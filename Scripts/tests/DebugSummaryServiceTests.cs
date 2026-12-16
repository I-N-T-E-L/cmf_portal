using System;
using System.Collections;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Reflection;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

public static class DebugSummaryServiceTests
{
    public static void CheckGeneralQueryEvidenceAndFailures()
    {
        var previous = System.Web.HttpContext.Current;
        try
        {
            var request = new System.Web.HttpContext(new System.Web.HttpRequest("", "http://localhost/", ""), new System.Web.HttpResponse(new StringWriter()));
            request.Items["CMF_DiscoveredHsdPlatforms"] = typeof(CmfPlatformCatalog).GetField("KnownPlatformMetadata", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            System.Web.SessionState.SessionStateUtility.AddHttpSessionStateToContext(request,
                new System.Web.SessionState.HttpSessionStateContainer("general-fixture", new System.Web.SessionState.SessionStateItemCollection(),
                    new System.Web.HttpStaticObjectsCollection(), 20, true, System.Web.HttpCookieMode.UseCookies, System.Web.SessionState.SessionStateMode.InProc, false));
            System.Web.HttpContext.Current = request;
            CheckGeneralQueryEvidenceAndFailuresCore();
        }
        finally { System.Web.HttpContext.Current = previous; }
    }

    private static void CheckGeneralQueryEvidenceAndFailuresCore()
    {
        foreach (string question in new[] { "How many CMF_DUPLICATE issues are reported in graphics component vs other components?", "Count CMF_OK", "What about 14028713965?", "What about CMF-42?", "Who has the most open CMFs assigned to them?", "Compare assignees", "Give priorities", "List all open issues", "Show closed_date" })
            Check(CmfGeneralQueryService.NeedsRecordEvidence(question), "Rich question routing must include field names, component comparisons and explicit record references: " + question);
        var ticketHistory = new List<CmfGlobalAssistantTurn> {
            new CmfGlobalAssistantTurn { Role = "user", Text = "Show HSD 14028713965 on NVL-H" },
            new CmfGlobalAssistantTurn { Role = "assistant", Text = "Related ID 14028739343" }
        };
        string followUp = CmfGeneralQueryService.ResolveEvidenceQuestion("What is its exact stored priority?", ticketHistory);
        Check(followUp.Contains("14028713965") && !followUp.Contains("14028739343"), "Ticket follow-ups must recover user IDs, never assistant-invented references.");
        Check(CmfGeneralQueryService.ResolveEvidenceQuestion("Show HSD 14028739343", ticketHistory) == "Show HSD 14028739343", "An explicit new ticket must override conversation context.");
        Check(CmfGeneralQueryService.ResolveEvidenceQuestion("Show priority counts by platform", ticketHistory) == "Show priority counts by platform", "Unrelated questions must not inherit a ticket filter.");
        ticketHistory.Add(new CmfGlobalAssistantTurn { Role = "user", Text = "Who is its owner?" });
        Check(CmfGeneralQueryService.ResolveEvidenceQuestion("Does its title mention HDR?", ticketHistory).Contains("14028713965"), "Consecutive ticket follow-ups must retain the user-supplied reference.");
        ticketHistory.Add(new CmfGlobalAssistantTurn { Role = "user", Text = "Show pending counts for WCL" });
        Check(CmfGeneralQueryService.ResolveEvidenceQuestion("What is its priority?", ticketHistory) == "What is its priority?", "A topic change must stop ticket-reference inheritance.");
        Check(CmfGeneralQueryService.ResolveEvidenceQuestion("Show HSD14028713965", null) == "Show HSD 14028713965", "Compact HSD references must route to exact numeric ticket evidence.");
        var liveContext = new CmfGeneralQueryContext();
        var liveCalls = new List<string>();
        CmfGeneralQueryService.AddLiveTicketEvidence(liveContext, "14028713965 14028713965 14028739343 14028739344 14028739345", id => {
            liveCalls.Add(id);
            if (id == "14028739343") return new HsdArticleData { FetchSuccess = false, FetchHttpStatusCode = 403, FetchError = "private provider details" };
            if (id == "14028739344") throw new InvalidOperationException("private transport details");
            return new HsdArticleData { FetchSuccess = true, FetchSource = "rest", InsightFields = new Dictionary<string, string> {
                { "description", "Verified description text" }, { "comments", new string('x', 13000) }, { "status", "open" }
            } };
        });
        Check(liveCalls.SequenceEqual(new[] { "14028713965", "14028739343", "14028739344", "14028739345" }), "Live lookups must deduplicate without dropping requested tickets after the third.");
        var liveTicket = liveContext.Sources.Single(source => source.Section == "Live ticket 14028713965").Values;
        Check(liveTicket["API field: description"] == "Verified description text" && liveTicket["API field: comments"].Length == 13000, "Live source fields must not be truncated by General Query.");
        Check(liveTicket["Coverage"].Contains("not establish absence") && liveTicket["Scope"].Contains("not dashboard"), "Live ticket evidence must declare incomplete history and separate dashboard scope.");
        Check(liveContext.Sources.Single(source => source.Section == "Live ticket 14028739343").Values["HTTP status"] == "403", "Permission failures must remain explicit rather than becoming nonexistent tickets.");
        Check(!new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(liveContext).Contains("private"), "Live provider errors must not expose internal response bodies or transport details.");
        var aggregateContext = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddLiveTicketEvidence(aggregateContext, "Show priority counts", id => { throw new Exception("must not fetch"); });
        Check(aggregateContext.Sources.Count == 0, "Aggregate questions must never trigger live ticket retrieval without numeric IDs.");
        var requestedFieldContext = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddLiveTicketEvidence(requestedFieldContext, "What is the BKC version for 14028713965?", id =>
            new HsdArticleData { FetchSuccess = true, InsightFields = new Dictionary<string, string> {
                { "comments", new string('x', 13000) }, { "description", new string('x', 13000) },
                { "fix_description", new string('x', 13000) }, { "client_platf.bug.bkc_bsp_version", "BKC-verified-value" }
            } });
        Check(requestedFieldContext.Sources.Single().Values["API field: client_platf.bug.bkc_bsp_version"] == "BKC-verified-value",
            "Requested API fields must precede unrelated long text so the evidence budget cannot hide the requested value.");
        Check(requestedFieldContext.Sources.Single().Values.Where(field => field.Key.StartsWith("API field: ")).Sum(field => field.Value.Length) > 36000,
            "All returned fields must remain available beyond the former per-ticket character budget.");
        var aging = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddPendingAgingEvidence(aging, "NVL-H", new int?[] { 0, 3, 4, 7, 8, 14, 15, null, -1 }, 9);
        var buckets = aging.Sources.Single().Values;
        Check(new[] { "0-3 days", "4-7 days", "8-14 days", "Over 14 days", "Unknown request date", "Future request date", "Total pending" }
            .Select(label => buckets[label]).SequenceEqual(new[] { "2", "2", "2", "1", "1", "1", "9" }), "Pending age bucket boundaries, unknowns, future dates and totals must be exact.");
        var emptyAging = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddPendingAgingEvidence(emptyAging, "Empty", new int?[0], 0);
        Check(emptyAging.Sources.Single().Values["Total pending"] == "0", "An empty pending queue must have explicit zero-count aging evidence.");
        bool mismatchRejected = false;
        try { CmfGeneralQueryService.AddPendingAgingEvidence(aging, "Mismatch", new int?[] { 1 }, 2); }
        catch (InvalidOperationException) { mismatchRejected = true; }
        Check(mismatchRejected && aging.Sources.Count == 1, "Aging population mismatches must fail before adding partial evidence.");
        Func<string, string, string, Dictionary<string, string>> record = (id, status, disposition) => new Dictionary<string, string> {
            { "cp_id", id }, { "status", status }, { "cmf_request", disposition }, { "sysdebug", "customer_must_fix" },
            { "customer_owner", "Actual owner" }, { "idst", "Assessment contact" }, { "component_group", "iGFX" },
            { "customer_company", "OEM" }, { "drivers", "M1" }, { "submitted_date", "2026-12-01" },
            { "ww_submitted", "WW48" }, { "priority", "p1-showstopper" }, { "los", "Yes" }, { "repro_on_rvp", "" }
        };
        var records = new[] { record("10000001", "open", "cmf_ok"), record("10000002", "verified", "cmf_duplicate"),
            record("10000003", "complete", "cmf_ok"), record("10000004", "future", "cmf_ok"),
            record("10000005", "open", "cmf_incomplete"), record("10000006", "rejected", "cmf_reject") };
        var pendingRecord = record("10000007", "open", "cmf_ask");
        pendingRecord["customer_owner"] = "Pending owner";
        records[2]["closed_date"] = "2026-12-03T12:55:18";
        records[2]["must_fix_for"] = "Customer release";
        records[2]["customer_impact"] = "1-critical";
        records[2]["ext_additional_info"] = new string('e', 42000);
        records[3]["promoted_id"] = "https://jira.example/browse/CMF-42";
        foreach (var queryCase in new[] {
            new { Question = "List accepted CMF issues excluding closed", Ids = new[] { "10000001", "10000002", "10000004" } },
            new { Question = "Show accepted records without closed", Ids = new[] { "10000001", "10000002", "10000004" } },
            new { Question = "List accepted CMFs except complete and rejected", Ids = new[] { "10000001", "10000002", "10000004" } },
            new { Question = "Show unique accepted CMF records", Ids = new[] { "10000001", "10000003", "10000004" } },
            new { Question = "List accepted CMFs excluding CMF_DUPLICATE", Ids = new[] { "10000001", "10000003", "10000004" } },
            new { Question = "List accepted CMFs without duplicates", Ids = new[] { "10000001", "10000003", "10000004" } },
            new { Question = "List CMF_INCOMPLETE and CMF_REJECT issue details", Ids = new[] { "10000005", "10000006" } },
            new { Question = "List implemented CMFs without future", Ids = new[] { "10000002" } },
            new { Question = "Show details for 10000005 with open and closed statuses", Ids = new[] { "10000005" } }
        })
        {
            var queryContext = new CmfGeneralQueryContext();
            var queryIntent = CmfGeneralQueryService.ReadQueryIntent(queryCase.Question);
            CmfGeneralQueryService.AddRecordEvidence(queryContext, "Fixture", records, new[] { pendingRecord }, queryIntent, 4, 1);
            Check(queryContext.Sources.Where(source => source.Section == "Issue detail").Select(source => source.Values["cp_id"])
                .SequenceEqual(queryCase.Ids), "Shared intent must select the requested record population: " + queryCase.Question);
            Check(queryContext.Sources.Single(source => source.Section == "Record evidence definitions").Values["Accepted CMFs"] == "4",
                "Record predicates must never alter canonical dashboard totals.");
        }
        var cohortContext = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(cohortContext, "Fixture", records, new[] { pendingRecord },
            "Count accepted CMFs by component excluding closed and CMF_DUPLICATE", 4, 1);
        Check(cohortContext.Sources.Single(source => source.Section == "Query record population").Values["Accepted CMFs"] == "2"
            && cohortContext.Sources.Single(source => source.Section == "Query record breakdown component_group").Values["Accepted CMFs"] == "2"
            && cohortContext.Sources.Single(source => source.Section == "Record breakdown component_group").Values["Accepted CMFs"] == "4"
            && !cohortContext.Sources.Any(source => source.Section == "Issue detail"),
            "Aggregate predicates must reuse detail semantics in separate cohort evidence without adding unrelated record bodies.");
        var dispositionContext = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(dispositionContext, "Fixture", records, new[] { pendingRecord },
            "Count CMF_INCOMPLETE by component", 4, 1);
        Check(dispositionContext.Sources.Single(source => source.Section == "Query record population").Values["Issue List matches"] == "1"
            && dispositionContext.Sources.Single(source => source.Section == "Query record population").Values["Accepted CMFs"] == "0"
            && dispositionContext.Sources.Single(source => source.Section == "Query record population").Values["Pending"] == "0",
            "Explicit disposition counts must use scoped Issue List rows without relabeling nonaccepted rows or merging Pending.");
        Check(CmfGeneralQueryService.ReadQueryIntent("Show the latest 2 accepted records").RequestedCount == 2
            && CmfGeneralQueryService.ReadQueryIntent("List the two latest accepted records").RequestedCount == 2
            && CmfGeneralQueryService.ReadQueryIntent("Compare counts for the last 12 weeks").RequestedCount == null
            && CmfGeneralQueryService.ReadQueryIntent("Show HSD 14028713965").RequestedCount == null,
            "Equivalent bounded list-size wording must normalize without mistaking ticket IDs for list limits.");
        var limitedContext = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(limitedContext, "Fixture", records, new[] { pendingRecord }, "List 2 accepted records", 4, 1);
        Check(limitedContext.Sources.Count(source => source.Section == "Issue detail") == 4
            && limitedContext.Sources.Single(source => source.Section == "Record detail availability").Values["Requested list size"] == "2"
            && limitedContext.Sources.Single(source => source.Section == "Issue detail" && source.Values["cp_id"] == "10000003").Values["ext_additional_info"].Length == 42000,
            "Requested answer size must never cap matching evidence or shorten stored fields.");
        foreach (string question in new[] { "List records where owner = 'Actual owner' and component = iGFX",
            "List records where customer_owner equals 'Actual owner' and component_group is iGFX" })
        {
            var fieldContext = new CmfGeneralQueryContext();
            var fieldIntent = CmfGeneralQueryService.ReadQueryIntent(question);
            Check(fieldIntent.FilterClarification == null && fieldIntent.FieldFilters.Select(filter => filter.Field)
                .SequenceEqual(new[] { "customer_owner", "component_group" }), "Field aliases must normalize to stored keys: " + question);
            CmfGeneralQueryService.AddRecordEvidence(fieldContext, "Fixture", records, new[] { pendingRecord }, fieldIntent, 4, 1);
            Check(fieldContext.Sources.Count(source => source.Section == "Issue detail") == 4
                && fieldContext.Sources.Single(source => source.Section == "Query record population").Values["Accepted CMFs"] == "4",
                "Equivalent field predicates must drive both details and grouped counts.");
        }
        var unknownFieldContext = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(unknownFieldContext, "Fixture", records, new[] { pendingRecord },
            "List accepted records where repro_on_rvp != No", 4, 1);
        Check(!unknownFieldContext.Sources.Any(source => source.Section == "Issue detail")
            && unknownFieldContext.Sources.Single(source => source.Section == "Query filter field coverage").Values["Issue List rows with unknown filter fields"] == "4",
            "Missing fields must not satisfy inequality predicates or prove absence.");
        var flagRecords = new[] { record("10000031", "open", "cmf_ok"), record("10000032", "open", "cmf_ok"), record("10000033", "open", "cmf_ok") };
        flagRecords[0]["regression"] = "false";
        flagRecords[1]["regression"] = "1";
        flagRecords[2]["regression"] = "N/A";
        var flagContext = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(flagContext, "Fixture", flagRecords, new Dictionary<string, string>[0],
            "List records where regression != No", 3, 0);
        Check(flagContext.Sources.Single(source => source.Section == "Issue detail").Values["cp_id"] == "10000032"
            && flagContext.Sources.Single(source => source.Section == "Query filter field coverage").Values["Issue List rows with unknown filter fields"] == "1",
            "Binary filters must share Yes/No/Unknown definitions; N/A is not a confirmed inequality match.");
        var literalIntent = CmfGeneralQueryService.ReadQueryIntent("List records with customer_owner = 'unique NVL open'");
        Check(!literalIntent.UniqueAccepted && literalIntent.StatusFilters.Count == 0 && literalIntent.NamedPlatforms.Count == 0,
            "Literal filter values must not alter count population, status or platform scope.");
        var equalityDisposition = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(equalityDisposition, "Fixture", records, new[] { pendingRecord },
            "List issues with cmf_request = CMF_INCOMPLETE", 4, 1);
        Check(equalityDisposition.Sources.Single(source => source.Section == "Issue detail").Values["cp_id"] == "10000005",
            "Explicit disposition equality must use the scoped Issue List, not only accepted CMFs.");
        var mixedPopulationContext = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(mixedPopulationContext, "Fixture", records, new[] { pendingRecord }, "List open and pending CMFs", 4, 1);
        Check(mixedPopulationContext.Sources.Where(source => source.Section == "Issue detail").Select(source => source.Values["cp_id"])
            .SequenceEqual(new[] { "10000001", "10000007" })
            && mixedPopulationContext.Sources.Single(source => source.Section == "Issue detail" && source.Values["cp_id"] == "10000007").Values["Queue"] == "Pending assessment",
            "Mixed accepted/Pending list requests must retain both separately labeled record populations.");
        foreach (string question in new[] { "List records where owner = Actual owner", "List records where owner = Alice or Bob",
            "List records where owner = Alice or component = iGFX", "List records where priority > 1", "List records where closed_date >= invalid",
            "Compare Closed across platforms with Open > 0 or Pending > 0" })
        {
            var clarificationResult = CmfGeneralQueryService.RunQuery(question, "CMF_NVL_H_ALL_COMPONENTS_TABLE", "Dashboard", null,
                new List<string> { "CMF_NVL_H_ALL_COMPONENTS_TABLE" }, (tables, query) => { throw new Exception("Must clarify before retrieval"); },
                text => { throw new Exception("Must not generate"); }, text => { throw new Exception("Must not review"); });
            Check(!clarificationResult.Success && clarificationResult.ErrorCode == "general-query-clarification"
                && clarificationResult.Answer == null && clarificationResult.UnsupportedRequest,
                "Unsafe partial or unsupported predicate syntax must clarify without retrieval/model calls: " + question);
        }
        var aggregateRecords = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(aggregateRecords, "Fixture", records, new[] { pendingRecord },
            "bring out the total cmf issues across platforms with component wise share", 4, 1);
        Check(!aggregateRecords.Sources.Any(source => source.Section == "Issue detail" || source.Section == "Record detail availability"),
            "Aggregate component-share questions must not attach unrelated full record bodies to the model request.");
        var aggregateComponent = aggregateRecords.Sources.Single(source => source.Section == "Record breakdown component_group").Values;
        Check(aggregateRecords.Sources.Single(source => source.Section == "Record evidence definitions").Values["Accepted CMFs"] == "4"
            && aggregateComponent["Accepted CMFs"] == "4" && aggregateComponent["Unique accepted"] == "3"
            && aggregateComponent["Duplicate accepted"] == "1" && aggregateComponent["Pending"] == "1",
            "Aggregate routing must preserve complete canonical populations, component counts and duplicate/queue distinctions.");
        foreach (string question in new[] {
            "bring up the total cmf issues across each platform, wiith component wise split",
            "Show total CMF issues for each of the platforms with component-wise split"
        })
        {
            var eachPlatformAggregate = new CmfGeneralQueryContext();
            CmfGeneralQueryService.AddRecordEvidence(eachPlatformAggregate, "Fixture", records, new[] { pendingRecord }, question, 4, 1);
            Check(!eachPlatformAggregate.Sources.Any(source => source.Section == "Issue detail" || source.Section == "Record detail availability")
                && eachPlatformAggregate.Sources.Single(source => source.Section == "Record breakdown component_group").Values["Accepted CMFs"] == "4",
                "Each-platform aggregate wording must retain component counts without unrelated full record bodies: " + question);
        }
        var eachRecordDetails = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(eachRecordDetails, "Fixture", records, new[] { pendingRecord },
            "Show the total count and priority of each record", 4, 1);
        Check(eachRecordDetails.Sources.Count(source => source.Section == "Issue detail") == 4,
            "Each-record wording must still receive complete per-record evidence, even alongside an aggregate count.");
        var aggregateWithList = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(aggregateWithList, "Fixture", records, new[] { pendingRecord },
            "Show the total count and list all accepted CMF issues", 4, 1);
        Check(aggregateWithList.Sources.Count(source => source.Section == "Issue detail") == 4
            && aggregateWithList.Sources.Single(source => source.Section == "Issue detail" && source.Values["cp_id"] == "10000003").Values["ext_additional_info"].Length == 42000,
            "A mixed count/list request must retain every matching record and its full stored fields.");
        var aggregateWithField = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(aggregateWithField, "Fixture", records, new[] { pendingRecord },
            "How many CMF issues have customer_impact 1-critical?", 4, 1);
        Check(aggregateWithField.Sources.Count(source => source.Section == "Issue detail") == 4
            && aggregateWithField.Sources.Single(source => source.Section == "Issue detail" && source.Values["cp_id"] == "10000003").Values["customer_impact"] == "1-critical",
            "Named stored-field filters must retain full record evidence even when the question asks for a count.");
        var rich = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(rich, "Fixture", records, new[] { pendingRecord },
            "executive customer component owner driver milestone priority workweek submissions closure reasons recent sighting details 10000003", 4, 1);
        Check(rich.Sources.Single(source => source.Section == "Accepted lifecycle statuses").Values["verified"] == "1", "Verified needs its own accepted lifecycle count.");
        Check(rich.Sources.Single(source => source.Section == "Disposition distribution" && source.Values["Disposition"] == "cmf_incomplete").Values["Count"] == "1", "Incomplete dispositions must use the full issue population.");
        var ownerRows = rich.Sources.Where(source => source.Section == "Record breakdown customer_owner").ToList();
        Check(ownerRows.Single(source => source.Values["Value"] == "Actual owner").Values["Open"] == "1"
            && ownerRows.Single(source => source.Values["Value"] == "Pending owner").Values["Pending"] == "1"
            && !ownerRows.Any(source => source.Values["Value"] == "Assessment contact"), "Actual owners must not be replaced by iDST contacts or include verified as Open.");
        var classification = rich.Sources.Single(source => source.Section == "Issue classifications").Values;
        Check(classification["regression Unknown"] == "4" && classification["repro_on_rvp Unknown"] == "4", "Missing flags must remain Unknown, not No.");
        Check(classification["Promoted"] == "1", "Jira promotion references must not be discarded for lacking a numeric HSD ID.");
        Check(rich.Sources.Single(source => source.Section == "Disposition distribution" && source.Values["Disposition"] == "cmf_ask").Values["Count"] == "0", "Known absent dispositions must have explicit zeros, separate from the pending queue.");
        Check(rich.Sources.Single(source => source.Section == "Issue detail").Values["cp_id"] == "10000003", "A direct ID lookup must include closed records, not just Open/Pending facts.");
        Check(rich.Sources.Single(source => source.Section == "Issue detail").Values["closed_date"] == "2026-12-03T12:55:18"
            && rich.Sources.Single(source => source.Section == "Issue detail").Values["must_fix_for"] == "Customer release", "Closure dates and must-fix targets must retain their stored values.");
        Check(rich.Sources.Single(source => source.Section == "Issue detail").Values["customer_impact"] == "1-critical"
            && rich.Sources.Single(source => source.Section == "Issue detail").Values["ext_additional_info"].Length == 42000,
            "Every loaded public record field must survive detail projection without truncation.");
        foreach (string question in new[] { "Who has the most open CMFs assigned to them?", "Compare assignee counts", "Who is responsible for open CMFs?" })
        {
            var ownerContext = new CmfGeneralQueryContext();
            CmfGeneralQueryService.AddRecordEvidence(ownerContext, "Fixture", records, new[] { pendingRecord }, question, 4, 1);
            Check(ownerContext.Sources.Any(source => source.Section == "Record breakdown customer_owner" && source.Values["Value"] == "Actual owner" && source.Values["Open"] == "1"),
                "Equivalent ownership questions must receive actual-owner evidence: " + question);
        }
        var largeList = new CmfGeneralQueryContext();
        var manyRecords = Enumerable.Range(0, 40).Select(index => record((10000100 + index).ToString(), "open", "cmf_ok")).ToList();
        CmfGeneralQueryService.AddRecordEvidence(largeList, "Fixture", manyRecords, new Dictionary<string, string>[0], "List all open issues", 40, 0);
        Check(largeList.Sources.Count(source => source.Section == "Issue detail") == 40
            && largeList.Sources.Single(source => source.Section == "Record detail availability").Values["Returned records"] == "40", "Complete detail lists must extend beyond 25 records.");
        Check(rich.Sources.Any(source => source.Section == "Record breakdown ww_submitted" && source.Values["Value"] == "WW48"), "Submission workweek must come from ww_submitted.");
        var closedDetails = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(closedDetails, "Fixture", records, new[] { pendingRecord }, "Show recent closed sighting details", 4, 1);
        Check(closedDetails.Sources.Single(source => source.Section == "Issue detail").Values["cp_id"] == "10000003", "Closed lists must filter before sorting and limiting, not return recent open records.");
        var promotedDetails = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(promotedDetails, "Fixture", records, new[] { pendingRecord }, "Show details for CMF-42", 4, 1);
        Check(promotedDetails.Sources.Single(source => source.Section == "Issue detail").Values["cp_id"] == "10000004", "Jira promotion lookup must resolve its underlying CMF record.");
        var recentDetails = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(recentDetails, "Fixture", records, new[] { pendingRecord },
            "List recent CMF sightings with sighting IDs, promoted IDs, titles, owners, components and statuses", 4, 1);
        Check(recentDetails.Sources.Count(source => source.Section == "Issue detail") == 4,
            "Asking for a promoted-ID column must not filter unpromoted recent sightings out of the list.");
        var recencyRecords = new[] { record("10000011", "open", "cmf_ok"), record("10000012", "complete", "cmf_duplicate"),
            record("10000013", "open", "cmf_incomplete"), record("10000014", "open", "cmf_ok") };
        recencyRecords[0]["submitted_date"] = "2026-11-30T07:45:00";
        recencyRecords[0]["date_cmf_decided"] = "2026-11-30T08:00:00";
        recencyRecords[1]["submitted_date"] = "2026-11-20T07:45:00";
        recencyRecords[1]["date_cmf_decided"] = "2026-12-03T17:22:00";
        recencyRecords[2]["date_cmf_decided"] = "2026-12-04T17:22:00";
        recencyRecords[3]["date_cmf_decided"] = "invalid";
        var dateRangeContext = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(dateRangeContext, "Fixture", recencyRecords, new[] { pendingRecord },
            "List accepted CMFs where date_cmf_decided >= '2026-12-01' and date_cmf_decided <= '2026-12-03'", 3, 1);
        Check(dateRangeContext.Sources.Single(source => source.Section == "Issue detail").Values["cp_id"] == "10000012"
            && dateRangeContext.Sources.Single(source => source.Section == "Record evidence definitions").Values["Accepted CMFs"] == "3"
            && dateRangeContext.Sources.Single(source => source.Section == "Query filter field coverage").Values["Issue List rows with unknown filter fields"] == "1",
            "Date predicates must include the whole final calendar day, exclude nonaccepted rows and expose missing dates without changing canonical totals.");
        foreach (string question in new[] { "Show earliest accepted CMF", "List oldest accepted records", "List accepted records by decision date ascending" })
        {
            var ascendingContext = new CmfGeneralQueryContext();
            CmfGeneralQueryService.AddRecordEvidence(ascendingContext, "Fixture", recencyRecords, new[] { pendingRecord }, question, 3, 1);
            Check(ascendingContext.Sources.Where(source => source.Section == "Issue detail").Select(source => source.Values["cp_id"])
                .SequenceEqual(new[] { "10000011", "10000012", "10000014" })
                && ascendingContext.Sources.Single(source => source.Section == "Record detail availability").Values["Ordering"].StartsWith("date_cmf_decided ascending")
                && ascendingContext.Sources.Single(source => source.Section == "Record detail availability").Values["Unknown ordering dates"] == "1",
                "Ascending date intent must use real event dates and keep unknowns last: " + question);
        }
        foreach (string question in new[] { "fetch the hsd id of latest accepted cmf issue in NVL-H", "Latest accepted CMF", "Most recently approved CMF",
            "List recent acceptance records", "Latest accepted CMF; include its submitted date" })
        {
            Check(CmfGeneralQueryService.NeedsRecordEvidence(question), "Acceptance questions must load record evidence: " + question);
            var acceptanceContext = new CmfGeneralQueryContext();
            CmfGeneralQueryService.AddRecordEvidence(acceptanceContext, "Fixture", recencyRecords, new[] { pendingRecord }, question, 3, 1);
            var acceptanceDetails = acceptanceContext.Sources.Where(source => source.Section == "Issue detail").ToList();
            var availability = acceptanceContext.Sources.Single(source => source.Section == "Record detail availability").Values;
            Check(acceptanceDetails.Select(source => source.Values["cp_id"]).SequenceEqual(new[] { "10000012", "10000011", "10000014" }),
                "Latest acceptance must use decision dates, include closed duplicates, exclude nonaccepted records and leave unknown dates last: " + question);
            Check(availability["Ordering"].StartsWith("date_cmf_decided descending") && availability["Unknown ordering dates"] == "1",
                "Acceptance evidence must expose its ordering date and incomplete date coverage.");
        }
        foreach (string question in new[] { "Latest accepted CMF by submitted date", "Latest accepted CMF using submitted_date", "Latest submitted accepted CMF", "List recent sightings" })
        {
            var submissionContext = new CmfGeneralQueryContext();
            CmfGeneralQueryService.AddRecordEvidence(submissionContext, "Fixture", recencyRecords, new[] { pendingRecord }, question, 3, 1);
            Check(submissionContext.Sources.First(source => source.Section == "Issue detail").Values["cp_id"] == "10000014"
                && submissionContext.Sources.Single(source => source.Section == "Record detail availability").Values["Ordering"].StartsWith("submitted_date descending"),
                "Explicit submission ordering and unqualified sightings must retain submission-date ordering: " + question);
        }
        var pendingRecency = new CmfGeneralQueryContext();
        pendingRecord["date_cmf_ask"] = "2026-12-02T08:00:00";
        CmfGeneralQueryService.AddRecordEvidence(pendingRecency, "Fixture", recencyRecords, new[] { pendingRecord }, "Show latest pending request and its acceptance date", 3, 1);
        Check(pendingRecency.Sources.Single(source => source.Section == "Record detail availability").Values["Ordering"].StartsWith("date_cmf_ask descending"),
            "Pending request ordering must remain based on the queue request date, not acceptance.");
        var lifecycleRecords = new[] { record("10000021", "complete", "cmf_ok"), record("10000022", "rejected", "cmf_duplicate"),
            record("10000023", "complete", "cmf_ok"), record("10000024", "open", "cmf_ok") };
        lifecycleRecords[0]["submitted_date"] = "2026-12-04T08:00:00";
        lifecycleRecords[0]["date_cmf_decided"] = "2026-12-04T09:00:00";
        lifecycleRecords[0]["closed_date"] = "2026-12-02T08:00:00";
        lifecycleRecords[0]["updated_date"] = "2026-12-02T09:00:00";
        lifecycleRecords[1]["closed_date"] = "2026-12-03T08:00:00";
        lifecycleRecords[1]["updated_date"] = "2026-12-01T09:00:00";
        lifecycleRecords[2]["closed_date"] = "invalid";
        lifecycleRecords[2]["updated_date"] = "invalid";
        lifecycleRecords[2]["status_updated_on"] = "2026-12-05T09:00:00";
        lifecycleRecords[3]["closed_date"] = "2026-12-04T08:00:00";
        lifecycleRecords[3]["updated_date"] = "2026-12-04T09:00:00";
        foreach (string question in new[] { "recently closed", "Latest closed accepted CMF", "List recent CMF closures", "Which accepted CMF was closed most recently?" })
        {
            Check(CmfGeneralQueryService.NeedsRecordEvidence(question), "Closure recency must load detail evidence: " + question);
            var closureContext = new CmfGeneralQueryContext();
            CmfGeneralQueryService.AddRecordEvidence(closureContext, "Fixture", lifecycleRecords, new[] { pendingRecord }, question, 4, 1);
            Check(closureContext.Sources.Where(source => source.Section == "Issue detail").Select(source => source.Values["cp_id"])
                .SequenceEqual(new[] { "10000022", "10000021", "10000023" }), "Closure recency must sort closed records by closure date, not submission or acceptance: " + question);
            Check(closureContext.Sources.Single(source => source.Section == "Record detail availability").Values["Ordering"].StartsWith("closed_date descending")
                && closureContext.Sources.Single(source => source.Section == "Record detail availability").Values["Unknown ordering dates"] == "1",
                "Invalid closure dates must remain unknown and sort last.");
        }
        foreach (string question in new[] { "recently updated", "Latest updated accepted CMFs", "List recently modified CMFs", "Which accepted CMF was updated most recently?",
            "Show recently updated accepted CMFs with closed_date and submission date" })
        {
            Check(CmfGeneralQueryService.NeedsRecordEvidence(question), "Update recency must load detail evidence: " + question);
            var updateContext = new CmfGeneralQueryContext();
            CmfGeneralQueryService.AddRecordEvidence(updateContext, "Fixture", lifecycleRecords, new[] { pendingRecord }, question, 4, 1);
            Check(updateContext.Sources.Where(source => source.Section == "Issue detail").Select(source => source.Values["cp_id"])
                .SequenceEqual(new[] { "10000024", "10000021", "10000022", "10000023" }), "Update recency must use record updates, not status changes or requested display dates: " + question);
            Check(updateContext.Sources.Single(source => source.Section == "Record detail availability").Values["Ordering"].StartsWith("updated_date descending")
                && updateContext.Sources.Single(source => source.Section == "Record detail availability").Values["Unknown ordering dates"] == "1",
                "Invalid update timestamps must not fall back to status_updated_on.");
        }
        foreach (var ordering in new[] {
            new { Question = "Show recently closed CMFs by submitted date", Field = "submitted_date" },
            new { Question = "Show recently updated CMFs by decision date", Field = "date_cmf_decided" },
            new { Question = "Show recently accepted closed CMFs", Field = "date_cmf_decided" },
            new { Question = "Show recent closed CMFs using closure timestamp", Field = "closed_date" },
            new { Question = "Show latest accepted CMFs by update timestamp", Field = "updated_date" },
            new { Question = "Show recently updated pending requests", Field = "updated_date" }
        })
        {
            var orderingContext = new CmfGeneralQueryContext();
            CmfGeneralQueryService.AddRecordEvidence(orderingContext, "Fixture", lifecycleRecords, new[] { pendingRecord }, ordering.Question, 4, 1);
            Check(orderingContext.Sources.Single(source => source.Section == "Record detail availability").Values["Ordering"].StartsWith(ordering.Field + " descending"),
                "Explicit date ordering and the recency event must take precedence over cohort wording: " + ordering.Question);
        }
        var missingUpdateRecords = lifecycleRecords.Select(row => new Dictionary<string, string>(row)).ToList();
        foreach (var row in missingUpdateRecords) row.Remove("updated_date");
        var missingUpdates = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(missingUpdates, "Fixture", missingUpdateRecords, new[] { pendingRecord }, "Show recently updated CMFs", 4, 1);
        Check(missingUpdates.Sources.Single(source => source.Section == "Record detail availability").Values["Unknown ordering dates"] == "4"
            && missingUpdates.Sources.Where(source => source.Section == "Issue detail").All(source => source.Values["updated_date"] == ""),
            "Unavailable update timestamps must stay explicitly unknown, never borrowed from other dates.");
        var onlyPromoted = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(onlyPromoted, "Fixture", records, new[] { pendingRecord },
            "Summarize promoted CMF bug counts and available promoted sighting IDs", 4, 1);
        Check(onlyPromoted.Sources.Single(source => source.Section == "Issue detail").Values["cp_id"] == "10000004",
            "An explicit promoted-CMF request must still filter to promoted records.");
        var emptyRecords = new CmfGeneralQueryContext();
        CmfGeneralQueryService.AddRecordEvidence(emptyRecords, "Empty", new Dictionary<string, string>[0], new Dictionary<string, string>[0], "dispositions", 0, 0);
        Check(emptyRecords.Sources.Where(source => source.Section == "Disposition distribution").All(source => source.Values["Count"] == "0"
            && source.Values["Percent of all issue records"].StartsWith("Undefined")), "Empty scope rates are undefined, not zero percent.");
        var mismatch = new CmfGeneralQueryContext();
        bool richMismatch = false;
        try { CmfGeneralQueryService.AddRecordEvidence(mismatch, "Fixture", records, new[] { pendingRecord }, "owners", 5, 1); }
        catch (InvalidOperationException) { richMismatch = true; }
        Check(richMismatch && mismatch.Sources.Count == 0, "Rich evidence must reconcile before publishing partial sources.");
        var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
        var platforms = CmfGlobalAssistantService.GetAvailablePlatformTables().Keys.ToList();
        var context = new CmfGeneralQueryContext { DateScope = "All dates", Guidance = "Fixture evidence" };
        string[] labels = { "NVL-H", "NVL-Hx", "NVL-S" };
        int[] counts = { 14, 3, 4 };
        int[] unique = { 10, 2, 4 };
        for (int index = 0; index < labels.Length; index++)
            context.Add(labels[index], "Summary", new Dictionary<string, string> {
                { "Metric", "Implemented" }, { "Value", counts[index].ToString() }, { "Unique", unique[index].ToString() }
            });
        Check(CmfGeneralQueryService.SerializeEvidence(context) == serializer.Serialize(context),
            "Small evidence must keep its original JSON when shared-column packing would be larger.");
        var packedContext = new CmfGeneralQueryContext { DateScope = "All dates", CapturedAt = "2026-12-05", Guidance = "Complete fixture guidance" };
        for (int index = 0; index < 120; index++)
        {
            var values = new Dictionary<string, string> {
                { "Metric", "Accepted component total" }, { "Value", index.ToString() },
                { "Component", "Component-" + index }, { "Unique", "0014" }, { "Duplicates", "0" },
                { "Unknown flag", null }, { "Empty text", "" }, { "Multiline text", "line one\nline two\t\"quoted\"" },
                { "Unicode text", "\u65e5\u672c\u8a9e" }, { "Case", "Upper" }, { "case", "Lower" }
            };
            if (index == 17) values.Add("Only this source has this field", new string('q', 42000) + "full-field-end-marker");
            packedContext.Add(index < 80 ? "NVL-H" : "NVL-Hx", index % 40 == 0 ? "Alternate section" : "Component breakdown", values);
        }
        packedContext.Add(null, null, null);
        packedContext.Add(null, null, new Dictionary<string, string>());
        packedContext.Add("NVL-H", "Component breakdown", new Dictionary<string, string> { { "Value", "last-source-marker" } });
        var unlimitedSerializer = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        string originalEvidence = unlimitedSerializer.Serialize(packedContext);
        string packedEvidence = CmfGeneralQueryService.SerializeEvidence(packedContext);
        var packedObject = (IDictionary)unlimitedSerializer.DeserializeObject(packedEvidence);
        Check(packedObject.Contains("SourceGroups") && packedEvidence.Length < originalEvidence.Length,
            "Repeated evidence fields must use a smaller lossless source-group encoding.");
        Check((string)packedObject["DateScope"] == packedContext.DateScope && (string)packedObject["CapturedAt"] == packedContext.CapturedAt
            && (string)packedObject["Guidance"] == packedContext.Guidance, "Packing must preserve date scope, capture time and all guidance.");
        int sourceIndex = 0;
        foreach (IDictionary group in (IList)packedObject["SourceGroups"])
        {
            var columns = group["Columns"] as IList;
            foreach (IList row in (IList)group["Rows"])
            {
                var expectedSource = packedContext.Sources[sourceIndex++];
                Check((string)row[0] == expectedSource.Id && (string)group["Platform"] == expectedSource.Platform
                    && (string)group["Section"] == expectedSource.Section, "Packing must preserve exact source IDs, labels and original source order.");
                Check((columns == null) == (expectedSource.Values == null), "Packing must distinguish null fields from an empty field dictionary.");
                Check(row.Count == 1 + (expectedSource.Values == null ? 0 : expectedSource.Values.Count), "Every source must retain all fields with no caps.");
                if (columns != null)
                    for (int columnIndex = 0; columnIndex < columns.Count; columnIndex++)
                        Check(expectedSource.Values.ContainsKey((string)columns[columnIndex])
                            && expectedSource.Values[(string)columns[columnIndex]] == (string)row[columnIndex + 1],
                            "Packing must preserve exact field names and values, including case, Unicode, nulls and long text.");
            }
        }
        Check(sourceIndex == packedContext.Sources.Count && unlimitedSerializer.Serialize(packedContext) == originalEvidence,
            "Packing must neither lose sources nor mutate the canonical context.");
        Console.WriteLine("General Query evidence packing: original=" + originalEvidence.Length + "; packed=" + packedEvidence.Length + "; sources=" + sourceIndex);
        string valid = serializer.Serialize(new { answer = "NVL-H: 14; NVL-Hx: 3; NVL-S: 4.", sources = new[] { "source-1", "source-2", "source-3" } });
        Func<string, string> approve = text => {
            Check(text.Contains("\nProposed chart:\n") && (text.Contains("\"ChartType\":\"bar\"") || text.Contains("\nProposed chart:\nnull")), "The exact chart or its absence must be included in the independent evidence review.");
            string hash = System.Text.RegularExpressions.Regex.Match(text, "\"hash\":\"([a-f0-9]+)\"").Groups[1].Value;
            return serializer.Serialize(new { hash = hash, supported = true, numbersCorrect = true, scopeCorrect = true,
                answersQuestion = true, comparisonsCorrect = true, reason = "" });
        };
        Func<Func<string, string>, Func<string, string>, CmfGlobalAssistantResponse> run = (generate, verify) =>
            CmfGeneralQueryService.RunQuery("Compare implemented CMFs in the NVL family", "CMF_NVL_H_ALL_COMPONENTS_TABLE", "Dashboard", null,
                platforms, (tables, question) => context, generate, verify, true);
        string sharedPlan = null;
        int sharedInferenceCalls = 0;
        string sharedQuestion = "List the two oldest unique accepted CMF records by component, excluding closed, where owner = 'Actual owner'";
        var sharedIntentResult = CmfGeneralQueryService.RunQuery(sharedQuestion, platforms[0], "Dashboard", null, platforms, null,
            text => {
                const string marker = "\nResolved query intent (server parsing; not source evidence):\n";
                int start = text.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
                sharedPlan = text.Substring(start, text.IndexOf("\nServer evidence:\n", start, StringComparison.Ordinal) - start);
                var plan = (IDictionary)serializer.DeserializeObject(sharedPlan);
                Check((string)plan["IntentOrigin"] == "ai" && (int)plan["RequestedCount"] == 2 && (bool)plan["OrderAscending"] && (bool)plan["UniqueAccepted"]
                    && ((IList)plan["ExcludedStatuses"]).Count == 2 && ((IList)plan["FieldFilters"]).Count == 1
                    && (string)plan["DateScope"] == "All dates" && text.EndsWith("\nQuestion:\n" + sharedQuestion, StringComparison.Ordinal),
                    "Generation must receive the full normalized intent, actual date scope and unchanged raw question.");
                return serializer.Serialize(new { answer = "Shared intent fixture.", sources = new[] { "source-1" } });
            }, text => {
                Check(sharedPlan != null && text.Contains("\nResolved query intent (server parsing; not source evidence):\n" + sharedPlan + "\nQuestion:\n"),
                    "Independent review must receive exactly the same resolved query plan as generation.");
                return approve(text);
            }, loadIntentContext: (tables, queryIntent) => {
                Check(queryIntent.RequestedCount == 2 && queryIntent.OrderAscending && queryIntent.ResolvedPlatforms.SequenceEqual(tables),
                    "The production-style typed loader must receive the same intent and resolved platform scope.");
                var loaded = new CmfGeneralQueryContext { DateScope = "All dates" };
                CmfGeneralQueryService.AddRecordEvidence(loaded, "Fixture", records, new[] { pendingRecord }, queryIntent, 4, 1);
                return loaded;
            }, inferIntent: text => {
                sharedInferenceCalls++;
                return serializer.Serialize(new { Decision = "apply", Clarification = "",
                    Intent = CmfRequestIntentService.CreateBaseline(sharedQuestion) });
            });
        Check(sharedIntentResult.Success && sharedIntentResult.Mode == "ai" && sharedInferenceCalls == 1, "AI shared intent publication still requires independent approval and exactly one planning call.");
        foreach (string approvedQuestion in new[] { "list top 5 ingredients with highest cmf_approved", "list top 5 ingredients with highest Total_CMF_Approved" })
        {
            var approvedIntent = CmfRequestIntentService.CreateBaseline(approvedQuestion);
            Check(approvedIntent.IndicatorSections.Count == 0 && approvedIntent.RequestedCount == 5
                && !approvedIntent.OrderAscending && approvedIntent.FieldFilters.Count == 0,
                "User field wording must not require a query-specific indicator alias in the baseline parser.");
            int approvedPlanningCalls = 0;
            var approvedPlan = CmfRequestIntentService.Infer(approvedQuestion, "general", platforms[0], null, platforms, text => {
                approvedPlanningCalls++;
                Check(text.Contains("Published field catalog (server schema; not record data)")
                    && text.Contains("\"SourceField\":\"Total_CMF_Approved\"") && text.Contains("\"DisplayName\":\"Approved CMFs\"")
                    && !text.Contains("cmf_approved and Total_CMF_Approved name"),
                    "The AI planner must receive existing source/display field relationships, not a query-specific alias instruction.");
                approvedIntent.PublishedFields.Add(new CmfGeneralQueryService.PublishedFieldSelection {
                    FieldId = "Ingredient Indicator.Total_CMF_Approved", Operation = "rank" });
                approvedIntent.Metrics.Clear();
                approvedIntent.IncludeDetails = false;
                approvedIntent.OrderingDate = null;
                return serializer.Serialize(new { Decision = "apply", Clarification = (string)null, Intent = approvedIntent });
            });
            Check(approvedPlanningCalls == 1 && approvedPlan.Question == approvedQuestion
                && approvedPlan.IndicatorSections.SequenceEqual(new[] { "Ingredient Indicator" }) && !approvedPlan.NeedsRecords
                && approvedPlan.PublishedFields.Single().Operation == "rank",
                "Catalog selections must drive source loading without record recomputation in one planning call.");
        }
        var publishedCatalog = CmfGeneralQueryService.GetQueryFieldCatalog();
        Check(publishedCatalog.Select(field => field.Id).Distinct().Count() == publishedCatalog.Count
            && publishedCatalog.Count(field => field.SourceField == "Total_CMF_Approved") == 3
            && publishedCatalog.Single(field => field.Id == "Design Indicator.SWImageFreeze").Operations.SequenceEqual(new[] { "select" })
            && publishedCatalog.Single(field => field.Id == "Ingredient Indicator.crit_tpt").Unit == "days"
            && publishedCatalog.Single(field => field.Id == "OEM Indicator.CustomerIssuePercentage").Unit == "percent",
            "The catalog must retain source-specific IDs, numeric units and nonnumeric field capabilities.");
        foreach (var field in publishedCatalog.Where(field => field.DataType == "number"))
        {
            string catalogQuestion = "Rank the five highest published " + field.DisplayName + " values";
            string resolvedPlan = null;
            int catalogPlanningCalls = 0;
            int catalogLoadingCalls = 0;
            var catalogResponse = CmfGeneralQueryService.RunQuery(catalogQuestion, platforms[0], "Dashboard", null, platforms, null,
                text => {
                    const string marker = "\nResolved query intent (server parsing; not source evidence):\n";
                    int start = text.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
                    resolvedPlan = text.Substring(start, text.IndexOf("\nServer evidence:\n", start, StringComparison.Ordinal) - start);
                    Check(resolvedPlan.Contains("\"FieldId\":\"" + field.Id + "\"") && resolvedPlan.Contains("\"Operation\":\"rank\"")
                        && resolvedPlan.Contains("\"SourceField\":\"" + field.SourceField + "\"")
                        && resolvedPlan.Contains("\"Unit\":\"" + field.Unit + "\""),
                        "Generation must receive validated field IDs, operations and resolved source metadata.");
                    return serializer.Serialize(new { answer = "Published field fixture.", sources = new[] { "source-1" } });
                }, text => {
                    Check(resolvedPlan != null && text.Contains("\nResolved query intent (server parsing; not source evidence):\n" + resolvedPlan + "\nQuestion:\n"),
                        "Independent review must receive identical catalog selections and source metadata.");
                    return approve(text);
                }, loadIntentContext: (tables, queryIntent) => {
                    catalogLoadingCalls++;
                    Check(queryIntent.IndicatorSections.SequenceEqual(new[] { field.Section }) && !queryIntent.NeedsRecords
                        && queryIntent.GroupFields.SequenceEqual(new[] { field.GroupField }),
                        "Only the validated catalog source and published grouping may control indicator loading.");
                    var loaded = new CmfGeneralQueryContext { DateScope = "All dates" };
                    loaded.Add("Fixture", field.Section, new Dictionary<string, string> { { field.DisplayName, "4" } });
                    return loaded;
                }, inferIntent: text => {
                    catalogPlanningCalls++;
                    Check(text.Contains("\"Id\":\"Issue List.customer_owner\"") && text.Contains("\"Id\":\"Summary.Pending\"")
                        && text.Contains("Published source definitions") && text.Contains("SQL AVG(int)"),
                        "AI planning needs existing record fields, canonical metrics and exact published population definitions.");
                    var plan = CmfRequestIntentService.CreateBaseline(catalogQuestion);
                    plan.PublishedFields.Add(new CmfGeneralQueryService.PublishedFieldSelection { FieldId = field.Id, Operation = "rank" });
                    plan.IndicatorSections.Clear();
                    plan.Metrics.Clear();
                    plan.StatusFilters.Clear();
                    plan.DispositionFilters.Clear();
                    plan.GroupFields = new List<string> { field.GroupField };
                    plan.OrderingDate = null;
                    plan.IncludeDetails = false;
                    plan.RequestedCount = 5;
                    return serializer.Serialize(new { Decision = "apply", Clarification = "", Intent = plan });
                });
            Check(catalogResponse.Success && catalogPlanningCalls == 1 && catalogLoadingCalls == 1,
                "Published numeric field " + field.Id + " must support catalog-routed, independently reviewed rankings in one planning call. "
                    + catalogResponse.ErrorCode + ": " + catalogResponse.Message);
            string chartQuestion = "Line chart of published " + field.DisplayName;
            int chartPlanningCalls = 0;
            int chartLoadingCalls = 0;
            var catalogChart = CmfGeneralQueryService.SuggestTrendChartsWithIntent(chartQuestion, platforms[0], null, platforms,
                (tables, queryIntent) => {
                    chartLoadingCalls++;
                    Check(queryIntent.IndicatorSections.SequenceEqual(new[] { field.Section }) && !queryIntent.NeedsRecords,
                        "Catalog indicator chart selections must route to the same published source without loading records.");
                    var loaded = new CmfGeneralQueryContext { DateScope = "All dates" };
                    foreach (string value in new[] { "9", "Unavailable (no measured value)", "0" })
                        loaded.Add("Fixture", field.Section, new Dictionary<string, string> { { field.DisplayName, value } });
                    return loaded;
                }, text => {
                    chartPlanningCalls++;
                    var plan = CmfRequestIntentService.CreateBaseline(chartQuestion);
                    plan.IndicatorSections.Clear();
                    plan.Metrics.Clear();
                    plan.StatusFilters.Clear();
                    plan.DispositionFilters.Clear();
                    plan.GroupFields = new List<string> { field.GroupField };
                    plan.OrderingDate = null;
                    plan.IncludeDetails = false;
                    plan.PublishedFields.Add(new CmfGeneralQueryService.PublishedFieldSelection { FieldId = field.Id, Operation = "chart" });
                    plan.Trend.Kind = "indicator";
                    plan.Trend.Measure = field.DisplayName;
                    plan.Trend.ChartTypes.Add("line");
                    return serializer.Serialize(new { Decision = "apply", Clarification = "", Intent = plan });
                });
            Check(catalogChart.Success && catalogChart.HasChart && catalogChart.Chart.ChartType == "line"
                && catalogChart.Chart.Series.Single().NumericData.SequenceEqual(new decimal?[] { 9m, null, 0m })
                && chartPlanningCalls == 1 && chartLoadingCalls == 1,
                "Published numeric field " + field.Id + " must preserve measured values, gaps and zero in catalog-routed Trend charts.");
        }
        foreach (string invalidSelection in new[] { "unknown-id", "text-rank", "bad-operation", "wrong-source", "regroup", "record-filter", "record-date", "duplicate", "missing-id", "extra-key", "general-chart" })
        {
            const string selectionQuestion = "Rank published ingredient measurements";
            int invalidPlanningCalls = 0;
            var failedSelection = CmfGeneralQueryService.RunQuery(selectionQuestion, platforms[0], "Dashboard", null, platforms,
                (tables, query) => { throw new Exception("An invalid catalog selection must not load evidence."); },
                text => { throw new Exception("An invalid catalog selection must not generate an answer."); },
                text => { throw new Exception("An invalid catalog selection must not run review."); },
                inferIntent: text => {
                    invalidPlanningCalls++;
                    var plan = CmfRequestIntentService.CreateBaseline(selectionQuestion);
                    plan.IndicatorSections.Clear();
                    plan.Metrics.Clear();
                    plan.OrderingDate = null;
                    plan.PublishedFields.Add(new CmfGeneralQueryService.PublishedFieldSelection {
                        FieldId = invalidSelection == "unknown-id" ? "Ingredient Indicator.Invented" : invalidSelection == "text-rank"
                            ? "Ingredient Indicator.Component" : "Ingredient Indicator.Noise",
                        Operation = invalidSelection == "bad-operation" ? "execute-sql" : invalidSelection == "general-chart" ? "chart" : "rank"
                    });
                    if (invalidSelection == "wrong-source") plan.IndicatorSections.Add("OEM Indicator");
                    if (invalidSelection == "regroup") plan.GroupFields = new List<string> { "customer_owner" };
                    if (invalidSelection == "record-filter") plan.FieldFilters.Add(new CmfGeneralQueryService.RecordFieldPredicate { Field = "priority", Operator = "=", Value = "P1" });
                    if (invalidSelection == "record-date") plan.OrderingDate = "submitted_date";
                    if (invalidSelection == "duplicate") plan.PublishedFields.Add(plan.PublishedFields[0]);
                    if (invalidSelection == "missing-id") { plan.PublishedFields.Clear(); plan.IndicatorSections.Add("Ingredient Indicator"); }
                    var rawPlan = (IDictionary)serializer.DeserializeObject(serializer.Serialize(plan));
                    if (invalidSelection == "extra-key") ((IDictionary)((IList)rawPlan["PublishedFields"])[0])["Sql"] = "SELECT * FROM records";
                    return serializer.Serialize(new { Decision = "apply", Clarification = "", Intent = rawPlan });
                });
            Check(!failedSelection.Success && failedSelection.ErrorCode == "general-intent" && failedSelection.Answer == null && invalidPlanningCalls == 1,
                "Invalid or unsupported catalog selections must fail before loading/generation/review, with no fallback.");
        }
        foreach (string invalidClarification in new[] { null, "", "   ", new string('x', 501) })
        {
            int clarificationCalls = 0;
            var failedIntent = CmfGeneralQueryService.RunQuery(sharedQuestion, platforms[0], "Dashboard", null, platforms,
                (tables, query) => { throw new Exception("Invalid clarification must not load data."); },
                text => { throw new Exception("Invalid clarification must not generate an answer."); },
                text => { throw new Exception("Invalid clarification must not run review."); },
                inferIntent: text => {
                    clarificationCalls++;
                    return serializer.Serialize(new { Decision = "clarify", Clarification = invalidClarification, Intent = (object)null });
                });
            Check(clarificationCalls == 1 && !failedIntent.Success && failedIntent.ErrorCode == "general-intent"
                && failedIntent.Answer == null && failedIntent.Message.Contains("valid CMF plan")
                && !failedIntent.Message.Contains("AI provider could not complete"),
                "Malformed clarifications must fail closed with an intent-specific error and no fallback or extra model calls.");
        }
        var eligibleContext = new CmfGeneralQueryContext { DateScope = "All dates" };
        foreach (string label in new[] { "Active", "Zero" })
        {
            eligibleContext.Add(label, "Summary", new Dictionary<string, string> { { "Metric", "Open" }, { "Value", label == "Active" ? "1" : "0" } });
            eligibleContext.Add(label, "Summary", new Dictionary<string, string> { { "Metric", "Closed" }, { "Value", "3" } });
        }
        string eligibilitySnapshot = serializer.Serialize(eligibleContext);
        foreach (string question in new[] { "Compare Closed across platforms with Open > 0", "Compare Closed across platforms excluding platforms with no Open issues" })
        {
            var eligibilityIntent = CmfGeneralQueryService.ReadQueryIntent(question);
            Check(eligibilityIntent.StatusFilters.SequenceEqual(new[] { "complete", "rejected" }),
                "Filter-only platform metrics must not become record-status predicates.");
            var eligible = CmfGeneralQueryService.SelectQueryContext(eligibilityIntent, eligibleContext);
            Check(eligible.Sources.Where(source => source.Section == "Summary").All(source => source.Platform == "Active")
                && eligible.Sources.Single(source => source.Section == "Query platform selection").Values["Matching platform count"] == "1"
                && eligible.Sources.Select(source => source.Id).Distinct().Count() == eligible.Sources.Count,
                "General Query must reuse canonical platform eligibility without source-ID collisions.");
        }
        var emptyEligibility = CmfGeneralQueryService.SelectQueryContext(CmfGeneralQueryService.ReadQueryIntent("Compare Closed across platforms with Open > 3"), eligibleContext);
        Check(emptyEligibility.Sources.Single().Values["Matching platform count"] == "0"
            && serializer.Serialize(eligibleContext) == eligibilitySnapshot,
            "Verified empty platform cohorts must be explicit and leave the full source context unchanged.");
        eligibleContext.Sources.First(source => source.Platform == "Zero" && source.Values["Metric"] == "Open").Values["Value"] = "unknown";
        Check(CmfGeneralQueryService.SelectQueryContext(CmfGeneralQueryService.ReadQueryIntent("Compare Closed across platforms with Open > 0"), eligibleContext) == null,
            "Missing counts on an excluded platform must not be hidden by General Query eligibility filtering.");
        var result = run(text => {
            Check(text.Contains("Current assistant mode: Trend Graph, not General Query") && text.Contains("they are already using it"),
                "Trend generation must identify its active mode rather than redirecting to its own tab.");
            return valid;
        }, text => {
            Check(text.Contains("Current assistant mode: Trend Graph, not General Query"), "The reviewer must receive the active Trend mode.");
            return approve(text);
        });
        Check(result.Success && result.Answer.Contains("NVL-Hx: 3"), "A verified answer must be published without a canned replacement.");
        Check(result.HasChart && result.Chart.Series.Count == 1 && result.Chart.Series[0].Name == "Implemented"
            && result.Chart.Series[0].Data.SequenceEqual(counts), "The comparison chart must contain only requested canonical metrics.");
        var textOnly = CmfGeneralQueryService.RunQuery("Compare implemented CMFs in the NVL family and generate a chart", "CMF_NVL_H_ALL_COMPONENTS_TABLE", "Dashboard", null,
            platforms, (tables, question) => context, text => {
                Check(text.Contains("General Query is text-only") && text.Contains("Trend Graph tab"), "General Query must not advertise image/chart generation.");
                return valid;
            }, text => {
                Check(text.Contains("General Query is text-only") && text.Contains("\nProposed chart:\nnull"), "The reviewer must enforce text-only General Query output.");
                return approve(text);
            });
        Check(textOnly.Success && !textOnly.HasChart && textOnly.Chart == null && textOnly.Answer.Contains("NVL-H"),
            "General Query comparisons retain textual analysis but never generate charts, even when requested.");
        var packedPipelineContext = new CmfGeneralQueryContext { DateScope = packedContext.DateScope,
            CapturedAt = packedContext.CapturedAt, Guidance = packedContext.Guidance,
            Sources = packedContext.Sources.Where(source => source.Section != null).ToList() };
        string packedPipelineEvidence = CmfGeneralQueryService.SerializeEvidence(packedPipelineContext);
        string packedGeneration = null;
        var packedResult = CmfGeneralQueryService.RunQuery("Compare implemented CMFs in the NVL family", platforms[0], "Dashboard",
            null, platforms, (tables, question) => packedPipelineContext, text => {
                packedGeneration = text;
                Check(text.Contains("\nServer evidence:\n" + packedPipelineEvidence + "\nConversation (not evidence):\n"),
                    "General generation must receive the complete packed evidence, not the repeated original JSON.");
                return valid;
            }, text => {
                Check(text.Contains("\nServer evidence:\n" + packedPipelineEvidence + "\nProposed answer:\n")
                    && packedGeneration != null, "Independent review must receive exactly the same complete packed evidence as generation.");
                return approve(text);
            });
        Check(packedResult.Success && packedResult.Answer == textOnly.Answer,
            "Packing must preserve answer/citation schemas and the full independent verification pipeline: " + packedResult.Message);
        string ticketQuestion = "What is its exact stored priority?";
        int ticketFetches = 0;
        var ticketResult = CmfGeneralQueryService.RunQuery(ticketQuestion, platforms[0], "Dashboard",
            new List<CmfGlobalAssistantTurn> { new CmfGlobalAssistantTurn { Role = "user", Text = "Show HSD14028713965 on NVL-H" } },
            platforms, (tables, question) => {
                Check(question.Contains("14028713965"), "The real context loader must receive the inherited ticket ID, including compact references.");
                var ticketContext = new CmfGeneralQueryContext { DateScope = "All dates", CapturedAt = "2026-12-04" };
                ticketContext.Add("NVL-H", "Record detail", new Dictionary<string, string> { { "cp_id", "14028713965" }, { "priority", "p1-showstopper" } });
                return ticketContext;
            }, text => {
                Check(text.EndsWith("\nQuestion:\n" + ticketQuestion) && text.Contains("API field: description"), "Generation must retain the original question while receiving newly fetched live fields.");
                return serializer.Serialize(new { answer = "Stored portal priority: p1-showstopper.", sources = new[] { "source-1" } });
            }, approve, fetchArticle: id => {
                ticketFetches++;
                Check(id == "14028713965", "Live retrieval must use the inherited user ID.");
                return new HsdArticleData { FetchSuccess = true, FetchSource = "rest", InsightFields = new Dictionary<string, string> { { "description", "Fresh ticket text" } } };
            });
        Check(ticketResult.Success && ticketFetches == 1 && !ticketResult.HasChart, "An ID-less follow-up must complete the original strict General Query pipeline with fresh ticket evidence.");
        var listedContext = new CmfGeneralQueryContext { DateScope = "All dates" };
        listedContext.Add("NVL-H", "Issue detail", new Dictionary<string, string> { { "cp_id", "10000003" }, { "priority", "p1-showstopper" } });
        listedContext.Add("NVL-H", "Issue detail", new Dictionary<string, string> { { "cp_id", "10000004" }, { "priority", "p2-high" } });
        string listQuestion = "List the two latest closed sightings";
        var listed = CmfGeneralQueryService.RunQuery(listQuestion, "CMF_NVL_H_ALL_COMPONENTS_TABLE", "Dashboard", null,
            platforms, (tables, question) => listedContext,
            text => serializer.Serialize(new { answer = "10000003 and 10000004.", sources = new[] { "source-1", "source-2" } }), approve);
        var listedHistory = new List<CmfGlobalAssistantTurn> {
            new CmfGlobalAssistantTurn { Role = "user", Text = listQuestion },
            new CmfGlobalAssistantTurn { Role = "assistant", Text = listed.Answer }
        };
        var listFollowUp = CmfGeneralQueryService.RunQuery("Give their priorities", "CMF_WCL_ALL_COMPONENTS_TABLE", "Dashboard", listedHistory,
            platforms, (tables, question) => {
                Check(tables.SequenceEqual(new[] { "CMF_NVL_H_ALL_COMPONENTS_TABLE" }) && question.Contains("10000003") && question.Contains("10000004"),
                    "List follow-ups must recover verified server IDs and original scope, then reload fresh records.");
                return listedContext;
            }, text => serializer.Serialize(new { answer = "10000003: p1-showstopper; 10000004: p2-high.", sources = new[] { "source-1", "source-2" } }), approve);
        Check(listed.Success && listFollowUp.Success, "Verified list follow-ups must complete the unchanged evidence-review pipeline.");
        var namedList = CmfGeneralQueryService.RunQuery("Give priorities for that list", "CMF_WCL_ALL_COMPONENTS_TABLE", "Dashboard", listedHistory,
            platforms, (tables, question) => {
                Check(question.Contains("10000003") && question.Contains("10000004"), "That-list wording must recover the verified record set.");
                return listedContext;
            }, text => serializer.Serialize(new { answer = "10000003: p1-showstopper; 10000004: p2-high.", sources = new[] { "source-1", "source-2" } }), approve);
        Check(namedList.Success, "Named-list follow-ups must pass the evidence check.");
        var explicitReference = CmfGeneralQueryService.RunQuery("What is its priority for HSD14028739343?", "CMF_WCL_ALL_COMPONENTS_TABLE", "Dashboard", listedHistory,
            platforms, (tables, question) => {
                Check(question.Contains("14028739343") && !question.Contains("10000003") && !question.Contains("10000004"),
                    "An explicit compact HSD reference must override cached list references even in referential wording.");
                return listedContext;
            }, text => serializer.Serialize(new { answer = "This ticket is not in the supplied scoped record evidence.", sources = new string[0] }), approve);
        Check(explicitReference.Success, "Explicit new references must remain eligible for a reviewed missing-data answer.");
        listedHistory[1].Text += " 99999999";
        var altered = CmfGeneralQueryService.RunQuery("Give their priorities", "CMF_WCL_ALL_COMPONENTS_TABLE", "Dashboard", listedHistory,
            platforms, (tables, question) => {
                Check(!question.Contains("10000003") && !question.Contains("99999999"), "Altered assistant text must not recover or inject cached record IDs.");
                return listedContext;
            }, text => serializer.Serialize(new { answer = "Please provide the record IDs.", sources = new string[0] }), approve);
        Check(altered.Success, "Missing verified context can return a reviewed clarification.");
        var lengthyHistory = new List<CmfGlobalAssistantTurn> { new CmfGlobalAssistantTurn { Role = "user", Text = "Show HSD14028713965" } };
        for (int index = 0; index < 12; index++) lengthyHistory.Add(new CmfGlobalAssistantTurn { Role = "user", Text = "What about its priority?" });
        Check(CmfGeneralQueryService.ResolveEvidenceQuestion("What about them?", lengthyHistory).Contains("14028713965"), "Reference recovery must not discard older turns after eight entries.");
        string longQuestion = "Count open CMFs " + new string('x', 4100);
        string longTurn = new string('y', 5000) + "history-end-marker";
        var longResult = CmfGeneralQueryService.RunQuery(longQuestion, platforms[0], "Dashboard",
            new List<CmfGlobalAssistantTurn> { new CmfGlobalAssistantTurn { Role = "user", Text = longTurn } }, platforms,
            (tables, question) => context, text => {
                Check(text.Contains("history-end-marker") && text.EndsWith(longQuestion), "Questions and history must not be truncated at 4,000 characters.");
                return serializer.Serialize(new { answer = new string('z', 25000), sources = new[] { "source-1" } });
            }, approve);
        Check(longResult.Success && longResult.Answer.Length == 25000, "Reviewed answers beyond the former 24,000-character cap must be accepted.");
        string ambiguous = CmfGeneralQueryService.ResolveEvidenceQuestion("What is its priority?", new List<CmfGlobalAssistantTurn> {
            new CmfGlobalAssistantTurn { Role = "user", Text = "Compare 14028713965 and 14028739343" }
        });
        Check(ambiguous.Contains("14028713965") && ambiguous.Contains("14028739343"), "Ambiguous multiple-ticket context must not silently choose one ticket.");
        Check(CmfGeneralQueryService.BuildChart("Compare unique implemented counts", context).Series[0].Data.SequenceEqual(unique), "Unique charts must use unique evidence.");
        Check(CmfGeneralQueryService.BuildChart("How many implemented CMFs?", context) == null, "Simple counts must not invent a chart.");
        string openPlatformsQuestion = "compare the open issues across all platforms with open issues";
        var openPlatformsContext = new CmfGeneralQueryContext { DateScope = "All dates" };
        for (int index = 0; index < platforms.Count; index++)
            foreach (string metric in new[] { "Open", "Implemented", "Pending" })
            {
                int count = metric == "Open" ? (index == 0 ? 4 : index == platforms.Count - 1 ? 8 : 0)
                    : index + (metric == "Implemented" ? 10 : 20);
                openPlatformsContext.Add(platforms[index], "Summary", new Dictionary<string, string> {
                    { "Metric", metric }, { "Value", count.ToString() }, { "Unique", Math.Max(0, count - 1).ToString() }
                });
            }
        string openPlatformsSnapshot = serializer.Serialize(openPlatformsContext);
        var allOpenPlatforms = CmfGeneralQueryService.BuildChart("Compare open, implemented and pending issues across all platforms", openPlatformsContext);
        Check(allOpenPlatforms.Categories.SequenceEqual(platforms) && allOpenPlatforms.Series[0].Data.Contains(0),
            "Unqualified all-platform comparisons must retain platforms with zero open issues.");
        var positivePlatformIndices = Enumerable.Range(0, platforms.Count).Where(index => allOpenPlatforms.Series[0].Data[index] > 0).ToList();
        var positivePlatforms = positivePlatformIndices.Select(index => platforms[index]).ToList();
        foreach (string question in new[] { openPlatformsQuestion,
            "Compare open, implemented and pending issues across all platforms with open issues",
            "Compare open issues across platforms having open issues",
            "Compare unique open issues across platforms that have any open CMFs" })
        {
            var filtered = CmfGeneralQueryService.BuildChart(question, openPlatformsContext);
            Check(filtered != null && filtered.Categories.SequenceEqual(positivePlatforms)
                && filtered.Series.Single(series => series.Name == "Open").Data.All(value => value > 0),
                "Explicit platforms-with-open-issues comparisons must exclude zero-open categories: " + question);
            foreach (var series in filtered.Series)
            {
                var original = allOpenPlatforms.Series.Single(item => item.Name == series.Name);
                Check(series.Data.SequenceEqual(positivePlatformIndices.Select(index => original.Data[index]
                    - (question.Contains("unique") && series.Name != "Pending" ? 1 : 0))),
                    "Filtering platforms must preserve exact metric values and category alignment: " + series.Name);
            }
            foreach (var option in CmfGeneralQueryService.BuildTrendChartOptions(question, filtered))
                Check(option.Chart.Categories.SequenceEqual(filtered.Categories)
                    && option.Chart.Series.All(series => series.Data.SequenceEqual(filtered.Series.Single(item => item.Name == series.Name).Data)),
                    "Every compatible chart type must retain the same filtered platform snapshot.");
        }
        int openPlatformLoads = 0;
        var openPlatformsResult = CmfGeneralQueryService.SuggestTrendCharts(openPlatformsQuestion, platforms[0], null,
            platforms, (tables, question) => {
                openPlatformLoads++;
                Check(tables.SequenceEqual(platforms), "Open-platform filtering must use the full requested scope before selecting positive counts.");
                return openPlatformsContext;
            });
        Check(openPlatformsResult.Success && openPlatformLoads == 1 && openPlatformsResult.ChartOptions.Count > 0
            && openPlatformsResult.ChartOptions.All(option => option.Chart.Categories.SequenceEqual(positivePlatforms)),
            "The exact user query must return only positive-open platforms in every suggested chart from one snapshot.");
        Check(serializer.Serialize(openPlatformsContext) == openPlatformsSnapshot,
            "Platform filtering must not mutate canonical source counts or evidence scope.");
        var noOpenPlatforms = new CmfGeneralQueryContext();
        foreach (string platform in platforms)
            noOpenPlatforms.Add(platform, "Summary", new Dictionary<string, string> {
                { "Metric", "Open" }, { "Value", "0" }, { "Unique", "0" }
            });
        Check(CmfGeneralQueryService.BuildChart(openPlatformsQuestion, noOpenPlatforms) == null,
            "A request restricted to platforms with open issues must not fabricate a chart when no platforms qualify.");
        foreach (string question in new[] {
            "Compare open issues across all platforms; exclude platforms with no open issues",
            "Compare open issues across all platforms; omit platforms without open issues",
            "Compare open counts across only platforms with non-zero open counts",
            "Compare open counts across platforms with positive open counts",
            "Compare open counts across platforms where open counts are > 0",
            "Compare open counts across platforms that do not have zero open issues",
            "Compare open counts across platforms with open counts greater than 0",
            "Compare open counts across platforms with more than 0 open issues"
        })
        {
            var filtered = CmfGeneralQueryService.BuildChart(question, openPlatformsContext);
            Check(filtered != null && filtered.Categories.SequenceEqual(positivePlatforms),
                "Equivalent presence, threshold and zero-exclusion wording must resolve to the same eligibility predicate: " + question);
        }
        var zeroPlatforms = platforms.Except(positivePlatforms).ToList();
        foreach (string question in new[] {
            "Compare open across platforms without open issues",
            "Compare open across platforms with no open issues",
            "Compare open across platforms with zero open counts",
            "Compare open across platforms; exclude platforms having open issues",
            "Compare open across platforms where open = 0"
        })
        {
            var filtered = CmfGeneralQueryService.BuildChart(question, openPlatformsContext);
            Check(filtered != null && filtered.Categories.SequenceEqual(zeroPlatforms) && filtered.Series.Single().Data.All(value => value == 0),
                "Absence and exclusion must retain zero-count platforms, not invert the request: " + question);
        }
        foreach (string platform in platforms)
            foreach (string metric in new[] { "Closed", "Total CMFs" })
            {
                int index = platforms.IndexOf(platform);
                int count = metric == "Closed" ? (index % 2) * 3 : index + 50;
                openPlatformsContext.Add(platform, "Summary", new Dictionary<string, string> {
                    { "Metric", metric }, { "Value", count.ToString() }, { "Unique", Math.Max(0, count - 1).ToString() }
                });
            }
        openPlatformsSnapshot = serializer.Serialize(openPlatformsContext);
        foreach (string metric in new[] { "Open", "Implemented", "Closed", "Pending", "Total CMFs" })
            foreach (bool useUnique in new[] { false, true })
            {
                string token = metric == "Total CMFs" ? "accepted" : metric.ToLowerInvariant();
                string question = "Compare " + (useUnique ? "unique " : "") + token + " across all platforms with non-zero " + token + " counts";
                var expected = openPlatformsContext.Sources.Where(row => row.Section == "Summary" && row.Values["Metric"] == metric)
                    .Where(row => int.Parse(row.Values[useUnique && metric != "Pending" ? "Unique" : "Value"]) > 0).ToList();
                var filtered = CmfGeneralQueryService.BuildChart(question, openPlatformsContext);
                Check(filtered != null && filtered.Categories.SequenceEqual(expected.Select(row => row.Platform))
                    && filtered.Series.Single().Name == metric
                    && filtered.Series.Single().Data.SequenceEqual(expected.Select(row => int.Parse(row.Values[useUnique && metric != "Pending" ? "Unique" : "Value"]))),
                    "All canonical metrics must share eligibility and population handling; Pending stays a separate queue: " + question);
            }
        foreach (var thresholdCase in new[] {
            new { Condition = "at least 4 open issues", Expected = new[] { 0, platforms.Count - 1 } },
            new { Condition = "AT   LEAST   4 Open issues", Expected = new[] { 0, platforms.Count - 1 } },
            new { Condition = "more than 4 open issues", Expected = new[] { platforms.Count - 1 } },
            new { Condition = "open counts >= 4", Expected = new[] { 0, platforms.Count - 1 } },
            new { Condition = "open counts == 4", Expected = new[] { 0 } },
            new { Condition = "open counts exactly 4", Expected = new[] { 0 } },
            new { Condition = "open counts less than 1", Expected = Enumerable.Range(1, platforms.Count - 2).ToArray() },
            new { Condition = "at most 0 open issues", Expected = Enumerable.Range(1, platforms.Count - 2).ToArray() },
            new { Condition = "open counts != 0", Expected = new[] { 0, platforms.Count - 1 } }
        })
        {
            var filtered = CmfGeneralQueryService.BuildChart("Compare pending across all platforms with " + thresholdCase.Condition, openPlatformsContext);
            Check(filtered != null && filtered.Categories.SequenceEqual(thresholdCase.Expected.Select(index => platforms[index]))
                && filtered.Series.Single().Name == "Pending"
                && filtered.Series.Single().Data.SequenceEqual(thresholdCase.Expected.Select(index => index + 20)),
                "Filter-only metrics must not become plotted series; threshold boundaries must be exact: " + thresholdCase.Condition);
        }
        var conjunction = CmfGeneralQueryService.BuildChart("Compare pending across platforms with open > 0 and implemented >= 11", openPlatformsContext);
        Check(conjunction != null && conjunction.Categories.SequenceEqual(new[] { platforms.Last() })
            && conjunction.Series.Single().Name == "Pending", "Independent metric predicates must intersect without adding filter-only metrics to the chart.");
        foreach (string chartType in new[] { "horizontal bar", "pie", "donut", "scatter" })
        {
            string question = "Show a " + chartType + " chart of " + (chartType == "scatter" ? "open and implemented" : "open")
                + " across all platforms; exclude platforms with no open issues";
            var directChart = CmfGeneralQueryService.BuildTrendChart(question, openPlatformsContext);
            var directResponse = CmfGeneralQueryService.SuggestTrendCharts(question, platforms[0], null, platforms, (tables, dataQuestion) => openPlatformsContext);
            Check(directChart != null && directChart.Categories.SequenceEqual(positivePlatforms)
                && directResponse.Success && directResponse.HasChart && directResponse.Chart.Categories.SequenceEqual(positivePlatforms),
                "Named chart builders and suggestions must preserve the original eligibility intent: " + chartType);
        }
        var filterOnlySuggestion = CmfGeneralQueryService.SuggestTrendCharts("Compare closed across platforms with pending assessments",
            platforms[0], null, platforms, (tables, question) => openPlatformsContext);
        Check(filterOnlySuggestion.Success && filterOnlySuggestion.ChartOptions.Any(option => option.Type == "stacked-percent")
            && filterOnlySuggestion.ChartOptions.All(option => option.Chart.Series.Single().Name == "Closed"),
            "Filter-only Pending must not disable valid composition types or be combined with accepted counts.");
        foreach (string question in new[] { openPlatformsQuestion,
            "Compare open across all platforms; exclude platforms with no open issues",
            "Compare open across all platforms with non-zero open counts" })
        {
            var normalized = CmfGeneralQueryService.BuildTrendChart(question, openPlatformsContext);
            Check(normalized != null && normalized.Subtitle.Contains("Platform selection: Open > 0 (current summary counts)"),
                "Equivalent nonnegative count predicates must normalize to identical internal semantics and cohort metadata.");
        }
        foreach (string question in new[] {
            "Compare open across platforms with high open counts",
            "Compare open across platforms with open > 0 or pending > 0",
            "Compare open across platforms with open > 0 and open = 0",
            "Compare open across platforms with open > 8 and open < 4",
            "Compare open across platforms without open and pending issues",
            "Compare open across platforms with open and unsupported counts",
            "Compare open across platforms with open > 1.5",
            "Compare open across platforms with open -1",
            "Compare open across platforms with open counts between 1 and 4",
            "Compare open across all platforms including platforms with no open issues",
            "Compare open across all platforms; don't filter platforms with no open issues",
            "Compare open across all platforms, not just platforms with open issues",
            "Compare open across platforms with more than 999999999999999999 open issues",
            "Compare open across platforms with open > 0; do not exclude platforms with no open issues"
        })
        {
            var warning = CmfGeneralQueryService.SuggestTrendCharts(question, platforms[0], null, platforms,
                (tables, dataQuestion) => { throw new Exception("Ambiguous predicates must be rejected before loading data."); });
            var directWarning = CmfGeneralQueryService.ProcessTrendGraph(question, platforms[0], "Dashboard", null, platforms,
                (tables, dataQuestion) => { throw new Exception("Direct ambiguous predicates must also avoid data loading."); });
            Check(!warning.Success && warning.Mode == "chart-warning" && !warning.HasChart && !string.IsNullOrWhiteSpace(warning.Message)
                && !directWarning.Success && directWarning.Mode == "chart-warning",
                "Ambiguous, conflicting or unrepresentable filters require clarification, never silent inclusion or exclusion: " + question);
        }
        foreach (string badValue in new[] { "", "unknown", "-1" })
        {
            var badContext = serializer.Deserialize<CmfGeneralQueryContext>(openPlatformsSnapshot);
            badContext.Sources.Single(row => row.Platform == platforms[1] && row.Values["Metric"] == "Implemented").Values["Value"] = badValue;
            Check(CmfGeneralQueryService.BuildChart("Compare implemented across platforms with open > 0", badContext) == null,
                "Invalid counts on an excluded platform must not be hidden by filtering: " + badValue);
        }
        var missingPredicateContext = serializer.Deserialize<CmfGeneralQueryContext>(openPlatformsSnapshot);
        missingPredicateContext.Sources.RemoveAll(row => row.Platform == platforms[1] && row.Values["Metric"] == "Open");
        Check(CmfGeneralQueryService.BuildChart("Compare implemented across platforms with open > 0", missingPredicateContext) == null,
            "Missing predicate evidence is not a zero count.");
        Check(serializer.Serialize(openPlatformsContext) == openPlatformsSnapshot,
            "Every direct and suggested filter must leave the canonical context immutable.");
        var graphContext = new CmfGeneralQueryContext { DateScope = "All dates" };
        foreach (var metric in new[] { new { Name = "Open", Count = 3 }, new { Name = "Implemented", Count = 4 },
            new { Name = "Closed", Count = 2 }, new { Name = "Total CMFs", Count = 10 }, new { Name = "Pending", Count = 7 } })
            graphContext.Add("NVL-H", "Summary", new Dictionary<string, string> { { "Metric", metric.Name },
                { "Value", metric.Count.ToString() }, { "Unique", metric.Count.ToString() } });
        for (int index = 0; index < 12; index++)
            graphContext.Add("NVL-H", "Weekly Trend", new Dictionary<string, string> {
                { "Week", "WW" + (index + 1) }, { "Week start", new DateTime(2026, 1, 5).AddDays(index * 7).ToString("yyyy-MM-dd") },
                { "Open unique backlog estimate", (index + 1).ToString() }, { "Open duplicate backlog estimate", "2" },
                { "Implemented unique backlog estimate", "4" }, { "Implemented duplicate backlog estimate", "1" },
                { "Accepted unique", "3" }, { "Accepted duplicates", "1" }, { "Closed unique events", "2" }, { "Closed duplicate events", "1" }
            });
        var flow = CmfGeneralQueryService.BuildTrendChart("Show an issue flow chart", graphContext);
        Check(flow.ChartType == "sankey" && flow.Series.Single().Data.SequenceEqual(new[] { 3, 4, 2, 1 })
            && !flow.Categories.Contains("Pending"), "Status flow must reconcile accepted CMFs without adding the separate pending queue or inventing transitions.");
        var backlog = CmfGeneralQueryService.BuildTrendChart("Show open backlog for the last 4 weeks", graphContext);
        Check(backlog.ChartType == "line" && backlog.Title.Contains("estimated") && backlog.Categories.Count == 4
            && backlog.Series.Single().Data.SequenceEqual(new[] { 11, 12, 13, 14 }), "Backlog charts must honor week selection, duplicates and estimate labeling.");
        var uniqueBacklog = CmfGeneralQueryService.BuildTrendChart("Show unique open backlog", graphContext);
        Check(uniqueBacklog.Categories.Count == 12 && uniqueBacklog.Series.Single().Data.SequenceEqual(Enumerable.Range(1, 12)),
            "Default backlog charts must retain all supplied weeks and honor unique-only population.");
        var events = CmfGeneralQueryService.BuildTrendChart("Show weekly issue flow", graphContext);
        Check(events.Series.Count == 2 && events.Series[0].Data.All(value => value == 4) && events.Series[1].Data.All(value => value == 3),
            "Weekly event flow must use acceptance and closure events, never backlog balances.");
        foreach (string eventQuestion in new[] { "Show weekly closed CMFs for the last 6 weeks", "Show weekly closure events for the last 6 weeks" })
        {
            var closedEvents = CmfGeneralQueryService.BuildTrendChart(eventQuestion, graphContext);
            Check(closedEvents != null && closedEvents.Series.Count == 1 && closedEvents.Categories.Count == 6
                && closedEvents.Series.Single().Name.Contains("Closed events") && closedEvents.Series.Single().Data.All(value => value == 3)
                && closedEvents.Title == "Weekly CMF closure events", "Closed-only weekly requests must not add acceptance events.");
        }
        foreach (string eventQuestion in new[] { "Show weekly accepted CMFs", "Show weekly acceptance events" })
        {
            var acceptedEvents = CmfGeneralQueryService.BuildTrendChart(eventQuestion + " unique", graphContext);
            Check(acceptedEvents != null && acceptedEvents.Series.Count == 1 && acceptedEvents.Categories.Count == 12
                && acceptedEvents.Series.Single().Name.Contains("Accepted events") && acceptedEvents.Series.Single().Data.All(value => value == 3)
                && acceptedEvents.Title == "Weekly CMF acceptance events", "Accepted-only weekly requests must preserve unique counts without adding closures.");
        }
        Check(CmfGeneralQueryService.BuildTrendChart("Show pending backlog", graphContext) == null
            && CmfGeneralQueryService.BuildTrendChart("Show backlog for the last 999 weeks", graphContext) == null,
            "Unavailable pending history and excess requested weeks must not be fabricated.");
        var graphResult = CmfGeneralQueryService.ProcessTrendGraph("Show a backlog graph", platforms[0], "Dashboard", null,
            platforms, (tables, question) => graphContext);
        Check(graphResult.Success && graphResult.HasChart && graphResult.Mode == "chart" && graphResult.Answer == string.Empty,
            "Canonical Trend graphs must return chart-only results without requiring model generation.");
        var backlogOptions = CmfGeneralQueryService.BuildTrendChartOptions("Show unique open backlog", uniqueBacklog);
        Check(backlogOptions.First().Type == "line" && backlogOptions.Any(option => option.Type == "area")
            && !backlogOptions.Any(option => option.Type == "pie" || option.Type == "sankey"),
            "Temporal suggestions must not offer current-state composition charts.");
        foreach (var option in backlogOptions)
            Check(option.Chart.Categories.SequenceEqual(uniqueBacklog.Categories)
                && option.Chart.Series.Single().Data.SequenceEqual(uniqueBacklog.Series.Single().Data),
                "Every suggestion must preserve the query's exact date window, metric and count population.");
        backlogOptions[0].Chart.Series[0].Data[0] = 999;
        Check(uniqueBacklog.Series[0].Data[0] == 1 && backlogOptions[1].Chart.Series[0].Data[0] == 1,
            "Chart options must not mutate the source or one another.");
        var comparisonOptions = CmfGeneralQueryService.BuildTrendChartOptions("Compare open and pending CMFs",
            CmfGeneralQueryService.BuildChart("Compare open and pending CMFs", graphContext));
        Check(comparisonOptions.Any(option => option.Type == "scatter")
            && comparisonOptions.Any(option => option.Type == "sankey") && !comparisonOptions.Any(option => option.Type == "alluvial")
            && !comparisonOptions.Any(option => option.Type == "stacked" || option.Type == "stacked-percent" || option.Type == "pie" || option.Type == "donut"),
            "Suggestions may show independently labeled flows, but must not compose the separate pending and accepted populations.");
        string groupedStatusQuestion = "compare the open, implemented/verified/future, closed, pending issues in each platform";
        var groupedStatusContext = new CmfGeneralQueryContext { DateScope = "All dates" };
        string[] groupedStatusMetrics = { "Open", "Implemented", "Pending", "Closed" };
        for (int index = 0; index < platforms.Count; index++)
            for (int metric = 0; metric < groupedStatusMetrics.Length; metric++)
                groupedStatusContext.Add(platforms[index], "Summary", new Dictionary<string, string> {
                    { "Metric", groupedStatusMetrics[metric] }, { "Value", (index + metric + 1).ToString() }
                });
        int groupedStatusLoads = 0;
        var groupedStatusResult = CmfGeneralQueryService.SuggestTrendCharts(groupedStatusQuestion, platforms[0], null,
            platforms, (tables, question) => {
                groupedStatusLoads++;
                Check(tables.SequenceEqual(platforms), "Each-platform status comparisons must retain the full platform catalog.");
                return groupedStatusContext;
            });
        Check(groupedStatusResult.Success && groupedStatusResult.Mode == "chart-options" && groupedStatusLoads == 1,
            "The exact grouped-status request must produce deterministic suggestions from one snapshot.");
        Check(groupedStatusResult.ChartOptions.Select(option => option.Type).OrderBy(type => type)
            .SequenceEqual(new[] { "bar", "horizontal-bar", "line", "sankey" }),
            "Ordinary four-metric comparisons must offer Sankey without redundant Alluvial or composition charts.");
        string componentFlowQuestion = "open, implemented and pending across various component in all platforms";
        var componentFlowContext = new CmfGeneralQueryContext { DateScope = "All dates" };
        var componentFlowPlatforms = platforms.Take(2).ToList();
        foreach (string componentPlatform in componentFlowPlatforms)
        {
            foreach (var componentMetric in new[] {
                new { Name = "Total CMFs", Value = "6" }, new { Name = "Open", Value = "4" },
                new { Name = "Implemented", Value = "2" }, new { Name = "Pending", Value = "3" }
            }) componentFlowContext.Add(componentPlatform, "Summary", new Dictionary<string, string> {
                { "Metric", componentMetric.Name }, { "Value", componentMetric.Value }
            });
            componentFlowContext.Add(componentPlatform, "Record breakdown component_group", new Dictionary<string, string> {
                { "Field", "component_group" }, { "Value", "Shared component" }, { "Accepted CMFs", "6" },
                { "Unique accepted", "5" }, { "Open", "4" }, { "Implemented", "2" }, { "Pending", "3" }
            });
        }
        var componentFlowResult = CmfGeneralQueryService.SuggestTrendCharts(componentFlowQuestion, platforms[0], null,
            componentFlowPlatforms, (tables, question) => componentFlowContext);
        Check(componentFlowResult.Success && componentFlowResult.ChartOptions.Any(option => option.Type == "alluvial"),
            "Platform/component/status comparisons must infer a third stage from the requested status metrics and offer Alluvial.");
        var componentAlluvial = componentFlowResult.ChartOptions.Single(option => option.Type == "alluvial").Chart;
        Check(componentFlowResult.ChartOptions.Select(option => option.Type).OrderBy(type => type)
            .SequenceEqual(new[] { "alluvial", "bar", "horizontal-bar", "line" }),
            "A mixed component distribution must not bypass stacked/pie/combined-total safeguards.");
        Check(componentAlluvial.DimensionField == "component_group" && !componentAlluvial.SeparatePopulations
            && componentAlluvial.Categories.SequenceEqual(new[] { "Shared component" })
            && componentAlluvial.Series.Count == componentFlowPlatforms.Count * 3,
            "Three-stage options must retain every scoped platform/component/metric identity.");
        foreach (var componentSeries in componentAlluvial.Series)
        {
            Check(componentFlowPlatforms.Contains(componentSeries.Platform)
                && new[] { "Open", "Implemented", "Pending" }.Contains(componentSeries.Metric)
                && componentSeries.Data.Single() == (componentSeries.Metric == "Open" ? 4 : componentSeries.Metric == "Implemented" ? 2 : 3)
                && componentSeries.Population == (componentSeries.Metric == "Pending" ? "pending-assessment" : "accepted-status"),
                "Scoped component counts and Pending provenance must survive suggestion cloning.");
        }
        Check(componentAlluvial.Subtitle.Contains("no combined total") && componentAlluvial.Subtitle.Contains("not transition history"),
            "Three-stage mixed flows must describe current distributions, not accepted totals or transitions.");
        foreach (string componentQuestion in new[] {
            componentFlowQuestion, "Break down open, implemented and pending by platform -> component -> status",
            "Show open, implemented and pending by component within all platforms"
        })
        {
            var dimensionalFlow = CmfGeneralQueryService.SuggestTrendCharts(componentQuestion, platforms[0], null,
                componentFlowPlatforms, (tables, question) => componentFlowContext);
            Check(dimensionalFlow.Success && dimensionalFlow.ChartOptions.Single(option => option.Type == "alluvial").Chart.DimensionField == "component_group",
                "Implicit and explicit component stages must use structured canonical evidence.");
        }
        var directComponentFlow = CmfGeneralQueryService.SuggestTrendCharts("Show an alluvial chart of " + componentFlowQuestion,
            platforms[0], null, componentFlowPlatforms, (tables, question) => componentFlowContext);
        Check(directComponentFlow.Success && directComponentFlow.Mode == "chart" && directComponentFlow.Chart.DimensionField == "component_group"
            && directComponentFlow.Chart.Series.SelectMany(series => series.Data).Sum() == componentAlluvial.Series.SelectMany(series => series.Data).Sum(),
            "An explicit component Alluvial must render directly with the same canonical matrix.");
        Check(componentAlluvial.FlowStages.SequenceEqual(new[] { "platform", "component_group", "status" }),
            "Unordered component requests must retain the existing default stage order.");
        foreach (string orderedQuestion in new[] {
            "alluvial graph for all platforms to open vs implemented vs pending to components",
            "alluvial graph by platform -> status -> component for open, implemented and pending",
            "alluvial graph by platform then status followed by components for open, implemented and pending"
        })
        {
            var ordered = CmfGeneralQueryService.SuggestTrendCharts(orderedQuestion, platforms[0], null,
                componentFlowPlatforms, (tables, question) => componentFlowContext);
            Check(ordered.Success && ordered.Mode == "chart"
                && ordered.Chart.FlowStages.SequenceEqual(new[] { "platform", "status", "component_group" })
                && ordered.Chart.Series.SelectMany(series => series.Data).Sum() == componentAlluvial.Series.SelectMany(series => series.Data).Sum(),
                "Explicit platform/status/component paths must preserve their requested order and canonical counts.");
            var orderedOptions = CmfGeneralQueryService.BuildTrendChartOptions(orderedQuestion, ordered.Chart);
            orderedOptions[0].Chart.FlowStages[1] = "Changed stage";
            Check(ordered.Chart.FlowStages[1] == "status" && orderedOptions[1].Chart.FlowStages[1] == "status",
                "Stage lists must be independently cloned for every chart option.");
        }
        var separateComponentFlow = CmfGeneralQueryService.SuggestTrendCharts("Keep Pending separate; " + componentFlowQuestion,
            platforms[0], null, componentFlowPlatforms, (tables, question) => componentFlowContext);
        Check(separateComponentFlow.ChartOptions.Single(option => option.Type == "alluvial").Chart.SeparatePopulations,
            "Explicit population separation must survive three-stage component routing.");
        foreach (string unsupportedOrder in new[] { "component -> status -> platform", "status to platform to component",
            "component then platform followed by status", "Open vs Implemented vs Pending -> components -> platforms" })
        {
            var unsupported = CmfGeneralQueryService.SuggestTrendCharts("Alluvial chart " + unsupportedOrder
                + " for Open, Implemented and Pending across all platforms", platforms[0], null,
                componentFlowPlatforms, (tables, question) => componentFlowContext);
            Check(unsupported.UnsupportedRequest && !unsupported.HasChart,
                "Unsupported explicit stage orders must not be silently replaced by a different flow.");
        }
        Check(!CmfGeneralQueryService.SuggestTrendCharts("Without a multi-stage breakdown; " + componentFlowQuestion,
            platforms[0], null, componentFlowPlatforms, (tables, question) => componentFlowContext)
            .ChartOptions.Any(option => option.Type == "alluvial"), "Negated stage intent must not implicitly offer component Alluvial.");
        var componentBar = componentFlowResult.ChartOptions.Single(option => option.Type == "bar").Chart;
        componentBar.Categories[0] = "Changed component";
        componentBar.Series[0].Platform = "Changed platform";
        componentBar.Series[0].Metric = "Changed metric";
        componentBar.Series[0].Data[0] = 999;
        Check(componentAlluvial.Categories[0] == "Shared component" && componentAlluvial.Series[0].Platform == componentFlowPlatforms[0]
            && componentAlluvial.Series[0].Metric == "Open" && componentAlluvial.Series[0].Data[0] == 4,
            "Component identities and count arrays must be independently cloned for every option.");
        foreach (string multiStageQuestion in new[] {
            "Show a multi-stage breakdown of " + groupedStatusQuestion,
            "Show a nested breakdown of " + groupedStatusQuestion,
            "Break down by platform -> component -> status; " + groupedStatusQuestion,
            "Break down by platform, component and status; " + groupedStatusQuestion
        })
            Check(CmfGeneralQueryService.BuildTrendChartOptions(multiStageQuestion, groupedStatusResult.ChartOptions[0].Chart)
                .Any(option => option.Type == "alluvial"),
                "Alluvial suggestions require multi-stage or nested dimension breakdown intent and existing data compatibility.");
        foreach (string singleStageQuestion in new[] {
            groupedStatusQuestion,
            "Break down by platform and component; " + groupedStatusQuestion,
            "Compare platforms and statuses; " + groupedStatusQuestion,
            "Show separate population groups; " + groupedStatusQuestion,
            "Show a flow diagram of " + groupedStatusQuestion,
            "Show a curvy chart of " + groupedStatusQuestion,
            "Without a multi-stage breakdown, " + groupedStatusQuestion
        })
            Check(!CmfGeneralQueryService.CompleteTrendChartRequest(singleStageQuestion, groupedStatusResult.ChartOptions[0].Chart,
                "All platforms").ChartOptions.Any(option => option.Type == "alluvial"),
                "Multiple metrics, platform scope, population grouping and ambiguous chart names must not reintroduce Alluvial suggestions.");
        foreach (var explicitRequest in new[] {
            new { Prompt = "Show a column chart of " + groupedStatusQuestion, Type = "bar" },
            new { Prompt = "Show a vertical bar chart of " + groupedStatusQuestion, Type = "bar" },
            new { Prompt = "Show a Sankey chart of " + groupedStatusQuestion, Type = "sankey" },
            new { Prompt = "Show an alluvial chart of " + groupedStatusQuestion, Type = "alluvial" },
            new { Prompt = "Show a horizontal bar chart of " + groupedStatusQuestion, Type = "horizontal-bar" }
        })
        {
            int explicitLoads = 0;
            var explicitResult = CmfGeneralQueryService.SuggestTrendCharts(explicitRequest.Prompt, platforms[0], null,
                platforms, (tables, question) => { explicitLoads++; return groupedStatusContext; });
            Check(explicitResult.Success && explicitResult.Mode == "chart" && explicitResult.HasChart
                && explicitResult.Chart.ChartType == explicitRequest.Type && explicitResult.ChartOptions == null && explicitLoads == 1,
                "An explicitly supported type must render directly from one snapshot, without suggesting alternatives.");
        }
        Check(groupedStatusResult.ChartOptions.Select(option => option.Type).SequenceEqual(new[] { "bar", "horizontal-bar", "line", "sankey" })
            && groupedStatusResult.Message == string.Empty,
            "Compatible suggestions must use deterministic order without an AI-ranking notice.");
        var fuzzy = CmfGeneralQueryService.SuggestTrendCharts("Show a sanky chart of " + groupedStatusQuestion,
            platforms[0], null, platforms, (tables, question) => groupedStatusContext);
        Check(fuzzy.Success && !fuzzy.HasChart && fuzzy.ChartOptions.Count == 1 && fuzzy.ChartOptions[0].Type == "sankey"
            && fuzzy.Message.Contains("Possibly related"), "A close typo must mention a related compatible type, not silently draw it.");
        var ambiguousChart = CmfGeneralQueryService.SuggestTrendCharts("Show a bar or Sankey chart of " + groupedStatusQuestion,
            platforms[0], null, platforms, (tables, question) => groupedStatusContext);
        Check(ambiguousChart.Success && ambiguousChart.ChartOptions.Select(option => option.Type).SequenceEqual(new[] { "bar", "sankey" })
            && ambiguousChart.Message == "The chart type is unclear. Possibly related compatible types: Column, Sankey.",
            "Multiple possible types must retain deterministic compatible choices and only an ambiguity explanation.");
        var incompatible = CmfGeneralQueryService.SuggestTrendCharts("Show a pie chart of " + groupedStatusQuestion,
            platforms[0], null, platforms, (tables, question) => groupedStatusContext);
        Check(!incompatible.Success && incompatible.UnsupportedRequest && incompatible.Message.Contains("not compatible"),
            "Supported but incompatible types must warn rather than substitute a different graph.");
        foreach (string unsupported in new[] { "radar", "histogram", "waterfall", "box plot" })
            Check(!CmfGeneralQueryService.SuggestTrendCharts("Show a " + unsupported + " chart of open CMFs", platforms[0], null,
                platforms, (tables, question) => { throw new Exception("Known unsupported types must not load data."); }).Success,
                "Known unsupported types must stop before data or AI calls.");
        var repeatedSuggestions = CmfGeneralQueryService.SuggestTrendCharts(groupedStatusQuestion, platforms[0], null, platforms,
            (tables, question) => groupedStatusContext);
        Check(repeatedSuggestions.Success && repeatedSuggestions.Message == string.Empty
            && repeatedSuggestions.ChartOptions.Select(option => option.Type).SequenceEqual(groupedStatusResult.ChartOptions.Select(option => option.Type)),
            "Repeated suggestions must preserve stable ordering without provider-dependent results.");
        foreach (string separationQuestion in new[] {
            "Show separate panels for " + groupedStatusQuestion,
            "Keep Pending separate from the other statuses; " + groupedStatusQuestion,
            "Group by population: " + groupedStatusQuestion,
            "Open, Implemented and Closed as one group versus Pending assessments; " + groupedStatusQuestion
        })
        {
            var separatedOptions = CmfGeneralQueryService.BuildTrendChartOptions(separationQuestion, groupedStatusResult.ChartOptions[0].Chart);
            Check(separatedOptions.Where(option => option.Type == "sankey" || option.Type == "alluvial")
                .Count(option => option.Chart.SeparatePopulations) == 1,
                "Population grouping must preserve separated Sankey without itself suggesting Alluvial.");
            var explicitSeparatedOptions = CmfGeneralQueryService.BuildTrendChartOptions("Show an Alluvial chart; " + separationQuestion,
                groupedStatusResult.ChartOptions[0].Chart);
            Check(explicitSeparatedOptions.Single(option => option.Type == "alluvial").Chart.SeparatePopulations,
                "An explicitly requested Alluvial chart must retain requested population grouping.");
        }
        foreach (string jointQuestion in new[] {
            groupedStatusQuestion,
            "Show separate charts for each platform: " + groupedStatusQuestion,
            "Show separate charts per platform: " + groupedStatusQuestion,
            "Compare Open versus Pending; " + groupedStatusQuestion,
            "Do not separate Pending; " + groupedStatusQuestion,
            "Show separate panels but keep these together: " + groupedStatusQuestion
        })
            Check(CmfGeneralQueryService.BuildTrendChartOptions(jointQuestion, groupedStatusResult.ChartOptions[0].Chart)
                .All(option => !option.Chart.SeparatePopulations),
                "Metric names, platform grouping or a rejected separation must not split Pending from the requested comparison.");
        var directSeparated = CmfGeneralQueryService.SuggestTrendCharts("Show a Sankey chart of " + groupedStatusQuestion
            + "; keep Pending separate from the other statuses", platforms[0], null, platforms, (tables, question) => groupedStatusContext);
        Check(directSeparated.Success && directSeparated.HasChart && directSeparated.Chart.SeparatePopulations,
            "A directly requested chart must preserve explicit population grouping intent.");
        var unknownType = CmfGeneralQueryService.SuggestTrendCharts("Show a curvy chart of " + groupedStatusQuestion,
            platforms[0], null, platforms, (tables, question) => groupedStatusContext);
        Check(unknownType.Success && unknownType.ChartOptions.Count == 4 && unknownType.Message.Contains("Compatible alternatives"),
            "Unrecognized terminology must offer compatible alternatives without declaring a definite unsupported type.");
        var namedLine = CmfGeneralQueryService.SuggestTrendCharts("Show a line chart of unique open backlog", platforms[0], null,
            platforms, (tables, question) => graphContext);
        Check(namedLine.Success && namedLine.HasChart && namedLine.Chart.ChartType == "line"
            && namedLine.Chart.Series.Single().Data.SequenceEqual(uniqueBacklog.Series.Single().Data),
            "Explicit Line must render the original temporal counts directly.");
        var legacyChart = new CmfPulseChartPayload { ChartType = "bar", Categories = new List<string> { "Approved", "Incomplete" },
            Series = new List<CmfPulseChartSeries> { new CmfPulseChartSeries { Name = "Disposition", Data = new List<int> { 4, 2 } } } };
        var legacyDirect = CmfGeneralQueryService.CompleteTrendChartRequest("Show a horizontal bar chart of dispositions", legacyChart,
            "NVL-H");
        Check(legacyDirect.Success && legacyDirect.HasChart && legacyDirect.Chart.ChartType == "horizontal-bar"
            && legacyDirect.Chart.Series.Single().Data.SequenceEqual(new[] { 4, 2 }),
            "The legacy chart path must use the same direct-routing contract and retain its counts.");
        foreach (var option in groupedStatusResult.ChartOptions)
        {
            Check(option.Chart.Categories.SequenceEqual(platforms)
                && option.Chart.Series.Select(series => series.Name).SequenceEqual(groupedStatusMetrics),
                "Implemented/verified/future must use one Implemented metric alongside Open, Closed and Pending.");
            bool populationFlow = option.Type == "sankey" || option.Type == "alluvial";
            Check(!option.Chart.SeparatePopulations && option.Chart.Series.All(series => series.Population == (populationFlow
                    ? series.Name == "Pending" ? "pending-assessment" : "accepted-status" : null)),
                "Flow provenance must distinguish populations without separating an ordinary requested comparison.");
            if (populationFlow)
                Check(option.Chart.Subtitle.Contains("no combined total") && option.Chart.Subtitle.Contains("not transition history"),
                    "Joint comparisons must not imply a combined accepted total or observed transitions.");
            for (int metric = 0; metric < groupedStatusMetrics.Length; metric++)
                Check(option.Chart.Series[metric].Data.SequenceEqual(Enumerable.Range(metric + 1, platforms.Count)),
                    "Grouped-status suggestions must preserve every canonical platform count.");
        }
        foreach (string overlapQuestion in new[] { "Compare open and total", "Compare open, pending and total", "Compare accepted and pending" })
            Check(!CmfGeneralQueryService.BuildTrendChartOptions(overlapQuestion,
                CmfGeneralQueryService.BuildChart("Compare open and pending", graphContext))
                .Any(option => option.Type == "sankey" || option.Type == "alluvial"),
                "Separate-flow eligibility must not bypass the overlapping total/accepted guard.");
        var emptyComparison = CmfGeneralQueryService.BuildChart("Compare open and pending", graphContext);
        foreach (var series in emptyComparison.Series) series.Data = series.Data.Select(value => 0).ToList();
        Check(!CmfGeneralQueryService.BuildTrendChartOptions("Compare open and pending", emptyComparison)
            .Any(option => option.Type == "sankey" || option.Type == "alluvial"), "Empty populations must not offer a Flow chart.");
        emptyComparison.Series[0].Name = "Unknown";
        emptyComparison.Series[0].Data[0] = 1;
        Check(!CmfGeneralQueryService.BuildTrendChartOptions("Compare open and pending", emptyComparison)
            .Any(option => option.Type == "sankey" || option.Type == "alluvial"), "Unknown metrics must not be assigned accepted-status provenance.");
        Check(CmfGeneralQueryService.BuildTrendChart("Show a horizontal bar chart of " + groupedStatusQuestion,
            groupedStatusContext) != null, "Explicit business chart types must recognize the same grouped status alias.");
        Check(CmfGeneralQueryService.BuildChart("Compare open, implemented and verified issues", graphContext) == null
            && CmfGeneralQueryService.BuildChart("Compare open, implemented and future issues", graphContext) == null,
            "Separate Verified or Future metrics must not be silently replaced by grouped Implemented counts.");
        var unsupportedGraph = CmfGeneralQueryService.SuggestTrendCharts("Show a bubble chart", platforms[0], null,
            platforms, (tables, question) => { throw new Exception("Removed chart requests must not load data."); });
        Check(!unsupportedGraph.Success && unsupportedGraph.ErrorCode == "general-graph"
            && unsupportedGraph.Message.Contains("chart") && !unsupportedGraph.Message.Contains("AI provider"),
            "Deterministic chart failures must not be reported as AI-provider failures.");
        Check(CmfGeneralQueryService.BuildTrendChartOptions("Show a bubble chart", flow).Count == 0,
            "Suggestions must not reintroduce removed chart types through a fallback.");
        foreach (var business in new[] {
            new { Question = "Show a stacked bar chart of statuses", Type = "stacked" },
            new { Question = "Show a 100% stacked bar chart of statuses", Type = "stacked-percent" },
            new { Question = "Show a horizontal bar chart of open CMFs", Type = "horizontal-bar" },
            new { Question = "Show a pie chart of open CMFs", Type = "pie" },
            new { Question = "Show a donut chart of accepted statuses", Type = "donut" },
            new { Question = "Show an alluvial chart of accepted statuses", Type = "alluvial" },
            new { Question = "Show a scatter plot of open and pending CMFs", Type = "scatter" },
            new { Question = "Show an area chart of open backlog for the last 4 weeks", Type = "area" },
            new { Question = "Show a combo chart of weekly CMF events", Type = "combo" }
        }) {
            var businessChart = CmfGeneralQueryService.BuildTrendChart(business.Question, graphContext);
            Check(CmfGeneralQueryService.SupportsTrendChart(business.Question) && businessChart != null && businessChart.ChartType == business.Type,
                "An explicit corporate chart type must reach its own builder: " + business.Question);
            var directBusiness = CmfGeneralQueryService.SuggestTrendCharts(business.Question, platforms[0], null,
                platforms, (tables, question) => graphContext);
            Check(directBusiness.Success && directBusiness.HasChart && directBusiness.Chart.ChartType == business.Type
                && directBusiness.ChartOptions == null, "Each supported explicit business type must bypass suggestions: " + business.Question);
        }
        var stacked = CmfGeneralQueryService.BuildTrendChart("Show a stacked bar chart of statuses", graphContext);
        Check(stacked.Series.Sum(series => series.Data[0]) == 10 && !stacked.Series.Any(series => series.Name == "Pending"),
            "Accepted-status stacks must reconcile to the total without the separate Pending queue.");
        for (int index = 0; index < 8; index++)
            graphContext.Add("NVL-H", "Record breakdown component_group", new Dictionary<string, string> {
                { "Field", "component_group" }, { "Value", "Component " + index }, { "Accepted CMFs", (index + 1).ToString() },
                { "Unique accepted", index.ToString() }, { "Open", index.ToString() }, { "Implemented", "1" }, { "Pending", "2" }, { "Closed", "0" }
            });
        foreach (string type in new[] { "donut", "horizontal bar", "stacked bar", "100% stacked bar", "scatter", "alluvial" })
        {
            var dimensional = CmfGeneralQueryService.BuildTrendChart("Show a " + type + " chart of "
                + (type == "scatter" ? "open and pending" : "total") + " CMFs by component", graphContext);
            Check(dimensional != null && dimensional.Categories.Count == 8, "Corporate dimensional charts must keep every supplied component: " + type);
        }
        var uniqueComponents = CmfGeneralQueryService.BuildTrendChart("Show a donut chart of unique total CMFs by component", graphContext);
        Check(uniqueComponents.Series[0].Data.SequenceEqual(Enumerable.Range(0, 8)), "Unique component totals must use unique accepted evidence.");
        int suggestionLoads = 0;
        var suggestions = CmfGeneralQueryService.SuggestTrendCharts("Show unique total CMFs by component", platforms[0], null,
            platforms, (tables, question) => { suggestionLoads++; return graphContext; });
        Check(suggestions.Success && suggestions.Mode == "chart-options" && suggestions.Chart == null
            && suggestions.Answer == string.Empty && !suggestions.HasPptx && suggestionLoads == 1,
            "Suggestions must load one data snapshot without generating charts, model prose or a report.");
        Check(suggestions.ChartOptions.Any(option => option.Type == "donut")
            && !suggestions.ChartOptions.Any(option => option.Type == "treemap")
            && suggestions.ChartOptions.Any(option => option.Type == "line"),
            "An untyped component request must offer Line as a categorical comparison without enabling removed chart types.");
        foreach (var option in suggestions.ChartOptions)
            Check(option.Chart.Categories.Count == 8 && option.Chart.Series[0].Data.SequenceEqual(Enumerable.Range(0, 8)),
                "Every component choice must preserve all categories and exact unique counts.");
        var circular = CmfGeneralQueryService.SuggestTrendCharts("Show a circular chart of unique total CMFs by component", platforms[0], null,
            platforms, (tables, question) => graphContext);
        Check(circular.Success && circular.ChartOptions.Select(option => option.Type).OrderBy(type => type).SequenceEqual(new[] { "donut", "pie" })
            && circular.Message == "The chart type is unclear. Possibly related compatible types: Pie, Donut.",
            "Circular wording must clarify related compatible pie/donut types without ranking.");
        var overlapSuggestions = CmfGeneralQueryService.SuggestTrendCharts("Compare open and total CMFs", platforms[0], null,
            platforms, (tables, question) => graphContext);
        Check(overlapSuggestions.Success && !overlapSuggestions.ChartOptions.Any(option => option.Type == "stacked"
            || option.Type == "donut" || option.Type == "sankey"), "Open and Total must not be offered as disjoint parts.");
        CmfGeneralQueryService.AddPendingAgingEvidence(graphContext, "NVL-H", new int?[] { 1, 4, 8, 18, null, -1, 2 }, 7);
        var agingDonut = CmfGeneralQueryService.BuildTrendChart("Show a donut chart of pending aging", graphContext);
        Check(agingDonut != null && agingDonut.Series[0].Data.Sum() == 7 && agingDonut.Categories.Contains("Unknown request date"),
            "Age distributions must retain missing/future request dates and reconcile with Pending.");
        var crossBuilderContext = new CmfGeneralQueryContext { DateScope = "All dates", CapturedAt = "fixture" };
        foreach (string label in new[] { "Active", "Zero" })
            foreach (var sourceRow in graphContext.Sources)
            {
                var values = new Dictionary<string, string>(sourceRow.Values);
                if (label == "Zero" && sourceRow.Section == "Summary" && values["Metric"] == "Open")
                {
                    values["Value"] = "0";
                    values["Unique"] = "0";
                }
                crossBuilderContext.Add(label, sourceRow.Section, values);
            }
        string crossBuilderSnapshot = serializer.Serialize(crossBuilderContext);
        foreach (string question in new[] {
            "Show a stacked bar chart of statuses across platforms with open > 0",
            "Show a donut chart of accepted statuses across platforms with open > 0",
            "Show an alluvial chart of accepted statuses across platforms with open > 0",
            "Show a horizontal graph of total CMFs by component across platforms with open > 0",
            "Show a donut chart of total CMFs by component across platforms with open > 0",
            "Show a scatter plot of open and pending by component across platforms with open > 0",
            "Show a donut chart of pending aging across platforms with open > 0",
            "Show an area chart of open backlog for the last 4 weeks across platforms with open > 0",
            "Show weekly accepted and closed events for the last 4 weeks across platforms with open > 0",
            "Show a combo chart of weekly CMF events across platforms with open > 0"
        })
        {
            var filtered = CmfGeneralQueryService.BuildTrendChart(question, crossBuilderContext);
            var expected = CmfGeneralQueryService.BuildTrendChart(question, graphContext);
            Check(filtered != null && expected != null && filtered.Categories.SequenceEqual(expected.Categories.Select(category =>
                category.StartsWith("NVL-H / ", StringComparison.Ordinal) ? category.Replace("NVL-H / ", "Active / ")
                : category == "NVL-H" ? "Active" : category)) && filtered.Series.Count == expected.Series.Count,
                "Current-summary eligibility must consistently select platform sources in status, dimensional, aging and temporal builders: " + question);
            for (int index = 0; index < filtered.Series.Count; index++)
                Check(filtered.Series[index].Data.SequenceEqual(expected.Series[index].Data)
                    && !filtered.Series[index].Name.Contains("Zero"), "Cross-builder selection must preserve exact series data without zero-platform leakage.");
            var response = CmfGeneralQueryService.SuggestTrendCharts(question, platforms[0], null, platforms, (tables, dataQuestion) => crossBuilderContext);
            Check(response.Success && (response.HasChart ? response.Chart.Series.Count == filtered.Series.Count
                : response.ChartOptions.All(option => option.Chart.Series.Count == filtered.Series.Count)),
                "Direct and suggested cross-builder routes must use identical eligibility: " + question);
        }
        Check(serializer.Serialize(crossBuilderContext) == crossBuilderSnapshot, "Cross-builder filtering must leave every original source and metadata value unchanged.");
        var alluvial = CmfGeneralQueryService.BuildTrendChart("Show an alluvial chart of accepted statuses", graphContext);
        Check(alluvial.ChartType == "alluvial" && alluvial.Series[0].Data.Sum() == 10 && !alluvial.Categories.Contains("Pending")
            && alluvial.Subtitle.Contains("not transition history"), "Alluvial status distributions must preserve the accepted population and label current-state semantics.");
        Check(CmfGeneralQueryService.BuildTrendChart("Show an alluvial chart of open and pending CMFs", graphContext) == null,
            "Alluvial composition must not mix Pending with accepted statuses.");
        foreach (string removed in new[] { "Show a bubble chart of open CMFs", "Compare open CMFs in a sunburst chart", "Show a suburst of total CMFs", "Show a bubble chart of weekly backlog",
            "Show a ribbon chart of weekly accepted CMFs for the last 12 weeks", "Show a ribbon chart of open backlog", "Show ribbons of unique implemented backlog",
            "Show a heatmap of open CMFs by component", "Show a heat map of weekly open backlog", "Show heat-maps of pending aging", "Show a Pareto chart of total CMFs by component",
            "Show a treemap of total CMFs", "Show a tree map of weekly open backlog", "Show tree-maps of pending aging" })
            Check(CmfGeneralQueryService.SupportsTrendChart(removed) && CmfGeneralQueryService.BuildTrendChart(removed, graphContext) == null,
                "Removed types must fail in the canonical route rather than falling back to another graph: " + removed);
        Check(CmfGeneralQueryService.BuildTrendChartOptions("Show total CMFs", new CmfPulseChartPayload {
            ChartType = "treemap", Categories = flow.Categories, Series = flow.Series }).Count == 0,
            "Removed Treemap payloads must not seed suggestions for another type.");
        var explicitCombination = CmfGeneralQueryService.BuildTrendChart("Show a combination chart of weekly accepted and closed events with open backlog for the last 4 weeks", graphContext);
        Check(explicitCombination != null && explicitCombination.ChartType == "combo" && explicitCombination.Series.Count == 3
            && explicitCombination.Series[0].Data.All(value => value == 4) && explicitCombination.Series[2].Data.SequenceEqual(new[] { 11, 12, 13, 14 }),
            "Combination requests must keep event counts separate from explicitly requested estimated backlog.");
        foreach (string invalidGraph in new[] { "Show a stacked bar chart of open and pending", "Show a donut chart of total and open",
            "Show a heatmap of monthly history", "Show a scatter chart of open only", "Show a donut chart of unique open by component",
            "Show a donut chart of duplicate CMFs", "Show a heatmap of showstopper CMFs" })
            Check(CmfGeneralQueryService.BuildTrendChart(invalidGraph, graphContext) == null, "Unsupported business comparisons must not silently become a different chart: " + invalidGraph);
        Check(!CmfGeneralQueryService.SupportsSummaryChart("Plot current platform CMF pending, approved, incomplete and duplicate counts"),
            "Legacy Trend disposition presets must not be narrowed to a pending-only canonical chart.");
        Check(CmfGeneralQueryService.BuildChart("Compare pending aging across platforms", context) == null, "An aging question must not receive an unrelated total-pending chart.");
        var openContext = new CmfGeneralQueryContext();
        openContext.Add("NVL-H", "Summary", new Dictionary<string, string> { { "Metric", "Open" }, { "Value", "22" } });
        foreach (string question in new[] { "Compare open CMF issues with LOS versus missing LOS", "Compare open issues by components", "Compare open priority and regression counts" })
            Check(CmfGeneralQueryService.BuildChart(question, openContext) == null, "A dimensional question must not receive an unrelated Open-total chart: " + question);
        Check(CmfGeneralQueryService.ResolvePlatforms("all platforms", "", null, platforms).Count == platforms.Count && platforms.Count > 6, "All platforms must not be capped at six.");
        Check(CmfGeneralQueryService.ResolvePlatforms("regression counts by platform", "", null, platforms).Count == platforms.Count, "By-platform breakdowns must load every canonical platform.");
        foreach (string question in new[] {
            "bring up the total cmf issues across each platform, wiith component wise split",
            "Show totals for each of the platforms", "Compare every platform", "Show counts per platform", "Show platform-wise counts",
            "which is the last accepted cmf across any platform?", "Which is the latest accepted CMF on any platform?",
            "Show recently accepted CMFs from any of the platforms", "Compare open CMFs across any platforms", "Show totals for ANY PLATFORM"
        })
            Check(CmfGeneralQueryService.ResolvePlatforms(question, "CMF_NVL_Hx_ALL_COMPONENTS_TABLE", ticketHistory, platforms).SequenceEqual(platforms),
                "Explicit all/each/any/per-platform scope must override the active dashboard and prior platform context: " + question);
        var eachNvlPlatform = CmfGeneralQueryService.ResolvePlatforms("Show totals for each platform in the NVL family", "CMF_WCL_ALL_COMPONENTS_TABLE", null, platforms);
        Check(eachNvlPlatform.Count == platforms.Count(table => table.StartsWith("CMF_NVL_", StringComparison.OrdinalIgnoreCase))
            && eachNvlPlatform.All(table => table.StartsWith("CMF_NVL_", StringComparison.OrdinalIgnoreCase)),
            "An explicit family restriction must retain its named platform subset rather than expanding globally.");
        Check(CmfGeneralQueryService.ResolvePlatforms("Show recently accepted CMFs from any platform in the NVL family",
            "CMF_WCL_ALL_COMPONENTS_TABLE", ticketHistory, platforms).SequenceEqual(eachNvlPlatform),
            "Any-platform wording must preserve an explicit named family restriction.");
        var anyPlatformContext = new CmfGeneralQueryContext { DateScope = "All dates" };
        foreach (string table in platforms)
            anyPlatformContext.Add(table, "Summary", new Dictionary<string, string> { { "Metric", "Accepted" }, { "Value", "1" } });
        foreach (string question in new[] { "which is the last accepted cmf across any platform?",
            "Which of those is the latest accepted CMF across any platform?" })
        {
            var anyPlatformResult = CmfGeneralQueryService.RunQuery(question, "CMF_NVL_H_ALL_COMPONENTS_TABLE", "Dashboard",
                ticketHistory, platforms, (tables, evidenceQuestion) => {
                    Check(tables.SequenceEqual(platforms), "The evidence loader must receive all platforms for any-platform questions, including follow-ups.");
                    return anyPlatformContext;
                }, text => serializer.Serialize(new { answer = "Every available platform is included in the supplied evidence.",
                    sources = anyPlatformContext.Sources.Select(source => source.Id).ToArray() }), approve);
            Check(anyPlatformResult.Success && anyPlatformResult.ScopeLabel == string.Join(", ", platforms.ToArray()),
                "Any-platform answers must retain the full loaded scope through generation and independent verification.");
        }
        Check(CmfGeneralQueryService.ResolvePlatforms("Show the total count for the current platform", "CMF_NVL_Hx_ALL_COMPONENTS_TABLE", null, platforms).Single()
            == "CMF_NVL_Hx_ALL_COMPONENTS_TABLE", "Unqualified current-platform requests must retain their dashboard context.");
        Check(CmfGeneralQueryService.ResolvePlatforms("Summarize disposition TPT, resolution TPT and overall TPT in days", "CMF_NVL_H_ALL_COMPONENTS_TABLE", null, platforms).Single()
            == "CMF_NVL_H_ALL_COMPONENTS_TABLE", "Overall TPT is a metric, not a command to leave the selected platform.");
        Check(CmfGeneralQueryService.ResolvePlatforms("Show overall TPT for the Overall dashboard", "CMF_NVL_H_ALL_COMPONENTS_TABLE", null, platforms).Single()
            == CmfPlatformCatalog.OverallPlatformTableName, "An explicit Overall dashboard request must still override the selected platform.");
        Check(CmfGeneralQueryService.ResolvePlatforms("How many pending?", CmfPlatformCatalog.OverallPlatformTableName, null, platforms).Single()
            == CmfPlatformCatalog.OverallPlatformTableName, "Overall must not silently become H plus S.");
        var family = CmfGeneralQueryService.ResolvePlatforms("NVL family", "", null, platforms);
        Check(family.Count == platforms.Count(table => table.StartsWith("CMF_NVL_", StringComparison.OrdinalIgnoreCase))
            && family.Any(table => table.IndexOf("Hx", StringComparison.OrdinalIgnoreCase) >= 0), "NVL family must include every available NVL platform, including Hx.");
        Check(CmfGeneralQueryService.ResolvePlatforms("And pending?", "", new List<CmfGlobalAssistantTurn> {
            new CmfGlobalAssistantTurn { Role = "user", Text = "Compare NVL family implemented CMFs" }
        }, platforms).SequenceEqual(family), "A follow-up must retain its explicit family scope and load fresh data.");

        int generated = 0;
        result = run(text => ++generated == 1 ? "not JSON" : valid, approve);
        Check(result.Success && generated == 2, "Malformed JSON gets exactly one bounded format repair.");
        int malformedReviews = 0;
        result = run(text => valid, text => ++malformedReviews == 1 ? "Checks passed" : approve(text));
        Check(result.Success && malformedReviews == 2, "A prose reviewer response gets one fresh, independently evaluated JSON-format repair.");
        malformedReviews = 0;
        result = run(text => valid, text => { malformedReviews++; return "Checks passed"; });
        Check(!result.Success && result.Answer == null && result.ErrorCode == "general-verify-format" && malformedReviews == 2,
            "Persistently invalid review JSON must fail explicitly after one repair, never publish an unverified answer.");
        result = run(text => "{\"answer\":\"Invented\",\"sources\":[\"unknown-source\"]}", approve);
        Check(!result.Success && result.Answer == null && result.ErrorCode == "general-answer-format", "Unknown citations must fail explicitly.");
        foreach (string field in new[] { "supported", "numbersCorrect", "scopeCorrect", "answersQuestion", "comparisonsCorrect", "hash" })
        {
            int reviews = 0;
            result = run(text => valid, text => {
                reviews++;
                var review = serializer.Deserialize<Dictionary<string, object>>(approve(text));
                review[field] = field == "hash" ? (object)"stale-hash" : false;
                return serializer.Serialize(review);
            });
            Check(!result.Success && result.ErrorCode == "general-grounding" && result.Answer == null && reviews == 2,
                "A failed " + field + " check must remain failed after one bounded revision.");
        }
        int revisionReviews = 0;
        result = run(text => valid, text => ++revisionReviews == 1 ? approve(text).Replace("\"numbersCorrect\":true", "\"numbersCorrect\":false") : approve(text));
        Check(result.Success && revisionReviews == 2, "A revised answer may publish only after a fresh successful review.");
        result = run(text => { throw new InvalidOperationException("Provider HTTP 503; bearer do-not-expose-this-secret"); }, approve);
        Check(!result.Success && result.ErrorCode == "general-generate" && result.Message.Contains("503") && !result.Message.Contains("do-not-expose")
            && !string.IsNullOrEmpty(result.DiagnosticId) && result.Answer == null, "Provider failures need a safe explicit error and diagnostic reference, never a successful fallback.");
        foreach (string quotaStage in new[] { "generate", "verify" })
        {
            result = CmfGeneralQueryService.Failure(quotaStage, new InvalidOperationException(
                "GNAI request failed (429 Too Many Requests): Individual daily cost limit of 30.000000 reached. bearer do-not-expose-this-secret"));
            Check(!result.Success && result.ErrorCode == "general-" + quotaStage && result.Answer == null
                && result.Message.Contains("daily spending limit") && result.Message.Contains("https://gnai.intel.com/user")
                && result.Message.Contains("restarting IIS will not reset") && result.Message.Contains("429")
                && !result.Message.Contains("Please retry") && !result.Message.Contains("do-not-expose")
                && !string.IsNullOrEmpty(result.DiagnosticId),
                "Daily quota failures must explain the account action without suggesting an immediate retry or exposing provider secrets.");
        }
        result = CmfGeneralQueryService.Failure("generate", new InvalidOperationException("Provider HTTP 429: requests per minute limit exceeded"));
        Check(result.Message.Contains("Wait before retrying") && !result.Message.Contains("daily spending limit"),
            "A temporary 429 must not be misreported as exhausted daily spending quota.");
        result = CmfGeneralQueryService.RunQuery("Count open CMFs", platforms[0], "Dashboard", null, platforms,
            (tables, question) => { throw new InvalidOperationException("Unavailable database"); }, text => valid, approve);
        Check(!result.Success && result.ErrorCode == "general-data" && result.Answer == null, "Database failures must not become zero or partial counts.");
        result = CmfGeneralQueryService.RunQuery("", "", "Dashboard", null, platforms,
            (tables, question) => { throw new Exception("Must not load data"); }, text => valid, approve);
        Check(!result.Success && result.ErrorCode == "question-length", "Empty prompts must be rejected before data or model calls.");
    }

    private sealed class PulseDownloadWorkerRequest : System.Web.Hosting.SimpleWorkerRequest
    {
        private readonly string method;
        public readonly MemoryStream Body = new MemoryStream();
        public readonly Dictionary<string, string> ResponseHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public PulseDownloadWorkerRequest(string directory, string verb, string query)
            : base("/", directory, "CmfPptxDownload.ashx", query, new StringWriter()) { method = verb; }
        public override string GetHttpVerbName() { return method; }
        public override bool IsClientConnected() { return true; }
        public override void SendKnownResponseHeader(int index, string value) { ResponseHeaders[System.Web.HttpWorkerRequest.GetKnownResponseHeaderName(index)] = value; }
        public override void SendUnknownResponseHeader(string name, string value) { ResponseHeaders[name] = value; }
        public override void SendResponseFromMemory(byte[] data, int length) { Body.Write(data, 0, length); }
    }

    private static System.Web.HttpContext CreatePulseDownloadContext(string directory, string method, string query, System.Web.SessionState.SessionStateItemCollection items, out PulseDownloadWorkerRequest worker)
    {
        worker = new PulseDownloadWorkerRequest(directory, method, query);
        var context = new System.Web.HttpContext(worker);
        var session = new System.Web.SessionState.HttpSessionStateContainer("fixture-session", items, new System.Web.HttpStaticObjectsCollection(), 20, true, System.Web.HttpCookieMode.UseCookies, System.Web.SessionState.SessionStateMode.InProc, false);
        System.Web.SessionState.SessionStateUtility.AddHttpSessionStateToContext(context, session);
        return context;
    }

    public static void CheckPulsePptxDownloadLifecycle(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-download-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "CMF_Pulse_fixture.pptx");
        byte[] contents = new byte[] { 80, 75, 3, 4, 17, 29 };
        try {
            File.WriteAllBytes(path, contents);
            var items = new System.Web.SessionState.SessionStateItemCollection();
            PulseDownloadWorkerRequest worker;
            var owner = CreatePulseDownloadContext(directory, "GET", "", items, out worker);
            string url = CmfPptxDownloadHandler.RegisterDownload(owner, path, directory);
            Check(url.StartsWith("CmfPptxDownload.ashx?token="), "PowerPoint download bypasses the cleanup handler.");
            string query = url.Substring(url.IndexOf('?') + 1);
            items["CmfPulsePptxDownload:" + query.Substring("token=".Length)] = Path.GetFileName(path);
            var otherSession = CreatePulseDownloadContext(directory, "GET", query, new System.Web.SessionState.SessionStateItemCollection(), out worker);
            CmfPptxDownloadHandler.ProcessDownload(otherSession, directory);
            Check(otherSession.Response.StatusCode == 410 && File.Exists(path), "A different session accessed or consumed the report.");
            var post = CreatePulseDownloadContext(directory, "POST", query, items, out worker);
            CmfPptxDownloadHandler.ProcessDownload(post, directory);
            Check(post.Response.StatusCode == 405 && File.Exists(path), "A non-download method consumed the report.");
            var head = CreatePulseDownloadContext(directory, "HEAD", query, items, out worker);
            CmfPptxDownloadHandler.ProcessDownload(head, directory);
            Check(head.Response.StatusCode == 200 && File.Exists(path) && worker.Body.Length == 0, "A HEAD request consumed the report or returned file bytes.");
            var download = CreatePulseDownloadContext(directory, "GET", query, items, out worker);
            CmfPptxDownloadHandler.ProcessDownload(download, directory);
            Check(download.Response.StatusCode == 200 && worker.Body.ToArray().SequenceEqual(contents) && !File.Exists(path), "A successful transfer lost bytes or left its generated file behind.");
            Check(worker.ResponseHeaders["Content-Disposition"] == "attachment; filename=\"CMF_Pulse_fixture.pptx\"", "An existing session download lost its original filename.");
            var replay = CreatePulseDownloadContext(directory, "GET", query, items, out worker);
            CmfPptxDownloadHandler.ProcessDownload(replay, directory);
            Check(replay.Response.StatusCode == 410, "A consumed report could be downloaded again.");
            var invalid = CreatePulseDownloadContext(directory, "GET", "token=../../template.pptx", items, out worker);
            CmfPptxDownloadHandler.ProcessDownload(invalid, directory);
            Check(invalid.Response.StatusCode == 410, "An invalid token was accepted.");

            File.WriteAllBytes(path, contents);
            using (var output = new MemoryStream()) {
                bool interrupted = false;
                try { CmfPptxDownloadHandler.TransferAndDelete(path, output, () => { throw new IOException("Fixture transmission failure"); }, () => true); }
                catch (IOException) { interrupted = true; }
                Check(interrupted && File.Exists(path), "An interrupted transfer deleted the report before a retry.");
            }
            using (var output = new MemoryStream())
                Check(!CmfPptxDownloadHandler.TransferAndDelete(path, output, () => { }, () => false) && File.Exists(path), "A disconnected client consumed the report.");
            using (var output = new MemoryStream())
                Check(CmfPptxDownloadHandler.TransferAndDelete(path, output, () => { }, () => true) && output.ToArray().SequenceEqual(contents) && !File.Exists(path), "A retried transfer did not delete the completed report.");

            File.WriteAllBytes(path, contents);
            string downloadFileName = "NVL_WCL_PTL_CMFs_WW43.2.pptx";
            string namedUrl = CmfPptxDownloadHandler.RegisterDownload(owner, path, directory, downloadFileName);
            string namedQuery = namedUrl.Substring(namedUrl.IndexOf('?') + 1);
            var namedHead = CreatePulseDownloadContext(directory, "HEAD", namedQuery, items, out worker);
            CmfPptxDownloadHandler.ProcessDownload(namedHead, directory);
            namedHead.Response.Flush();
            Check(worker.ResponseHeaders["Content-Disposition"] == "attachment; filename=\"" + downloadFileName + "\"" && File.Exists(path) && worker.Body.Length == 0, "A HEAD request changed the family/workweek filename or consumed the report.");
            var namedDownload = CreatePulseDownloadContext(directory, "GET", namedQuery, items, out worker);
            CmfPptxDownloadHandler.ProcessDownload(namedDownload, directory);
            Check(worker.ResponseHeaders["Content-Disposition"] == "attachment; filename=\"" + downloadFileName + "\"" && worker.Body.ToArray().SequenceEqual(contents) && !File.Exists(path), "The download filename differs from the card filename or changed transfer/cleanup behavior.");
            File.WriteAllBytes(path, contents);
            foreach (string invalidName in new[] { "../NVL_CMFs_WW43.2.pptx", "NVL_CMFs_WW43.2.pptx\"\r\nX-Injected: true", "NVL_CMFs_WW43.8.pptx" }) {
                bool nameRejected = false;
                try { CmfPptxDownloadHandler.RegisterDownload(owner, path, directory, invalidName); }
                catch (ArgumentException) { nameRejected = true; }
                Check(nameRejected && File.Exists(path), "An unsafe download filename was accepted or consumed the report.");
            }

            File.WriteAllBytes(path, contents);
            string current = Path.Combine(directory, "CMF_Pulse_current.pptx");
            string other = Path.Combine(directory, "template.pptx");
            File.WriteAllBytes(current, contents);
            File.WriteAllBytes(other, contents);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-25));
            File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddHours(-25));
            CmfPptxDownloadHandler.DeleteExpiredReports(directory);
            Check(!File.Exists(path) && File.Exists(current) && File.Exists(other), "Expiry cleanup removed a current report or a non-report file.");
            bool outsideRejected = false;
            try { CmfPptxDownloadHandler.RegisterDownload(owner, Path.Combine(workspaceRoot, "App_Data", "CMF_Pulse_outside.pptx"), directory); }
            catch (ArgumentException) { outsideRejected = true; }
            Check(outsideRejected, "A download outside private report storage was accepted.");
        } finally { Directory.Delete(directory, true); }
    }

    public static void CheckSamplePptxTableSelection()
    {
        var keys = new List<string> { "component_summary", "design_summary", "open_cmf_issues", "implemented_cmf_issues", "pending_cmf_review" };
        var mergedKeys = keys.Where(key => key != "implemented_cmf_issues").ToList();
        Check(CmfExecutivePptxService.NormalizeContentSelection(keys).SequenceEqual(mergedKeys), "Legacy implemented selections must merge into the issue table without duplicate sections.");
        Check(CmfExecutivePptxService.NormalizeContentSelection(keys.Concat(keys)).SequenceEqual(mergedKeys), "Repeated table selections would produce duplicate report sections.");
        Check(CmfExecutivePptxService.NormalizeContentSelection(new[] { "implemented_cmf_issues" }).Single() == "open_cmf_issues", "An implemented-only legacy selection must use the combined issue table.");
        bool rejected = false;
        try { CmfExecutivePptxService.NormalizeContentSelection(new[] { "sample_screenshot" }); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "Unmapped sample content must not be accepted as a portal table.");
    }

    public static void CheckPortalPptxSummaryNumberDisplay(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-summary-numbers-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        string openHeading = CmfExecutivePptxService.ReadTemplateContent(template).Format("headers.portal_component.open", "PV");
        Check(openHeading == "PV\nOpen (LOS) + Duplicate", "The PPT Open heading must describe unique LOS and duplicate totals only.");
        string[][] examples = {
            new[] { "0(0)+0", "0" }, new[] { "0+0", "0" },
            new[] { "5(0)+0", "5" }, new[] { "5(2)+0", "5(2)" },
            new[] { "5(0)+3", "5+3" }, new[] { "5(2)+3", "5(2)+3" },
            new[] { "0(0)+3", "0+3" }, new[] { "0(1)+3", "0(1)+3" },
            new[] { "2(0)+3", "2+3" }, new[] { "0+3", "0+3" },
            new[] { "3+0", "3" }, new[] { "1(2)+3", "1(2)+3" },
            new[] { "0(2)+0", "0(2)" }, new[] { "0", "0" }, new[] { "N/A", "" }
        };
        var summary = new CmfExecutiveDataSection {
            ContentKey = "component_summary", Title = "CMF Summary", RowsPerSlide = 50,
            Headers = new List<string> { "Ingredient", openHeading },
            Rows = examples.Select((example, index) => new[] { index == 0 ? "0(0)+0" : "Metric_" + index, example[0] }).ToList()
        };
        var design = new CmfExecutiveDataSection {
            ContentKey = "design_summary", Title = "Design Summary", RowsPerSlide = 50,
            Headers = new List<string> { "Design", "Count" }, Rows = new List<string[]> { new[] { "0(0)+0", "0(0)+0" } }
        };
        var spec = new CmfExecutiveDeckSpec { SelectedContent = new List<string> { summary.ContentKey, design.ContentKey }, DataSections = new List<CmfExecutiveDataSection> { summary, design } };
        try {
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "summary-numbers", template), false)) {
                var tables = deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<A.Table>()).ToList();
                var summaryTable = tables.Single(table => table.Elements<A.TableRow>().First().Elements<A.TableCell>().First().InnerText == "Ingredient");
                Check(summaryTable.Elements<A.TableRow>().First().Elements<A.TableCell>().Last().InnerText.Replace("\r", string.Empty).Replace("\n", string.Empty)
                    == "PVOpen (LOS) + Duplicate", "The generated table lost the requested Open heading.");
                var rows = summaryTable.Elements<A.TableRow>().Skip(1).ToList();
                Check(rows.Count == examples.Length, "Number display formatting lost a CMF Summary row.");
                for (int index = 0; index < examples.Length; index++) {
                    var cells = rows[index].Elements<A.TableCell>().ToList();
                    Check(cells[0].InnerText == summary.Rows[index][0], "Number display formatting changed a component label.");
                    Check(cells[1].InnerText == examples[index][1], "CMF Summary number display differs from the component table rule: " + examples[index][0]);
                    Check(summary.Rows[index][1] == examples[index][0], "Display formatting mutated the source summary counts.");
                }
                Check(tables.Single(table => table.Elements<A.TableRow>().First().InnerText == "DesignCount").Elements<A.TableRow>().Last().Elements<A.TableCell>().All(cell => cell.InnerText == "0(0)+0"), "CMF Summary display rules leaked into Design Summary.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Summary number display has invalid Open XML.");
            }
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckPortalPptxMissingValueLabels(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-missing-values-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        var sections = new List<CmfExecutiveDataSection> {
            new CmfExecutiveDataSection {
                ContentKey = "component_summary", Title = "CMF Summary", RowsPerSlide = 50,
                Headers = new List<string> { "Ingredient", "Open", "Impl/Verified" },
                Rows = new List<string[]> { new[] { " unassigned ", "0(0)+0(0)", "0+0" }, new[] { "Unknown source preserved", "1(0)+0", "0+3" } }
            },
            new CmfExecutiveDataSection {
                ContentKey = "design_summary", Title = "Design Summary", RowsPerSlide = 50,
                Headers = new List<string> { "Design", "SW Image Freeze", "Support Model" },
                Rows = new List<string[]> { new[] { "DESIGN_A", "Unknown", " N/A " }, new[] { "DESIGN_B", " NA ", "Unassigned" }, new[] { "DESIGN_C", "Unknown freeze date", "Support model unassigned pending" } }
            },
            new CmfExecutiveDataSection {
                ContentKey = "open_cmf_issues", Title = "CMF Issues", RowsPerSlide = 50,
                Headers = new List<string> { "Sighting ID", "Promoted ID", "Customer Detail", "Image Freeze", "Customer Company", "Duplicate ID | Customer Detail | ImageFreezeDate", "Title", "Component", "RVP Repro", "Status" },
                Rows = new List<string[]> {
                    new[] { "14000000001", "N/A", "Unknown", "NA", "unassigned", null, "Full title mentions N/A and Unknown", "Unassigned", "N/A", "Unknown status; N/A is part of this update." },
                    new[] { "14000000002", null, "", "Unknown", "Customer", " \t ", "Actual title", "NA", "no", " N/A " }
                },
                IssueColors = new Dictionary<string, string> { { "14000000001", "FF0000" }, { "14000000002", "FFFF00" } }
            },
            new CmfExecutiveDataSection {
                ContentKey = "pending_cmf_review", Title = "Pending Review", RowsPerSlide = 50,
                Headers = new List<string> { "ID", "Title", "Customer Detail", "Component", "Why CMF Change" },
                Rows = new List<string[]> { new[] { "14000000003", "N/A check remains", "unknown", "NA", "" }, new[] { "14000000004", "Actual pending title", "Unassigned", "N/A", " N/A " } }
            }
        };
        var expected = new List<List<string[]>> {
            new List<string[]> { new[] { "", "0", "0" }, new[] { "Unknown source preserved", "1", "0+3" } },
            new List<string[]> { new[] { "DESIGN_A", "", "" }, new[] { "DESIGN_B", "", "" }, new[] { "DESIGN_C", "Unknown freeze date", "Support model unassigned pending" } },
            new List<string[]> {
                new[] { "14000000001", "", "", "", "", "NA", "Full title mentions N/A and Unknown", "", "", "Unknown status; N/A is part of this update." },
                new[] { "14000000002", "", "", "", "Customer", "NA", "Actual title", "", "no", "" }
            },
            new List<string[]> { new[] { "14000000003", "N/A check remains", "", "", "" }, new[] { "14000000004", "Actual pending title", "", "", "" } }
        };
        var originalRows = sections.SelectMany(section => section.Rows).Select(row => row.ToArray()).ToList();
        var spec = new CmfExecutiveDeckSpec { SelectedContent = sections.Select(section => section.ContentKey).ToList(), DataSections = sections };
        try {
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "missing-values", template), false)) {
                var tables = deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<A.Table>()).ToList();
                for (int sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++) {
                    var section = sections[sectionIndex];
                    var rows = tables.Where(table => table.Elements<A.TableRow>().First().Elements<A.TableCell>().Select(cell => cell.InnerText).SequenceEqual(section.Headers))
                        .SelectMany(table => table.Elements<A.TableRow>().Skip(1)).ToList();
                    Check(rows.Count == expected[sectionIndex].Count, "Missing-label formatting lost or duplicated rows for " + section.ContentKey);
                    for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++) {
                        var cells = rows[rowIndex].Elements<A.TableCell>().ToList();
                        Check(cells.Select(cell => cell.InnerText).SequenceEqual(expected[sectionIndex][rowIndex]), "Missing-label formatting changed a non-placeholder value or left a label in " + section.ContentKey);
                        if (section.ContentKey == "open_cmf_issues" || section.ContentKey == "pending_cmf_review")
                            Check(cells[0].Descendants<A.HyperlinkOnClick>().Count() == 1, "Missing-label formatting removed an existing issue/pending ID link.");
                        if (section.ContentKey == "open_cmf_issues" || section.ContentKey == "pending_cmf_review")
                            Check(!cells[section.ContentKey == "open_cmf_issues" ? 5 : 4].Descendants<A.HyperlinkOnClick>().Any(), "A missing-value cell acquired a fabricated issue link.");
                        if (section.ContentKey == "open_cmf_issues") {
                            Check(!cells[1].Descendants<A.HyperlinkOnClick>().Any(), "A blank Promoted ID has a fabricated link.");
                            Check(cells[0].GetFirstChild<A.TableCellProperties>().GetFirstChild<A.SolidFill>().RgbColorModelHex.Val.Value == section.IssueColors[cells[0].InnerText], "Missing-label formatting changed issue colors.");
                        }
                    }
                }
                Check(CmfExecutivePptxService.GetSlideCount(spec) == deck.PresentationPart.Presentation.SlideIdList.ChildElements.Count, "Missing-label formatting made the reported and actual slide counts disagree.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Missing-label formatting has invalid Open XML.");
            }
            Check(sections.SelectMany(section => section.Rows).Select((row, index) => row.SequenceEqual(originalRows[index])).All(unchanged => unchanged), "Missing-label formatting mutated portal source rows.");
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckPortalPptxUnifiedIssues(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-unified-issues-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        string[] duplicateDetails = {
            "14028861066 | dell_nvl_slate2_cslp | 02.1 '27",
            "14028895144 | lenovo_nvl_yogabook_9i | 06.2 '27, 14028632264 | hp_nvl_mancala_cslp | Unknown, 14028823768 | lenovo_nvl_bordeaux | 05.1 '27",
            string.Empty
        };
        string[] daysOpen = { "0", "37", null };
        string[] processors = { "novalake_h", "novalake_h,novalake_hx", null };
        string[] mustFixFor = { "PV", "Pre-PV, PV", null };
        var section = new CmfExecutiveDataSection {
            ContentKey = "open_cmf_issues", Title = "NVL-H", RowsPerSlide = 1, MaxColumnsPerSlide = 13, RepeatedColumnCount = 2,
            Headers = new List<string> { "Sl. No.", "must_fix_for", "Sighting ID", "Promoted ID", "Days Open", "Customer Detail", "Image Freeze", "Duplicate ID | Customer Detail | ImageFreezeDate", "Title", "Component", "Processor", "RVP Repro", "Status" },
            Rows = Enumerable.Range(1, 3).Select(index => new[] { "99", mustFixFor[index - 1], "1400000000" + index, "1600000000" + index,
                daysOpen[index - 1], "customer_design_" + index, "05.1 '27", duplicateDetails[index - 1], "Full issue title " + index,
                "platform.Common.sw.firmware.Pcode", processors[index - 1], "yes", "Engineering update https://example.com/status/" + index + ". Review continues." }).ToList(),
            IssueColors = new Dictionary<string, string> { { "14000000001", "FF0000" }, { "14000000002", "FFC000" }, { "14000000003", "FFFF00" } }
        };
        var spec = new CmfExecutiveDeckSpec { SelectedContent = new List<string> { section.ContentKey }, DataSections = new List<CmfExecutiveDataSection> { section } };
        Check(CmfExecutivePptxService.ReadTemplateContent(template).Lines("headers.portal_issues").SequenceEqual(section.Headers), "The installed template does not have the requested thirteen issue headings.");
        try {
            Directory.CreateDirectory(directory);
            string linkedTemplate = Path.Combine(directory, "linked-template.pptx");
            File.Copy(template, linkedTemplate);
            using (PresentationDocument source = PresentationDocument.Open(linkedTemplate, true)) {
                foreach (SlidePart part in source.PresentationPart.SlideParts) {
                    foreach (P.Shape footer in part.Slide.Descendants<P.Shape>().Where(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseFooter").ToList()) footer.Remove();
                    string relationshipId = part.AddHyperlinkRelationship(new Uri("https://example.com/footer"), true).Id;
                    uint shapeId = part.Slide.Descendants<P.NonVisualDrawingProperties>().Select(properties => properties.Id.Value).DefaultIfEmpty(0U).Max() + 1U;
                    part.Slide.CommonSlideData.ShapeTree.Append(new P.Shape(
                        new P.NonVisualShapeProperties(new P.NonVisualDrawingProperties { Id = shapeId, Name = "LinkedTemplateFooter" }, new P.NonVisualShapeDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()),
                        new P.ShapeProperties(new A.Transform2D(new A.Offset { X = 100000L, Y = source.PresentationPart.Presentation.SlideSize.Cy.Value - 140000L }, new A.Extents { Cx = 2000000L, Cy = 100000L })),
                        new P.TextBody(new A.BodyProperties(), new A.ListStyle(), new A.Paragraph(new A.Run(new A.RunProperties(new A.HyperlinkOnClick { Id = relationshipId }) { FontSize = 800 }, new A.Text("Linked footer"))))));
                    part.Slide.Save();
                }
            }
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "unified", linkedTemplate), false)) {
                int issueCount = 0;
                foreach (P.SlideId slideId in deck.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>()) {
                    SlidePart part = (SlidePart)deck.PresentationPart.GetPartById(slideId.RelationshipId);
                    Check(part.Slide.Descendants<A.HyperlinkOnClick>().Any(link => part.HyperlinkRelationships.Any(relationship => relationship.Id == link.Id.Value && relationship.Uri.AbsoluteUri == "https://example.com/footer")), "An existing template web link was removed or broken on a continuation slide.");
                    foreach (A.Table table in part.Slide.Descendants<A.Table>()) {
                        Check(table.GetFirstChild<A.TableGrid>().Elements<A.GridColumn>().Count() == 13, "Issue fields were split into different column-group tables.");
                        Check(table.Elements<A.TableRow>().First().Elements<A.TableCell>().Select(cell => cell.InnerText).SequenceEqual(section.Headers), "A continuation page lost or reordered the duplicate-detail heading.");
                        foreach (A.TableRow row in table.Elements<A.TableRow>().Skip(1)) {
                            var cells = row.Elements<A.TableCell>().ToList();
                            string sightingId = cells[2].InnerText;
                            Check(cells[0].InnerText == (issueCount + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)
                                && !cells[0].Descendants<A.HyperlinkOnClick>().Any(), "Serial numbers restarted on a continuation slide or acquired issue hyperlinks.");
                            Check(cells[2].GetFirstChild<A.TableCellProperties>().GetFirstChild<A.SolidFill>().RgbColorModelHex.Val.Value == section.IssueColors[sightingId], "The sighting ID did not retain its LOS/implemented color.");
                            for (int column = 2; column < 4; column++) {
                                var link = cells[column].Descendants<A.HyperlinkOnClick>().Single();
                                var relationship = part.HyperlinkRelationships.Single(item => item.Id == link.Id.Value);
                                Check(relationship.Uri.AbsoluteUri == "https://hsdes.intel.com/appstore/article/#/" + cells[column].InnerText, "An issue ID does not have its HSD web link.");
                            }
                            Check(cells.All(cell => cell.Descendants<A.RunProperties>().All(properties => properties.FontSize.Value == 800)), "The thirteen-column issue layout did not use its compact font.");
                            string[] sourceRow = section.Rows.Single(source => source[2] == sightingId);
                            Check(cells[1].InnerText == (sourceRow[1] ?? string.Empty) && !cells[1].Descendants<A.HyperlinkOnClick>().Any(), "must_fix_for changed a source value, lost a blank or received an issue-ID link.");
                            Check(cells[4].InnerText == (sourceRow[4] ?? string.Empty), "Days Open lost a zero, changed a source value or failed to preserve a blank.");
                            Check(!cells[4].Descendants<A.HyperlinkOnClick>().Any(), "Days Open received an issue-ID hyperlink.");
                            Check(cells[10].InnerText == (sourceRow[10] ?? string.Empty), "Processor changed a multi-value source, inferred a value or lost a blank.");
                            string expectedDuplicateText = string.IsNullOrWhiteSpace(sourceRow[7]) ? "NA" : sourceRow[7];
                            Check(Enumerable.Range(1, 12).All(column => cells[column].InnerText == (column == 7 ? expectedDuplicateText : sourceRow[column] ?? string.Empty)), "An issue field moved under the wrong header or lost content.");
                            Check(cells[7].InnerText == expectedDuplicateText, "A duplicate ID, customer detail or image-freeze value was changed or lost, or an empty cell did not display NA.");
                            var expectedDuplicateLinks = System.Text.RegularExpressions.Regex.Matches(sourceRow[7], @"\b\d{11}\b").Cast<System.Text.RegularExpressions.Match>()
                                .Select(match => "https://hsdes.intel.com/appstore/article/#/" + match.Value).ToList();
                            var actualDuplicateLinks = cells[7].Descendants<A.HyperlinkOnClick>()
                                .Select(link => part.HyperlinkRelationships.Single(item => item.Id == link.Id.Value).Uri.AbsoluteUri).ToList();
                            Check(actualDuplicateLinks.SequenceEqual(expectedDuplicateLinks), "Duplicate IDs lost their individual HSD links or an empty cell acquired a fabricated link.");
                            Check(cells[12].InnerText == sourceRow[12], "Status text was changed while preserving its link.");
                            var statusLink = cells[12].Descendants<A.HyperlinkOnClick>().Single();
                            Check(part.HyperlinkRelationships.Single(item => item.Id == statusLink.Id.Value).Uri.AbsoluteUri == "https://example.com/status/" + sightingId.Last(), "A link in status text was lost or included trailing punctuation.");
                            issueCount++;
                        }
                    }
                }
                Check(issueCount == 3 && CmfExecutivePptxService.GetSlideCount(spec) == 5, "Unified issue continuation pages or their dedicated title were lost or duplicated.");
                Check(section.Rows.All(row => row[0] == "99"), "Serial numbering mutated the source issue rows.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Unified issue links or table formatting have invalid Open XML.");
            }
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckPortalPptxIssueGrouping(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-issue-grouping-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        var colors = new[] { "FFC000", "FF0000", "FFFF00", "FFC000", "FF0000", "FFFF00", "FF0000", "FF0000", "FFC000" };
        var mustFixFor = new[] { "PV", "Post-PV", "Pre-PV, PV", "Post-PV", "PV", null, " pv ", "pv", " ",
            "vendor Alpha", "Alpha_HF", "vendor Beta", "BetaHF", "QS", "QSHF", "PV_HF", "PVHV",
            "PR2_HF", "PR10", "PR1_HF", "PR2", "PR1", "MR2HF", "MR10", "MR1", "MR2",
            "Hotfix", "ZZZ", "BKC", "TBD", "Beta, Alpha", "MR1, PR3", "MR1_HF", "PR2HF", "alpha", "  beta  ", "prePV",
            "PRx", "PRx_HF", "MRx", "MRx_HF" };
        var expectedOrder = new[] { 35, 31, 10, 11, 36, 12, 13, 14, 15, 2, 4, 3, 37, 7, 8, 5, 1,
            17, 16, 22, 20, 21, 34, 18, 32, 19, 38, 39, 25, 33, 26, 23, 24, 40, 41, 9, 6, 29, 27, 30, 28 };
        var section = new CmfExecutiveDataSection {
            ContentKey = "open_cmf_issues", Title = "Grouped issues", RowsPerSlide = 50, MaxColumnsPerSlide = 13,
            Headers = CmfExecutivePptxService.ReadTemplateContent(template).Lines("headers.portal_issues"),
            Rows = Enumerable.Range(1, mustFixFor.Length).Select(index => new[] { string.Empty, mustFixFor[index - 1],
                (14000000000L + index).ToString(System.Globalization.CultureInfo.InvariantCulture), (16000000000L + index).ToString(System.Globalization.CultureInfo.InvariantCulture),
                "12", "Customer design", "05.1 '27", string.Empty, "Full issue title " + index,
                index == 2 || index == 4 || index == 6 || index == 7 || index == 8 ? "component.Alpha" : "component.Zulu", "novalake_h", "yes",
                index == 2 || index == 5 || index == 6 ? string.Join("\n", Enumerable.Repeat("Engineering update remains complete.", 16)) : "Short update" }).ToList(),
            IssueColors = Enumerable.Range(1, mustFixFor.Length).ToDictionary(index => (14000000000L + index).ToString(System.Globalization.CultureInfo.InvariantCulture), index => colors[(index - 1) % colors.Length])
        };
        var originalRows = section.Rows.Select(row => string.Join("|", row)).ToList();
        var spec = new CmfExecutiveDeckSpec { SelectedContent = new List<string> { section.ContentKey }, DataSections = new List<CmfExecutiveDataSection> { section } };
        try {
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "grouped", template), false)) {
                var ids = new List<string>();
                var serials = new List<string>();
                var exportedMustFixFor = new List<string>();
                int tablePages = 0;
                foreach (P.SlideId slideId in deck.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>()) {
                    SlidePart part = (SlidePart)deck.PresentationPart.GetPartById(slideId.RelationshipId);
                    var tables = part.Slide.Descendants<A.Table>().ToList();
                    if (tables.Count == 0) continue;
                    tablePages++;
                    Check(tables.Count == 1, "Ordered issue continuation pages must contain a single table.");
                    ids.AddRange(tables[0].Elements<A.TableRow>().Skip(1).Select(row => row.Elements<A.TableCell>().ElementAt(2).InnerText));
                    serials.AddRange(tables[0].Elements<A.TableRow>().Skip(1).Select(row => row.Elements<A.TableCell>().First().InnerText));
                    exportedMustFixFor.AddRange(tables[0].Elements<A.TableRow>().Skip(1).Select(row => row.Elements<A.TableCell>().ElementAt(1).InnerText));
                }
                Check(tablePages > 1, "Issue grouping must be checked across continuation pages.");
                Check(ids.SequenceEqual(expectedOrder.Select(index => (14000000000L + index).ToString(System.Globalization.CultureInfo.InvariantCulture))), "Milestone phase, numeric release, hotfix, alphabetical or color/component/ID ordering was lost across slides.");
                Check(serials.SequenceEqual(Enumerable.Range(1, mustFixFor.Length).Select(index => index.ToString(System.Globalization.CultureInfo.InvariantCulture))), "Serial numbers do not follow the final milestone grouping across slides.");
                Check(exportedMustFixFor.SequenceEqual(expectedOrder.Select(index => mustFixFor[index - 1] ?? string.Empty)), "Grouping changed stored must-fix-for values or duplicated a multi-value issue.");
                Check(section.Rows.Select(row => string.Join("|", row)).SequenceEqual(originalRows), "Issue grouping or serial numbering mutated source rows.");
                foreach (SlidePart part in deck.PresentationPart.SlideParts.Where(part => part.Slide.Descendants<P.Shape>().Any(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "SelectedSectionTitle"))) {
                    var labels = part.Slide.Descendants<P.Shape>().Where(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name.Value.StartsWith("IssueLegendLabel_", StringComparison.Ordinal)).ToList();
                    Check(labels.Select(shape => shape.InnerText).SequenceEqual(new[] { "No LOS", "LOS", "Implemented / Future" }), "The issue section title is missing its complete color legend.");
                    var swatches = part.Slide.Descendants<P.Shape>().Where(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name.Value.StartsWith("IssueLegendColor_", StringComparison.Ordinal)).ToList();
                    Check(swatches.Select(shape => shape.ShapeProperties.GetFirstChild<A.SolidFill>().RgbColorModelHex.Val.Value).SequenceEqual(new[] { "FF0000", "FFC000", "FFFF00" }), "The issue legend does not match the row colors.");
                    for (int legendIndex = 0; legendIndex < labels.Count; legendIndex++) {
                        A.Transform2D labelBounds = labels[legendIndex].ShapeProperties.Transform2D;
                        A.Transform2D swatchBounds = swatches[legendIndex].ShapeProperties.Transform2D;
                        Check(labelBounds.Offset.Y.Value * 2 + labelBounds.Extents.Cy.Value == swatchBounds.Offset.Y.Value * 2 + swatchBounds.Extents.Cy.Value, "An issue legend swatch is not vertically centered with its label.");
                        A.BodyProperties labelBody = labels[legendIndex].TextBody.BodyProperties;
                        Check(labelBody.Anchor != null && labelBody.Anchor.Value == A.TextAnchoringTypeValues.Center && labelBody.TopInset.Value == labelBody.BottomInset.Value, "Issue legend text is not vertically centered within its row.");
                    }
                    Check(part.Slide.Descendants<P.Shape>().Single(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "SelectedSectionTitle").TextBody.BodyProperties.Anchor == null, "Legend alignment changed the section title's text anchoring.");
                    Check(!part.Slide.Descendants<A.Table>().Any() && labels.All(shape => shape.ShapeProperties.Transform2D.Offset.X.Value >= 6096000L && shape.ShapeProperties.Transform2D.Offset.Y.Value >= 4500000L), "The issue legend is not isolated at the bottom right of its title page.");
                }
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Grouped issues or legends have invalid Open XML.");
            }
            section.Rows.Clear();
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "empty", template), false))
                Check(deck.PresentationPart.Presentation.SlideIdList.ChildElements.Count == 1 && CmfExecutivePptxService.GetSlideCount(spec) == 1,
                    "An empty issue section should not generate a title, legend, or no-data page.");
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckPortalPptxEmptySections(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-empty-sections-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        var sections = new List<CmfExecutiveDataSection> {
            new CmfExecutiveDataSection { ContentKey = "component_summary", Title = "Empty component table", Headers = new List<string> { "Ingredient", "Count" }, Rows = null },
            new CmfExecutiveDataSection { ContentKey = "component_summary", Title = "Zero-count summary retained", Headers = new List<string> { "Ingredient", "Count" }, Rows = new List<string[]> { new[] { "HW", "0(0)+0" } } },
            new CmfExecutiveDataSection { ContentKey = "design_summary", Title = "Empty design table", Headers = new List<string> { "Design", "Count" }, Rows = new List<string[]> { null, new string[0], new[] { " ", "\t" } } },
            new CmfExecutiveDataSection { ContentKey = "open_cmf_issues", Title = "Empty issue table", Headers = new List<string> { "Sighting ID", "Status" }, Rows = new List<string[]>(), IssueColors = new Dictionary<string, string>() },
            new CmfExecutiveDataSection { ContentKey = "pending_cmf_review", Title = "Pending review retained", Headers = new List<string> { "ID", "Status" }, Rows = new List<string[]> { null, new string[0], new[] { "14010000001", "Under review" } } }
        };
        var spec = new CmfExecutiveDeckSpec { SelectedContent = new List<string> { "component_summary", "design_summary", "open_cmf_issues", "pending_cmf_review" }, DataSections = sections };
        try {
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "mixed", template), false)) {
                Check(deck.PresentationPart.Presentation.SlideIdList.ChildElements.Count == 5 && CmfExecutivePptxService.GetSlideCount(spec) == 5, "Empty sections still contribute to the generated or reported slide count.");
                var titles = deck.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>()
                    .Select(slideId => ((SlidePart)deck.PresentationPart.GetPartById(slideId.RelationshipId)).Slide)
                    .SelectMany(slide => slide.Descendants<P.Shape>().Where(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "SelectedSectionTitle"))
                    .Select(shape => shape.InnerText).ToList();
                Check(titles.SequenceEqual(new[] { "Zero-count summary retained", "Pending review retained" }), "The planner retained an empty title or changed the order of populated sections.");
                var tables = deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<A.Table>()).ToList();
                Check(tables.Count == 2 && tables.All(table => table.Elements<A.TableRow>().Count() == 2), "Blank rows became table pages or a populated row was lost.");
                Check(tables.Single(table => table.Elements<A.TableRow>().First().InnerText == "IngredientCount").Elements<A.TableRow>().Last().InnerText == "HW0", "A valid zero-count summary was hidden or changed.");
                Check(!deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<P.Shape>()).Any(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "SelectedSectionEmpty"), "An omitted section still renders a no-data message.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Skipping empty sections produced invalid Open XML.");
            }
            foreach (var section in sections) if (section.Rows != null) section.Rows.Clear();
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "all-empty", template), false)) {
                Check(deck.PresentationPart.Presentation.SlideIdList.ChildElements.Count == 1 && CmfExecutivePptxService.GetSlideCount(spec) == 1, "An entirely empty selection should omit every table title and data page.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "An all-empty selection produced an invalid cover-only presentation.");
            }
            spec.DataSections.Clear();
            Check(CmfExecutivePptxService.GetSlideCount(spec) == 1, "Missing portal table sections were replaced with placeholder slides.");
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckPortalPptxPlatformFullWidthTables(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-platform-width-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        var platformProperty = typeof(CmfExecutiveDataSection).GetProperty("PlatformKey");
        Check(platformProperty != null, "Table sections need an explicit platform key to keep platform blocks together.");
        var pendingHeaders = new List<string> { "Sl. No.", "ID", "Title", "Customer Detail", "Component", "Component Group", "iDST", "Customer Owner", "RVP Repro", "Reproducibility", "Date CMF Ask", "CMF Request", "Why CMF Change", "Pending Reason", "Justification" };
        Check(CmfExecutivePptxService.ReadTemplateContent(template).Lines("headers.portal_pending").SequenceEqual(pendingHeaders), "Pending template headings do not match the serial column and fourteen source fields.");
        var keys = new List<string> { "component_summary", "design_summary", "open_cmf_issues", "pending_cmf_review" };
        var sections = new List<CmfExecutiveDataSection>();
        foreach (string platform in new[] { "NVL-S", "NVL-H" }) {
            foreach (string key in keys) {
                var section = new CmfExecutiveDataSection {
                    ContentKey = key, Title = platform + " " + key, RowsPerSlide = 2, MaxColumnsPerSlide = 3, RepeatedColumnCount = 1,
                    Headers = Enumerable.Range(0, 9).Select(index => index == 0 ? "Component" : "Milestone " + index).ToList(),
                    Rows = new List<string[]> { new[] { "HW", "1", "0", "1", "0", "1", "0", "1", "0" }, new[] { "memory", "0", "0", "0", "0", "0", "0", "0", "0" }, new[] { "Total", "1", "0", "1", "0", "1", "0", "1", "0" } }
                };
                if (key == "pending_cmf_review") {
                    section.Headers = pendingHeaders;
                    section.Rows = new List<string[]> {
                        new[] { "14029151180", "[SIPLE/NVL] SOL drops and display lost on EMA server after entering BIOS Setup.", "dell_nvl_siple_sff_high", "platform.Common.sw.firmware.CSME", "CSME", "Kevin, Manalo", "Hu, Elay", "", "frequently_50%-90%", "12/1/2026 11:39:44 AM", "cmf_ask", "", "iDST", "SOL function lost, does not meet Dell's shipment criteria" },
                        new[] { "14010000002", "Full pending title with additional reproduction context", "Customer design", "HW", "Graphics", "Review owner", "Customer owner", "yes", "always", "12/2/2026 9:15:00 AM", "cmf_incomplete", "Additional reproduction details requested", "CE", "Blocks customer qualification and shipment" },
                        new[] { "14010000003", "Pending request without matching issue metadata", "Customer design", "HW", "", "", "", "", "", "", "cmf_ask", "", "", "" }
                    };
                    section.Rows = section.Rows.Select(row => new[] { string.Empty }.Concat(row).ToArray()).ToList();
                }
                if (key == "component_summary" || key == "design_summary") {
                    section.Headers.AddRange(Enumerable.Range(9, 4).Select(index => "Milestone " + index));
                    section.Rows = section.Rows.Select(row => row.Concat(new[] { "1", "0", "1", "0" }).ToArray()).ToList();
                    if (key == "design_summary") section.Rows[0][0] = "Customer Design Alpha";
                    if (platform == "NVL-S") section.RowsPerSlide = 50;
                }
                platformProperty.SetValue(section, platform, null);
                sections.Add(section);
            }
        }
        var spec = new CmfExecutiveDeckSpec { SelectedContent = keys.AsEnumerable().Reverse().ToList(), DataSections = sections };
        try {
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "platform-width", template), false)) {
                var titles = new List<string>();
                CmfExecutiveDataSection current = null;
                var exported = new Dictionary<string, List<string>>();
                int pendingPages = 0;
                int singlePageSummaries = 0;
                int enlargedSummaries = 0;
                var summaryFontSizes = new List<int>();
                foreach (P.SlideId slideId in deck.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>()) {
                    SlidePart part = (SlidePart)deck.PresentationPart.GetPartById(slideId.RelationshipId);
                    var title = part.Slide.Descendants<P.Shape>().SingleOrDefault(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "SelectedSectionTitle");
                    if (title != null) { titles.Add(title.InnerText); current = sections.Single(section => section.Title == title.InnerText); exported[current.Title] = new List<string>(); }
                    foreach (var table in part.Slide.Descendants<A.Table>()) {
                        var rows = table.Elements<A.TableRow>().ToList();
                        Check(rows[0].Elements<A.TableCell>().Select(cell => cell.InnerText).SequenceEqual(current.Headers), "A section still splits its columns across different tables.");
                        if (current.ContentKey == "pending_cmf_review") {
                            pendingPages++;
                            var columns = table.GetFirstChild<A.TableGrid>().Elements<A.GridColumn>().ToList();
                            Check(columns.Count == 15 && columns[1].Width.Value * 15 >= columns.Sum(column => column.Width.Value) - 15, "Pending issue IDs need at least an average column width to avoid wrapping.");
                        }
                        bool summaryTable = current.ContentKey == "component_summary" || current.ContentKey == "design_summary";
                        if (current.Headers.Count > 9 && !summaryTable) Check(rows.Skip(1).SelectMany(row => row.Descendants<A.RunProperties>()).All(properties => properties.FontSize != null && properties.FontSize.Value < 900), "A non-summary table's font size changed.");
                        Check(rows[0].Elements<A.TableCell>().All(cell => cell.TableCellProperties.GetFirstChild<A.SolidFill>().RgbColorModelHex.Val == "3659AE"), "Header rows do not match the sample blue.");
                        Check(rows[0].Descendants<A.RunProperties>().All(properties => properties.GetFirstChild<A.SolidFill>().RgbColorModelHex.Val == "FFFFFF"), "Header text is not white.");
                        Check(rows[0].Elements<A.TableCell>().All(cell => cell.TableCellProperties.Anchor != null && cell.TableCellProperties.Anchor.Value == A.TextAnchoringTypeValues.Center)
                            && rows[0].Descendants<A.ParagraphProperties>().All(properties => properties.Alignment != null && properties.Alignment.Value == A.TextAlignmentTypeValues.Center), "Existing centered header alignment changed.");
                        if (summaryTable) {
                            int baselineFontSize = (int)Math.Round(Math.Max(6.5f, 9.0f - Math.Max(0, current.Headers.Count - 9) * 0.35f) * 100);
                            var bodyFontSizes = rows.Skip(1).SelectMany(row => row.Descendants<A.RunProperties>()).Select(properties => properties.FontSize.Value).Distinct().ToList();
                            Check(bodyFontSizes.Count == 1 && bodyFontSizes[0] >= baselineFontSize && bodyFontSizes[0] <= baselineFontSize + 150, "Summary font enlargement is inconsistent or exceeds the fitting limit.");
                            summaryFontSizes.Add(bodyFontSizes[0]);
                            Check(bodyFontSizes[0] <= 1000, "Summary body text exceeds the preferred 10-point default.");
                            if (bodyFontSizes[0] > baselineFontSize) enlargedSummaries++;
                            Check(rows[0].Descendants<A.RunProperties>().All(properties => properties.FontSize.Value == bodyFontSizes[0] + 50), "Summary headers did not retain their half-point font emphasis.");
                            var contentBounds = table.Ancestors<P.GroupShape>().Single().GroupShapeProperties.GetFirstChild<A.TransformGroup>();
                            var tableBounds = table.Ancestors<P.GraphicFrame>().Single().Transform;
                            long topGap = tableBounds.Offset.Y.Value - contentBounds.ChildOffset.Y.Value;
                            long bottomGap = contentBounds.ChildOffset.Y.Value + contentBounds.ChildExtents.Cy.Value - tableBounds.Offset.Y.Value - tableBounds.Extents.Cy.Value;
                            Check(topGap >= 0 && bottomGap >= 0 && Math.Abs(topGap - bottomGap) <= 1, "A summary table is not vertically centered in its available slide area.");
                            long availableHeight = contentBounds.Extents.Cy.Value;
                            if (current.RowsPerSlide >= current.Rows.Count) {
                                singlePageSummaries++;
                                Check(rows.Count == current.Rows.Count + 1, "A single-page summary was unexpectedly split.");
                                Check(rows.Sum(row => row.Height.Value) < availableHeight, "A single-page summary still stretches to fill the slide.");
                                object measured = typeof(CmfExecutivePptxService).GetMethod("MeasureSelectedTable", BindingFlags.NonPublic | BindingFlags.Static)
                                    .Invoke(null, new object[] { current.Headers, current.Rows, 11092000L, spec, current });
                                long headerHeight = (long)measured.GetType().GetProperty("HeaderHeight").GetValue(measured, null);
                                var naturalHeights = (List<long>)measured.GetType().GetProperty("RowHeights").GetValue(measured, null);
                                Check(rows.Select(row => row.Height.Value).SequenceEqual(new[] { headerHeight }.Concat(naturalHeights).Select(height => (long)(height * spec.TableHeightScale))), "Single-page summary rows differ from their measured content heights.");
                                Check(Math.Abs((long)(table.Ancestors<P.GraphicFrame>().Single().Transform.Extents.Cy.Value * spec.TableHeightScale) - rows.Sum(row => row.Height.Value)) <= rows.Count, "The single-page summary frame does not match its natural row heights.");
                                measured.GetType().GetProperty("HeaderHeight").SetValue(measured, 1L, null);
                                int tightCellFontSize = (int)typeof(CmfExecutivePptxService).GetMethod("GetFittingSummaryTableFontSize", BindingFlags.NonPublic | BindingFlags.Static)
                                    .Invoke(null, new object[] { current.Headers, current.Rows, measured, spec, baselineFontSize });
                                Check(tightCellFontSize == baselineFontSize, "Tight summary cells must keep their original font rather than changing the table layout.");
                            } else {
                                Check(Math.Abs(rows.Sum(row => row.Height.Value) - availableHeight) <= rows.Count + 1, "A multi-page summary no longer fills the available slide height.");
                            }
                        }
                        foreach (var row in rows.Skip(1)) {
                            var cells = row.Elements<A.TableCell>().ToList();
                            exported[current.Title].Add(string.Join("|", cells.Select(cell => cell.InnerText)));
                            if (current.ContentKey == "pending_cmf_review") {
                                Check(cells[0].InnerText == exported[current.Title].Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                    && !cells[0].Descendants<A.HyperlinkOnClick>().Any(), "Pending serial numbers restarted across slides, did not reset per platform or acquired issue links.");
                                var link = cells[1].Descendants<A.HyperlinkOnClick>().SingleOrDefault();
                                Check(link != null && part.HyperlinkRelationships.Any(relationship => relationship.Id == link.Id.Value && relationship.Uri.AbsoluteUri == "https://hsdes.intel.com/appstore/article/#/" + cells[1].InnerText), "Expanded pending tables lost their issue ID hyperlinks.");
                            }
                            for (int column = 0; column < cells.Count; column++) {
                                A.TextAlignmentTypeValues expectedAlignment = summaryTable && column > 0 ? A.TextAlignmentTypeValues.Center : A.TextAlignmentTypeValues.Left;
                                A.TextAnchoringTypeValues expectedAnchor = summaryTable ? A.TextAnchoringTypeValues.Center : A.TextAnchoringTypeValues.Top;
                                Check(cells[column].TableCellProperties.Anchor != null && cells[column].TableCellProperties.Anchor.Value == expectedAnchor, "Summary cells are not vertically centered or another table's vertical alignment changed.");
                                Check(cells[column].Descendants<A.ParagraphProperties>().All(properties => properties.Alignment != null && properties.Alignment.Value == expectedAlignment), "Summary body cells are not horizontally centered or a leftmost/other-table cell changed alignment.");
                            }
                            bool total = cells[0].InnerText == "Total";
                            Check(cells.All(cell => total ? cell.TableCellProperties.GetFirstChild<A.SolidFill>().RgbColorModelHex.Val == "E7A737"
                                : new[] { "E6F1FA", "CDE0F5" }.Contains(cell.TableCellProperties.GetFirstChild<A.SolidFill>().RgbColorModelHex.Val.Value)), "Body or total rows do not use the sample colors.");
                            if (total) Check(row.Descendants<A.RunProperties>().All(properties => properties.Bold != null && properties.Bold.Value), "Total rows must be bold across all fields.");
                        }
                    }
                }
                Check(pendingPages > 1, "Expanded pending fields were not checked across row continuations.");
                Check(singlePageSummaries == 2, "Both single-page summary types must be checked for compact sizing.");
                Check(enlargedSummaries >= 2, "Readable summary text was not enlarged within the unchanged table layout.");
                Check(summaryFontSizes.Count >= 4 && summaryFontSizes.Distinct().Count() == 1, "CMF and Design Summary must share one font size across all platforms and continuation pages.");
                Check(titles.SequenceEqual(sections.Select(section => section.Title)), "Platforms are interleaved or their section order differs from Summary, Design, Issues, Pending.");
                foreach (var section in sections) {
                    Check(exported[section.Title].SequenceEqual(section.Rows.Select((row, index) => string.Join("|", row.Select((value, column) =>
                        section.ContentKey == "pending_cmf_review" && column == 0 ? (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : value)))),
                        "A full-width table lost or duplicated rows or fields.");
                    if (section.ContentKey == "pending_cmf_review") Check(section.Rows.All(row => row[0] == string.Empty), "Pending serial numbering mutated source rows.");
                }
                Check(CmfExecutivePptxService.GetSlideCount(spec) == deck.PresentationPart.Presentation.SlideIdList.ChildElements.Count, "The full-width platform report has an incorrect download count.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Platform grouping or full-width styling produced invalid Open XML.");
            }
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckPortalPptxTableOnlyPages(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-table-only-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        var issues = new CmfExecutiveDataSection {
            ContentKey = "open_cmf_issues", Title = "Issue section title", RowsPerSlide = 50,
            Headers = CmfExecutivePptxService.ReadTemplateContent(template).Lines("headers.portal_issues"),
            Rows = Enumerable.Range(1, 3).Select(index => new[] { "1402000000" + index, "1602000000" + index, "12", "Design", "Freeze", string.Empty, "Title", "Component", "yes", "Status" }).ToList(),
            IssueColors = new Dictionary<string, string> { { "14020000001", "FF0000" }, { "14020000002", "FFC000" }, { "14020000003", "FFFF00" } }
        };
        var pending = new CmfExecutiveDataSection {
            ContentKey = "pending_cmf_review", Title = "Pending section title", RowsPerSlide = 3,
            Headers = new List<string> { "ID", "Status" },
            Rows = Enumerable.Range(1, 5).Select(index => new[] { "1401000000" + index, index == 1 ? string.Join("\n", Enumerable.Repeat("Engineering update", 8)) : "Under review" }).ToList()
        };
        var spec = new CmfExecutiveDeckSpec { SelectedContent = new List<string> { issues.ContentKey, pending.ContentKey }, DataSections = new List<CmfExecutiveDataSection> { issues, pending } };
        try {
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "table-only", template), false)) {
                int titles = 0;
                int tables = 0;
                var pendingCounts = new List<int>();
                foreach (P.SlideId slideId in deck.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>()) {
                    SlidePart part = (SlidePart)deck.PresentationPart.GetPartById(slideId.RelationshipId);
                    var title = part.Slide.Descendants<P.Shape>().SingleOrDefault(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "SelectedSectionTitle");
                    var slideTables = part.Slide.Descendants<A.Table>().ToList();
                    Check(slideTables.Count <= 1, "A slide contains two separate tables.");
                    var labels = part.Slide.Descendants<P.Shape>().Where(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name.Value.StartsWith("IssueLegendLabel_", StringComparison.Ordinal)).ToList();
                    if (title != null) {
                        titles++;
                        Check(slideTables.Count == 0, "A section-title slide also contains a table.");
                        Check(title.Descendants<A.RunProperties>().Any(properties => properties.FontSize != null && properties.FontSize.Value == 3400), "A table section title does not use the increased 34-point font.");
                        if (title.InnerText == issues.Title)
                            Check(labels.Count == 3 && labels.All(shape => shape.ShapeProperties.Transform2D.Offset.X.Value >= 6096000L && shape.ShapeProperties.Transform2D.Offset.Y.Value >= 4500000L), "The issue legend is not at the bottom right of its title page.");
                    }
                    if (slideTables.Count == 0) continue;
                    tables++;
                    Check(labels.Count == 0 && !part.Slide.Descendants<P.Shape>().Any(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseTitle"), "A table-only page still contains a heading or issue legend.");
                    var rows = slideTables[0].Elements<A.TableRow>().ToList();
                    Check(rows[0].Descendants<A.ParagraphProperties>().All(properties => properties.Alignment != null && properties.Alignment.Value == A.TextAlignmentTypeValues.Center), "Table column headings are not centered.");
                    var group = part.Slide.Descendants<P.GroupShape>().Single();
                    var groupTransform = group.GroupShapeProperties.GetFirstChild<A.TransformGroup>();
                    long availableHeight = groupTransform.Extents.Cy.Value;
                    bool pendingTable = rows[0].Elements<A.TableCell>().First().InnerText == "ID";
                    if (pendingTable)
                        Check(Math.Abs(rows.Sum(row => row.Height.Value) - availableHeight) <= rows.Count + 1, "A multi-page table no longer fills the available slide height.");
                    else
                        Check(rows.Sum(row => row.Height.Value) < availableHeight, "A single-page issue table still stretches to fill the slide.");
                    long slideHeight = deck.PresentationPart.Presentation.SlideSize.Cy.Value;
                    long footerTop = part.SlideLayoutPart.SlideMasterPart.SlideMaster.Descendants<A.Transform2D>()
                        .Where(transform => transform.Offset != null && transform.Extents != null && transform.Extents.Cy.Value > 0 && transform.Offset.Y.Value >= slideHeight * 4 / 5)
                        .Select(transform => transform.Offset.Y.Value).DefaultIfEmpty(slideHeight).Min();
                    Check(groupTransform.Offset.Y.Value == slideHeight / 30 && groupTransform.Offset.Y.Value + availableHeight == footerTop - slideHeight / 30, "A removed legacy footer boundary still leaves unused table space.");
                    if (pendingTable) {
                        pendingCounts.Add(rows.Count - 1);
                        foreach (var row in rows.Skip(1)) {
                            var cell = row.Elements<A.TableCell>().First();
                            var link = cell.Descendants<A.HyperlinkOnClick>().Single();
                            Check(part.HyperlinkRelationships.Single(relationship => relationship.Id == link.Id.Value).Uri.AbsoluteUri == "https://hsdes.intel.com/appstore/article/#/" + cell.InnerText, "A pending ID is missing its HSD web link.");
                        }
                    }
                }
                Check(titles == 2 && tables == 3 && CmfExecutivePptxService.GetSlideCount(spec) == 6, "Dedicated titles or minimum table-page counts are incorrect.");
                Check(pendingCounts.SequenceEqual(new[] { 2, 3 }), "Rows were balanced by count rather than their measured heights.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Table-only pages have invalid Open XML.");
            }
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckPortalPptxCompactRows(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-compact-table-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        var section = new CmfExecutiveDataSection {
            ContentKey = "pending_cmf_review", Title = "Compact rows", RowsPerSlide = 20,
            Headers = new List<string> { "ID", "Status" },
            Rows = Enumerable.Range(0, 12).Select(index => new[] { "ISSUE_" + index, "Open" }).ToList()
        };
        var spec = new CmfExecutiveDeckSpec {
            SelectedContent = new List<string> { section.ContentKey }, DataSections = new List<CmfExecutiveDataSection> { section }
        };
        try {
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "compact", template), false)) {
                Check(deck.PresentationPart.Presentation.SlideIdList.ChildElements.Count == 3, "Short rows did not produce exactly one title and one table page.");
                var table = deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<DocumentFormat.OpenXml.Drawing.Table>()).Single();
                var rows = table.Elements<DocumentFormat.OpenXml.Drawing.TableRow>().ToList();
                Check(rows.Count == 13, "Compact table lost a record or header.");
                Check(rows.Skip(1).Max(row => row.Height.Value) - rows.Skip(1).Min(row => row.Height.Value) <= 1, "Equal short rows received inconsistent content heights.");
                var tablePart = deck.PresentationPart.SlideParts.Single(part => part.Slide.Descendants<A.Table>().Any());
                var groupTransform = tablePart.Slide.Descendants<P.GroupShape>().Single().GroupShapeProperties.GetFirstChild<A.TransformGroup>();
                Check(rows.Sum(row => row.Height.Value) < groupTransform.Extents.Cy.Value, "A single-page table still stretches to fill the slide.");
                object measured = typeof(CmfExecutivePptxService).GetMethod("MeasureSelectedTable", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { section.Headers, section.Rows, 11092000L, spec, section });
                long headerHeight = (long)measured.GetType().GetProperty("HeaderHeight").GetValue(measured, null);
                var naturalHeights = (List<long>)measured.GetType().GetProperty("RowHeights").GetValue(measured, null);
                Check(rows.Select(row => row.Height.Value).SequenceEqual(new[] { headerHeight }.Concat(naturalHeights).Select(height => (long)(height * spec.TableHeightScale))), "Single-page rows differ from their measured content heights.");
                Check(Math.Abs((long)(table.Ancestors<P.GraphicFrame>().Single().Transform.Extents.Cy.Value * spec.TableHeightScale) - rows.Sum(row => row.Height.Value)) <= rows.Count, "The single-page table frame does not match its natural row heights.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Compact table report has invalid Open XML.");
            }
            section.Rows = new List<string[]> {
                new[] { "SHORT_BEFORE", "Open" },
                new[] { "LONG", string.Join(" ", Enumerable.Repeat("Detailed engineering status remains visible.", 12)) },
                new[] { "SHORT_AFTER", "Open" }
            };
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "mixed", template), false)) {
                var table = deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<DocumentFormat.OpenXml.Drawing.Table>()).Single();
                var rows = table.Elements<DocumentFormat.OpenXml.Drawing.TableRow>().ToList();
                Check(rows[2].Height.Value > rows[1].Height.Value * 2, "Long status text did not receive enough row height.");
                Check(Math.Abs(rows[1].Height.Value - rows[3].Height.Value) <= 1, "Equal short rows received inconsistent height.");
                Check(table.InnerText.Contains(section.Rows[1][1]), "Compact layout shortened the full status text.");
                Check(rows.Sum(row => row.Height.Value) < table.Ancestors<P.GroupShape>().Single().GroupShapeProperties.GetFirstChild<A.TransformGroup>().Extents.Cy.Value, "A single-page table with wrapped text still fills the slide.");
                Check(CmfExecutivePptxService.GetSlideCount(spec) == 3, "Mixed short/long rows were split despite fitting on one table page after the title.");
            }
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckPortalPptxSparsePages(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-sparse-table-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        string narrative = string.Join(" ", Enumerable.Repeat("Engineering status remains available for review.", 12));
        var spec = new CmfExecutiveDeckSpec {
            SelectedContent = new List<string> { "open_cmf_issues" },
            DataSections = new List<CmfExecutiveDataSection> {
                new CmfExecutiveDataSection {
                    ContentKey = "open_cmf_issues", Title = "NVL-H", RowsPerSlide = 20, MaxColumnsPerSlide = 4, RepeatedColumnCount = 1,
                    Headers = new List<string> { "ID", "METADATA", "Design", "OEM", "Title", "Component", "Status" },
                    Rows = Enumerable.Range(0, 12).Select(index => new[] { "ISSUE_" + index, "Short", "Board", "OEM", "Issue title", "HW", narrative }).ToList()
                }
            }
        };
        try {
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "sparse", template), false)) {
                var tables = deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<A.Table>()).ToList();
                Check(tables.All(table => table.Elements<A.TableRow>().First().Elements<A.TableCell>().Select(cell => cell.InnerText).SequenceEqual(spec.DataSections[0].Headers)), "A wide table split its columns instead of continuing complete rows.");
                Check(tables.Sum(table => table.Elements<A.TableRow>().Count() - 1) == 12, "Full-width pagination lost or duplicated rows.");
                Check(string.Join(" ", tables.Select(table => table.InnerText)).Contains("ISSUE_11"), "Independent table pagination dropped the final issue.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Independently paginated tables have invalid Open XML.");
            }
            spec.DataSections[0].Rows = Enumerable.Range(0, 3).Select(index => new[] { "ISSUE_" + index, "Short", "Board", "OEM", "Title", "HW", "Open" }).ToList();
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "packed", template), false)) {
                Check(deck.PresentationPart.Presentation.SlideIdList.ChildElements.Count == 3, "A short full-width table should need only its cover, title and one data page.");
                var tables = deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<A.Table>()).ToList();
                Check(tables.Count == 1 && tables[0].Elements<A.TableRow>().First().Elements<A.TableCell>().Count() == spec.DataSections[0].Headers.Count, "A short full-width table was split into multiple tables.");
                Check(tables.All(table => table.Elements<A.TableRow>().Count() == 4), "Separate table pages lost rows or repeated headers.");
                Check(CmfExecutivePptxService.GetSlideCount(spec) == 3, "The download count does not reflect the title and full-width data page.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Packed tables have invalid Open XML.");
            }
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckPortalPptxRowBackfill(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-backfill-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        string large = string.Join("\n", Enumerable.Repeat("Engineering update.", 16));
        string small = string.Join("\n", Enumerable.Repeat("Engineering update.", 9));
        var section = new CmfExecutiveDataSection {
            ContentKey = "open_cmf_issues", Title = "NVL-H", RowsPerSlide = 50,
            Headers = new List<string> { "ID", "Status" },
            Rows = new List<string[]> {
                new[] { "LARGE_1", large }, new[] { "LARGE_2", large },
                new[] { "SMALL_1", small }, new[] { "SMALL_2", small }
            }
        };
        var spec = new CmfExecutiveDeckSpec {
            SelectedContent = new List<string> { section.ContentKey }, DataSections = new List<CmfExecutiveDataSection> { section }
        };
        try {
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "backfill", template), false)) {
                Check(CmfExecutivePptxService.GetSlideCount(spec) == 4, "Measured sequential pagination did not minimize table pages after the section title.");
                var tables = deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<A.Table>()).ToList();
                Check(tables.Count == 2 && tables.All(table => table.Elements<A.TableRow>().Count() == 3), "Balanced pages did not retain complete rows and repeated headers.");
                var ids = deck.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().Select(slideId => (SlidePart)deck.PresentationPart.GetPartById(slideId.RelationshipId))
                    .SelectMany(part => part.Slide.Descendants<A.Table>()).SelectMany(table => table.Elements<A.TableRow>().Skip(1).Select(row => row.Elements<A.TableCell>().First().InnerText)).ToList();
                Check(ids.SequenceEqual(section.Rows.Select(row => row[0])), "Balancing reordered, lost, or duplicated an issue.");
                Check(section.Rows.All(source => tables.SelectMany(table => table.Elements<A.TableRow>().Skip(1)).Any(row => row.Elements<A.TableCell>().First().InnerText == source[0] && row.Elements<A.TableCell>().Last().InnerText == source[1])), "Balancing shortened issue text.");
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Backfilled tables have invalid Open XML.");
            }
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckPortalPptxTablePagination(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-portal-table-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        string narrative = new string('x', 180) + " FULL_STATUS_END";
        var spec = new CmfExecutiveDeckSpec {
            SelectedContent = new List<string> { "open_cmf_issues" },
            DataSections = new List<CmfExecutiveDataSection> {
                new CmfExecutiveDataSection {
                    ContentKey = "open_cmf_issues", Title = "NVL-S", RowsPerSlide = 3, MaxColumnsPerSlide = 4, RepeatedColumnCount = 1,
                    Headers = Enumerable.Range(0, 7).Select(index => "COLUMN_" + index).ToList(),
                    Rows = Enumerable.Range(0, 11).Select(index => new[] { "ISSUE_" + index, "DESIGN_" + index, "VALUE", "VALUE", "VALUE", "VALUE", narrative }).ToList()
                },
                new CmfExecutiveDataSection {
                    ContentKey = "open_cmf_issues", Title = "NVL-H", Headers = new List<string> { "Sighting ID" }, Rows = new List<string[]> { new[] { "OTHER_PLATFORM" } }
                }
            }
        };
        try {
            using (PresentationDocument deck = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "tables", template), false)) {
                Check(deck.PresentationPart.Presentation.SlideIdList.ChildElements.Count == 8, "Full-width row pagination lost a table page, platform title or second platform.");
                Check(CmfExecutivePptxService.GetSlideCount(spec) == 8, "Reported slide count does not include titles and full-width row continuation pages.");
                string text = string.Join(" ", deck.PresentationPart.SlideParts.Select(part => part.Slide.InnerText));
                Check(text.Contains(narrative) && text.Contains("ISSUE_10") && text.Contains("OTHER_PLATFORM"), "Portal table text was clipped or omitted.");
                foreach (var table in deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<DocumentFormat.OpenXml.Drawing.Table>()))
                {
                    Check(table.Elements<DocumentFormat.OpenXml.Drawing.TableRow>().First().InnerText.Contains("Sighting ID") || table.Elements<DocumentFormat.OpenXml.Drawing.TableRow>().First().InnerText.Contains("COLUMN_0"), "Continuation table omitted its identifying header.");
                    var widths = table.GetFirstChild<DocumentFormat.OpenXml.Drawing.TableGrid>().Elements<DocumentFormat.OpenXml.Drawing.GridColumn>().ToList();
                    if (table.InnerText.Contains(narrative)) Check(widths.Last().Width.Value > widths.First().Width.Value, "Long status text did not receive additional column width.");
                }
                Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Paginated portal report has invalid Open XML.");
            }
            spec.DataSections.RemoveAt(1);
            spec.DataSections[0].RowsPerSlide = 2;
            spec.DataSections[0].Rows = new List<string[]> {
                new[] { "SHORT_1", "value" }, new[] { "LONG", new string('x', 500) }, new[] { "SHORT_2", "value" }
            };
            Check(CmfExecutivePptxService.GetSlideCount(spec) == 4, "Full-width row continuations should not create extra column-group tail pages.");
        } finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    public static void CheckExecutivePptxTemplateContent(string workspaceRoot)
    {
        string active = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        byte[] activeBytes = File.ReadAllBytes(active);
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-wording-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string templatePath = Path.Combine(directory, "wording.pptx");
        File.Copy(active, templatePath);
        try {
            using (PresentationDocument template = PresentationDocument.Open(templatePath, true)) {
                foreach (CustomXmlPart part in template.PresentationPart.CustomXmlParts.ToList()) template.PresentationPart.DeletePart(part);
                CustomXmlPart wording = template.PresentationPart.AddCustomXmlPart(CustomXmlPartType.CustomXml);
                using (var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("<content xmlns=\"urn:cmf:pulse:ppt-content:v1\"><text key=\"cover.title\">{0} review\nCycle {1:D2}.{2}</text><text key=\"cover.name\">Presenter TBD</text><text key=\"section.kpis\">Metrics from template</text></content>"))) wording.FeedData(stream);
                foreach (SlideMasterPart master in template.PresentationPart.SlideMasterParts) {
                    foreach (A.Text text in master.SlideMaster.Descendants<A.Text>().Where(text => text.Text == "Ask CMF Pulse" || text.Text == "Department or Event Name")) text.Text = "Template footer only";
                    master.SlideMaster.Save();
                }
            }
            var spec = new CmfExecutiveDeckSpec { CoverPlatform = "NVL-H", GeneratedAt = new DateTime(2026, 12, 2), SelectedContent = new List<string> { "kpis" } };
            byte[] snapshot = File.ReadAllBytes(templatePath);
            Check(CmfExecutivePptxService.ReadTemplateContent(null, snapshot)["cover.name"] == "Presenter TBD", "Snapshot lost the template wording.");
            string path = CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "wording", templatePath + ".not-used", snapshot);
            using (PresentationDocument generated = PresentationDocument.Open(path, false)) {
                SlidePart cover = (SlidePart)generated.PresentationPart.GetPartById(generated.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().First().RelationshipId);
                Check(cover.Slide.InnerText.Contains("NVL-H review") && cover.Slide.InnerText.Contains("Cycle 49.3") && cover.Slide.InnerText.Contains("Presenter TBD"), "Generated cover ignored wording embedded in the template.");
                Check(!cover.Slide.InnerText.Contains("CMFs") && !cover.Slide.InnerText.Contains("[Your Name]"), "Hardcoded cover wording leaked into the generated report.");
                Check(generated.PresentationPart.SlideParts.Any(slide => slide.Slide.InnerText.Contains("Metrics from template")), "Content-slide heading ignored template wording.");
                Check(generated.PresentationPart.SlideMasterParts.SelectMany(master => master.SlideMaster.Descendants<A.Text>()).Any(text => text.Text == "Template footer only"), "Generation overwrote template footer content.");
                Check(!new OpenXmlValidator().Validate(generated).Any(), "Template-driven wording produced invalid Open XML.");
            }
            CmfPptxContent content = CmfExecutivePptxService.ReadTemplateContent(templatePath);
            content["kpi.total.label"] = "Template count";
            content["kpi.total.detail"] = "Currently {0}";
            var builder = typeof(CmfGlobalAssistantService).GetMethod("BuildExecutiveDeckSpec", BindingFlags.NonPublic | BindingFlags.Static);
            var built = (CmfExecutiveDeckSpec)builder.Invoke(null, new object[] {
                "Fixture query", "Fixture platform", string.Empty,
                new List<CmfPlatformMetricsSnapshot> { new CmfPlatformMetricsSnapshot { PlatformLabel = "Fixture platform", TotalCount = 23, OpenCount = 12 } },
                new List<CmfComponentMetricsSnapshot>(), new List<string[]>(), null, null, content
            });
            Check(built.Kpis[0].Label == "Template count" && built.Kpis[0].Value == "23" && built.Kpis[0].Subtext == "Currently 12", "Data builder ignored template wording or changed actual metric values.");
            Check(string.IsNullOrEmpty(built.ExecutiveTakeaway), "Missing AI findings were replaced with canned executive commentary.");
            Check(activeBytes.SequenceEqual(File.ReadAllBytes(active)), "Wording test modified the active template.");
        } finally {
            Directory.Delete(directory, true);
        }
    }

    public static void CheckExecutivePptxCover(string workspaceRoot)
    {
        string templatePath = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        byte[] sourceBytes = File.ReadAllBytes(templatePath);
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-cover-test-" + Guid.NewGuid().ToString("N"));
        try {
            var coverBuilder = typeof(CmfGlobalAssistantService).GetMethod("BuildPptxCoverPlatformLabel", BindingFlags.NonPublic | BindingFlags.Static);
            var fileNameBuilder = typeof(CmfGlobalAssistantService).GetMethod("BuildPptxDownloadFileName", BindingFlags.NonPublic | BindingFlags.Static);
            foreach (var selection in new[] {
                new { Platforms = new[] { "NVL-H" }, Cover = "NVL" },
                new { Platforms = new[] { "NVL-H", "NVL-Hx" }, Cover = "NVL" },
                new { Platforms = new[] { "NVL-H", "PTL", "ARL-H" }, Cover = "NVL, PTL, ARL" },
                new { Platforms = new[] { "ARL-S", "NVL-Hx", "ARL-H", "nvl-H", "PTL" }, Cover = "ARL, NVL, PTL" }
            }) {
                string platform = string.Join(" vs ", selection.Platforms);
                string coverPlatform = (string)coverBuilder.Invoke(null, new object[] { selection.Platforms });
                Check(coverPlatform == selection.Cover, "Cover families must be deduplicated in selected-platform order.");
                foreach (var sample in new[] {
                    new { Date = new DateTime(2026, 12, 2), Workweek = "WW49.3" },
                    new { Date = new DateTime(2026, 10, 20), Workweek = "WW43.2" },
                    new { Date = new DateTime(2026, 1, 1), Workweek = "WW01.4" },
                    new { Date = new DateTime(2026, 1, 4), Workweek = "WW01.7" },
                    new { Date = new DateTime(2026, 1, 5), Workweek = "WW02.1" }
                }) {
                    string downloadFileName = (string)fileNameBuilder.Invoke(null, new object[] { selection.Platforms, sample.Date });
                    Check(downloadFileName == selection.Cover.Replace(", ", "_") + "_CMFs_" + sample.Workweek + ".pptx", "Download filename must contain only deduplicated families and the cover workweek.");
                    var spec = new CmfExecutiveDeckSpec {
                        Title = "Legacy report title", Subtitle = "Legacy report subtitle", ScopeSummary = platform,
                        CoverPlatform = coverPlatform, GeneratedAt = sample.Date, SelectedContent = new List<string> { "kpis" }
                    };
                    string path = CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "cover", templatePath);
                    using (PresentationDocument template = PresentationDocument.Open(templatePath, false))
                    using (PresentationDocument deck = PresentationDocument.Open(path, false)) {
                        Check(!new OpenXmlValidator().Validate(deck).Any(), "Platform/workweek cover is not valid Open XML.");
                        SlidePart cover = (SlidePart)deck.PresentationPart.GetPartById(deck.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().First().RelationshipId);
                        P.Shape title = cover.Slide.Descendants<P.Shape>().Single(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseTitle");
                        List<A.Paragraph> lines = title.TextBody.Elements<A.Paragraph>().Where(paragraph => !string.IsNullOrWhiteSpace(paragraph.InnerText)).ToList();
                        Check(lines.Count == 2 && lines[0].InnerText == selection.Cover + " CMFs" && lines[1].InnerText == sample.Workweek, "Cover must show only the selected families and WWweek.workday on separate lines.");
                        Check(spec.ScopeSummary == platform, "Family-only cover labels changed the detailed platform scope.");
                        Check(lines.All(paragraph => paragraph.ParagraphProperties.Alignment.Value == A.TextAlignmentTypeValues.Center), "Both cover title lines must be centered.");
                        Check(lines[0].Descendants<A.RunProperties>().All(properties => properties.FontSize.Value == 7200), "Platform cover heading must use the increased 72-point font.");
                        P.Shape name = cover.Slide.Descendants<P.Shape>().Single(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseSubtitle");
                        Check(name.InnerText == "[Your Name]", "Cover name must remain an editable downloader-name placeholder.");
                        Check(name.TextBody.Descendants<A.RunProperties>().Any(properties => properties.Descendants<A.SchemeColor>().Any(color => color.Val.Value == A.SchemeColorValues.Accent3)), "Downloader-name placeholder lost the template's orange accent.");
                        SlidePart prototype = (SlidePart)template.PresentationPart.GetPartById(template.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().First().RelationshipId);
                        P.Shape originalTitle = prototype.Slide.Descendants<P.Shape>().Single(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseTitle");
                        A.RunProperties originalTitleProperties = originalTitle.TextBody.Elements<A.Paragraph>().First(paragraph => paragraph.Descendants<A.Text>().Any()).Descendants<A.RunProperties>().FirstOrDefault();
                        int weekFontSize = originalTitleProperties == null || originalTitleProperties.FontSize == null ? 5400 : Math.Min(5400, originalTitleProperties.FontSize.Value);
                        Check(lines[1].Descendants<A.RunProperties>().All(properties => properties.FontSize.Value == weekFontSize), "Increasing the platform heading changed the workweek font size.");
                        P.Shape originalName = prototype.Slide.Descendants<P.Shape>().Single(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseSubtitle");
                        Check(name.ShapeProperties.OuterXml == originalName.ShapeProperties.OuterXml, "Downloader-name placeholder moved or changed its template styling.");
                        Check(!cover.Slide.InnerText.Contains("Legacy report"), "Legacy title or subtitle leaked onto the platform cover.");
                    }
                }
            }
            Check(sourceBytes.SequenceEqual(File.ReadAllBytes(templatePath)), "Cover generation changed the reusable template.");
        } finally {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    public static void CheckExecutivePptxTemplate(string workspaceRoot)
    {
        string templatePath = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        byte[] templateBytes = File.ReadAllBytes(templatePath);
        string outputDirectory = Path.Combine(workspaceRoot, "App_Data", "pptx-test-" + Guid.NewGuid().ToString("N"));
        var spec = new CmfExecutiveDeckSpec {
            Title = "CMF template regression report", Subtitle = "Generated verification report", ScopeSummary = "NVL H vs NVL S",
            ExecutiveTakeaway = "Current report content, not source presentation content.",
            Kpis = new List<CmfExecutiveKpiItem>(), ExecutiveBullets = new List<string>(), HighlightBoxes = new List<string>(),
            ChartItems = new List<CmfExecutiveChartSeriesItem>(), ComponentChartItems = new List<CmfExecutiveChartSeriesItem>(),
            ComparisonTableHeaders = new List<string> { "Platform", "Total", "Pending", "CMF OK", "Incomplete", "Duplicates" },
            ComparisonTableRows = new List<string[]>(),
            TopIssuesTableHeaders = new List<string> { "Platform", "ID", "Component", "Request", "Status", "Title" },
            TopIssuesTableRows = new List<string[]>()
        };
        for (int index = 0; index < 5; index++) {
            spec.Kpis.Add(new CmfExecutiveKpiItem { Label = "Metric " + index, Value = (index + 10).ToString(), Subtext = "Selected scope" });
            spec.ExecutiveBullets.Add("Finding " + index + ": a source-backed finding remains editable in the template.");
            spec.ComponentChartItems.Add(new CmfExecutiveChartSeriesItem { Category = "Component " + index, PrimaryValue = 2, SecondaryValue = 10, TertiaryValue = 1 });
        }
        for (int index = 0; index < 6; index++) {
            spec.ChartItems.Add(new CmfExecutiveChartSeriesItem { Category = "Group " + index, PrimaryValue = 3, SecondaryValue = 20, TertiaryValue = 2 });
            spec.TopIssuesTableRows.Add(new[] { "NVL H", "14000000" + index, "Component", "CMF OK", "Open", "Current generated sighting " + index + ": a longer customer issue title that must wrap across lines" });
        }
        for (int index = 0; index < 10; index++) spec.ComparisonTableRows.Add(new[] { "Group " + index, "25", "3", "20", "0", "2" });
        spec.HighlightBoxes.AddRange(new[] { "Platform highlight", "Component signal", "Recommended focus" });
        try {
            string path = CmfExecutivePptxService.GenerateExecutiveDeck(spec, outputDirectory, "template-regression", templatePath);
            using (PresentationDocument template = PresentationDocument.Open(templatePath, false))
            using (PresentationDocument deck = PresentationDocument.Open(path, false)) {
                var validator = new OpenXmlValidator();
                Check(!validator.Validate(template).Any(), "Extracted template is not valid Open XML.");
                Check(!validator.Validate(deck).Any(), "Generated deck is not valid Open XML.");
                var templateIds = template.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().ToList();
                var ids = deck.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().ToList();
                Check(templateIds.Count == 2 && ids.Count == CmfExecutivePptxService.SlideCount && ids.Count == 5, "Expected one branded cover and four report content slides.");
                Check(deck.PresentationPart.Presentation.SlideSize.OuterXml == template.PresentationPart.Presentation.SlideSize.OuterXml, "Template slide dimensions changed.");
                Check(deck.PresentationPart.SlideMasterParts.Count() == template.PresentationPart.SlideMasterParts.Count(), "Generated report duplicated or replaced the template master.");
                int tableCount = 0;
                for (int index = 0; index < ids.Count; index++) {
                    SlidePart slide = (SlidePart)deck.PresentationPart.GetPartById(ids[index].RelationshipId);
                    SlidePart prototype = (SlidePart)template.PresentationPart.GetPartById(templateIds[index == 0 ? 0 : 1].RelationshipId);
                    P.SlideLayout expectedLayout = (P.SlideLayout)prototype.SlideLayoutPart.SlideLayout.CloneNode(true);
                    Check(slide.SlideLayoutPart.SlideLayout.OuterXml == expectedLayout.OuterXml, "Original cover/content layout or footer text changed.");
                    Check(slide.SlideLayoutPart.SlideMasterPart.SlideMaster.OuterXml == prototype.SlideLayoutPart.SlideMasterPart.SlideMaster.OuterXml, "Generation changed the source master or its literal footer content.");
                    Check(slide.NotesSlidePart == null && !slide.ImageParts.Any(), "Source report notes or screenshot images leaked into the generated deck.");
                    string text = string.Join(" ", slide.Slide.Descendants<A.Text>().Select(item => item.Text).ToArray());
                    Check(!text.Contains("{{") && !text.Contains("WW45") && !text.Contains("Vaibhav") && !text.Contains("NVL-S CMF Summary"), "Source content or template tokens leaked into report.");
                    var shapeIds = slide.Slide.Descendants<P.NonVisualDrawingProperties>().Select(item => item.Id.Value).ToList();
                    Check(shapeIds.Count == shapeIds.Distinct().Count(), "Duplicate shape IDs can require PowerPoint repair.");
                    if (index == 0) {
                        Check(text.Contains(spec.Title) && text.Contains(spec.Subtitle), "Cover does not use requested report title and subtitle.");
                        Check(!slide.Slide.Descendants<P.GroupShape>().Any(), "Report content was overlaid on the branded cover.");
                        P.Shape subtitle = slide.Slide.Descendants<P.Shape>().Single(item => item.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseSubtitle");
                        Check(subtitle.TextBody.Descendants<A.RunProperties>().Any(item => item.Descendants<A.SchemeColor>().Any(color => color.Val.Value == A.SchemeColorValues.Accent3)), "Cover subtitle lost the source template's accent color.");
                    } else {
                        P.GroupShape group = slide.Slide.Descendants<P.GroupShape>().Single();
                        A.TransformGroup transform = group.GroupShapeProperties.GetFirstChild<A.TransformGroup>();
                        Check(transform.Offset.Y.Value + transform.Extents.Cy.Value <= 6060000L, "Report content overlaps the template footer.");
                        P.Shape footer = slide.Slide.Descendants<P.Shape>().Concat(slide.SlideLayoutPart.SlideLayout.Descendants<P.Shape>())
                            .Concat(slide.SlideLayoutPart.SlideMasterPart.SlideMaster.Descendants<P.Shape>()).Single(shape => shape.TextBody != null && shape.TextBody.InnerText == "Department or Event Name");
                        Check(footer.InnerText == "Department or Event Name", "Content slide footer must use the editable department/event placeholder instead of portal branding or scope.");
                        List<P.Shape> inheritedFooters = prototype.SlideLayoutPart.SlideMasterPart.SlideMaster.Descendants<P.Shape>()
                            .Concat(prototype.SlideLayoutPart.SlideLayout.Descendants<P.Shape>()).Where(shape => shape.TextBody != null &&
                                (shape.TextBody.InnerText.Trim() == "Ask CMF Pulse" || shape.TextBody.InnerText.Trim() == "Department or Event Name")).ToList();
                        P.Shape originalFooter = inheritedFooters.FirstOrDefault()
                            ?? prototype.Slide.Descendants<P.Shape>().Single(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseFooter");
                        Check(footer.ShapeProperties.OuterXml == originalFooter.ShapeProperties.OuterXml, "Department/event placeholder changed the footer position or shape styling.");
                        Check(!slide.SlideLayoutPart.SlideMasterPart.SlideMaster.Descendants<A.Text>().Any(item => item.Text == "Ask CMF Pulse"), "Legacy portal branding remains in the master footer.");
                        Check(!slide.Slide.Descendants<P.Shape>().Any(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseFooter"), "A duplicate slide footer was added above the inherited footer.");
                        if (inheritedFooters.Count > 0) Check(footer.ShapeProperties.Transform2D.Offset.Y.Value > deck.PresentationPart.Presentation.SlideSize.Cy.Value * 9 / 10, "Department/event placeholder must stay in the bottom footer band.");
                        foreach (P.Shape shape in group.Descendants<P.Shape>()) {
                            A.Transform2D bounds = shape.ShapeProperties.Transform2D;
                            Check(bounds.Offset.X.Value >= 0 && bounds.Offset.X.Value + bounds.Extents.Cx.Value <= 12192000L, "Report shape extends beyond slide width.");
                            Check(bounds.Offset.Y.Value + bounds.Extents.Cy.Value <= 6370000L, "Report shape extends into footer area.");
                        }
                        foreach (P.GraphicFrame frame in group.Descendants<P.GraphicFrame>()) {
                            A.Table table = frame.Descendants<A.Table>().Single();
                            Check(table.TableGrid.Elements<A.GridColumn>().Sum(column => column.Width.Value) == frame.Transform.Extents.Cx.Value, "Table columns exceed their frame width.");
                            Check(table.Elements<A.TableRow>().Sum(row => row.Height.Value) <= frame.Transform.Extents.Cy.Value * 4400000L / 5150000L, "Table rows exceed their rendered frame height.");
                            if (frame.NonVisualGraphicFrameProperties.NonVisualDrawingProperties.Name == "TopSightingsTable")
                                Check(frame.Transform.Offset.Y.Value <= 3400000L && frame.Transform.Extents.Cy.Value >= 2850000L, "Sightings table lacks space for wrapped customer issue titles.");
                        }
                    }
                    tableCount += slide.Slide.Descendants<A.Table>().Count();
                }
                Check(tableCount == 2, "Editable comparison and sighting tables were lost.");
                string allText = string.Join(" ", deck.PresentationPart.SlideParts.SelectMany(part => part.Slide.Descendants<A.Text>()).Select(item => item.Text).ToArray());
                foreach (string marker in new[] { "METRIC 4", "Finding 4", "Recommended focus", "Group 9", "Current generated sighting 5" })
                    Check(allText.Contains(marker), "Generated report section was dropped: " + marker);
            }
            Check(templateBytes.SequenceEqual(File.ReadAllBytes(templatePath)), "Generation modified the reusable template.");
            bool missingRejected = false;
            try { CmfExecutivePptxService.GenerateExecutiveDeck(spec, outputDirectory, "missing-template", Path.Combine(outputDirectory, "missing.pptx")); }
            catch (FileNotFoundException) { missingRejected = true; }
            Check(missingRejected, "Missing branded template silently fell back to the old layout.");
        } finally {
            if (Directory.Exists(outputDirectory)) Directory.Delete(outputDirectory, true);
        }
    }

    public static void CheckExecutivePptxTemplateSwap(string workspaceRoot)
    {
        string activeTemplate = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        byte[] activeBytes = File.ReadAllBytes(activeTemplate);
        string root = Path.Combine(workspaceRoot, "App_Data", "pptx-swap-test-" + Guid.NewGuid().ToString("N"));
        string directory = Path.Combine(root, "templates");
        string output = Path.Combine(root, "reports");
        Directory.CreateDirectory(directory);
        string replacement = Path.Combine(directory, "different-brand-and-filename.pptx");
        try {
            File.Copy(activeTemplate, replacement);
            using (PresentationDocument template = PresentationDocument.Open(replacement, true)) {
                PresentationPart part = template.PresentationPart;
                part.Presentation.SlideSize.Cx = 9144000;
                part.Presentation.SlideSize.Cy = 6858000;
                part.Presentation.SlideSize.Type = P.SlideSizeValues.Screen4x3;
                var ids = part.Presentation.SlideIdList.Elements<P.SlideId>().ToList();
                SlidePart cover = (SlidePart)part.GetPartById(ids[0].RelationshipId);
                SlidePart content = (SlidePart)part.GetPartById(ids[1].RelationshipId);
                foreach (SlidePart slide in new[] { cover, content }) {
                    bool isCover = slide == cover;
                    foreach (P.Shape shape in slide.Slide.Descendants<P.Shape>().ToList()) {
                        string originalName = shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name;
                        shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name = "Unrelated template shape " + shape.NonVisualShapeProperties.NonVisualDrawingProperties.Id;
                        foreach (A.Text text in shape.Descendants<A.Text>()) text.Text = "REPLACEMENT SAMPLE CONTENT";
                        P.ApplicationNonVisualDrawingProperties properties = shape.NonVisualShapeProperties.ApplicationNonVisualDrawingProperties;
                        properties.RemoveAllChildren<P.PlaceholderShape>();
                        if (originalName == "CmfPulseTitle") {
                            properties.Append(new P.PlaceholderShape { Type = P.PlaceholderValues.Title });
                            shape.ShapeProperties.Transform2D = new A.Transform2D(new A.Offset { X = 450000, Y = isCover ? 2000000 : 350000 }, new A.Extents { Cx = 8244000, Cy = 800000 });
                        } else if (isCover) {
                            properties.Append(new P.PlaceholderShape { Type = P.PlaceholderValues.SubTitle, Index = 1U });
                            shape.ShapeProperties.Transform2D = new A.Transform2D(new A.Offset { X = 450000, Y = 4000000 }, new A.Extents { Cx = 8244000, Cy = 1100000 });
                        } else shape.Remove();
                    }
                    if (!isCover) {
                        P.Shape body = (P.Shape)slide.Slide.Descendants<P.Shape>().First().CloneNode(true);
                        body.NonVisualShapeProperties.NonVisualDrawingProperties.Id = 99U;
                        body.NonVisualShapeProperties.NonVisualDrawingProperties.Name = "Standard content placeholder";
                        body.NonVisualShapeProperties.ApplicationNonVisualDrawingProperties.RemoveAllChildren<P.PlaceholderShape>();
                        body.NonVisualShapeProperties.ApplicationNonVisualDrawingProperties.Append(new P.PlaceholderShape { Type = P.PlaceholderValues.Body, Index = 2U });
                        body.ShapeProperties.Transform2D = new A.Transform2D(new A.Offset { X = 450000, Y = 1500000 }, new A.Extents { Cx = 8244000, Cy = 4200000 });
                        slide.Slide.CommonSlideData.ShapeTree.Append(body);
                        ImagePart image = slide.AddImagePart(ImagePartType.Png);
                        using (var stream = new MemoryStream(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII="))) image.FeedData(stream);
                        slide.Slide.CommonSlideData.ShapeTree.Append(new P.Picture(
                            new P.NonVisualPictureProperties(new P.NonVisualDrawingProperties { Id = 100U, Name = "Replacement brand logo" }, new P.NonVisualPictureDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()),
                            new P.BlipFill(new A.Blip { Embed = slide.GetIdOfPart(image) }, new A.Stretch(new A.FillRectangle())),
                            new P.ShapeProperties(new A.Transform2D(new A.Offset { X = 8200000, Y = 6000000 }, new A.Extents { Cx = 250000, Cy = 250000 }), new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })));
                    }
                    slide.Slide.Save();
                }
                SlidePart extra = part.AddNewPart<SlidePart>();
                extra.Slide = (P.Slide)cover.Slide.CloneNode(true);
                foreach (A.Text text in extra.Slide.Descendants<A.Text>()) text.Text = "UNUSED EXTRA SOURCE SLIDE";
                extra.AddPart(cover.SlideLayoutPart);
                extra.Slide.Save();
                part.Presentation.SlideIdList.Append(new P.SlideId { Id = 258U, RelationshipId = part.GetIdOfPart(extra) });
                part.Presentation.Save();
            }
            using (PresentationDocument template = PresentationDocument.Open(replacement, false))
                Check(!new OpenXmlValidator().Validate(template).Any(), "Replacement fixture is not valid Open XML.");
            File.WriteAllBytes(Path.Combine(directory, "~$office-lock.pptx"), new byte[0]);
            Check(CmfExecutivePptxService.ResolveTemplatePath(directory) == replacement, "Replacement filename or Office lock file broke discovery.");
            string duplicate = Path.Combine(directory, "ambiguous.pptx");
            File.Copy(replacement, duplicate);
            bool ambiguousRejected = false;
            try { CmfExecutivePptxService.ResolveTemplatePath(directory); } catch (InvalidDataException) { ambiguousRejected = true; }
            File.Delete(duplicate);
            Check(ambiguousRejected, "Multiple active templates were selected nondeterministically.");
            bool emptyRejected = false;
            try { CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(root, "empty")); } catch (FileNotFoundException) { emptyRejected = true; }
            Check(emptyRejected, "Missing dedicated template folder was silently ignored.");
            byte[] replacementBytes = File.ReadAllBytes(replacement);
            var spec = new CmfExecutiveDeckSpec { Title = "First replacement report", Subtitle = "Current report subtitle", ScopeSummary = "Replacement scope" };
            string first = CmfExecutivePptxService.GenerateExecutiveDeck(spec, output, "swap", CmfExecutivePptxService.ResolveTemplatePath(directory));
            using (PresentationDocument deck = PresentationDocument.Open(first, false)) {
                Check(!new OpenXmlValidator().Validate(deck).Any(), "Replacement deck has broken package relationships or invalid XML.");
                Check(deck.PresentationPart.Presentation.SlideSize.Cx == 9144000, "Replacement aspect ratio was ignored.");
                var ids = deck.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().ToList();
                Check(ids.Count == 5 && deck.PresentationPart.SlideParts.Count() == 5, "Extra source slides leaked into the generated deck.");
                for (int index = 0; index < ids.Count; index++) {
                    SlidePart slide = (SlidePart)deck.PresentationPart.GetPartById(ids[index].RelationshipId);
                    string text = string.Join(" ", slide.Slide.Descendants<A.Text>().Select(item => item.Text).ToArray());
                    Check(!text.Contains("REPLACEMENT SAMPLE") && !text.Contains("UNUSED EXTRA") && !text.Contains("{{"), "Source content leaked from replacement template.");
                    if (index == 0) Check(text.Contains(spec.Title) && text.Contains(spec.Subtitle), "Standard cover placeholders were not populated.");
                    else {
                        P.GroupShape group = slide.Slide.Elements<P.CommonSlideData>().Single().ShapeTree.Elements<P.GroupShape>().Single();
                        A.TransformGroup transform = group.GroupShapeProperties.GetFirstChild<A.TransformGroup>();
                        Check(transform.Offset.X == 450000 && transform.Offset.Y == 1500000 && transform.Extents.Cx == 8244000 && transform.Extents.Cy == 4200000, "Report ignored replacement body placeholder bounds.");
                        foreach (P.GraphicFrame frame in group.Descendants<P.GraphicFrame>()) {
                            long expectedWidth = frame.Transform.Extents.Cx.Value * transform.Extents.Cx.Value / transform.ChildExtents.Cx.Value;
                            var columns = frame.Descendants<A.GridColumn>().ToList();
                            long actualWidth = columns.Sum(column => column.Width.Value);
                            Check(actualWidth <= expectedWidth && actualWidth >= expectedWidth - columns.Count, "Replacement table columns do not fit their rendered width.");
                        }
                        Check(slide.ImageParts.Count() == 1 && slide.Slide.Descendants<P.Picture>().Count() == 1, "Replacement artwork was lost on a cloned content slide.");
                        Check(!slide.Slide.Descendants<P.Shape>().Any(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseFooter"), "Replacement template received an unnecessary slide footer.");
                    }
                }
            }
            Check(replacementBytes.SequenceEqual(File.ReadAllBytes(replacement)), "Generation rewrote the replacement template.");
            using (PresentationDocument template = PresentationDocument.Open(replacement, true)) {
                SlidePart cover = (SlidePart)template.PresentationPart.GetPartById(template.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().First().RelationshipId);
                cover.Slide.CommonSlideData.Background = new P.Background(new P.BackgroundProperties(new A.SolidFill(new A.RgbColorModelHex { Val = "176A61" }), new A.EffectList()));
                cover.Slide.Save();
            }
            spec.Title = "Second replacement report";
            string second = CmfExecutivePptxService.GenerateExecutiveDeck(spec, output, "swap", CmfExecutivePptxService.ResolveTemplatePath(directory));
            using (PresentationDocument deck = PresentationDocument.Open(second, false)) {
                SlidePart cover = (SlidePart)deck.PresentationPart.GetPartById(deck.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().First().RelationshipId);
                Check(cover.Slide.InnerText.Contains(spec.Title) && !cover.Slide.InnerText.Contains("First replacement report"), "A previous report title was reused after swap.");
                Check(cover.Slide.CommonSlideData.Background.Descendants<A.RgbColorModelHex>().Single().Val == "176A61", "Replacement file changes required an application restart.");
            }
            Check(activeBytes.SequenceEqual(File.ReadAllBytes(activeTemplate)), "Swap regression changed the deployed template.");
        } finally {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    public static void CheckExecutivePptxContentSelection(string workspaceRoot)
    {
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-content-test-" + Guid.NewGuid().ToString("N"));
        string template = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        var keys = new[] { "kpis", "highlights", "platform_comparison", "component_breakdown", "top_sightings", "design_freeze", "oem_readiness", "turnaround_time", "owner_backlog", "pending_triage" };
        try {
            foreach (string key in keys) {
                var spec = new CmfExecutiveDeckSpec {
                    Title = "Selected content test", ScopeSummary = "Fixture scope", SelectedContent = new List<string> { key },
                    Kpis = new List<CmfExecutiveKpiItem> { new CmfExecutiveKpiItem { Label = "KPI_ONLY", Value = "7" } },
                    ExecutiveTakeaway = "HIGHLIGHTS_ONLY", ExecutiveBullets = new List<string> { "HIGHLIGHTS_ONLY" },
                    ChartTitle = "PLATFORM_ONLY", ChartItems = new List<CmfExecutiveChartSeriesItem>(),
                    ComponentChartItems = new List<CmfExecutiveChartSeriesItem> { new CmfExecutiveChartSeriesItem { Category = "COMPONENT_ONLY", PrimaryValue = 2 } },
                    TopIssuesTableHeaders = new List<string> { "Issue" }, TopIssuesTableRows = new List<string[]> { new[] { "SIGHTING_ONLY" } },
                    DataSections = keys.Skip(5).Select(item => new CmfExecutiveDataSection { ContentKey = item, Title = item, Headers = new List<string> { "Value" }, Rows = new List<string[]> { new[] { "DATA_" + item } } }).ToList()
                };
                string path = CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "selected", template);
                using (PresentationDocument deck = PresentationDocument.Open(path, false)) {
                    Check(deck.PresentationPart.Presentation.SlideIdList.ChildElements.Count == (keys.Take(5).Contains(key) ? 2 : 3), "Selected section did not produce the expected cover, optional table title, and content.");
                    Check(!new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2013).Validate(deck).Any(), "Selected-content report has invalid Open XML.");
                    string text = string.Join(" ", deck.PresentationPart.SlideParts.Select(part => part.Slide.InnerText));
                    string[] markers = { "KPI_ONLY", "HIGHLIGHTS_ONLY", "PLATFORM_ONLY", "COMPONENT_ONLY", "SIGHTING_ONLY" };
                    for (int index = 0; index < markers.Length; index++) Check(text.Contains(markers[index]) == (keys[index] == key), "Unchecked content leaked into the exported report: " + markers[index]);
                    foreach (string dataKey in keys.Skip(5)) Check(text.Contains("DATA_" + dataKey) == (dataKey == key), "Data section selection was not respected: " + dataKey);
                }
                spec.SelectedContent = keys.ToList();
                using (PresentationDocument all = PresentationDocument.Open(CmfExecutivePptxService.GenerateExecutiveDeck(spec, directory, "all", template), false))
                    Check(all.PresentationPart.Presentation.SlideIdList.ChildElements.Count == keys.Length + keys.Skip(5).Count() + 1, "Combined checkbox choices did not produce every selected section and table title.");
            }
            foreach (List<string> invalid in new[] { new List<string>(), new List<string> { "unknown" } }) {
                bool rejected = false;
                try { CmfExecutivePptxService.NormalizeContentSelection(invalid); } catch (ArgumentException) { rejected = true; }
                Check(rejected, "Invalid or empty content selection was accepted.");
            }
        } finally {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    public static void CheckPulseContentSectionMapping()
    {
        Check(CmfGlobalAssistantService.BuildPowerPointIngredientPredicate("component_group", null) == "1=1", "All ingredients must leave every original source row unrestricted.");
        string ingredientPredicate = CmfGlobalAssistantService.BuildPowerPointIngredientPredicate("d.component_group", new List<string> { " HW ", "hw", "Vendor's component", "Unassigned" });
        Check(ingredientPredicate.Contains("d.component_group") && ingredientPredicate.Contains("N'hw',N'vendor''s component',N'unassigned'")
            && ingredientPredicate.Contains("NULLIF(LTRIM(RTRIM("), "Ingredient filtering lost normalization, exact names, SQL quoting or unassigned rows.");
        bool emptyIngredientsRejected = false;
        try { CmfGlobalAssistantService.BuildPowerPointIngredientPredicate("component_group", new List<string>()); }
        catch (ArgumentException) { emptyIngredientsRejected = true; }
        Check(emptyIngredientsRejected, "An empty ingredient selection silently exported all records.");
        var platforms = new List<CmfPlatformMetricsSnapshot> { new CmfPlatformMetricsSnapshot { PlatformLabel = "Fixture platform", DispTptDays = 3, ResolveTptDays = 17, CritTptDays = 29 } };
        var context = new CmfPortalMultiTabContext();
        context.TopDesigns.Add(new CmfPortalDimensionItem { Name = "Fixture design", ExtraInfo = "WW09 2027", OpenCount = 4 });
        context.TopCustomersOem.Add(new CmfPortalDimensionItem { Name = "Fixture OEM", OpenCount = 5 });
        context.TopOwners.Add(new CmfPortalDimensionItem { Name = "Fixture owner", PendingAskCount = 6 });
        var pending = new List<CmfPendingIssueRecord> { new CmfPendingIssueRecord { SightingId = "123456789", Title = "Fixture pending", DateCmfAsk = "2026-12-01", Owner = "Fixture owner" } };
        var selected = new List<string> { "design_freeze", "oem_readiness", "turnaround_time", "owner_backlog", "pending_triage" };
        var method = typeof(CmfGlobalAssistantService).GetMethod("BuildSelectedContentSections", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var sections = (List<CmfExecutiveDataSection>)method.Invoke(null, new object[] { selected, platforms, context, pending, new CmfPptxContent() });
        Check(sections.Count == 5, "Selected preset contents were not all mapped.");
        Check(sections.Single(item => item.ContentKey == "design_freeze").Rows[0][1] == "WW09 2027", "Freeze value was inferred or changed.");
        Check(sections.Single(item => item.ContentKey == "oem_readiness").Rows[0][2] == "5", "OEM open risk value changed.");
        Check(sections.Single(item => item.ContentKey == "owner_backlog").Rows[0][3] == "6", "Owner pending backlog value changed.");
        Check(sections.Single(item => item.ContentKey == "turnaround_time").Rows[0].SequenceEqual(new[] { "Fixture platform", "3", "17", "29" }), "TPT values or definitions were mixed.");
        Check(sections.Single(item => item.ContentKey == "pending_triage").Rows[0][1] == "123456789", "Pending triage lost the actual sighting identity.");
        var empty = (List<CmfExecutiveDataSection>)method.Invoke(null, new object[] { new List<string> { "design_freeze" }, platforms, new CmfPortalMultiTabContext(), pending, new CmfPptxContent() });
        Check(empty.Count == 1 && empty[0].Rows.Count == 0, "Empty selected content fell back to a different section.");
        var rejected = CmfGlobalAssistantService.ProcessQuery("Create a PPT", "", "Dashboard", null, null, null, new List<string>());
        Check(!rejected.Success && rejected.Message.Contains("Select at least one"), "Empty selections were not rejected before database/model work.");
    }

    public static void CheckPulseUnsupportedPptRequests()
    {
        const string expectedWarning = "Unsupported request. Enter platform names, select tables using the checkboxes, and generate a PowerPoint report.";
        string[] names = { "NVL-H", "NVL-Hx", "PTL", "NovaLake", "PantherLake" };
        foreach (string prompt in new[] { "NVL-H", "NVL-H vs NVL-Hx", "Generate PPT for PTL", "Compare NovaLake vs PantherLake", "Create a PowerPoint presentation for this request: NVL-H", "Generate a CMF report for the current platform using the selected content sections.", "Make slides for the checked tables on the active platform", "all platforms", "Create a PPT for them" })
            Check(CmfGlobalAssistantService.GetPortalPptRequestError(prompt, names) == string.Empty, "Supported PPT platform request was rejected: " + prompt);
        foreach (string prompt in new[] {
            "make ppt of current platform, for every table whenever any of the row contains graphics or related word as a value in a row, remove all other rows which doesn't have graphics or the related word",
            "NVL-H graphics only", "Keep only audio rows", "Export fields Title and Status", "Recalculate totals for NVL-H", "Sort by owner", "Group by customer", "Use red fonts", "Change the layout", "Add a chart", "Include recommendations", "Update the existing deck", "Generate a report for yesterday" })
        {
            string error = CmfGlobalAssistantService.GetPortalPptRequestError(prompt, names);
            Check(error == expectedWarning, "Unsupported PPT instructions did not return the supported-capabilities warning: " + prompt);
            bool providerCalled = false;
            var result = CmfGlobalAssistantService.ProcessQuery(prompt, "", "Dashboard", null, null, null, new List<string> { "component_summary" },
                (tables, keys, content) => { providerCalled = true; throw new InvalidOperationException("Unsupported requests must not load export data."); });
            Check(!result.Success && result.UnsupportedRequest && result.Message == expectedWarning && !result.HasPptx && !providerCalled, "Unsupported PPT request reached report generation or returned different guidance.");
        }
        foreach (string prompt in new[] { "NVL-H 5 slides", "NVL-H pending only", "NVL-H for Dell", "Write a poem", "NVL-UNKNOWN" })
            Check(CmfGlobalAssistantService.GetPortalPptRequestError(prompt, names) == expectedWarning, "Unrecognized instructions did not return the supported-capabilities warning: " + prompt);
        Check(CmfGlobalAssistantService.GetPortalPptRequestError(new string('x', 2001), names) == expectedWarning, "Long PPT instructions did not return the supported-capabilities warning.");
    }

    public static void CheckExecutivePptxTemplateUpload(string workspaceRoot)
    {
        string active = CmfExecutivePptxService.ResolveTemplatePath(Path.Combine(workspaceRoot, "App_Data", "ask-cmf-pulse", "ppt-template"));
        string directory = Path.Combine(workspaceRoot, "App_Data", "pptx-upload-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            string blankTemplate = Path.Combine(directory, "blank-template.pptx");
            File.Copy(active, blankTemplate);
            P.Shape contentPrototype;
            using (PresentationDocument document = PresentationDocument.Open(blankTemplate, true)) {
                contentPrototype = (P.Shape)document.PresentationPart.SlideParts.SelectMany(slide => slide.Slide.Descendants<P.Shape>()).First().CloneNode(true);
                foreach (SlidePart slide in document.PresentationPart.SlideParts) {
                    foreach (var element in slide.Slide.CommonSlideData.ShapeTree.ChildElements.Where(element =>
                        !(element is P.NonVisualGroupShapeProperties) && !(element is P.GroupShapeProperties)).ToList()) element.Remove();
                    slide.Slide.Save();
                }
            }
            string installedDirectory = Path.Combine(directory, "installed");
            CmfPulseTemplateUploadResult installed = CmfExecutivePptxService.InstallTemplateFromPath(blankTemplate, installedDirectory);
            Check(installed.Success, "Valid two-slide template was not installed: " + string.Join(" ", installed.Errors.ToArray()));
            string installedPath = CmfExecutivePptxService.ResolveTemplatePath(installedDirectory);
            string originalName = CmfExecutivePptxService.ReadTemplateContent(installedPath)["cover.name"];
            string plainTemplate = Path.Combine(directory, "plain-template.pptx");
            File.Copy(blankTemplate, plainTemplate);
            using (PresentationDocument plain = PresentationDocument.Open(plainTemplate, true))
                foreach (CustomXmlPart part in plain.PresentationPart.CustomXmlParts.ToList()) plain.PresentationPart.DeletePart(part);
            byte[] plainBytes = File.ReadAllBytes(plainTemplate);
            CmfPulseTemplateUploadResult inherited = CmfExecutivePptxService.InstallTemplateFromPath(plainTemplate, installedDirectory);
            Check(inherited.Success, "A blank PowerPoint template without metadata could not inherit active-template wording: " + string.Join(" ", inherited.Errors.ToArray()));
            Check(!string.IsNullOrWhiteSpace(originalName) && CmfExecutivePptxService.ReadTemplateContent(installedPath)["cover.name"] == originalName, "Plain-template upload lost active-template wording.");
            Check(plainBytes.SequenceEqual(File.ReadAllBytes(plainTemplate)), "Upload added metadata to the user's source file rather than the staged installed template.");
            byte[] installedBytes = File.ReadAllBytes(installedPath);
            foreach (string fieldName in new[] { "cover-title", "subtitle", "content-title", "empty-title", "body-placeholder", "text-box", "blank", "blank-footer", "blank-footer-branding", "blank-cover-footer", "blank-layout-footer", "blank-master-footer", "extra-slide", "one-slide", "missing-layout", "no-content-space" }) {
                string path = Path.Combine(directory, fieldName + ".pptx");
                bool isolatedContent = new[] { "cover-title", "subtitle", "content-title", "empty-title", "body-placeholder", "text-box" }.Contains(fieldName);
                File.Copy(isolatedContent ? blankTemplate : active, path);
                string footerText = fieldName == "blank-footer-branding" ? "Ask CMF Pulse" : "Validation Engineering | Internal";
                using (PresentationDocument document = PresentationDocument.Open(path, true)) {
                    PresentationPart presentation = document.PresentationPart;
                    var ids = presentation.Presentation.SlideIdList.Elements<P.SlideId>().ToList();
                    SlidePart cover = (SlidePart)presentation.GetPartById(ids[0].RelationshipId);
                    SlidePart content = (SlidePart)presentation.GetPartById(ids[1].RelationshipId);
                    if (isolatedContent) {
                        P.Shape sample = (P.Shape)contentPrototype.CloneNode(true);
                        sample.NonVisualShapeProperties.NonVisualDrawingProperties.Name = "Unexpected report content";
                        P.ApplicationNonVisualDrawingProperties properties = sample.NonVisualShapeProperties.ApplicationNonVisualDrawingProperties;
                        properties.RemoveAllChildren<P.PlaceholderShape>();
                        if (fieldName != "text-box") properties.Append(new P.PlaceholderShape { Type = fieldName == "subtitle" ? P.PlaceholderValues.SubTitle : fieldName == "body-placeholder" ? P.PlaceholderValues.Body : P.PlaceholderValues.Title });
                        foreach (A.Text text in sample.Descendants<A.Text>()) text.Text = fieldName == "empty-title" || fieldName == "body-placeholder" ? string.Empty : "Sample report content is not allowed";
                        (fieldName == "content-title" || fieldName == "body-placeholder" ? content : cover).Slide.CommonSlideData.ShapeTree.Append(sample);
                    } else if (fieldName.StartsWith("blank", StringComparison.Ordinal)) {
                        P.Shape optionalFooter = (P.Shape)cover.Slide.Descendants<P.Shape>().First().CloneNode(true);
                        optionalFooter.NonVisualShapeProperties.NonVisualDrawingProperties.Id = 300U;
                        optionalFooter.NonVisualShapeProperties.NonVisualDrawingProperties.Name = "Optional department footer";
                        optionalFooter.NonVisualShapeProperties.ApplicationNonVisualDrawingProperties.RemoveAllChildren<P.PlaceholderShape>();
                        optionalFooter.ShapeProperties.Transform2D = new A.Transform2D(new A.Offset { X = 450000, Y = presentation.Presentation.SlideSize.Cy.Value * 93L / 100 },
                            new A.Extents { Cx = presentation.Presentation.SlideSize.Cx.Value / 3, Cy = presentation.Presentation.SlideSize.Cy.Value / 30 });
                        optionalFooter.TextBody = new P.TextBody(new A.BodyProperties(), new A.ListStyle(), new A.Paragraph(new A.Run(
                            new A.RunProperties(new A.SolidFill(new A.RgbColorModelHex { Val = "FFFFFF" })) { FontSize = 1000 }, new A.Text(footerText))));
                        foreach (SlidePart slide in new[] { cover, content }) {
                            slide.Slide.CommonSlideData.ShapeTree.RemoveAllChildren<P.Shape>();
                            slide.Slide.CommonSlideData.ShapeTree.RemoveAllChildren<P.GraphicFrame>();
                            slide.Slide.CommonSlideData.ShapeTree.RemoveAllChildren<P.Picture>();
                        }
                        foreach (SlideMasterPart master in presentation.SlideMasterParts) {
                            foreach (P.Shape shape in master.SlideMaster.Descendants<P.Shape>().Where(shape => shape.TextBody != null).ToList()) shape.Remove();
                            master.SlideMaster.Save();
                            foreach (SlideLayoutPart layout in master.SlideLayoutParts) {
                                foreach (P.Shape shape in layout.SlideLayout.Descendants<P.Shape>().Where(shape => shape.TextBody != null).ToList()) shape.Remove();
                                layout.SlideLayout.Save();
                            }
                        }
                        if (fieldName == "blank-footer" || fieldName == "blank-footer-branding" || fieldName == "blank-cover-footer") cover.Slide.CommonSlideData.ShapeTree.Append(optionalFooter.CloneNode(true));
                        if (fieldName == "blank-footer" || fieldName == "blank-footer-branding") content.Slide.CommonSlideData.ShapeTree.Append(optionalFooter.CloneNode(true));
                        if (fieldName == "blank-layout-footer") {
                            content.SlideLayoutPart.SlideLayout.CommonSlideData.ShapeTree.Append(optionalFooter.CloneNode(true));
                            content.SlideLayoutPart.SlideLayout.Save();
                        }
                        if (fieldName == "blank-master-footer") {
                            content.SlideLayoutPart.SlideMasterPart.SlideMaster.CommonSlideData.ShapeTree.Append(optionalFooter.CloneNode(true));
                            content.SlideLayoutPart.SlideMasterPart.SlideMaster.Save();
                        }
                    } else if (fieldName == "extra-slide") {
                        SlidePart extra = presentation.AddNewPart<SlidePart>();
                        extra.Slide = (P.Slide)cover.Slide.CloneNode(true);
                        extra.AddPart(cover.SlideLayoutPart);
                        extra.Slide.Save();
                        presentation.Presentation.SlideIdList.Append(new P.SlideId { Id = 258U, RelationshipId = presentation.GetIdOfPart(extra) });
                    } else if (fieldName == "one-slide") {
                        presentation.DeletePart(ids[1].RelationshipId);
                        ids[1].Remove();
                    } else if (fieldName == "missing-layout") {
                        content.DeletePart(content.SlideLayoutPart);
                    } else if (fieldName == "no-content-space") {
                        P.Shape footer = content.Slide.Descendants<P.Shape>().Single(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseFooter");
                        footer.ShapeProperties.Transform2D.Offset.Y = 1400000;
                    } else {
                        SlidePart slide = fieldName == "content-title" ? content : cover;
                        string name = fieldName == "subtitle" ? "CmfPulseSubtitle" : "CmfPulseTitle";
                        slide.Slide.Descendants<P.Shape>().Single(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == name).Remove();
                    }
                    cover.Slide.Save();
                    if (fieldName != "one-slide") content.Slide.Save();
                    presentation.Presentation.Save();
                }
                if (fieldName.StartsWith("blank", StringComparison.Ordinal)) {
                    Check(CmfExecutivePptxService.ValidateTemplateForUpload(path).Count == 0, "Upload rejected a blank/footer-only template: " + fieldName);
                    CmfPulseTemplateUploadResult accepted = CmfExecutivePptxService.InstallTemplateFromPath(path, installedDirectory);
                    Check(accepted.Success, "Template with optional/missing fields was not installed: " + fieldName + " " + string.Join(" ", accepted.Errors.ToArray()));
                    installedBytes = File.ReadAllBytes(installedPath);
                    if (fieldName.StartsWith("blank", StringComparison.Ordinal)) {
                        string report = CmfExecutivePptxService.GenerateExecutiveDeck(new CmfExecutiveDeckSpec {
                            CoverPlatform = "NVL-H", GeneratedAt = new DateTime(2026, 12, 2), SelectedContent = new List<string> { "kpis" }
                        }, directory, "blank-report", path);
                        using (PresentationDocument source = PresentationDocument.Open(path, false))
                        using (PresentationDocument generated = PresentationDocument.Open(report, false)) {
                            Check(!new OpenXmlValidator().Validate(generated).Any(), "Blank/footer-only template generated invalid Open XML.");
                            var sourceIds = source.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().ToList();
                            var outputIds = generated.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().ToList();
                            Func<SlidePart, List<P.Shape>> footers = slide => slide.Slide.Descendants<P.Shape>()
                                .Concat(slide.SlideLayoutPart.SlideLayout.Descendants<P.Shape>()).Concat(slide.SlideLayoutPart.SlideMasterPart.SlideMaster.Descendants<P.Shape>())
                                .Where(shape => shape.TextBody != null && shape.TextBody.InnerText == footerText).ToList();
                            for (int index = 0; index < outputIds.Count; index++) {
                                SlidePart input = (SlidePart)source.PresentationPart.GetPartById(sourceIds[index].RelationshipId);
                                SlidePart output = (SlidePart)generated.PresentationPart.GetPartById(outputIds[index].RelationshipId);
                                List<P.Shape> expectedFooters = footers(input), actualFooters = footers(output);
                                Check(expectedFooters.Count == actualFooters.Count, "Optional footer was lost or duplicated: " + fieldName);
                                for (int footerIndex = 0; footerIndex < expectedFooters.Count; footerIndex++) {
                                    Check(expectedFooters[footerIndex].TextBody.OuterXml == actualFooters[footerIndex].TextBody.OuterXml, "Optional footer text or formatting changed.");
                                    Check(expectedFooters[footerIndex].ShapeProperties.OuterXml == actualFooters[footerIndex].ShapeProperties.OuterXml, "Optional footer position changed.");
                                }
                                Check(!output.Slide.InnerText.Contains("Department or Event Name") && !output.Slide.InnerText.Contains("{{"), "Blank template received an invented footer or unresolved field.");
                                if (index == 0) Check(output.Slide.InnerText.Contains("NVL-H CMFs") && output.Slide.InnerText.Contains("WW49.3") && output.Slide.InnerText.Contains("[Your Name]"), "Blank cover did not receive generated title, workweek, and name placeholder.");
                                else Check(output.Slide.Descendants<P.GroupShape>().Any(), "Blank content slide did not receive report content.");
                            }
                        }
                    }
                    continue;
                }
                Check(CmfExecutivePptxService.ValidateTemplateForUpload(path).Count > 0, "Upload accepted a template with " + fieldName + ".");
                if (isolatedContent) Check(CmfExecutivePptxService.ValidateTemplateForUpload(path).Any(error => error.Contains("must be blank")), "Non-footer content did not receive a clear blank-slide validation error: " + fieldName);
                CmfPulseTemplateUploadResult rejected = CmfExecutivePptxService.InstallTemplateFromPath(path, installedDirectory);
                Check(!rejected.Success && rejected.Errors.Count > 0 && rejected.Message.Contains("not changed"), "Failed upload did not report " + fieldName + ".");
                Check(installedBytes.SequenceEqual(File.ReadAllBytes(installedPath)), "Failed upload changed the active template: " + fieldName);
            }
            foreach (string invalidPath in new[] { "", @"\\server\share\template.pptx", "https://example.com/template.pptx", Path.Combine(directory, "missing.pptx"), Path.Combine(directory, "wrong.txt") })
                Check(!CmfExecutivePptxService.InstallTemplateFromPath(invalidPath, installedDirectory).Success, "Upload accepted an invalid source path.");
            Check(Directory.GetFileSystemEntries(installedDirectory).Length == 1, "Upload staging or preflight files were left behind.");
        } finally {
            Directory.Delete(directory, true);
        }
    }

    public static void CheckSightingQualityClassification()
    {
        MethodInfo classify = typeof(CmfRecommendationService).GetMethod("ClassifySightingQualityField", BindingFlags.NonPublic | BindingFlags.Static);
        string[][] cases = {
            new[] { "SoC Stepping", "SoC Stepping: unknown\nProcessor: novalake_h\nCustomer Detail: edison1", "Missing" },
            new[] { "SoC Stepping", "SoC Stepping: A0", "Present" },
            new[] { "SoC Stepping", "SoC Stepping: A1", "Present" },
            new[] { "SoC Stepping", "SoC Stepping: B1", "Present" },
            new[] { "SoC Stepping", "SoC Stepping: C0", "Present" },
            new[] { "SoC Stepping", "SoC Stepping: QS", "Present" },
            new[] { "SoC Stepping", "SoC Stepping: A0/B0", "Present" },
            new[] { "SoC Stepping", "SoC Stepping: A0\nStepping: B0", "Conflicting" },
            new[] { "SoC Stepping", "Stepping: pending confirmation", "Partial" },
            new[] { "SoC Stepping", "SoC Stepping: A0\nStepping: A0", "Present" },
            new[] { "Processor", "Processor: Intel", "Partial" },
            new[] { "Processor", "Processor: novalake_h,eval", "Present" },
            new[] { "Processor", "Customer Detail: nvl_h", "Missing" },
            new[] { "Processor", "Processor: i7-13700\nHSD Processor: i7-14700", "Conflicting" },
            new[] { "ME SKU", "ME SKU: unknown\nProblem Description: consumer laptop fails", "Missing" },
            new[] { "ME SKU", "ME SKU: consumer\nME_SKU: corp", "Conflicting" },
            new[] { "ME SKU", "ME SKU: corp\nME_SKU: corporate", "Present" },
            new[] { "Title", "DB Title: Issue observed", "Partial" },
            new[] { "Title", "DB Title: Display goes blank after resume", "Present" },
            new[] { "Impact", "DB Impact: 2-high", "Missing" },
            new[] { "Impact", "Impact: 2-high", "Partial" },
            new[] { "Impact", "Impact: Blocks customer validation and FVT exit", "Present" },
            new[] { "Steps to Reproduce", "DB RVP Repro: yes\nProblem Description: crash during stress", "Missing" },
            new[] { "Steps to Reproduce", "Repro Steps: Setup Description", "Missing" },
            new[] { "Steps to Reproduce", "Repro Steps: Plug device and run test", "Partial" },
            new[] { "Steps to Reproduce", "Repro Steps: 1.Boot system.\n2.Plug monitor and verify display works.\n3.Repeat until failure.", "Present" },
            new[] { "Steps to Reproduce", "Repro Steps: 1. Setup Description\n2. Steps\n1. Connect monitor to typec port of unit.\n2. Connect monitor to another typec port of unit.\n3. Enter S4/restart.\n4. Resume from S4/restart.\n5. Find one of two monitors not display.-->issue\n3. Observations\n4. Attachments\n5. Recovery\nReconnect both monitors", "Present" },
            new[] { "Steps to Reproduce", "Repro Steps: 1. Boot the system.\n2. Connect the monitor.\n3. The monitor does not respond.", "Present" },
            new[] { "Steps to Reproduce", "Repro Steps: Connect the monitor, then enter S4, then resume; the monitor cannot display.", "Present" },
            new[] { "Steps to Reproduce", "Repro Steps: - Boot the system.\n- Connect the monitor.\n- Actual result: image is corrupted.", "Present" },
            new[] { "Steps to Reproduce", "Repro Steps: 1. Boot the system.\n2. Connect the monitor.\n3. Verify.", "Partial" },
            new[] { "Steps to Reproduce", "Repro Steps: 1. Setup Description\n2. Steps\nBoot system and connect monitor; no display.\n3. Observations", "Partial" },
            new[] { "Steps to Reproduce", "Repro Steps: 1. Boot the system.\n2. Connect the monitor.\n3. Recovery\nRestart the system if display fails.", "Missing" },
            new[] { "Steps to Reproduce", "Repro Steps: 1. Setup Description\nBoot the system. Connect the monitor.\n2. Steps\n3. Observations\nNo display.\n4. Attachments\ntrace.log\n5. Recovery\nRestart the system.", "Missing" },
            new[] { "Steps to Reproduce", "Repro Steps: Setup Description:\nBoot the system.\nSteps:\nObservations:\nSystem fails.\nRecovery:\nRestart and reconnect.", "Missing" },
            new[] { "Steps to Reproduce", "Repro Steps: 1. Setup Description\nConfigured test unit.\n2. Steps\nTBD\n3. Observations\nSystem fails.", "Missing" },
            new[] { "Steps to Reproduce", "Repro Steps: 1. Setup Description\nConfigured test unit.\n2. Steps\nTry the test.\n3. Observations\nSystem fails.\n5. Recovery\nRestart and reconnect.", "Partial" },
            new[] { "Steps to Reproduce", "Repro Steps: 1. Setup Description\nConfigured test unit.\n2. Steps\n1. Boot the system.\n2. Connect the USB-C monitor.\n3. Enter S4.\n4. Resume the system.\n3. Observations\nNo display.\n4. Attachments\ntrace.log\n5. Recovery\nRestart the system.", "Present" },
            new[] { "Steps to Reproduce", "Repro Steps: <p>1. Setup Description</p><p>Configured unit.</p><p>2. Steps</p><p>1. Boot the system.</p><p>2. Connect the monitor.</p><p>3. Observations</p><p>No display.</p><p>5. Recovery</p><p>Restart.</p>", "Present" },
            new[] { "Steps to Reproduce", "Repro Steps: Steps to Repro:\nPrepared the SUT as per the configuration and followed the PM BKM.\nFlashed the BIOS and installed the OS as per the stack mail.\nInstalled all required drivers.\nApplied the necessary OS and BIOS settings.\nEnsured the SUT was running in Administrator mode.\nEnabled Complete Memory Dump in Advanced System Settings.\nModified the system date and time as required.\nInstalled WDK and WDTF.\nInstalled the latest cycling tool and configured the trigger for WR KPI --1000 Cycles", "Present" },
            new[] { "Reproducibility / Failure Rate", "DB Reproducibility: not reproducible", "Partial" },
            new[] { "Reproducibility / Failure Rate", "DB Reproducibility: sporadic_10%-40%", "Present" },
            new[] { "Reproducibility / Failure Rate", "Title occurrence signal: model S4 reboot", "Missing" },
            new[] { "Exposure / Priority", "Priority: p3-medium", "Present" },
            new[] { "Exposure / Priority", "DB Impact: Critical blocker", "Missing" },
            new[] { "Exposure / Priority", "Exposure: 1-critical", "Present" },
            new[] { "Exposure / Priority", "Priority: p1-showstopper\nPriority: p3-medium", "Conflicting" },
            new[] { "Exposure / Priority", "Priority: p1-showstopper\nExposure: 2-high", "Present" }
        };
        foreach (string[] item in cases)
        {
            var field = (SightingQualityFieldAssessment)classify.Invoke(null, new object[] { item[0], item[1], "Clarify the field." });
            Check(field.Status == item[2], item[0] + " expected " + item[2] + ", got " + field.Status + ": " + item[1]);
            Check(field.Status != "Missing" || !field.Evidence.Contains("edison1"), "Unrelated background leaked into missing-field evidence.");
        }
        CheckSightingQualityCompleteness();
        CheckSightingQualitySevenPointScore();
        CheckSightingQualityStepsEvidence();
        CheckSightingQualityMergedIsolation();
        CheckRecommendationGuidelineConfidence();
    }

    private static void CheckRecommendationGuidelineConfidence()
    {
        MethodInfo parse = typeof(CmfRecommendationService).GetMethod("ParseStructuredRecommendation", BindingFlags.NonPublic | BindingFlags.Static);
        string raw = "RECOMMENDATION: CMF_REVIEW\nREASONING:\n"
            + "- **AI Recommendation:** The failure needs committee review because the scenario is not covered by the active guidelines.\n"
            + "RULE SCORES:\n"
            + "S | Severity | 3 | Contributing factor: Display loss. Evidence: Monitor stops responding. | Confidence: Borderline: Display-loss scenario not listed\n"
            + "B | Business Impact | 3 | Contributing factor: Customer validation blocked. Evidence: Exit testing cannot finish. | Direct\n"
            + "O | Occurrence | 2 | Contributing factor: Sporadic failure. Evidence: 10% of cycles. | Borderline: Frequency range not listed";
        var response = (CmfRecommendationResponse)parse.Invoke(null, new object[] { raw });
        Check(response.Recommendation == "CMF_REVIEW" && response.Evidence.Contains("committee review"), "AI Recommendation reasoning must survive response parsing.");
        Check(response.RuleScores[0].MatchConfidence == "Borderline"
            && response.RuleScores[0].BorderlineNote == "Display-loss scenario not listed", "Guideline confidence and its explanation were lost.");
        Check(!response.RuleScores[0].Evaluation.Contains("Confidence:"), "Confidence metadata leaked into the contributing factor.");

        MethodInfo criticalMetrics = typeof(CmfRecommendationService).GetMethod("GetBorderlineDecisionMetrics", BindingFlags.NonPublic | BindingFlags.Static);
        var critical = (List<CmfRecommendationRuleScore>)criticalMetrics.Invoke(null, new object[] { response.RuleScores });
        Check(critical.Count == 1 && critical[0].RuleId == "S", "Only decision-critical guideline gaps should trigger committee review.");
        MethodInfo reasoning = typeof(CmfRecommendationService).GetMethod("BuildBorderlineReviewReasoning", BindingFlags.NonPublic | BindingFlags.Static);
        string explanation = (string)reasoning.Invoke(null, new object[] { critical, response.RuleScores, string.Empty });
        Check(explanation.Contains("CMF_REVIEW") && explanation.Contains("Guideline gap")
            && explanation.Contains("Display-loss scenario not listed"), "The recommendation must explain the missing guideline scenario.");

        var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
        string json = serializer.Serialize(response);
        var roundTrip = serializer.Deserialize<CmfRecommendationResponse>(json);
        Check(roundTrip.RuleScores[0].MatchConfidence == "Borderline"
            && roundTrip.RuleScores[0].BorderlineNote == response.RuleScores[0].BorderlineNote, "The WebMethod response must retain the low-confidence tooltip data.");
        critical = (List<CmfRecommendationRuleScore>)criticalMetrics.Invoke(null, new object[] { new List<CmfRecommendationRuleScore> { response.RuleScores[1] } });
        Check(critical.Count == 0, "A direct guideline match must not trigger borderline review.");
    }

    public static void CheckSightingQualityMergedIsolation()
    {
        MethodInfo build = typeof(CmfRecommendationService).GetMethod("BuildFallbackSightingQualityAssessment", BindingFlags.NonPublic | BindingFlags.Static);
        string context = "--- CMF Portal Database ---\nSoC Stepping: unknown\nProcessor: novalake_h\nTitle: SUT issue\n--- Sighting 14029023598 (HSD Portal) ---\nSoC Stepping: unknown\n--- Duplicated / Merged Target Sighting 14028462214 ---\nSoC Stepping: A0,B0\n--- Duplicated / Merged Sighting 14028462214 (HSD Portal) ---\nSoC Stepping: A0,B0";
        var assessment = (SightingQualityAssessmentResponse)build.Invoke(null, new object[] {
            "14029023598", "SUT issue", "graphics", "", "", "yes", "always_100%", "", "", context
        });
        var stepField = assessment.Fields.Find(field => field.FieldName == "SoC Stepping");
        Check(stepField.Status == "Missing", "Merged sighting stepping A0,B0 must not leak into SQA when current sighting stepping is unknown.");
    }

    public static void CheckSightingQualityStepsEvidence()
    {
        MethodInfo build = typeof(CmfRecommendationService).GetMethod("BuildFallbackSightingQualityAssessment", BindingFlags.NonPublic | BindingFlags.Static);
        string steps = "1. Boot the system.\n2. Connect the USB-C monitor.\n3. Enter S4.\n4. Resume the system.";
        string context = "Repro Steps: Setup Description:\nConfigured test system.\nSteps:\n" + steps
            + "\nObservations:\nNo display.\nAttachments:\ntrace.log\nRecovery:\nRestart the system.\nReproducibility: sporadic_10%-40%\nRVP Repro: yes";
        var assessment = (SightingQualityAssessmentResponse)build.Invoke(null, new object[] {
            "123", "Display issue", "graphics", "", "", "yes", "sporadic_10%-40%", "", "", context
        });
        var repro = assessment.Fields.Find(field => field.FieldName == "Steps to Reproduce");
        Check(repro.Status == "Present", "Status was " + repro.Status + " instead of Present: " + repro.Characteristic);
        Check(repro.Evidence.Replace("\r", "") == ("Repro Steps: " + steps).Replace("\r", ""), "Evidence was [" + repro.Evidence + "] instead of [" + ("Repro Steps: " + steps) + "]");
        var rate = assessment.Fields.Find(field => field.FieldName == "Reproducibility / Failure Rate");
        Check(rate.Status == "Present" && rate.Evidence.Contains("sporadic_10%-40%"), "Failure-rate evidence must retain the reproducibility value.");
        Check(!rate.Evidence.Contains("RVP") && !rate.Evidence.Contains("yes") && !rate.Evidence.Contains("no"), "Failure-rate evidence must exclude RVP yes/no values.");

        var missing = (SightingQualityAssessmentResponse)build.Invoke(null, new object[] {
            "123", "Display issue", "graphics", "", "", "yes", "sporadic_10%-40%", "", "",
            context.Replace(steps, string.Empty)
        });
        var missingRepro = missing.Fields.Find(field => field.FieldName == "Steps to Reproduce");
        Check(missingRepro.Status == "Missing" && !missingRepro.Evidence.Contains("Restart"), "Setup, observations, or recovery must not fill an empty Steps section.");
    }

    public static void CheckSightingQualitySevenPointScore()
    {
        MethodInfo apply = typeof(CmfRecommendationService).GetMethod("ApplySightingQualityScoreModel", BindingFlags.NonPublic | BindingFlags.Static);
        string[] names = { "Title", "Reproducibility / Failure Rate", "Processor", "SoC Stepping", "Impact", "Steps to Reproduce", "Exposure / Priority" };
        string[] statuses = { "Present", "Partial", "Missing", "Conflicting" };
        for (int combination = 0; combination < 16384; combination++)
        {
            var assessment = new SightingQualityAssessmentResponse();
            int remaining = combination;
            double points = 0.0;
            foreach (string name in names)
            {
                string status = statuses[remaining % 4];
                remaining /= 4;
                points += status == "Present" ? 1.0 : status == "Partial" ? 0.5 : 0.0;
                assessment.Fields.Add(new SightingQualityFieldAssessment { FieldName = name, Status = status });
            }
            assessment.Fields.Add(new SightingQualityFieldAssessment { FieldName = "ME SKU", Status = "Present" });
            apply.Invoke(null, new object[] { assessment });
            int expected = (int)Math.Round(points / 7.0 * 100.0, MidpointRounding.AwayFromZero);
            Check(assessment.QualityScore == expected && assessment.BaselineScore == expected, "Seven-point score or ME SKU exclusion failed.");
            double displayed = Math.Round(assessment.QualityScore * 7.0 / 100.0 * 2.0, MidpointRounding.AwayFromZero) / 2.0;
            Check(displayed == points, "Percentage API must preserve the exact seven-point half-step score.");
        }
    }

    public static void CheckSightingQualityCompleteness()
    {
        MethodInfo gate = typeof(CmfRecommendationService).GetMethod("BuildSightingQualityCompletenessRecommendation", BindingFlags.NonPublic | BindingFlags.Static);
        string[] coreFields = { "Title", "Reproducibility / Failure Rate", "Processor", "SoC Stepping", "Impact", "Steps to Reproduce", "Exposure / Priority" };
        var assessment = new SightingQualityAssessmentResponse { Success = true, CpId = "123", QualityScore = 10 };
        foreach (string fieldName in coreFields)
        {
            assessment.Fields.Add(new SightingQualityFieldAssessment { FieldName = fieldName, Status = "Present" });
        }
        Check(gate.Invoke(null, new object[] { assessment, "Test" }) == null, "When all core fields are present, completeness recommendation must be null.");
        foreach (SightingQualityFieldAssessment field in assessment.Fields)
        {
            field.Status = "Partial";
            Check(gate.Invoke(null, new object[] { assessment, "Test" }) == null, "Partial fields alone must not trigger SQA incomplete tag.");
            field.Status = "Missing";
            var result = (CmfRecommendationResponse)gate.Invoke(null, new object[] { assessment, "Test" });
            Check(result != null && result.Recommendation == "CMF_INCOMPLETE", "Missing " + field.FieldName + " must trigger CMF_INCOMPLETE.");
            Check(result.Evidence.Contains(field.FieldName), "Reasoning must cite the missing field.");
            field.Status = "Present";
        }
        var config = CmfAssistantConfigService.GetConfig();
        string originalToken = config.GnaiApiKey;
        try
        {
            config.GnaiApiKey = "unit-test-offline-token";
            var quality = CmfRecommendationService.GenerateSightingQualityAssessment(new CmfRecommendationRequest { CpId = "sqa-seven-point-test", Title = "Test" });
            Check(quality.Fields.Count == 7 && quality.Fields.TrueForAll(field => field.FieldName != "ME SKU"), "ME SKU must be absent from the returned SQA checklist.");
            var directResult = CmfRecommendationService.GenerateCmfPendingRecommendation(new CmfRecommendationRequest { CpId = "sqa-gate-test", Title = "Test" });
            Check(!directResult.Success && !directResult.UsedFallback, "An unavailable model must not return a fabricated successful recommendation.");
            Check(directResult.Message.Contains("Retry"), "An unavailable model must return an actionable retry error.");
        }
        finally
        {
            config.GnaiApiKey = originalToken;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static object Invoke(string method, params object[] arguments)
    {
        return typeof(AiSummaryService).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, arguments);
    }

    public static void CheckPortalInfrastructureConfiguration()
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        var service = typeof(CmfAssistantConfigService);
        var config = (CmfAssistantUnifiedConfig)service.GetMethod("CreateDefaultConfig", flags).Invoke(null, null);
        var original = new { config.GnaiEndpoint, config.GnaiAnthropicEndpoint, config.PrimaryModel };
        var settings = new Hashtable {
            { "GNAI:Endpoint", "https://ai.example.invalid/messages" },
            { "GNAI:AnthropicEndpoint", "https://ai.example.invalid/anthropic/messages" },
            { "GNAI:OpenAiEndpoint", "https://ai.example.invalid/openai/chat/completions" },
            { "GNAI:ApiKey", "unit-test-token" },
            { "GNAI:Model", "claude-test-primary" },
            { "GNAI:FastSummaryModel", "claude-test-fast" },
            { "GNAI:FallbackModels", " claude-test-fast, ,claude-test-backup " },
            { "GNAI:Proxy", "http://proxy.example.invalid:8080" },
            { "GNAI:RequestTimeoutSeconds", "47" },
            { "HSD:Enabled", "false" },
            { "HSD:ProviderOrder", " gnai, rest " },
            { "HSD:ArticleApiBaseUrl", "https://hsd.example.invalid/article" },
            { "HSD:TimeoutSeconds", "19" },
            { "HSD:CacheRefreshSeconds", "240" },
            { "HSD:SkipCommentEndpointsWhenHistoryPresent", "false" },
            { "Database:ConnectionName", "portal-test" }
        };
        var connections = new ConnectionStringSettingsCollection();
        string connectionString = "Data Source=unit-test.invalid;Initial Catalog=portal_test;Integrated Security=True;";
        connections.Add(new ConnectionStringSettings("portal-test", connectionString, "System.Data.SqlClient"));
        var apply = service.GetMethod("ApplyPortalInfrastructureSettings", flags);
        apply.Invoke(null, new object[] { config, settings, connections });
        Check(config.GnaiEndpoint == original.GnaiEndpoint
            && config.GnaiAnthropicEndpoint == original.GnaiAnthropicEndpoint
            && config.GnaiOpenAiEndpoint == (string)settings["GNAI:OpenAiEndpoint"]
            && config.GnaiApiKey == (string)settings["GNAI:ApiKey"] && config.GnaiProxy == (string)settings["GNAI:Proxy"],
            "The shared XML token/proxy was not applied independently of JSON-owned endpoints.");
        Check(config.PrimaryModel == original.PrimaryModel && config.FastSummaryModel == "claude-4-5-haiku"
            && string.Join(",", config.FallbackModels.ToArray()) == "claude-4-5-haiku"
            && config.RequestTimeoutSeconds == 47, "XML overrode JSON-owned models or failed to load the shared timeout.");
        Check(config.HsdEnabled && config.SkipCommentEndpointsWhenHistoryPresent
            && config.HsdArticleApiBaseUrl != (string)settings["HSD:ArticleApiBaseUrl"]
            && string.Join(",", config.HsdProviderOrder.ToArray()) == "rest,gnai"
            && config.HsdTimeoutSeconds == 12 && config.HsdCacheRefreshSeconds == 120,
            "Assistant-only HSD settings were overridden by XML settings.");
        Check(config.DatabaseConnectionName == "portal-test" && config.DatabaseConnectionString == connectionString
            && config.DatabaseProviderName == "System.Data.SqlClient", "The named SQL connection was not resolved.");
        Check(config.ScaleMax == 4 && config.FeedbackMemoryEnabled && config.PlatformFamilyJargons.ContainsKey("NVL"),
            "Infrastructure loading changed feature defaults.");
        settings["GNAI:RequestTimeoutSeconds"] = "invalid";
        settings["HSD:Enabled"] = "invalid";
        apply.Invoke(null, new object[] { config, settings, connections });
        Check(config.RequestTimeoutSeconds == 47 && config.HsdEnabled,
            "Malformed XML values did not retain safe defaults.");
        var runtime = CmfAssistantConfigService.GetConfig();
        string originalToken = runtime.GnaiApiKey;
        try
        {
            runtime.GnaiApiKey = " unit-test-shared-token ";
            Check(CmfAssistantConfigService.ResolveGnaiToken() == "unit-test-shared-token",
                "The portal-wide token resolver did not return the shared credential.");
            foreach (Type consumer in new[] { typeof(AiSummaryService), typeof(CmfRecommendationService),
                typeof(HsdPortalService), typeof(ReportsAssistantService) })
            {
                string token = (string)consumer.GetMethod("ResolveGnaiToken", flags).Invoke(null, null);
                Check(token == "unit-test-shared-token", consumer.Name + " did not use the shared portal token.");
            }
            runtime.GnaiApiKey = "REPLACE_WITH_GNAI_TOKEN";
            Check(CmfAssistantConfigService.ResolveGnaiToken() == string.Empty,
                "The placeholder GNAI token was accepted as a real credential.");
        }
        finally
        {
            runtime.GnaiApiKey = originalToken;
        }
    }

    public static void CheckPortalConfigurationSplit()
    {
        string root = System.IO.Directory.GetCurrentDirectory();
        string jsonPath = System.IO.Path.Combine(root, "App_Data", "cmf-assistant-config.json");
        var json = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(System.IO.File.ReadAllText(jsonPath)) as IDictionary;
        Check(json != null && !json.Contains("database"), "Database infrastructure still has a duplicate JSON source.");
        var gnai = json["gnai"] as IDictionary;
        var hsd = json["hsd"] as IDictionary;
        var reports = json["reports"] as IDictionary;
        var ui = json["ui"] as IDictionary;
        Check(gnai != null && gnai.Count == 5 && gnai.Contains("endpoint") && gnai.Contains("anthropicEndpoint")
            && !gnai.Contains("apiKey") && gnai.Contains("primaryModel") && gnai.Contains("fastSummaryModel")
            && gnai.Contains("fallbackModels") && hsd != null,
            "Assistant-specific settings were not moved back to JSON.");
        Check(reports != null && reports.Contains("pythonExecutable") && ui != null && ui.Contains("syncfusionLicenseKey"),
            "Reports or unused UI integration settings were not preserved in JSON.");
        Check(json.Contains("plugins") && json.Contains("scoringRules") && json.Contains("jargonMappings"),
            "Feature configuration was removed from JSON.");
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        var service = typeof(CmfAssistantConfigService);
        foreach (string file in new[] { "Web.config", "Web.config.example" })
        {
            var xml = new System.Xml.XmlDocument();
            xml.Load(System.IO.Path.Combine(root, file));
            var settings = new Hashtable();
            foreach (System.Xml.XmlNode node in xml.SelectNodes("/configuration/appSettings/add"))
                settings[node.Attributes["key"].Value] = node.Attributes["value"].Value;
            var connections = new ConnectionStringSettingsCollection();
            foreach (System.Xml.XmlNode node in xml.SelectNodes("/configuration/connectionStrings/add"))
                connections.Add(new ConnectionStringSettings(node.Attributes["name"].Value,
                    node.Attributes["connectionString"].Value, node.Attributes["providerName"].Value));
            foreach (string key in new[] { "GNAI:ApiKey", "GNAI:Proxy", "GNAI:RequestTimeoutSeconds", "Database:ConnectionName" })
                Check(settings.Contains(key), file + " is missing infrastructure setting " + key);
            foreach (string key in new[] { "GNAI:Endpoint", "GNAI:AnthropicEndpoint", "GNAI:Model",
                "GNAI:FastSummaryModel", "GNAI:FallbackModels", "HSD:Enabled", "HSD:ProviderOrder", "HSD:ArticleApiBaseUrl",
                "HSD:TimeoutSeconds", "HSD:CacheRefreshSeconds", "HSD:SkipCommentEndpointsWhenHistoryPresent",
                "Python:Executable", "Syncfusion:LicenseKey" })
                Check(!settings.Contains(key), file + " still duplicates assistant-specific setting " + key);
            var config = (CmfAssistantUnifiedConfig)service.GetMethod("LoadConfigFromFile", flags).Invoke(null, new object[] { jsonPath });
            service.GetMethod("ApplyPortalInfrastructureSettings", flags).Invoke(null, new object[] { config, settings, connections });
            Check(config.DatabaseConnectionString == connections[(string)settings["Database:ConnectionName"]].ConnectionString
                && config.GnaiApiKey == (string)settings["GNAI:ApiKey"]
                && config.GnaiProxy == (string)settings["GNAI:Proxy"]
                && config.RequestTimeoutSeconds == Convert.ToInt32(settings["GNAI:RequestTimeoutSeconds"]),
                file + " infrastructure was not applied.");
            Check(config.ScaleMax == 4 && config.CompiledRulesText.Contains("gating_guardrails:")
                && config.FeedbackMemoryEnabled && config.PlatformFamilyJargons.ContainsKey("NVL"),
                "Feature rules, plugin settings or jargon did not survive the split.");
            Check(config.GnaiEndpoint == (string)gnai["endpoint"]
                && config.GnaiAnthropicEndpoint == (string)gnai["anthropicEndpoint"]
                && config.PrimaryModel == (string)gnai["primaryModel"]
                && config.FastSummaryModel == (string)gnai["fastSummaryModel"]
                && string.Join(",", config.FallbackModels.ToArray()) == string.Join(",", (object[])gnai["fallbackModels"])
                && config.HsdEnabled == (bool)hsd["enabled"]
                && config.HsdArticleApiBaseUrl == (string)hsd["articleApiBaseUrl"]
                && config.HsdTimeoutSeconds == Convert.ToInt32(hsd["timeoutSeconds"])
                && config.HsdCacheRefreshSeconds == Convert.ToInt32(hsd["cacheRefreshSeconds"])
                && config.SkipCommentEndpointsWhenHistoryPresent == (bool)hsd["skipCommentEndpointsWhenHistoryPresent"]
                && config.PythonExecutable == (string)reports["pythonExecutable"]
                && config.SyncfusionLicenseKey == (string)ui["syncfusionLicenseKey"],
                "Assistant-specific settings did not load from JSON.");
        }
        string reportsSource = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "App_Code", "ReportsAssistantService.cs"));
        Check(System.Text.RegularExpressions.Regex.Matches(reportsSource,
            @"CmfAssistantConfigService.GetConfig\(\).PythonExecutable").Count == 2,
            "Both Reports execution paths must use the JSON Python setting.");
        int timeout = (int)typeof(HsdPortalService).GetMethod("ResolveTimeoutMs", flags).Invoke(null, null);
        Check(timeout == CmfAssistantConfigService.GetConfig().HsdTimeoutSeconds * 1000,
            "HSD requests are not using the configured JSON timeout.");
        string dashboardPath = System.IO.Path.Combine(root, "App_Data", "dashboard-ai-config.json");
        var dashboardJson = new System.Web.Script.Serialization.JavaScriptSerializer()
            .DeserializeObject(System.IO.File.ReadAllText(dashboardPath)) as IDictionary;
        object dashboard = typeof(AiSummaryService).GetMethod("ReadDashboardAiConfiguration", flags)
            .Invoke(null, new object[] { dashboardPath });
        Check((string)dashboard.GetType().GetProperty("Model").GetValue(dashboard, null) == (string)dashboardJson["gnaiModel"]
            && (bool)dashboard.GetType().GetProperty("HasOverride").GetValue(dashboard, null),
            "Dashboard-specific model selection was not preserved.");
    }

    public static void CheckAssistantFeatureConfiguration()
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        var service = typeof(CmfAssistantConfigService);
        var defaults = (CmfAssistantUnifiedConfig)service.GetMethod("CreateDefaultConfig", flags).Invoke(null, null);
        var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
        string path = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "App_Data",
            "cmf-config-test-" + Guid.NewGuid().ToString("N") + ".json");
        var values = new {
            gnai = new { fastSummaryModel = "claude-test-fast", apiKey = "ignored-json-token", endpoint = "https://ai.example.invalid/messages",
                anthropicEndpoint = "https://ai.example.invalid/anthropic/messages", primaryModel = "claude-test-primary",
                fallbackModels = new[] { "claude-test-backup-first", "claude-test-backup-second" } },
            hsd = new { enabled = false, providerOrder = new[] { "gnai", "rest" },
                articleApiBaseUrl = "https://hsd.example.invalid/article", timeoutSeconds = 19, cacheRefreshSeconds = 240,
                skipCommentEndpointsWhenHistoryPresent = false },
            reports = new { pythonExecutable = @"D:\PythonTest\python.exe" },
            ui = new { syncfusionLicenseKey = "unit-test-license" },
            database = new { connectionString = "ignored-json-connection" }
        };
        try
        {
            System.IO.File.WriteAllText(path, serializer.Serialize(values));
            var config = (CmfAssistantUnifiedConfig)service.GetMethod("LoadConfigFromFile", flags).Invoke(null, new object[] { path });
            Check(config.FastSummaryModel == values.gnai.fastSummaryModel && !config.HsdEnabled
                && config.HsdArticleApiBaseUrl == values.hsd.articleApiBaseUrl
                && config.HsdTimeoutSeconds == 19 && config.HsdCacheRefreshSeconds == 240
                && !config.SkipCommentEndpointsWhenHistoryPresent
                && string.Join(",", config.FallbackModels.ToArray()) == string.Join(",", values.gnai.fallbackModels)
                && string.Join(",", config.HsdProviderOrder.ToArray()) == "gnai,rest"
                && config.PythonExecutable == values.reports.pythonExecutable
                && config.SyncfusionLicenseKey == values.ui.syncfusionLicenseKey,
                "Non-default assistant settings were not loaded from JSON.");
            Check(config.GnaiApiKey == defaults.GnaiApiKey && config.GnaiEndpoint == values.gnai.endpoint
                && config.GnaiAnthropicEndpoint == values.gnai.anthropicEndpoint && config.PrimaryModel == values.gnai.primaryModel,
                "JSON did not supply endpoints/models independently of the shared XML token.");
            Check(config.DatabaseConnectionString == defaults.DatabaseConnectionString,
                "Feature JSON overrode SQL configuration.");
            var settings = new Hashtable { { "GNAI:FastSummaryModel", "ignored-xml-model" },
                { "GNAI:Endpoint", "https://ignored.example.invalid" }, { "GNAI:AnthropicEndpoint", "https://ignored.example.invalid" },
                { "GNAI:ApiKey", "shared-xml-token" }, { "GNAI:Model", "ignored-xml-primary" },
                { "GNAI:FallbackModels", "ignored-xml-backup" },
                { "HSD:Enabled", "true" }, { "HSD:TimeoutSeconds", "99" } };
            service.GetMethod("ApplyPortalInfrastructureSettings", flags).Invoke(null,
                new object[] { config, settings, new ConnectionStringSettingsCollection() });
            Check(config.GnaiApiKey == (string)settings["GNAI:ApiKey"] && config.GnaiEndpoint == values.gnai.endpoint
                && config.GnaiAnthropicEndpoint == values.gnai.anthropicEndpoint && config.PrimaryModel == values.gnai.primaryModel
                && string.Join(",", config.FallbackModels.ToArray()) == string.Join(",", values.gnai.fallbackModels)
                && config.FastSummaryModel == values.gnai.fastSummaryModel && !config.HsdEnabled && config.HsdTimeoutSeconds == 19,
                "The XML token was not applied independently of JSON endpoint/model settings.");
        }
        finally
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        var runtime = CmfAssistantConfigService.GetConfig();
        bool enabled = runtime.HsdEnabled;
        try
        {
            runtime.HsdEnabled = false;
            HsdArticleData disabled = HsdPortalService.FetchArticle("123");
            Check(disabled.FetchError == "HSD integration disabled in cmf-assistant-config.json (hsd.enabled=false).",
                "Disabled HSD enrichment did not honor the assistant configuration.");
        }
        finally
        {
            runtime.HsdEnabled = enabled;
        }
    }

    public static void CheckDebugSummaryRecovery()
    {
        string prompt = (string)Invoke("BuildPrompt", "123", "", "Test issue", "open", "", "A driver comparison reproduced the hang.");
        Check(prompt.Contains("1-2 sentence executive Debug Summary") && prompt.Contains("<= 360 characters")
            && prompt.Contains("Do not prioritize one field over the other"),
            "The generation prompt lacks 1-2 sentence budget or no-priority chronology rules.");
        string valid = "Engineers reproduced the hang with driver v32.0.101; candidate fix is available and pending customer verification.";
        int calls = 0;
        Func<string, string> generate = feedback => { calls++; return valid; };
        object[] arguments = { generate, null, null };
        Check((bool)Invoke("TryGenerateValidatedDebugSummary", arguments) && (string)arguments[1] == valid && calls == 1,
            "A valid 1-2 sentence debug summary was changed or requested again.");

        foreach (string invalid in new[] {
            "- Bullet list instead of sentences.",
            "**Status**: The test still hangs.",
            "Per WW49.2: Root cause is still under investigation.",
            "Per sysdebug_forum: Fix is available.",
            "Root cause found. [Suggestion] Retest on next BIOS.",
            new string('a', 490)
        })
        {
            Check(!(bool)Invoke("TryNormalizeDebugSummary", new object[] { invalid, null }),
                "Malformed debug output unexpectedly passed validation: " + invalid);
            calls = 0;
            generate = feedback => {
                calls++;
                if (calls == 1)
                {
                    Check(feedback == null, "The first generation unexpectedly included correction feedback.");
                    return invalid;
                }
                Check(feedback.Contains("FORMAT CORRECTION") && feedback.Contains("1-2 sentence plain-text summary")
                    && feedback.Contains("<= 360 characters") && feedback.Contains("No bullets, no headings, no bold text"),
                    "The corrective generation lost formatting requirements.");
                return valid;
            };
            arguments = new object[] { generate, null, null };
            Check((bool)Invoke("TryGenerateValidatedDebugSummary", arguments) && (string)arguments[1] == valid && calls == 2,
                "An invalid first draft did not recover through one validated regeneration.");
        }

        calls = 0;
        generate = feedback => { calls++; return "- Still a bullet list."; };
        arguments = new object[] { generate, null, null };
        Check(!(bool)Invoke("TryGenerateValidatedDebugSummary", arguments) && calls == 2 && (string)arguments[1] == string.Empty,
            "Repeated invalid drafts escaped validation or exceeded the retry bound.");
        Check(((string)arguments[2]).Contains("not allowed"), "Failed summaries did not report a controlled format reason.");

        calls = 0;
        generate = feedback => { calls++; return null; };
        arguments = new object[] { generate, null, null };
        Check(!(bool)Invoke("TryGenerateValidatedDebugSummary", arguments) && calls == 1 && (string)arguments[1] == string.Empty,
            "A provider failure was retried or replaced with a fabricated summary.");

        calls = 0;
        generate = feedback => { calls++; return calls == 1 ? "- Invalid first draft." : null; };
        arguments = new object[] { generate, null, null };
        Check(!(bool)Invoke("TryGenerateValidatedDebugSummary", arguments) && calls == 2 && (string)arguments[1] == string.Empty,
            "A failed correction exposed an invalid draft or exceeded the retry bound.");
    }

    public static void CheckDebugSummaryEvidenceAndFormatting()
    {
        CheckSightingQualityClassification();
        CheckPortalInfrastructureConfiguration();
        CheckPortalConfigurationSplit();
        CheckAssistantFeatureConfiguration();
        CheckDebugSummaryRecovery();
        string conciseSummary = "The SDR root cause is confirmed as an OS-versus-driver max-brightness mismatch from DID 2.1 (80/500 vs. 240/1100 nits) on driver v32.0.101. Next step is a driver dev review.";
        object[] valid = { "\r\n" + conciseSummary + "\r\n", null };
        Check((bool)Invoke("TryNormalizeDebugSummary", valid), "Valid 1-2 sentence summary with version decimals/abbreviations was rejected.");
        Check((string)valid[1] == conciseSummary, "Valid summary text was unexpectedly altered.");
        foreach (string invalid in new[] {
            "", "- Bullet line.", "* Another bullet.", "**Issue Summary**",
            "# Heading", "Per WW49.2: Fix available.", "According to comments: Pending test.",
            "Status: Open.", "Issue hangs. [Suggestion] Retry test.",
            "Sentence one. Sentence two. Sentence three. Sentence four.",
            new string('x', 490)
        })
        {
            Check(!(bool)Invoke("TryNormalizeDebugSummary", new object[] { invalid, null }),
                "Invalid debug summary was accepted: " + invalid);
        }

        string prompt = (string)Invoke("BuildPrompt", "123", "", "Screen hang", "open", "",
            "Discussion Comment: Driver comparison did not resolve the hang.");
        Check(prompt.Contains("Driver comparison did not resolve the hang."), "Source evidence was omitted.");
        Check(prompt.Contains("Do not prioritize one field over the other"), "No-priority chronology rule was omitted.");
        Check(prompt.Contains("No debugging activity is documented in the available HSD updates."), "Missing-evidence guidance was omitted.");
        Check(prompt.Contains("suspected causes from confirmed root causes"), "Uncertainty guidance was omitted.");
        Check(prompt.Contains("NEVER mention field names or use attribution prefixes"), "No-attribution rule was omitted.");
        Check(prompt.Contains("No Markdown bullets, no headings, no bold text, no [Suggestion] lines"), "Plain-text output rule was omitted.");

        string forumEntries = "WW49.2: Latest driver tested.\nWW48.5: Repro confirmed.\nWW47.4: Logs collected.\nWW46.3: BIOS updated.\nWW45.2: Initial triage.\nWW44.1: Sighting opened.\nWW43.1: Very old entry.";
        HsdArticleData article = new HsdArticleData {
            FetchSuccess = true, ArticleId = "123", UpdatedDate = "2026-10-28",
            SysdebugForum = forumEntries, FixDescription = "Candidate fix in driver v32.0.101.",
            Comments = new List<string> { "[2026-11-30T10:00:00Z] Verification remains pending." }
        };
        string context = HsdPortalService.FormatForDebugSummary(article, "Current Sighting 123");
        Check(context.Contains("Sysdebug Forum (latest entries):") && context.Contains("WW49.2: Latest driver tested.")
            && !context.Contains("WW43.1: Very old entry."),
            "FormatForDebugSummary did not retain the latest 6 WW entries from sysdebug_forum.");
        Check(context.Contains("Discussion Comment #1 (newest):") && context.Contains("Verification remains pending."), "Discussion comments were omitted or lacked newest-first labeling.");
        Check(HsdPortalService.FormatForDebugSummary(new HsdArticleData(), "Missing") == "",
            "An unavailable article was treated as evidence.");
        HsdArticleData emptyForumArticle = new HsdArticleData {
            FetchSuccess = true, ArticleId = "124", SysdebugForum = "",
            Comments = new List<string> { "[2026-12-01T10:00:00Z] Repro on RVP." }
        };
        string emptyForumContext = HsdPortalService.FormatForDebugSummary(emptyForumArticle, "Current Sighting 124");
        Check(!emptyForumContext.Contains("Sysdebug Forum") && emptyForumContext.Contains("Repro on RVP."),
            "Empty sysdebug_forum should fall back cleanly to comments only.");

        // Verify 5-day staleness note calculation
        string staleNote = (string)Invoke("BuildStalenessNote", (DateTimeOffset?)DateTimeOffset.UtcNow.AddDays(-8));
        Check(staleNote.Contains("older than 5 days") && staleNote.Contains("8 days ago"),
            "Staleness note was not generated for activity older than 5 days: " + staleNote);
        string freshNote = (string)Invoke("BuildStalenessNote", (DateTimeOffset?)DateTimeOffset.UtcNow.AddDays(-2));
        Check(string.IsNullOrEmpty(freshNote), "Recent activity (<= 5 days) should not produce a staleness note: " + freshNote);

        string debugRetrieval = (string)typeof(HsdPortalService).GetMethod("BuildDebugHsdPrompt", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { "123" });
        Check(debugRetrieval.Contains("newest ten") && debugRetrieval.Contains("sysdebug_forum"),
            "The debug retrieval prompt did not request sysdebug_forum and newest ten comments.");

        var parsed = new HsdArticleData { Comments = new List<string>() };
        var comments = new ArrayList {
            new Hashtable { {"text", "Older comparison."}, {"updated_date", "2026-10-25T10:00:00Z"} },
            new Hashtable { {"text", "2020-01-01 is the build date; the latest test still hangs."}, {"updated_date", "2026-11-03T10:00:00Z"} },
            new Hashtable { {"text", "New driver did not reproduce the hang."}, {"updated_date", "2026-11-02T10:00:00Z"} },
            new Hashtable { {"text", "FORUM_CHANGE_SENTINEL"}, {"field", "client_platf.bug.sysdebug_forum"}, {"updated_date", "2026-11-04"} }
        };
        var mergeComments = typeof(HsdPortalService).GetMethod("MergeDebugComments", BindingFlags.NonPublic | BindingFlags.Static);
        mergeComments.Invoke(null, new object[] { comments, parsed });
        Check(parsed.Comments.Count == 3 && parsed.Comments[0].StartsWith("[2026-11-03T10:00:00Z]"),
            "Comments were not ordered by their own timestamps.");
        Check(parsed.Comments[1].Contains("New driver"), "Recent results were superseded by older evidence.");
        mergeComments.Invoke(null, new object[] { new ArrayList { "An undated comment mentions 2026-11-05 in its body." }, parsed });
        Check(parsed.DebugEvidenceLimitation.Contains("undated"), "Undated activity was assigned an invented chronology.");
        var many = new ArrayList();
        for (int day = 1; day <= 12; day++) many.Add(new Hashtable {
            {"text", new string('x', 700) + " Day " + day},
            {"updated_date", "2026-10-" + day.ToString("00") + "T10:00:00Z"}
        });
        var recent = new HsdArticleData { Comments = new List<string>() };
        mergeComments.Invoke(null, new object[] { many, recent });
        Check(recent.Comments.Count == 10 && recent.Comments[0].EndsWith("Day 12") && recent.Comments[9].EndsWith("Day 3"),
            "The newest ten debug comments were not retained.");
        Check(recent.Comments[0].Length > 700, "Debug comments were truncated unexpectedly.");
        var shared = new HsdArticleData { Comments = new List<string>() };
        typeof(HsdPortalService).GetMethod("ParseInlineComments", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { new Hashtable { {"comments", many} }, shared, false, null });
        Check(shared.Comments.Count == 12 && shared.Comments[0].EndsWith("Day 1"),
            "The shared comment parser did not retain inline comments within MaxComments.");

        // Verify string-typed HSDES inline comments ("++++<id> <author>" oldest-first, non-incremental IDs, HTML tags, exact version preservation)
        var inlineBlocks = new System.Text.StringBuilder();
        string[] nonIncrementalIds = { "1668030985", "1567412544", "1668038509", "1567413255", "1668042281", "1567418810",
            "1668050001", "1567419900", "1668051111", "1567420000", "1668052222", "1567421469" };
        for (int idx = 0; idx < nonIncrementalIds.Length; idx++)
        {
            inlineBlocks.AppendLine("++++" + nonIncrementalIds[idx] + " engineer" + (idx + 1));
            if (idx == nonIncrementalIds.Length - 1)
            {
                inlineBlocks.AppendLine("<div><p>Tested&nbsp;driver <b>v32.0.101.9094</b>, IFWI <code>W7CN07WW-FVT2</code>, FW 0x1A2B, path \\\\share\\drop\\fix_v2.bin &lt;10% repro; contact <dev@intel.com>.</p><style>.x{color:red}</style></div>");
            }
            else
            {
                inlineBlocks.AppendLine("<p>Update #" + (idx + 1) + " from log check.</p>");
            }
        }
        var inlineStringArticle = new HsdArticleData { FetchSuccess = true, Comments = new List<string>() };
        Func<string, DateTimeOffset?> oldestFirstTimestamps = cid =>
            cid == "1668030985" ? (DateTimeOffset?)new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero)
            : cid == "1567421469" ? (DateTimeOffset?)new DateTimeOffset(2026, 12, 3, 16, 18, 43, TimeSpan.Zero)
            : null;
        typeof(HsdPortalService).GetMethod("ParseInlineComments", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { new Hashtable { {"comments", inlineBlocks.ToString()} }, inlineStringArticle, true, oldestFirstTimestamps });
        Check(inlineStringArticle.Comments.Count == 10,
            "String-typed inline comments should retain the latest 10 blocks for debug summary (got " + inlineStringArticle.Comments.Count + ").");
        Check(inlineStringArticle.Comments[0].StartsWith("[2026-12-03T16:18:43Z] [engineer12]: ")
            && inlineStringArticle.Comments[0].Contains("v32.0.101.9094")
            && inlineStringArticle.Comments[0].Contains("W7CN07WW-FVT2")
            && inlineStringArticle.Comments[0].Contains("0x1A2B")
            && inlineStringArticle.Comments[0].Contains("\\\\share\\drop\\fix_v2.bin")
            && inlineStringArticle.Comments[0].Contains("<10%")
            && inlineStringArticle.Comments[0].Contains("<dev@intel.com>")
            && !inlineStringArticle.Comments[0].Contains("<div>")
            && !inlineStringArticle.Comments[0].Contains("color:red"),
            "Latest string-typed inline comment lost versions/paths, timestamp stamp, or failed to strip HTML: " + inlineStringArticle.Comments[0]);
        Check(inlineStringArticle.Comments[9].StartsWith("[engineer3]: "),
            "Oldest-first reversal did not select the 10 newest comments (10th was: " + inlineStringArticle.Comments[9] + ").");
        DateTimeOffset inlineLatestDate;
        Check(HsdPortalService.TryExtractLatestDebugActivityDate(inlineStringArticle, out inlineLatestDate)
            && inlineLatestDate.Year == 2026 && inlineLatestDate.Month == 12 && inlineLatestDate.Day == 3,
            "Stamped comment_id timestamp on inline comments should drive TryExtractLatestDebugActivityDate for 5-day staleness.");

        // Verify flipped newest-first inline string comments (no dates in text) are NOT reversed when comment_id timestamps show first > last
        string flippedNewestFirstInline = "++++1567421469 eng_new\nLatest fix validated on IFWI 1.2.3.\n++++1668030985 eng_old\nInitial triage started.";
        var newestFirstArticle = new HsdArticleData { FetchSuccess = true, Comments = new List<string>() };
        typeof(HsdPortalService).GetMethod("ParseInlineComments", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { new Hashtable { {"comments", flippedNewestFirstInline} }, newestFirstArticle, true, oldestFirstTimestamps });
        Check(newestFirstArticle.Comments.Count == 2 && newestFirstArticle.Comments[0].StartsWith("[2026-12-03T16:18:43Z] [eng_new]: "),
            "Newest-first inline comments verified by comment_id timestamps must not be reversed: " + newestFirstArticle.Comments[0]);

        // Verify internal_summary applies ONLY to promoted tickets, handles JSON arrays, and FormatForDebugSummary excludes fix_description
        var promotedParsed = new HsdArticleData { FetchSuccess = true, ArticleId = "14029217152", Comments = new List<string>() };
        string promotedJson = "{\"data\":[{\"id\":\"14029217152\",\"status\":\"open\",\"fix_description\":\"Fix in branch\",\"ip_sw_graphics.bug.internal_summary\":[\"[Sysdebug Update WW49.4]: HDR brightness mismatch confirmed.\",\"Panel B target=1100nits.\"]}]}";
        typeof(HsdPortalService).GetMethod("ParseArticleJson", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { promotedJson, promotedParsed });
        Check(string.IsNullOrEmpty(promotedParsed.SysdebugForum)
            && promotedParsed.InternalSummary.Contains("HDR brightness mismatch confirmed")
            && promotedParsed.InternalSummary.Contains("Panel B target=1100nits"),
            "Array-typed *.internal_summary should be captured into InternalSummary without polluting SysdebugForum.");
        string asPrimary = HsdPortalService.FormatForDebugSummary(promotedParsed, "Current Sighting 14029217152", false);
        string asPromoted = HsdPortalService.FormatForDebugSummary(promotedParsed, "Promoted Ticket 14029217152", true);
        Check(!asPrimary.Contains("HDR brightness mismatch") && !asPrimary.Contains("Fix in branch"),
            "Primary sightings must not use internal_summary or fix_description in debug summary.");
        Check(asPromoted.Contains("Internal Summary (latest entries):")
            && asPromoted.Contains("HDR brightness mismatch confirmed")
            && !asPromoted.Contains("Fix in branch"),
            "Promoted tickets should use internal_summary when sysdebug_forum is absent and exclude fix_description.");
        DateTimeOffset promotedWwDate;
        Check(HsdPortalService.TryExtractLatestDebugActivityDate(promotedParsed, out promotedWwDate, true),
            "Bracketed WW tag inside promoted internal_summary should be recognized for staleness calculation.");

        string followUpPrompt = (string)Invoke("BuildFollowUpPrompt", "123", "", "Hang", "open", "sysdebug-info",
            context, "- Previous finding.", "What was tried?");
        Check(followUpPrompt.Contains("What was tried?") && followUpPrompt.Contains("Issue ID: 123"),
            "Issue details follow-up prompt was malformed.");

        MethodInfo dupMethod = typeof(CmfRecommendationService).GetMethod("HasDuplicateIssueEvidence", BindingFlags.NonPublic | BindingFlags.Static, null,
            new Type[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(string).MakeByRefType() }, null);
        object[] dupArgs = new object[] { "14028813189", "Hang issue", "cmf_ask", "Blocks test", "Discussion Comments:\n[1] Marked as duplicate of 14028999999", null };
        Check(!(bool)dupMethod.Invoke(null, dupArgs) && string.IsNullOrEmpty((string)dupArgs[5]),
            "Comment-only duplicate speculation was treated as an explicit merge reference.");
        dupArgs[4] = "Merge ID: 14028999999";
        Check((bool)dupMethod.Invoke(null, dupArgs) && ((string)dupArgs[5]).Contains("14028999999"),
            "An explicit merge reference was not detected.");
        dupArgs[4] = "Merge ID: 14028813189";
        Check(!(bool)dupMethod.Invoke(null, dupArgs), "A self-reference was treated as a merged sighting.");
    }

    public static void Main()
    {
        CheckDebugSummaryEvidenceAndFormatting();
        var assistantConfig = CmfAssistantConfigService.GetConfig();
        assistantConfig.HsdEnabled = false;
        assistantConfig.GnaiEndpoint = "REPLACE_TEST_ENDPOINT";
        Check(AiSummaryService.GenerateIssueSummary(null).Success == false, "Invalid requests succeeded.");
        AiSummaryResponse unavailable = AiSummaryService.GenerateIssueSummary(new AiSummaryRequest {
            IssueId = "123", Title = "Screen hang", ContextDetails = "Promoted ID: 456"
        });
        Check(!unavailable.Success && !unavailable.UsedFallback && string.IsNullOrEmpty(unavailable.Summary)
            && unavailable.Message.Contains("HSD Live API retrieval failed"),
            "HSD retrieval failure must surface an explicit error instead of fabricating a summary: " + unavailable.Message);

        MethodInfo snapMethod = typeof(CmfRecommendationService).GetMethod("FormatSnappedFivePointScore", BindingFlags.NonPublic | BindingFlags.Static);
        Check((string)snapMethod.Invoke(null, new object[] { 86 }) == "3.25", "Score 86/100 (3.44/4) must stay in CMF_REVIEW band (3.25/4, below 3.50).");
        Check((string)snapMethod.Invoke(null, new object[] { 88 }) == "3.5", "Score 88/100 (3.52/4) must snap to 3.5 in CMF_OK band.");
        Check((string)snapMethod.Invoke(null, new object[] { 65 }) == "2.5", "Score 65/100 (2.60/4) must snap to 2.5 in CMF_REJECT band.");

        MethodInfo humanizeMethod = typeof(CmfRecommendationService).GetMethod("HumanizeOccurrenceCategory", BindingFlags.NonPublic | BindingFlags.Static);
        Check((string)humanizeMethod.Invoke(null, new object[] { "very_sporadic_<10%" }) == "Rare (<10% of tries)", "Raw reproducibility enum was not humanized.");

        MethodInfo normNarrativeMethod = typeof(CmfRecommendationService).GetMethod("NormalizeCmfRecommendationNarrative", BindingFlags.NonPublic | BindingFlags.Static);
        string cleanedNarrative = (string)normNarrativeMethod.Invoke(null, new object[] { "- **AI Recommendation (*CMF_REVIEW*):** Keep in *CMF_REVIEW* while testing patch." });
        Check(cleanedNarrative == "**AI Recommendation:** Keep in **CMF_REVIEW** while testing patch.", "AI Recommendation label or stray single-asterisk around CMF_REVIEW was not normalized: " + cleanedNarrative);

        string cleanedImpact = (string)Invoke("CleanupSightingImpactSummary", "- **Validation & customer blockage:** Customer FVT sign-off is blocked by the system hang.\n- Issue is rarer or 1/12 prototypes.\n- **Real-world & program risk:** End users could lose unsaved work if the laptop freezes during normal use.");
        Check(!cleanedImpact.Contains("prototypes") && !cleanedImpact.Contains("rarer"), "Occurrence/prototype-count line was not stripped from Impact Summary: " + cleanedImpact);

        string hyphenImpact = (string)Invoke("CleanupSightingImpactSummary", "- **Validation & customer blockage:** Lenovo's HLK FVT System - PNP (disable/enable) with IO Before/After reliability test is blocked by BSOD 0x50 and is treated as a showstopper.\n- **Real-world & program risk:** End users could hit a blue-screen crash during device reconnect.");
        Check(hyphenImpact.Contains("System - PNP (disable/enable)"), "Hyphen inside 'System - PNP' was split into a separate bullet: " + hyphenImpact);

        string cleanedDesc = (string)Invoke("CleanupSightingDescription", "Running System - PNP test causes a 0x50 BSOD.\n\n- **Root cause & lab repro:** Memory dumps show a use-after-free in IntcSSDW.sys (IntcSSDW.sys; Bugcheck 0x50; freed obj ffff908426dd0cd0).\n- **Current fix status:** Patch pending.", "Title", "");
        Check(cleanedDesc.Contains("IntcSSDW.sys") && !cleanedDesc.Contains("ffff908426dd0cd0"), "Hex memory pointer was not stripped from Problem Description: " + cleanedDesc);
        Check(cleanedDesc.Contains("**Repro details:**") && !cleanedDesc.Contains("Root cause & lab repro"), "Repro Details label was not normalized: " + cleanedDesc);
        Check(!cleanedDesc.Contains("Current fix status") && !cleanedDesc.Contains("Patch pending"), "Fix status bullet was not removed from Problem Description: " + cleanedDesc);
        Check(cleanedDesc.Contains("Recovery not documented"), "Missing recovery was not defaulted to 'Recovery not documented': " + cleanedDesc);

        string descPrompt = (string)Invoke("BuildSightingDescriptionPrompt", "14028965450", "Flicker issue", "Context");
        Check(descPrompt.Contains("**Repro details:**") && descPrompt.Contains("reproduction details") && descPrompt.Contains("Do NOT repeat the problem statement and do NOT include debug analysis") && !descPrompt.Contains("Root cause & lab repro") && !descPrompt.Contains("**Current fix status:**"), "Description prompt did not update to strictly reproduction details only.");

        // Verify Repro details strips debug analysis / instruction-fetch / root-cause sentences (Sighting 14028740117 screenshot)
        string strippedReproDesc = (string)Invoke("CleanupSightingDescription",
            "[Platform] WinPVT-MeatGrinder+Direct3D+AC/DC cycling triggers 0xA BSOD (IRQL_NOT_LESS_OR_EQUAL) on HP NVL-H Graham units.\n\n" +
            "- **Frequency & recovery:** Fails 3-5 of 15 units per test cycle; recovery not documented.\n" +
            "- **Repro details:** RVP repro: No; customer units reproduce on pure OS 26H1 builds 28020.2731 and 28020.2818 but not on earlier or later builds. Debug analysis indicates P-core instruction-fetch anomaly where a frequently-jumped-to compare-and-branch instruction (cmp rbx,rdi in nt!MiFindSuitableLookasideReplacement) spans two 64-byte cache lines only in failing builds, suggesting CPU front-end defect rather than memory corruption (in promoted issue 15020064833).",
            "0xA BSOD", "Component: Platform\nRVP Platform Debug Details: No");
        Check(strippedReproDesc.Contains("customer units reproduce on pure OS 26H1 builds") && !strippedReproDesc.Contains("Debug analysis indicates") && !strippedReproDesc.Contains("instruction-fetch anomaly"), "Debug analysis sentence was not stripped from Repro details: " + strippedReproDesc);

        string conflictDesc = (string)Invoke("CleanupSightingDescription",
            "Plugging/unplugging the power adapter while FurMark runs causes a full-screen flicker.\n\n" +
            "- **What happens & recovery:** Whole-screen flicker on adapter plug/unplug during FurMark; customer saw frequent failures (~50-90%); closing FurMark stops the issue.\n" +
            "- **Root cause & lab repro:** Reproduced on the Lenovo Y712P customer unit but not on RVP; a display Pipe A underrun was observed.\n" +
            "- **Current fix status:** ETL collection and RVP validation are pending.",
            "Flicker", "");
        Check(!conflictDesc.Contains("Whole-screen flicker on adapter plug/unplug"), "Redundant opening symptom clause was not stripped from first bullet: " + conflictDesc);
        Check(conflictDesc.Contains("Status unclear") && !conflictDesc.Contains("but not on RVP"), "Conflicting RVP repro statement was not reconciled: " + conflictDesc);

        string fixPrompt = (string)Invoke("BuildSightingFixStatusPrompt", "14028965450", "Flicker issue", "Context");
        Check(fixPrompt.Contains("**Fix & workaround:**") && fixPrompt.Contains("**Validation status:**") && fixPrompt.Contains("Promoted Issue"), "Fix status prompt is missing expected labels or promoted issue attribution.");
        string cleanedFix = (string)Invoke("CleanupSightingFixStatus", "- **Fix & workaround:** Disabling FeatureTestControl suppresses the flicker.\n- **Validation status:** ETL collection and RVP validation are pending.", "");
        Check(cleanedFix.Contains("**Fix & workaround:**") && cleanedFix.Contains("**Validation status:**"), "Fix status cleanup failed: " + cleanedFix);

        string qiraDesc = (string)Invoke("CleanupSightingDescription",
            "Saying \"hey Qira\" sometimes fails to wake the Qira app.\n\n" +
            "- **Frequency & recovery:** Happens about 2 of 7 cycles; status unclear on recovery - one note says reboot unit, other notes list Recovery not documented.\n" +
            "- **Repro details:** Reproduced on customer UUTs.",
            "[Client][Lenovo][Huaqin][Flex_7i][NVL][Win11_26H1][FVT] Say \"hey Qira\", there're two cases that Qira app may not be waken up.(FR:2/2UUTs,2/7Cycles).",
            "Problem Description: 7. Frequency of Occurrence: 1/1UUTs,2/3Cycles");
        Check(qiraDesc.Contains("2/2UUTs,2/7Cycles") && qiraDesc.Contains("1/1UUTs,2/3Cycles"), "Conflicting UUT/cycle counts between title and description were not recorded: " + qiraDesc);
        Check(qiraDesc.Contains("recovery requires reboot unit") && !qiraDesc.Contains("Recovery not documented"), "Documented reboot recovery was contradicted by Recovery not documented: " + qiraDesc);

        MethodInfo normRuleMethod = typeof(CmfRecommendationService).GetMethod("NormalizeModelMetricEvaluation", BindingFlags.NonPublic | BindingFlags.Static);
        CmfRecommendationRuleScore rRule = new CmfRecommendationRuleScore {
            RuleId = "R", RuleName = "Recovery", Score = "3",
            Evaluation = "Contributing factor: Requires driver update/retest. Evidence: Recovery NA and please retest with ISST WZS 45.1.0.402."
        };
        normRuleMethod.Invoke(null, new object[] { rRule, "Recovery Mechanism: reboot unit" });
        Check(!rRule.Evaluation.Contains("driver update/retest") && rRule.Evaluation.Contains("Requires system reboot"), "Software update/retest was not replaced with runtime recovery on R metric: " + rRule.Evaluation);

        MethodInfo sqaFallbackMethod = typeof(CmfRecommendationService).GetMethod("BuildFallbackSightingQualityAssessment", BindingFlags.NonPublic | BindingFlags.Static);
        SightingQualityAssessmentResponse sqaResp = (SightingQualityAssessmentResponse)sqaFallbackMethod.Invoke(null, new object[] {
            "14028995309",
            "[Client][Lenovo] Qira issue (FR:2/2UUTs,2/7Cycles)",
            "audio", "Blocks Qira test", "", "no", "frequently_50%-90%", "lenovo", "owner",
            "Problem Description: 7. Frequency of Occurrence 1/1UUTs,2/3Cycles"
        });
        SightingQualityFieldAssessment occField = sqaResp.Fields.Find(f => f.FieldName == "Reproducibility / Failure Rate");
        Check(occField != null && occField.Status == "Conflicting" && occField.Evidence.Contains("2/2UUTs,2/7Cycles") && occField.Evidence.Contains("1/1UUTs,2/3Cycles"), "SQA did not flag conflicting UUT/cycle counts between title and description.");

        // Verify unified JSON configuration service & Anthropic/OpenAI endpoint routing
        CmfAssistantUnifiedConfig unifiedCfg = CmfAssistantConfigService.GetConfig();
        Check(unifiedCfg != null && unifiedCfg.ScaleMax == 4 && unifiedCfg.CmfOkMinScore == 3.50 && unifiedCfg.CmfReviewMinScore == 2.75 && !string.IsNullOrEmpty(unifiedCfg.CompiledRulesText), "Unified JSON configuration failed to load 4-point scoring rules.");
        Check(CmfAssistantConfigService.ResolveGnaiEndpointForModel("https://gnai.intel.com/api/providers/openai/v1/chat/completions", "claude-4-5-sonnet") == "https://gnai.intel.com/api/providers/anthropic/v1/messages", "Claude Sonnet did not route to GNAI Anthropic endpoint.");
        Check(CmfAssistantConfigService.ResolveGnaiEndpointForModel("https://gnai.intel.com/api/providers/openai/v1/chat/completions", "claude-4-5-haiku") == "https://gnai.intel.com/api/providers/anthropic/v1/messages", "Claude Haiku did not route to GNAI Anthropic endpoint.");
        Check(CmfAssistantConfigService.ResolveGnaiEndpointForModel("https://gnai.intel.com/api/providers/anthropic/v1/messages", "gpt-5-mini") == "https://gnai.intel.com/api/providers/openai/v1/chat/completions", "gpt-5-mini did not route to GNAI OpenAI endpoint.");

        // Verify 4-Point Gating Guardrails (B<=2 or D<=2 cap at CMF_REVIEW, and B=4/CX=4/D=4 High Normal-Flow UX Exception as CMF_OK)
        MethodInfo resolveDispMethod = typeof(CmfRecommendationService).GetMethod("ResolveCmfDisposition", BindingFlags.NonPublic | BindingFlags.Static, null, new Type[] { typeof(string), typeof(int), typeof(int), typeof(List<CmfRecommendationRuleScore>), typeof(string), typeof(string), typeof(string), typeof(string), typeof(string) }, null);
        List<CmfRecommendationRuleScore> uxExceptionRules = new List<CmfRecommendationRuleScore> {
            new CmfRecommendationRuleScore { RuleId = "S", RuleName = "Severity", Score = "3", Evaluation = "Contributing factor: Persistent display flicker. Evidence: flicker" },
            new CmfRecommendationRuleScore { RuleId = "O", RuleName = "Occurrence", Score = "4", Evaluation = "Contributing factor: Every time (100% repro). Evidence: 100%" },
            new CmfRecommendationRuleScore { RuleId = "D", RuleName = "Detection", Score = "4", Evaluation = "Contributing factor: Triggered on boot to desktop. Evidence: desktop" },
            new CmfRecommendationRuleScore { RuleId = "R", RuleName = "Recovery", Score = "4", Evaluation = "Contributing factor: Requires system reboot. Evidence: reboot" },
            new CmfRecommendationRuleScore { RuleId = "B", RuleName = "Business Impact", Score = "4", Evaluation = "Contributing factor: Blocks customer FVT validation. Evidence: FVT" },
            new CmfRecommendationRuleScore { RuleId = "CX", RuleName = "Customer Experience", Score = "4", Evaluation = "Contributing factor: Core display unusable. Evidence: display" }
        };
        string uxDisp = (string)resolveDispMethod.Invoke(null, new object[] { "CMF_OK", 95, 88, uxExceptionRules, "111", "Display flicker", "cmf_ask", "Blocks FVT", "" });
        Check(uxDisp == "CMF_OK", "High normal-flow UX exception (S=3, O=4, D=4, R=4, B=4, CX=4 -> 3.80/4) did not qualify as CMF_OK: " + uxDisp);

        List<CmfRecommendationRuleScore> guardrailCapRules = new List<CmfRecommendationRuleScore> {
            new CmfRecommendationRuleScore { RuleId = "S", RuleName = "Severity", Score = "4", Evaluation = "Contributing factor: System blue-screen crash. Evidence: BSOD" },
            new CmfRecommendationRuleScore { RuleId = "O", RuleName = "Occurrence", Score = "4", Evaluation = "Contributing factor: Every time (100% repro). Evidence: 100%" },
            new CmfRecommendationRuleScore { RuleId = "D", RuleName = "Detection", Score = "2", Evaluation = "Contributing factor: Single app button click. Evidence: button" },
            new CmfRecommendationRuleScore { RuleId = "R", RuleName = "Recovery", Score = "4", Evaluation = "Contributing factor: Requires system reboot. Evidence: reboot" },
            new CmfRecommendationRuleScore { RuleId = "B", RuleName = "Business Impact", Score = "2", Evaluation = "Contributing factor: Low business exposure. Evidence: isolated" },
            new CmfRecommendationRuleScore { RuleId = "CX", RuleName = "Customer Experience", Score = "4", Evaluation = "Contributing factor: Laptop becomes unusable. Evidence: BSOD" }
        };
        string capDisp = (string)resolveDispMethod.Invoke(null, new object[] { "CMF_OK", 90, 88, guardrailCapRules, "222", "Single app BSOD", "cmf_ask", "Isolated", "" });
        Check(capDisp == "CMF_REVIEW", "Low business or narrow trigger guardrail (B=2, D=2) did not cap disposition at CMF_REVIEW: " + capDisp);

        // Verify 5-Tag Model: CMF_DUPLICATE for duplicate ticket and CMF_INCOMPLETE when core metrics are missing (Guardrail #3)
        string dupDisp = (string)resolveDispMethod.Invoke(null, new object[] { "CMF_OK", 90, 88, uxExceptionRules, "14028813189", "Hang issue", "cmf_ask", "Blocks test", "Discussion Comments:\n[1] Marked as duplicate of 14028999999" });
        Check(dupDisp == "CMF_DUPLICATE", "Duplicate ticket mention should resolve to CMF_DUPLICATE in 5-Tag Model: " + dupDisp);

        MethodInfo singlePassMethod = typeof(CmfRecommendationService).GetMethod("BuildSinglePassAlignedReasoning", BindingFlags.NonPublic | BindingFlags.Static);
        string dupReasoning = (string)singlePassMethod.Invoke(null, new object[] {
            "CMF_DUPLICATE", "CMF_DUPLICATE", "", uxExceptionRules, "Hang issue", "graphics", "Blocks test", "always_100%", "Discussion Comments:\n[1] Marked as duplicate of 14028999999", "No"
        });
        Check(dupReasoning.Contains("**CMF_DUPLICATE**") && dupReasoning.Contains("14028999999"), "CMF_DUPLICATE reasoning did not state duplicate ticket ID: " + dupReasoning);

        List<CmfRecommendationRuleScore> lowIncompleteRules = new List<CmfRecommendationRuleScore> {
            new CmfRecommendationRuleScore { RuleId = "S", RuleName = "Severity", Score = "2", Evaluation = "Contributing factor: Minor UI glitch. Evidence: glitch" },
            new CmfRecommendationRuleScore { RuleId = "O", RuleName = "Occurrence", Score = "1", Evaluation = "Contributing factor: Occurrence details not stated. Evidence: missing evidence" },
            new CmfRecommendationRuleScore { RuleId = "D", RuleName = "Detection", Score = "2", Evaluation = "Contributing factor: Corner-case flow. Evidence: test" },
            new CmfRecommendationRuleScore { RuleId = "R", RuleName = "Recovery", Score = "2", Evaluation = "Contributing factor: Recovery not documented. Evidence: missing evidence" },
            new CmfRecommendationRuleScore { RuleId = "B", RuleName = "Business Impact", Score = "1", Evaluation = "Contributing factor: Business impact details not stated. Evidence: missing evidence" },
            new CmfRecommendationRuleScore { RuleId = "CX", RuleName = "Customer Experience", Score = "2", Evaluation = "Contributing factor: Minimal user impact. Evidence: minor" }
        };
        string incompDisp = (string)resolveDispMethod.Invoke(null, new object[] { "CMF_INCOMPLETE", 40, 88, lowIncompleteRules, "333", "Minor glitch", "cmf_ask", "", "" });
        Check(incompDisp == "CMF_INCOMPLETE", "Missing core metrics should resolve to CMF_INCOMPLETE in 5-Tag Model: " + incompDisp);
        string incompReasoning = (string)singlePassMethod.Invoke(null, new object[] {
            "CMF_INCOMPLETE", "CMF_INCOMPLETE", "", lowIncompleteRules, "Minor glitch", "graphics", "", "", "", "No"
        });
        Check(incompReasoning.Contains("**CMF_INCOMPLETE**") && incompReasoning.Contains("Occurrence") && incompReasoning.Contains("Recovery"), "CMF_INCOMPLETE reasoning did not list incomplete metrics: " + incompReasoning);

        // Verify Component in opening sentence, preservation of sentences ending in 'platform.', & strict Yes/No RVP repro prefix
        string compRvpDesc = (string)Invoke("CleanupSightingDescription",
            "[Common.sw.win-driverAudio DSP] [Audio DSP] Saying \"hey Qira\" fails to wake the Qira app on the Lenovo Flex_7i NVL platform.\n\n- **Frequency & recovery:** Frequent; closing app recovers.\n- **Repro details:** RVP repro: Not applicable; reproduced on customer unit.",
            "Flicker",
            "Component: platform.Common.sw.win-driver\nComponent: Audio DSP\nRVP Platform Debug Details: NA");
        Check(compRvpDesc.StartsWith("[Audio DSP] Saying \"hey Qira\"") && !compRvpDesc.Contains("Common.sw.win-driver"), "Opening sentence had duplicate or raw win-driver component prefix: " + compRvpDesc);
        Check(compRvpDesc.Contains("RVP repro: No;") && !compRvpDesc.Contains("Not applicable"), "RVP repro was not normalized to strict Yes/No: " + compRvpDesc);

        // Verify Promoted ID extraction
        string extractedPromoted = AiSummaryService.ExtractPromotedIdFromContext("14028995309", "Discussion: This issue is promoted to sfip: https://hsdes.intel.com/appstore/article-one/#/15020108437");
        Check(extractedPromoted == "15020108437", "Promoted ID was not extracted from context: " + extractedPromoted);
        Check(AiSummaryService.ExtractPromotedIdFromContext("14028995309", "Promoted ID: N/A") == "NA", "Missing promoted ID did not default to NA.");

        // Verify duplicate CMF_REVIEW tag stripping, next-steps replacement with justification, and mandatory RVP repro mention in reasoning
        List<CmfRecommendationRuleScore> sampleRules = new List<CmfRecommendationRuleScore> {
            new CmfRecommendationRuleScore { RuleId = "S", RuleName = "Severity", Score = "3", Evaluation = "Contributing factor: Momentary full-screen flicker. Evidence: flicker" },
            new CmfRecommendationRuleScore { RuleId = "O", RuleName = "Occurrence", Score = "4", Evaluation = "Contributing factor: Frequent (50-90% of tries). Evidence: frequent" },
            new CmfRecommendationRuleScore { RuleId = "D", RuleName = "Detection", Score = "4", Evaluation = "Contributing factor: AC adapter plug/unplug. Evidence: plug" },
            new CmfRecommendationRuleScore { RuleId = "R", RuleName = "Recovery", Score = "3", Evaluation = "Contributing factor: Requires closing FurMark. Evidence: close" },
            new CmfRecommendationRuleScore { RuleId = "B", RuleName = "Business Impact", Score = "4", Evaluation = "Contributing factor: Blocks validation stress test. Evidence: block" },
            new CmfRecommendationRuleScore { RuleId = "CX", RuleName = "Customer Experience", Score = "4", Evaluation = "Contributing factor: Disrupts normal display use. Evidence: display" }
        };
        string alignedReasoning = (string)singlePassMethod.Invoke(null, new object[] {
            "CMF_OK", "CMF_OK",
            "- **Key risk drivers:** Display flickers on AC plug.\n- **Score tradeoff:** High severity and business urgency.\n- **AI Recommendation ([CMF_OK]):** CMF_OK: Confirm true reproducibility and attach fail videos plus display ETL for pass and fail.",
            sampleRules, "Title", "graphics", "Blocks test", "frequently_50%-90%", "Repro On RVP: Yes", "Yes"
        });
        Check(!alignedReasoning.Contains("([CMF_OK])") && !alignedReasoning.Contains("CMF_OK: Confirm") && alignedReasoning.Contains("because") && alignedReasoning.IndexOf("reproduced on RVP", StringComparison.OrdinalIgnoreCase) >= 0, "Duplicate CMF tag, next-step sentence, or mandatory RVP repro mention failed: " + alignedReasoning);

        // Verify RVP repro = No / NA handling in CMF_OK reasoning (preserves CMF_OK and explicitly states RVP repro: No)
        string rvpNoReasoning = (string)singlePassMethod.Invoke(null, new object[] {
            "CMF_OK", "CMF_OK",
            "- **Key risk drivers:** Display flickers on AC plug.\n- **Score tradeoff:** High severity and business urgency.\n- **AI Recommendation:** Approve as **CMF_OK** because this reproducible failure blocks customer validation.",
            sampleRules, "Title", "graphics", "Blocks test", "frequently_50%-90%", "Repro On RVP: NA", "NA"
        });
        Check(rvpNoReasoning.Contains("**CMF_OK**") && rvpNoReasoning.IndexOf("RVP repro: No", StringComparison.OrdinalIgnoreCase) >= 0, "RVP repro = NA/No was not explicitly noted in CMF_OK reasoning: " + rvpNoReasoning);

        CmfFeedbackSubmitResponse fb1 = CmfFeedbackMemoryService.RecordFeedback("9990001", "Display flicker on desktop", "iGFX", "CMF_REVIEW", "CMF_OK", false, "Persistent desktop flicker blocks daily use");
        CmfFeedbackSubmitResponse fb2 = CmfFeedbackMemoryService.RecordFeedback("9990001", "Display flicker on desktop", "iGFX", "CMF_OK", "CMF_OK", true, "Confirmed CMF_OK scenario");
        Check(fb1.Success && fb2.Success && fb2.TotalRecordedCount == fb1.TotalRecordedCount + 1, "Submitting feedback on the same sighting ID overwrote the previous entry instead of appending a new scenario entry.");
        string scenarioContext = CmfFeedbackMemoryService.BuildFewShotFeedbackContext("iGFX", "Display flicker");
        Check(scenarioContext.Contains("LEARNED REVIEWER SCENARIO LOG") && scenarioContext.Contains("Scenario #1"), "Few-shot feedback context was not formatted as a scenario learning log: " + scenarioContext);

        // Run unit-test-only Critique Audit across all generated sections
        RunUnitTestCritiqueAudit(compRvpDesc, cleanedFix, cleanedImpact, alignedReasoning);

        MethodInfo chainMethod = typeof(CmfRecommendationService).GetMethod("ResolveGnaiModelChain", BindingFlags.NonPublic | BindingFlags.Static);
        List<string> modelChain = (List<string>)chainMethod.Invoke(null, new object[] { "claude-4-5-sonnet" });
        Check(modelChain.Count >= 3 && modelChain[0] == "claude-4-5-sonnet" && modelChain[1] == "claude-4-5-haiku" && modelChain[2] == "gpt-5-mini", "3-tier GNAI model chain was not resolved properly.");

        // Verify CMF Pulse AI Global Assistant & Executive PPTX Generation
        Check(CmfGlobalAssistantService.IsPptxRequested("Create me a PPT with NVL-H vs NVL-S to understand the trend of CMF pending issues"), "PPTX request prompt was not detected.");
        Check(!CmfGlobalAssistantService.IsPptxRequested("How many CMF_DUPLICATE issues are reported in graphics component vs other components?"), "Non-PPTX prompt should not trigger PPTX in prompt_only mode.");

        CmfGlobalAssistantResponse pulsePptxResp = CmfGlobalAssistantService.ProcessQuery(
            "Create me a PPT with NVL-H vs NVL-S to understand the trend of CMF pending issues, cmf_ok, cmf_incomplete",
            "CMF_NVL_H_ALL_COMPONENTS_TABLE",
            "Dashboard",
            null);
        Check(pulsePptxResp != null && pulsePptxResp.Success && !pulsePptxResp.HasChart && pulsePptxResp.Chart == null && string.IsNullOrEmpty(pulsePptxResp.Answer) && pulsePptxResp.HasPptx && pulsePptxResp.SlideCount == CmfExecutivePptxService.SlideCount, "CMF Pulse must return the requested executive PPTX without an extra AI answer or chart preview for NVL-H vs NVL-S.");
        Check(pulsePptxResp.ScopeLabel.Contains("NVL-H") && pulsePptxResp.ScopeLabel.Contains("NVL-S"), "CMF Pulse AI did not resolve NVL-H vs NVL-S scope: " + pulsePptxResp.ScopeLabel);

        CmfGlobalAssistantResponse pulseCompResp = CmfGlobalAssistantService.ProcessQuery(
            "How many CMF_DUPLICATE issues are reported in graphics component vs other components?",
            "CMF_NVL_H_ALL_COMPONENTS_TABLE",
            "CMF Pending",
            null);
        Check(pulseCompResp != null && pulseCompResp.Success && pulseCompResp.HasChart && !pulseCompResp.HasPptx, "CMF Pulse AI component duplicate query failed or unexpectedly generated PPTX.");

        // Run full CMF Pulse AI Critique Agent evaluation (Dynamic schema, Dashboard context, Zero manipulation, General chatbot checks)
        RunCmfPulseCritiqueEvaluation();

        Console.WriteLine("PASS: Debug summary and CMF AI Assistant formatting, scoring, and guardrail tests.");
    }

    private static void RunCmfPulseCritiqueEvaluation()
    {
        // 1. General Chatbot Checks: Empty input, Greeting, Off-topic refusal
        CmfGlobalAssistantResponse emptyResp = CmfGlobalAssistantService.ProcessQuery("   ", "CMF_NVL_H_ALL_COMPONENTS_TABLE", "Dashboard");
        Check(!emptyResp.Success, "Critique failed: Empty prompt should be rejected.");

        CmfGlobalAssistantResponse greetResp = CmfGlobalAssistantService.ProcessQuery("Hello", "CMF_NVL_H_ALL_COMPONENTS_TABLE", "Dashboard");
        Check(greetResp.Success && !greetResp.HasChart && !greetResp.HasPptx && greetResp.Answer.Contains("CMF Pulse AI"), "Critique failed: Greeting check did not return conversational help.");

        CmfGlobalAssistantResponse offTopicResp = CmfGlobalAssistantService.ProcessQuery("What is the weather forecast and a good pasta recipe?", "CMF_NVL_H_ALL_COMPONENTS_TABLE", "Dashboard");
        Check(offTopicResp.Success && !offTopicResp.HasChart && !offTopicResp.HasPptx && offTopicResp.ScopeLabel == "Out of Scope", "Critique failed: Off-topic prompt was not declined.");

        // 2. Dynamic Platform Discovery Check (NVL-Hx is in SQL INFORMATION_SCHEMA.TABLES, not hardcoded in CmfPlatformCatalog)
        Dictionary<string, string> discoveredPlatforms = CmfGlobalAssistantService.GetAvailablePlatformTables();
        Check(discoveredPlatforms.ContainsKey("CMF_NVL_Hx_ALL_COMPONENTS_TABLE"), "Critique failed: Dynamic SQL table CMF_NVL_Hx_ALL_COMPONENTS_TABLE was not auto-discovered.");
        List<string> dynamicTarget = CmfGlobalAssistantService.ResolveTargetPlatforms("Compare NVL-Hx vs NVL-S", "");
        Check(dynamicTarget.Contains("CMF_NVL_Hx_ALL_COMPONENTS_TABLE") && dynamicTarget.Contains("CMF_NVL_S_ALL_COMPONENTS_TABLE"), "Critique failed: Dynamic platform NVL-Hx was not resolved from prompt.");

        // 3. Multi-turn Follow-Up Resolution Check ("Create a PPT for them" inherits NVL-H vs NVL-S from history)
        List<CmfGlobalAssistantTurn> history = new List<CmfGlobalAssistantTurn> {
            new CmfGlobalAssistantTurn { Role = "user", Text = "Compare NVL-H vs PTL pending issues" },
            new CmfGlobalAssistantTurn { Role = "assistant", Text = "Compared NVL-H vs PTL." }
        };
        List<string> followUpTargets = CmfGlobalAssistantService.ResolveTargetPlatforms("Now create a PPT for them", "CMF_LNL_ALL_COMPONENTS_TABLE", history);
        Check(followUpTargets.Contains("CMF_NVL_H_ALL_COMPONENTS_TABLE") && followUpTargets.Contains("CMF_PTL_ALL_COMPONENTS_TABLE"), "Critique failed: Multi-turn follow-up did not carry forward NVL-H and PTL from history.");

        // 4. Zero Data Manipulation Check against live SQL Server counts (NVL-H Total=172, NVL-S Total=51)
        CmfGlobalAssistantResponse liveCompare = CmfGlobalAssistantService.ProcessQuery(
            "Compare NVL-H vs NVL-S CMF status",
            "CMF_NVL_H_ALL_COMPONENTS_TABLE",
            "Dashboard",
            null,
            "Dashboard KPI Card: Critical SLA Met 94% | Active Filter: All Milestones");
        Check(liveCompare.Success && liveCompare.HasChart && liveCompare.Chart.Categories.Count == 2, "Critique failed: Live NVL-H vs NVL-S chart categories missing.");
        Check(liveCompare.Chart.Series[1].Data[0] > 0 && liveCompare.Chart.Series[1].Data[1] > 0, "Critique failed: Chart series did not return expected SQL CMF_OK counts.");

        // 5. Specific Pending Issue Query Check (Most recent issue in CMF Pending list & when it came in)
        CmfGlobalAssistantResponse recentPendingResp = CmfGlobalAssistantService.ProcessQuery(
            "give me brief details of the most recent issue in cmf pending list and when did it come in the list",
            "CMF_NVL_H_ALL_COMPONENTS_TABLE",
            "CMF Pending",
            null);
        Check(recentPendingResp.Success && !recentPendingResp.HasChart && !recentPendingResp.HasPptx, "Critique failed: Specific pending issue query should not show a platform trend chart.");
        Check(System.Text.RegularExpressions.Regex.IsMatch(recentPendingResp.Answer, @"\b\d{10,12}\b") && recentPendingResp.Answer.IndexOf("Added to the CMF Pending list", StringComparison.OrdinalIgnoreCase) >= 0, "Critique failed: Most recent pending issue ID and ask date were not returned: " + recentPendingResp.Answer);

        // 6. Verify GNAI API Key is stored directly in cmf-assistant-config.json (not FROM_ENV_OR_WEB_CONFIG)
        CmfAssistantUnifiedConfig cfg = CmfAssistantConfigService.GetConfig();
        Check(cfg != null && !string.IsNullOrWhiteSpace(cfg.GnaiApiKey) && cfg.GnaiApiKey != "FROM_ENV_OR_WEB_CONFIG" && cfg.GnaiApiKey.Length > 50, "Critique failed: GNAI apiKey is not populated directly in cmf-assistant-config.json.");
        Check(CmfAssistantConfigService.ResolveGnaiToken() == cfg.GnaiApiKey, "Critique failed: ResolveGnaiToken() did not return the key from cmf-assistant-config.json.");

        // 7. Verify Multi-Tab Portal Coverage (CMF Summary Designs/Freeze, TPT, OEMs, Owners, Config/CMF Rules)
        CmfGlobalAssistantResponse designResp = CmfGlobalAssistantService.ProcessQuery(
            "What are the top customer designs and their SW image freeze dates?",
            "CMF_NVL_H_ALL_COMPONENTS_TABLE",
            "CMF Summary",
            null);
        Check(designResp.Success && designResp.Answer.IndexOf("Freeze", StringComparison.OrdinalIgnoreCase) >= 0, "Critique failed: Design & SW Image Freeze query did not return freeze details: " + designResp.Answer);

        CmfGlobalAssistantResponse tptResp = CmfGlobalAssistantService.ProcessQuery(
            "What is the average disposition TPT and resolution TPT for NVL-H?",
            "CMF_NVL_H_ALL_COMPONENTS_TABLE",
            "CMF Summary",
            null);
        Check(tptResp.Success && tptResp.Answer.IndexOf("TPT", StringComparison.OrdinalIgnoreCase) >= 0, "Critique failed: TPT query did not return turnaround time metrics: " + tptResp.Answer);

        CmfGlobalAssistantResponse ownerResp = CmfGlobalAssistantService.ProcessQuery(
            "Who are the top owners with the most issues on NVL-H?",
            "CMF_NVL_H_ALL_COMPONENTS_TABLE",
            "Issue List",
            null);
        Check(ownerResp.Success && ownerResp.Answer.Length > 40, "Critique failed: Owner breakdown query failed: " + ownerResp.Answer);

        CmfGlobalAssistantResponse rulesResp = CmfGlobalAssistantService.ProcessQuery(
            "What are the scoring rules, weights, and AI models in the Config tab?",
            "CMF_NVL_H_ALL_COMPONENTS_TABLE",
            "Config/CMF Rules",
            null);
        Check(rulesResp.Success && rulesResp.Answer.Contains("claude-4-5-sonnet") && rulesResp.Answer.Contains("3.50"), "Critique failed: Config/CMF Rules query did not return model and 3.50 threshold details: " + rulesResp.Answer);

        // 8. Verify Jargon & Family Codename Comparison ("comparison of novalake vs pantherlake for graphics component")
        // Must resolve both NVL (NVL-H, NVL-S, NVL-Hx) and PTL, report Family Totals + Individual SKU breakdown, and generate a component comparison chart
        CmfGlobalAssistantResponse jargonCompResp = CmfGlobalAssistantService.ProcessQuery(
            "comparison of novalake vs pantherlake for graphics component",
            "CMF_NVL_H_ALL_COMPONENTS_TABLE",
            "Dashboard",
            null);
        Check(jargonCompResp.Success && jargonCompResp.HasChart, "Critique failed: 'novalake vs pantherlake for graphics component' did not succeed or return a chart.");
        Check(jargonCompResp.ScopeLabel.Contains("NVL-H") && jargonCompResp.ScopeLabel.Contains("NVL-S") && jargonCompResp.ScopeLabel.Contains("PTL"), "Critique failed: 'novalake vs pantherlake' did not resolve both NVL SKUs and PTL in scope: " + jargonCompResp.ScopeLabel);
        Check(jargonCompResp.Answer.IndexOf("NVL", StringComparison.OrdinalIgnoreCase) >= 0 && jargonCompResp.Answer.IndexOf("PTL", StringComparison.OrdinalIgnoreCase) >= 0 && jargonCompResp.Answer.IndexOf("NVL-H", StringComparison.OrdinalIgnoreCase) >= 0 && jargonCompResp.Answer.IndexOf("NVL-S", StringComparison.OrdinalIgnoreCase) >= 0, "Critique failed: Answer did not include both Family Totals and Individual SKU breakdown for NovaLake vs PantherLake: " + jargonCompResp.Answer);

        // 9. Verify Fuzzy Jargon Matching (typos like "novalke vs pantherlak for grafics")
        List<string> fuzzyPlatforms = CmfGlobalAssistantService.ResolveTargetPlatforms("compare novalke vs pantherlak", "");
        Check(fuzzyPlatforms.Contains("CMF_NVL_H_ALL_COMPONENTS_TABLE") && fuzzyPlatforms.Contains("CMF_PTL_ALL_COMPONENTS_TABLE"), "Critique failed: Fuzzy Levenshtein matching did not resolve 'novalke vs pantherlak'.");

        // 10. Verify Ask CMF Pulse Scenario Feedback Log & Auto-Learning Jargon
        CmfFeedbackSubmitResponse pulseFb1 = CmfFeedbackMemoryService.RecordPulseFeedback("Compare NVL-H vs PTL audio", "NVL-H vs PTL", "Dashboard", false, "map soundwire to Audio");
        CmfFeedbackSubmitResponse pulseFb2 = CmfFeedbackMemoryService.RecordPulseFeedback("Compare NVL-H vs PTL audio", "NVL-H vs PTL", "Dashboard", true, "Include SKU breakdown");
        Check(pulseFb1.Success && pulseFb2.Success && pulseFb2.TotalRecordedCount == pulseFb1.TotalRecordedCount + 1, "Critique failed: Pulse feedback log did not append scenario entries.");
        Check(pulseFb1.Message.IndexOf("soundwire", StringComparison.OrdinalIgnoreCase) >= 0, "Critique failed: Pulse feedback did not auto-learn jargon 'soundwire -> Audio': " + pulseFb1.Message);
        string pulseFewShot = CmfFeedbackMemoryService.BuildPulseFewShotFeedbackContext("audio", "Dashboard");
        Check(pulseFewShot.Contains("LEARNED ASK CMF PULSE SCENARIO FEEDBACK"), "Critique failed: Pulse few-shot feedback context was not generated.");

        // 11. Verify Excel (.xlsx) Importer for Scoring Guidelines & Guardrails
        string excelPath = System.IO.Path.Combine(System.Environment.CurrentDirectory, "CMF_6_Category_Scoring_Mechanism.xlsx");
        if (!System.IO.File.Exists(excelPath)) excelPath = @"c:\Users\pdn\Downloads\check_cmf_portal\CMF_6_Category_Scoring_Mechanism.xlsx";
        if (System.IO.File.Exists(excelPath))
        {
            using (System.IO.FileStream fs = System.IO.File.Open(excelPath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
            {
                string importMsg;
                bool imported = CmfAssistantConfigService.ImportScoringGuidelinesFromExcel(fs, out importMsg);
                Check(imported && importMsg.Contains("4-point scoring guidelines"), "Critique failed: Excel scoring guidelines import failed: " + importMsg);
            }
        }

        // 12. Verify Custom Report Template Saving & Template-Driven PPTX Generation in Ask CMF Pulse
        CmfPulseReportTemplate savedTpl = CmfGlobalAssistantService.SaveCustomPulseReportTemplate(
            "Weekly OEM Freeze Executive Deck",
            "Slide 1: Weekly OEM & Freeze Executive Review; Slide 3: OEM & SW Image Freeze Matrix; Slide 4: Top Component Blockers",
            "oem_freeze_readiness");
        Check(savedTpl != null && !string.IsNullOrWhiteSpace(savedTpl.TemplateId), "Critique failed: Custom Pulse report template was not saved.");
        CmfGlobalAssistantResponse tplPptResp = CmfGlobalAssistantService.ProcessQuery(
            "Generate executive report for NVL-H",
            "CMF_NVL_H_ALL_COMPONENTS_TABLE",
            "CMF Summary",
            null,
            null,
            savedTpl.TemplateId);
        Check(tplPptResp != null && tplPptResp.Success && tplPptResp.HasPptx && tplPptResp.SlideCount == CmfExecutivePptxService.SlideCount, "Critique failed: Custom report template + 1-line prompt did not generate the branded PPTX deck.");

        // 13. Verify Plain-English Reasoning Flow, Formula Stripping, Tag-Override Alignment & TBT S=4 Floor
        var trimMethod = typeof(CmfRecommendationService).GetMethod("TrimCrispReasoningSentence", BindingFlags.NonPublic | BindingFlags.Static);
        Check(trimMethod != null, "TrimCrispReasoningSentence method not found.");
        string trimmedFormula = (string)trimMethod.Invoke(null, new object[] {
            "TBT dock enumeration failure is a core loss (S=3), with FVT blocked (B=4). Weighted score (3×0.30 + 2×0.15 + 4×0.10 + 4×0.30 + 2×0.15 = 2.85) falls in review band.",
            "3/4"
        });
        Check(!trimmedFormula.Contains("0.30") && !trimmedFormula.Contains("2.85") && !trimmedFormula.Contains("(S=3)") && !trimmedFormula.Contains("(B=4)"),
            "Formula or metric code leaked after TrimCrispReasoningSentence: " + trimmedFormula);

        var normMetricMethod = typeof(CmfRecommendationService).GetMethod("NormalizeModelMetricEvaluation", BindingFlags.NonPublic | BindingFlags.Static);
        Check(normMetricMethod != null, "NormalizeModelMetricEvaluation method not found.");
        CmfRecommendationRuleScore tbtRule = new CmfRecommendationRuleScore
        {
            RuleId = "S",
            RuleName = "Severity",
            Score = "3",
            Evaluation = "Contributing factor: TBT dock not enumerated. Evidence: Core subsystem loss under S0/Sx resume."
        };
        normMetricMethod.Invoke(null, new object[] {
            tbtRule,
            "",
            "[Lenovo_Yoga][FVT]Unit can be charged but TBT dock/hub cannot be recongnized when connect TBT dock/hub to TBT port under S0 or resume from MS/S4/S5."
        });
        Check(tbtRule.Score == "4", "TBT dock enumeration failure was not promoted to S=4: got " + tbtRule.Score);

        var alignReasoningMethod = typeof(CmfRecommendationService).GetMethod("BuildSinglePassAlignedReasoning", BindingFlags.NonPublic | BindingFlags.Static);
        Check(alignReasoningMethod != null, "BuildSinglePassAlignedReasoning method not found.");
        var sampleScores = new System.Collections.Generic.List<CmfRecommendationRuleScore>
        {
            tbtRule,
            new CmfRecommendationRuleScore { RuleId = "O", RuleName = "Occurrence", Score = "2", Evaluation = "Contributing factor: Under 10% sporadic. Evidence: 4% failure rate." },
            new CmfRecommendationRuleScore { RuleId = "D", RuleName = "Detection / Trigger Scope", Score = "4", Evaluation = "Contributing factor: Normal S0 and Sx resume. Evidence: Normal dock plug-in." },
            new CmfRecommendationRuleScore { RuleId = "B", RuleName = "Business Impact", Score = "4", Evaluation = "Contributing factor: FVT phase gate blocked. Evidence: Blocks FVT exit." },
            new CmfRecommendationRuleScore { RuleId = "RVP", RuleName = "RVP Repro Status", Score = "2", Evaluation = "Contributing factor: Blank. Evidence: RVP repro not established." }
        };
        string overriddenReasoning = (string)alignReasoningMethod.Invoke(null, new object[] {
            "CMF_OK",
            "CMF_REVIEW",
            "- **Why the score is 3/4:** Weighted score (3×0.30 + 2×0.15 = 2.85) falls in CMF_REVIEW band.\n- **AI Recommendation:** **CMF_REVIEW** — RVP repro is blank so cannot approve.",
            sampleScores,
            "TBT dock cannot be recognized",
            "TBT",
            "FVT phase gate blocked",
            "very_sporadic_<10%",
            "",
            "Blank",
            null
        });
        string[] ovLines = overriddenReasoning.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        Check(ovLines.Length == 2, "Expected 2 aligned reasoning bullets, got: " + overriddenReasoning);
        Check(!ovLines[0].Contains("CMF_REVIEW") && !ovLines[0].Contains("0.30"), "Bullet 1 leaked tag or formula after override: " + ovLines[0]);
        Check(ovLines[1].Contains("**CMF_OK**") && !ovLines[1].Contains("cannot approve"), "Bullet 2 kept contradictory rationale after tag override: " + ovLines[1]);

        var alignIncompleteMethod = typeof(CmfRecommendationService).GetMethod("BuildAlignedIncompleteReasoning", BindingFlags.NonPublic | BindingFlags.Static);
        Check(alignIncompleteMethod != null, "BuildAlignedIncompleteReasoning method not found.");
        string incompleteReasoning = (string)alignIncompleteMethod.Invoke(null, new object[] {
            "CMF_INCOMPLETE",
            "- **Why the score is 3.25/4:** Second-level TBT daisy-chain device fails to enumerate after S4/S5 resume (moderate functional loss, Score 3 Severity), sporadic 10-20% reproduction rate across NVL platforms (Score 3 Occurrence), triggered during normal S4/S5 resume workflow (Score 3 Detection), explicitly blocks FVT phase exit and product shipping per P1-Showstopper escalation (Score 4 Business Impact), while RVP repro is \"no,\" indicating isolation to customer units (Score 1 RVP). Weighted score of 3.25/4 falls below **CMF_OK** threshold (3.50), but critical SoC Stepping field is missing, preventing full metric validation.\n- **AI Recommendation:** **CMF_INCOMPLETE** — SoC Stepping field is missing and required to complete severity and platform-scope assessment, request submitter provide SoC stepping details before CMF disposition can proceed.",
            new System.Collections.Generic.List<string> { "SoC Stepping" },
            sampleScores,
            null,
            "TBT daisy-chain device fails to enumerate",
            "TBT",
            "Blocks FVT phase exit",
            "sporadic_10%-40%",
            "",
            "No"
        });
        string[] incLines = incompleteReasoning.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        Check(incLines.Length == 2, "Expected 2 aligned incomplete reasoning bullets, got: " + incompleteReasoning);
        Check(!incLines[0].Contains("Score 3") && !incLines[0].Contains("Score 4") && !incLines[0].Contains("Score 1") && !incLines[0].Contains("CMF_OK") && !incLines[0].Contains("3.50") && !incLines[0].Contains("missing"),
            "Bullet 1 still leaked parenthetical scores, threshold/band, or missing-field note: " + incLines[0]);
        Check(!incLines[1].Contains("request submitter"), "Bullet 2 still leaked trailing action clause: " + incLines[1]);
    }

    private static void RunUnitTestCritiqueAudit(string description, string fixStatus, string impactSummary, string reasoning)
    {
        Check(!description.TrimStart().StartsWith("- "), "Critique audit failed: Problem Description is missing its opening sentence.");
        Check(System.Text.RegularExpressions.Regex.IsMatch(description, @"\bRVP\s+repro\s*:\s*(?:Yes|No)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "Critique audit failed: Problem Description is missing strict Yes/No RVP repro status.");
        Check(!description.Contains("Current fix status") && !description.Contains("Customer fix status"), "Critique audit failed: Fix status leaked into Problem Description.");
        Check(fixStatus.Contains("**Fix & workaround:**") && fixStatus.Contains("**Validation status:**"), "Critique audit failed: Fix Status section is missing required structure.");
        Check(!System.Text.RegularExpressions.Regex.IsMatch(impactSummary, @"\b\d+\s*/\s*\d+\s*(?:UUTs?|units?|cycles?|prototypes?)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "Critique audit failed: Occurrence/sample count leaked into Impact Summary.");
        Check(reasoning.Contains("**AI Recommendation:**") && !System.Text.RegularExpressions.Regex.IsMatch(reasoning, @"\*\*AI\s+Recommendation\s*\([^)]*\)\s*:\*\*", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "Critique audit failed: Reasoning still has redundant tag inside AI Recommendation label.");
    }
}
