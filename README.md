# CMF Portal Demo

This repository contains an ASP.NET Web Forms CMF portal demo that runs locally with IIS Express. The portal provides platform-scoped CMF dashboards, Issue List and CMF Pending views, AI-assisted summaries/recommendations, Reports & Analytics, and CMF rule configuration.

## What's New in `updated_recommendation`

1. **Redesigned AI Debug Summary (`docs/ai-skills/Dbg_sum_Skill.md`):**
   - Replaced the old multi-bullet/chat drawer implementation with a crisp **1–2 sentence plain-text executive Debug Summary** (≤ 360 chars, no bullets, no `[Suggestion]` lines, no attribution prefixes like `"Per WW49.2:"`).
   - Extracts **both** `sysdebug_forum` (latest 5–6 WW entries, capped at 1,500 chars) and the **latest 10 comments** each from the current sighting and linked promoted ticket (skipping image OCR); falls back cleanly to comments when `sysdebug_forum` is empty.
   - Deterministically computes a **5-day staleness note** in C# when the latest comment or `sysdebug_forum` WW entry is older than 5 days.
   - Moved the button to the **Status** column (paired with **AI Issue Details** in the **Title** column) as compact `26×26` top-right icon buttons with native tooltips and zero hover reflow/overlap.
   - Opens in a **compact centered modal card** (`#aiDebugSummaryModal`) with Sighting ID + HSD link, Status pill, CMF Ask Date, **Refresh** (`forceRefresh: true`), and **Copy** icon buttons (follow-up chat removed).

2. **HSD Live API Hardening & Auth Resilience (`App_Code/HsdPortalService.cs`, `CMF_Web_portal.aspx.cs`):**
   - Configured `hsd.providerOrder = ["rest"]`, `timeoutSeconds = 25`, `skipCommentEndpointsWhenHistoryPresent = false` in `App_Data/cmf-assistant-config.json`, and removed the hardcoded 6s timeout clamp.
   - Added automatic Kerberos ticket refresh (`klist.exe get`) on `HTTP 401` for local IIS Express, optional `HSD:ApiToken` support (`Web.config.example`) for central IIS hosting, proper `HttpWebResponse` cleanup, normalized 250-char prefix comment deduplication, and actionable 401/403/timeout error messages across all AI CMF Assistant endpoints (with 8s negative cache evicted on Refresh).

3. **CMF Analysis & Config Calibration (`App_Code/CmfRecommendationService.cs`, `App_Code/CmfAssistantConfigService.cs`):**
   - Fixed `IsVagueMetricFactor` so `"customer impact"` / `"issue impact"` are only flagged as vague on exact match rather than substring match, preserving specific factors (e.g., `"P1-showstopper with 1-critical customer impact"`).
   - Fixed `CmfAssistantConfigService.LoadConfigFromFile` so an explicit empty `fallbackModels: []` in `App_Data/cmf-assistant-config.json` is respected without falling back to `claude-4-5-haiku`.
   - Full scoring rubrics, 5-category / 4-point weights, guardrails, and 5-tag disposition rules are documented in **`docs/ai-skills/CMF_Analysis_Skill.md`** and driven by **`App_Data/cmf-assistant-config.json`** (editable via the 3-tab **Config/CMF Rules** admin tab).

4. **Dedicated AI Feature Skill Docs (`docs/ai-skills/`):**
   - `docs/ai-skills/Dbg_sum_Skill.md` — AI Debug Summary specification.
   - `docs/ai-skills/CMF_Analysis_Skill.md` — CMF Analysis (AI CMF Assistant) specification.
   - `docs/ai-skills/Issue_Details_Skill.md` — AI Issue Details specification.

5. **Portal-Wide `"Intel Clear"` Typography, Global `Ask CMF Pulse` & One-Click Launcher:**
   - **Catalog-based field interpretation:** the AI receives structured metadata built from existing indicator source/display mappings, supported record fields and canonical Summary metrics. The catalog includes source sections, types, units, populations and supported operations; published population definitions are shared with the evidence loader. User wording is resolved by the AI, not query-specific alias regexes. Published requests return `PublishedFields` catalog IDs with `select`, `rank` or `chart` operations, and the server derives the existing indicator loader sections from validated IDs. Unknown IDs, invalid operations, text-field rankings, incompatible grouping and record-filtered or unique-only indicator requests are rejected before loading. General Query generation and independent review receive the same resolved field metadata. Existing source values, dashboard scope and duplicate rules are preserved; no generated SQL, schema guessing or manual count recomputation is introduced. The catalog describes supported portal sources, not arbitrary database columns.
   - Global `--portal-font-ui: "Intel Clear", sans-serif;` across all tabs, modals, and drawers (`Content/cmf-portal-theme.css`).
   - Global **`Ask CMF Pulse`** cross-tab assistant with native 16:9 `.pptx` export (`App_Code/CmfGlobalAssistantService.cs`, `App_Code/CmfExecutivePptxService.cs`).
   - **General Query:** answers counts, comparisons, follow-ups, portal workflow and scoring-rule questions from fresh server-side dashboard evidence (`App_Code/CmfGeneralQueryService.cs`), not truncated browser text or legacy raw SQL. It is text-only, including Markdown tables: no image or chart generation. Visual requests are directed to Trend Graph; the client also blocks chart payloads in General Query. Unqualified questions use the active Dashboard platform (including Overall), or the Issue/Pending platform on those views; explicit platform/family scope and conversational follow-ups are supported. "Any platform," like "all/every/each platform," searches every catalog platform rather than inheriting the active or previous platform; an explicit named platform or family restriction still takes precedence. All-platform comparisons include every catalog platform without a six-platform cap. Counts respect the active dashboard date filter and include duplicates unless unique counts are requested. Open is accepted must-fix status `open`; Implemented includes `implemented`, `verified` and `future`; Pending is the separate assessment queue. Answers require valid citations and a separate model evidence check; bounded format/review corrections never bypass validation. Missing evidence is reported honestly, not fabricated. Provider/data/validation failures return an explicit error and diagnostic reference, never a successful canned fallback; the question is restored for retry. Redacted details are saved privately as `App_Data/cmf-assistant-cache/general-query-error-<reference>.json` and sent to server trace. Diagnostic write failures are also surfaced. Explicit ticket questions additionally retrieve bounded live HSDES evidence as described below; this does not refresh the portal database or enable arbitrary SQL execution or document searches.
   - **General Query live HSD lookup:** numeric HSD IDs, compact `HSD14028713965` references and HSD URLs reuse the configured `HsdPortalService` article API and its existing authentication. Referential follow-ups recover user-supplied IDs or records from an exact, previously reviewed answer saved in the same server session, then reload fresh evidence. Assistant text alone cannot introduce record IDs. Explicit new IDs take precedence; unrelated topic changes stop inheritance. All distinct requested IDs and all nonempty returned fields are retained without ticket-count, per-field or per-ticket character caps. Available discussion pagination is followed; attachments and linked tickets are not automatically fetched. Provider omissions and unavailable discussion endpoints remain explicit, and returned content does not establish exhaustive absence or the latest comment without verified timestamps and ordering. Live sources identify retrieval time, provider and coverage. Live values remain separate from date/platform-filtered portal records and never replace dashboard populations or overwrite stored portal fields. Existing access permissions still apply; no new credentials or cross-user ticket cache are introduced.
   - **Trend Graph:** enter a data request and click the bottom **Generate** button. An explicitly named supported, data-compatible chart renders immediately without suggestions. Without a named type, all compatible types are listed. Unclear names, close misspellings and broad terms such as circular/flow chart produce a visible clarification with possibly related compatible choices; unrecognized terminology offers compatible alternatives instead of guessing a graph. Known unsupported types, and supported types incompatible with the requested data, return a visible dull-yellow warning. Suggestions retain their deterministic compatible order; no AI ranking or ranking-status notice is used. The assistant replies with a flat list of individual native chart-type checkboxes, styled like the PPT selector, without family controls, choice icons or an inline Generate button. There is no separate Select all button: clicking the suggestion heading or message background selects every type if any is unchecked, or clears every type if all are checked. Enter/Space on the heading does the same; individual checkbox clicks stay independent, and bulk changes are blocked while busy. Select one or more types, then use the same bottom **Generate** button to place the selected charts below that reply. Its label stays Generate, including while busy; it becomes gray and inactive while busy or when neither request text nor an active chart selection is available. The dedicated `SuggestPortalTrendCharts` endpoint uses one fresh data snapshot per query; generation and regeneration use that same snapshot without further data or AI requests. Each query keeps its own selections and results, but submitting a new Trend query permanently disables all previous suggestion messages, including their checkboxes, heading/background toggles and generation actions. This remains true if the new query renders a chart directly or fails; General Query submissions and local chart regeneration do not disable the current Trend suggestions. New request text takes precedence over local generation. Regeneration replaces only the current query's charts, and clearing history removes its pickers and chart resources. The existing `AskPortalTrendGraph` single-chart endpoint remains available. Canonical summary comparisons use bars, weekly acceptance/closure events use lines, backlog histories use explicitly labeled estimates, and accepted-CMF current status splits use Sankey diagrams. A status split is not transition history; Pending remains a separate assessment queue. Overlapping metrics such as Open plus Total or Pending plus accepted statuses are not offered as composition charts. Counts preserve requested unique/duplicate conventions, and explicit last/past week selections must fit the available history. Existing disposition charts retain their data path with Trend-only model-prose and PowerPoint generation disabled. All Trend Graph types share a vivid palette with no gray series or category coding, including older payloads; neutral axes, grid lines and text remain readable. Graphs use high-DPI canvases, responsive tooltips, icon controls and browser-local PNG download at three times display resolution. Failures retain accessible caution icons and restore the request for retry. Trend history stores selected chart metadata for follow-ups. This is server-data visualization, not an arbitrary AI-image generator; chart-type selection and canonical graph creation do not require AI model calls. General Query and PPT behavior remain separate.
   - **AI request interpretation:** General Query and both Trend Graph endpoints use [CmfRequestIntentService](App_Code/CmfRequestIntentService.cs) to infer a complete typed plan before evidence loading. It reuses the existing configured General Query model through a dedicated intent instruction in AiSummaryService; no new credentials or configuration are required. The model selects canonical metrics, exclusions, scope, grouping, filters, ordering, indicators, aging and chart intent, not SQL, counts or executable code. Validated plans feed the existing typed loaders and chart builders directly, rather than rewriting the request for regex parsing. Strict schema/type/capability checks reject unknown fields, platforms, metrics, unsafe operators, invented references and unsupported flow orders. Explicit stored-field/platform filters and server date scope remain protected. There is no fallback behavior: provider failures, malformed plans, missing inference and legacy decisions return an explicit error without evidence loading or result generation. Ambiguous or unsupported requests stop with clarification. Intent inference and General Query generation/review use only their configured model, never backup models. Typed chart execution selects its builder directly, never retries with a different chart type. General Query generation and hash-bound independent review receive the same validated plan and fresh evidence. All twelve supported chart styles, deterministic compatibility/order, weekly windows, estimates, flow metadata and immutable snapshots remain. Supported record cohorts now share General Query predicates and count evidence; unsupported evidence recomputation is refused rather than ignored. Planning adds one model call per new request and its associated latency/cost; selecting or regenerating existing chart choices adds no inference call. PPT Generation and dashboard binding are unchanged.
   - **Trend data parity:** Trend Graph consumes the same stored-record filters, status/disposition exclusions, promoted-only selection, unique accepted counts and server date/platform scope as General Query. Filtered accepted totals/statuses and separately labeled Issue List counts use query-cohort evidence, never dashboard-total substitutes. Nonaccepted disposition distributions use all matching Issue List records, not Pending or accepted totals. Count charts support joint grouping, stored submitted workweeks, actual owners, status/disposition/flag dimensions and top/bottom-N categories ranked by one count metric, with label-ordered ties. Unique Open/Implemented/Closed and status splits exclude accepted duplicates without deduplicating Pending. Filtered Pending aging uses database-computed calendar ages and preserves unknown/future dates. Filtered weekly events use database week offsets for retained acceptance/closure dates of the current record cohort, not historical cohort membership; unusable/future event dates are explicitly excluded. Published indicator/TPT/percentage/sample-count measurements and numeric rule thresholds support column, horizontal and line charts with decimal values, unavailable gaps and measured-row ranking with boundary ties retained; averages are never pooled. Published measurement grouping must match its Ingredient, Design or OEM section. Record-filtered/unique-only indicator recomputation, unsupported regrouping, and filtered historical backlog stop explicitly when the source cannot supply that evidence. Trend does not perform General Query's live individual-HSD lookup. Existing chart selections regenerate from their original immutable snapshot without another inference/data request.
   - **Line charts:** explicit Line requests and compatible Line suggestions support platform/status comparisons, component/owner breakdowns, stored submitted-workweek groups, filtered counts, Pending aging and published numeric measurements, alongside weekly events and estimated backlog. Categorical lines preserve source order and exact values and are labeled as comparisons, not historical changes. Every visible category has an axis label and tick; dense or long-name lines rotate full labels vertically without wrapping or truncation, while short, sparse lines retain horizontal labels. Chart height reserves label space. Dense lines keep every category in the original dataset and use a wider, width-dependent slider window to navigate readable groups without label overlap; full zoom-out is available when all labels fit. Sparse measured lines initially include a real measurement. Unavailable measurements remain gaps, measured zero remains zero, and isolated measured points stay visible. Incompatible or unavailable evidence still stops explicitly; no alternate chart or model is tried.
   - **Chart execution and validation baseline:** canonical metrics, count populations and platform-count eligibility remain server-controlled. The parser supplies the schema and explicit constraints checked against the AI plan, never a fallback execution plan. "Platforms with open issues" means `Open > 0`; "without open issues" means `Open = 0`. Integer thresholds and AND conditions remain supported. Filter-only metrics do not become plotted series: "Compare Closed across platforms with Open > 0" plots Closed only. Eligibility uses current summary counts in the selected platform/date scope, including historical-week charts. Unique counts affect accepted metrics, never Pending. Missing, invalid or negative counts are not zero; unresolved or unsupported conditions stop with clarification. Inclusive comparisons retain zero-count platforms. Read-only filtering preserves aligned categories/series and independent snapshots across platform comparisons, status splits, dimensional breakdowns, pending aging and temporal builders.
   - **Status wording:** "open vs close" means Open versus canonical Closed, not Open alone. Standalone `close`, `closure` and `closures` preserve canonical counts and scope; UI-close commands and closure reason/date/timestamp fields do not add Closed. Explicit metric exclusions remove series without changing platform eligibility or General Query record exclusions. Excluding every named metric requires clarification, never a default Total CMFs chart. AI inference resolves semantic wording and typos; genuinely ambiguous populations require clarification. Suggestions remain compatible with the complete requested comparison, excluding misleading single-series pie/donut choices for multi-series comparisons.
   - **Chart choices:** individual green checkbox labels form one vertical list with no family wrapper or family button. Suggestion messages fit their longest single-line heading or option label, with a minimum width of one-third of the Trend message area and a maximum bounded by the drawer; all options share the same width. One text-line of space separates the heading from the options. Selection makes no additional data request. Sankey and Alluvial links retain their earlier softer transparency; other chart colors and fills are unchanged. Flow charts grow vertically to keep every node's count visible, including tiny strips; long names truncate horizontally without removing the separate count line.
   - **Mixed Flow comparisons:** non-temporal comparisons of Pending with one or more of Open, Implemented (including the explicit implemented/verified/future group), or Closed can suggest Sankey. Alluvial suggestions require a requested multi-stage or nested breakdown, including ordered paths such as Platform -> Component -> Status. Requests for multiple canonical status/queue metrics by component across platforms also imply these three stages, for example "open, implemented and pending across various component in all platforms". Component Alluvial uses typed platform/metric identities and defaults to Platform -> Component -> Status, with platform-scoped intermediate components. Explicit paths such as "alluvial graph for all platforms to open vs implemented vs pending to components" use Platform -> Status -> Component instead: each middle status appears once per population group, with aggregated status-to-component links and terminal component counts. Shared status nodes and their component links retain exact per-platform breakdowns in tooltips; passing through a shared node does not visually identify an individual platform's component path. Both orders preserve each platform/component/metric count and carry independently cloned FlowStages metadata. Status-only comparisons, platform scope or separate population groups alone do not qualify. Exact compatible Alluvial chart requests still render directly. By default, all requested categories share one diagram; platform and component labels use a compact count line in the selected metrics' order, with the full named breakdown in tooltips and no combined accepted total or transition-history claim. Separate Accepted Statuses and Pending Assessments groups render only when the query requests population grouping, such as "keep Pending separate" or "group by population"; component flows retain three stages in each group. Merely naming Pending, comparing statuses, or requesting separate charts per platform does not split populations. Selected accepted statuses need not exhaust the accepted population. Overlapping Total/accepted combinations, unknown metrics, and entirely empty comparisons remain excluded from Flow suggestions. Stacked, percentage and pie/donut composition safeguards are unchanged.
   - **Trend reliability:** direct replies, suggested choices and renderers share safe-integer, shape and chart-arity checks. Ordinary Sankey uses separate internal source/category identities, so matching labels do not drop flows. Hidden charts render when their container becomes visible; all chart types recalculate canvas/layout widths on resize while retaining legend and zoom selections. Dense columns expose every category through zoom, and horizontal bars reserve a responsive label gutter. Percentage tooltips retain the hovered category and raw counts. Missing chart libraries or incompatible rendering data produce visible notices instead of blank cards. Weekly acceptance-only or closure-only requests plot only that event metric, preserving the requested week window and duplicate policy; unspecified weekly event requests retain both. Explicit three-stage component Alluvial paths currently support only Platform -> Component -> Status and Platform -> Status -> Component; other explicit orders are rejected rather than silently reordered.
   - **Corporate chart types:** name the type in a Trend Graph request: stacked bar, 100% stacked bar, horizontal bar, pie, donut/doughnut, scatter, alluvial, area or combination/combo chart. These nine additional styles use deterministic server-side counts and the existing ECharts renderer, not AI calls. Examples: "Show an alluvial chart of accepted statuses across the NVL family", "Show an alluvial chart of total CMFs by component across the NVL family", "Show a horizontal bar chart of open CMFs by component", and "Show a donut chart of pending aging". Existing bar, line and Sankey support remains. Bubble, sunburst (including the "suburst" spelling), ribbon, heatmap, Pareto and Treemap have been removed from Trend Graph; requests for them are rejected, not silently converted to another type. The separate Overall dashboard heatmap is unchanged.
   - **Corporate chart data:** component, OEM/customer, design, actual owner, priority and milestone breakdowns retain every supplied category, with zoom/scroll for dense graphs. Pie/donut use one nonoverlapping measure; accepted-status stacks include Open, Implemented, Closed and other accepted statuses, never Pending or an additional Total segment. Percentage stacks preserve integer counts in tooltips and leave empty populations undefined. Scatter uses two count measures. Alluvial uses fixed categorical columns with count-conserving platform-to-status or platform-to-category links; this is a current distribution, not historical transitions. Pending aging can also be shown separately as an alluvial distribution. Weekly area and combo graphs preserve event-versus-estimated-backlog distinctions. Pending age charts retain unknown/future date categories. Unique dimension charts support accepted totals and individual canonical status counts through shared query-cohort evidence. Explicit unsupported filters or ranking combinations, missing metrics, monthly/daily histories, targets and forecasts return an accessible warning rather than unrelated counts or invented zero values. These graphs describe the portal's CMF data, not sales/revenue, marketing attribution or causation.
   - **PPT Generation:** select whole platform families or individual platforms in the report panel, then click **Generate**. Click the **Platforms** heading or its outer frame to select all platforms, or clear them when all are selected. No platforms are selected initially; Generate stays disabled until at least one platform and content table are checked. One deck uses the exact selected platform IDs, independently of prior chats or the active dashboard, without a six-platform limit. The cover lists each selected family once (for example, NVL, PTL, ARL); content slides retain individual-platform names and data. Downloaded files use only those family names and the cover's workweek, for example `NVL_WCL_PTL_CMFs_WW43.2.pptx`. Existing empty-table omission remains unchanged. General Query and Trend Graph retain their text inputs.
   - **PPT ingredients:** the **Ingredients** selector appears only after selecting a platform and always stays beside **Platforms**, including on narrow screens. Neither panel has a separate Select all checkbox: click its heading or outer frame to select every choice if any is unchecked, or clear them when all are selected. Heading controls also support Enter and Space. Choices reload from ingredient groups present in the selected platforms' issue and pending-review tables; multiple platforms show their combined, deduplicated choices. **Unassigned** appears only when a selected source contains a blank group. All choices start selected. Every platform selection change defaults the newly loaded ingredient list to all selected, even if the previous list was partly or completely unchecked. Manual ingredient choices remain unchanged until the platform selection changes again. Late responses from earlier platform selections are ignored. All selected means no ingredient restriction, preserving every existing table row, field, total and ordering. A subset filters Component Summary and Design Summary source records before their existing aggregation, filters Issue List by its canonical ingredient-to-issue groups (not the displayed detailed component path), and filters Pending Review by its ingredient group. Existing date filters and empty-table omission remain unchanged. Generate is disabled during ingredient loading, with no available ingredients, or with no ingredient selected; failed loading offers a retry.
   - **PPT results:** generation uses an inline status, not a chat interface or platform-name message bubbles. The ready download replaces **Generate**, with its filename and slide count plus an **X** to release the download and restore Generate without resetting the choices. Downloads remain reusable in page memory while the platform, ingredient and content selections stay unchanged, including across feature switches and drawer close/reopen. Changing any selection also clears the download and releases its browser copy; returning to an earlier selection requires generating again. General Query and Trend Graph keep their chat interfaces.
   - **Pending aging and chat tables:** aging questions load canonical active pending request dates with the current platform/date scope and compute inclusive **0-3**, **4-7**, **8-14**, and **over 14** calendar-day bands. Unknown and future request dates are separate categories; the six categories must reconcile with the pending total. The dashboard's existing age chart bands are unchanged. Chat renders complete Markdown tables and replies through Marked and DOMPurify, with scrollable tables/code and a full escaped-text fallback if rendering libraries are unavailable. Compact issue-description rendering is unchanged; chat no longer truncates replies to six bullets.
   - **General Query detail evidence:** relevant questions load canonical issue and active pending records, reconciling accepted and pending totals before answering. Stored public fields include closure and implementation dates, must-fix targets, impact, processor/family/release, stepping, fixed-in version, reproduction, progress, debug text and submission/update metadata. All loaded record fields survive projection. Linked issue fields on pending records use an `issue_` prefix to avoid overwriting assessment values. Owner, assignee, assigned-to, responsibility and workload wording resolve to actual `customer_owner`, never iDST; `drivers` remains a milestone label, not a software version. Unknown or unavailable values are not No. Disposition rates use all scoped issue records, not only accepted CMFs, and never add pending assessments. Detail evidence contains every matching scoped record without a 25-row cap; the answer respects the user's requested list size and stored date ordering. Verified list follow-ups retain the original platform scope unless explicitly overridden and reload referenced records under the current date filter. Scoped ID lookups include closed and nonaccepted records and recognize promoted HSD/Jira references. "By platform" expands to all catalog platforms. General Query preserves complete prompts, history and reviewed answers without application character or turn-count caps. Provider context/output capacity, account quotas, HTTP payload limits, session lifetime and request timeouts still apply; failures remain explicit and never bypass evidence validation.
   - **General Query indicator evidence:** TPT, indicator and indicator-percentage questions load the requested Design, Ingredient and/or OEM Indicator tables through the same data-only SQL loaders used by the dashboard modals. Evidence includes all grouped rows, published CMF Overall/Disposition/Resolution TPT in days, approved/ASK/REJECT counts, percentage numerators/denominators, and available SW Image Freeze metadata. Internal sample counts validate missing measurements but are not sent to the model or added to answers. Requested portal/database values are reused directly, not manually recalculated from records; unrequested statistics are omitted. Unspecified TPT refers to explicitly named CMF Overall TPT. Measured zero is distinct from an empty average; missing measurements are unavailable, zero percentage denominators are undefined, and tied maxima are retained. Indicator-only rankings omit unrelated full Issue List text, not indicator rows or server record aggregates; mixed detail requests retain full record evidence. Generation and independent review receive the same typed indicator selection and complete published evidence.
   - **Indicator measurement scope:** existing dashboard indicator definitions are preserved, not replaced by canonical Summary-card definitions. Ingredient approved counts exclude duplicates; Design/OEM approved counts include them. Platform Overall TPT averages approved `days_active`; Disposition and Resolution use their existing must-fix date expressions and SQL integer-average semantics. Overall-dashboard indicator Overall/Resolution TPT instead use valid request-to-implementation intervals across source issue rows, while its Disposition placeholder has no measured samples. These differences are declared in evidence. Do not sum or pool displayed averages, confuse ASK with the Pending queue, or infer root causes from closed-reason percentages. Platform/date scope is honored, but these tables do not apply question-specific record filters or unique-only requests. Platform Design Indicator retains its metadata join and explicitly declares unmatched-design coverage limitations. Existing chat answers are not rewritten automatically.
   - **General Query recency:** "latest accepted CMF" ranks accepted must-fix records by `date_cmf_decided`, including duplicates and already-closed CMFs. "Recently closed" uses `closed_date` for complete/rejected records; "recently updated" or "recently modified" uses the record's `updated_date`, not `status_updated_on` or a linked issue timestamp. Explicit "by ... date" ordering takes precedence; otherwise the event described as recent controls ordering, so "recently updated accepted CMFs" uses update time. Unqualified sightings use `submitted_date`, and pending request recency uses `date_cmf_ask`. Missing ordering dates remain unknown, not replaced by another timestamp. These are assistant ordering conventions, not a universal portal sorting rule.
   - **General Query execution:** the General-only evidence snapshot reuses canonical summary and weekly-trend loaders but skips dashboard-only presentation calculations and dashboard-panel cache copies. Source IDs, fields, full history, date and duplicate rules, live HSD discussion pagination, retries and independent hash-bound review are preserved. Provider HTTP connections are reused only for General Query; other assistant transport behavior and dashboard/Trend snapshot defaults are unchanged. Metadata-only `Server-Timing` headers and trace entries expose `cmf_data`, `cmf_hsd`, `cmf_generate`, `cmf_verify` and `cmf_total` durations in milliseconds; timing collection cannot fail an answer. No stale-answer cache, evidence truncation, answer-schema change or parallel HSD fetching is introduced. The optional live equivalence test in `Scripts/tests/portal-integration.test.js` runs when `CMF_PORTAL_TEST_URL` is set and removes its temporary local handler in `finally`.
   - **General Query token usage:** a normal answer uses one model generation and one independent verification request; format repairs or rejected-answer revisions can require more calls. General Query losslessly packs consecutive sources sharing a platform, section and field schema into shared columns and ordered rows, retaining every exact source ID, field name and value. Both generation and review receive the same complete evidence; canonical contexts, full history, detailed text, date rules, citation/answer schemas and verification gates remain unchanged. Packing is used only when its serialized JSON is smaller than the original, and Trend Graph is unchanged. Repeated field labels consume less input text, but large explicit detail requests and histories still consume tokens. Character-size reductions are not exact token or credit savings; billing depends on the provider's tokenizer, model, cache policy, retries and account pricing.
   - **Aggregate General Query evidence:** count, total, distribution and component-share questions retain canonical definitions, status/disposition/classification counts and requested breakdowns without attaching unrelated full per-record text merely because the question says "issues", "records" or "tickets". All scoped records still participate in server-computed aggregates and reconciliation. Explicit lists, identifiers, fields, text, dates, recency and unsupported detail filters retain the complete record-evidence path; mixed count/list questions are not truncated. This avoids oversized aggregate prompts without changing provider limits, timeouts or independent review. Very large explicit full-detail/history requests remain subject to provider capacity.
   - **General Query platform scope:** "each platform", "each of the platforms", "across each/every/all platform", "per platform" and "platform-wise" resolve all available catalog platforms when the question does not explicitly name a platform/family subset. These phrases override the active dashboard and inherited conversation scope. Named subsets and unqualified current-platform requests retain their existing behavior. In count/split questions, "each platform" remains aggregate-only; "each record", explicit lists and requested record fields still retain complete detail evidence.
   - **General Query intent:** a typed server plan resolves platform scope, references, metrics, unique accepted population, grouping, record filters, date ordering and requested list size. The production evidence loader, answer generator and independent reviewer receive the same resolved plan; the original question and complete conversation remain available. Status exclusions such as "excluding Closed" or "without duplicates" share predicates between detail lists and separately labeled query-cohort counts/breakdowns. Canonical dashboard totals remain unchanged. Explicit CMF disposition queries can select nonaccepted scoped Issue List records; Pending remains a separate queue. Stored-field equality/inequality supports aliases such as `owner = 'Actual owner'` and `component = iGFX`; quote multiword values and combine conditions with AND. Explicit comparisons on submission, request, acceptance, implementation, closure and update date fields apply within the active dashboard date scope, not instead of it. Date-only equality compares calendar dates; missing/invalid fields do not establish matches or nonmatches and have separate coverage evidence. Unrepresentable field predicates and conflicting platform-count conditions return clarification, not guessed filters or generated SQL. Current-summary platform eligibility reuses the chart predicate grammar while remaining separate from record-status selection. Earliest/oldest/ascending requests sort ascending; unknown dates stay last. Requested list size guides the answer, never truncates matching evidence or stored fields. This is a bounded deterministic grammar; arbitrary natural-language conditions are not guaranteed to normalize. Existing citation/hash-bound review, follow-up reference protection, provider limits and date/population safeguards remain. PPT/report request parsing is unchanged.
   - **Chat table copying:** each generated General Query table has an icon-only Copy table control. It writes the complete table as styled HTML and tab-separated text for rich-text and spreadsheet pasting, with a legacy browser fallback and explicit copy status. Destination applications determine the final paste formatting; no rows are truncated and surrounding answer text is not copied. Trend Graph emits graphs instead of text or tables.
   - **Chart downloads:** every Trend Graph download icon offers PNG image (the existing 3x-resolution export). Editable PowerPoint is offered only for native PowerPoint chart types: Bar, Horizontal Bar, Line, Area, Stacked, 100% Stacked, Pie, Donut, Scatter and Combo. Sankey/Alluvial remain available as graphs with PNG download only; unsupported chart types cannot export as PPTX. PPTX exports contain one slide generated locally with the pinned PptxGenJS 4.0.1 browser bundle in `Scripts/pptxgenjs-4.0.1.bundle.js` (upstream: https://www.npmjs.com/package/pptxgenjs, MIT license), using native charts with embedded Excel data so values, labels, colors and chart formatting are editable. All source categories and values are retained, including those outside the current zoom window, and the original snapshot is included in slide notes. No database, AI request, server report or PPT template change is needed. Export errors are shown on that chart; PNG is never silently substituted for PPTX.
   - One-click local IIS Express launcher (`Start_CMF_Portal.bat` on port `8080`).

### Configuration vs. Code Ownership

- **Driven by `App_Data/cmf-assistant-config.json`:** GNAI endpoints & models, HSD REST settings, Reports Python path, scoring rubrics/symptoms, dimension weights, `cmfOkMinScore` / `cmfReviewMinScore`, mandatory requirement flags, `gatingGuardrails`, `permutationAnalysis`, feedback memory, and jargon synonyms.
- **Driven by `Web.config`:** SQL connection string (`gfxitt`), shared `GNAI:ApiKey`, `GNAI:Proxy`, `GNAI:RequestTimeoutSeconds`, and optional `HSD:ApiToken`.
- **Driven by `App_Data/dashboard-ai-config.json`:** Dashboard AI Insights model override and cache signature.
- **Fixed in C#/CSS/JS:** Priority 1–6 post-scoring disposition gate and hybrid 7-point SQA rules (`CmfRecommendationService.cs`), duplicate `client_platf` tenant qualification (`HsdPortalService.cs`), 3-chapter Story Brief layout and 1–2 line Debug Summary validator/5-day staleness rule (`AiSummaryService.cs`), and UI theme (`cmf-portal-theme.css`).

## Prerequisites

Install or confirm the following on your Windows machine:

1. Visual Studio Code
2. .NET Framework 4.8 Developer Pack or runtime
3. IIS Express
4. Access to the configured SQL Server database used by the `gfxitt` connection string
5. Python, only if you want to use the Reports Assistant Python analytics flow
6. Network access to the configured AI and HSD services, if AI features are required

Recommended IIS Express path:

```powershell
C:\Program Files\IIS Express\iisexpress.exe
```

## Project Structure

Important files and folders:

```text
CMF_Web_portal.aspx                  Main Web Forms page and client-side UI
CMF_Web_portal.aspx.cs               Main code-behind logic for tabs, dashboard, grids, AI WebMethods
App_Data/cmf-assistant-config.json   GNAI endpoints/models, HSD, Reports Python, UI integration and feature rules
Web.config                           SQL, shared GNAI token/proxy/timeout plus ASP.NET .NET 4.8 and IIS configuration
Web.config.example                   Deployment template for infrastructure and runtime settings
App_Code/                            Server-side services for AI, CMF recommendations, Ask CMF Pulse, HSD, reports
App_Data/                            Configuration JSONs, feedback memory logs, and generated report artifacts
docs/ai-skills/                      Feature specifications for AI Debug Summary, CMF Analysis, and AI Issue Details
Content/                             CSS and generated report content
Scripts/                             JavaScript, unit tests (`Scripts/tests/`), and Python analytics scripts
bin/                                 Runtime assemblies required by the Web Forms app
```

The runtime entry point is `CMF_Web_portal.aspx`.

### Platform Discovery

Platform buttons and Overall aggregation discover populated HSD source tables on
each request, rather than enumerating a fixed platform catalog. Sources must be
`dbo.CMF_<platform>_ALL_COMPONENTS_TABLE` tables with at least one positive numeric
`cp_id`. Empty tables, the synthetic Overall name, and names containing dummy,
backup, archive, temporary, or test tokens are excluded. Table identifiers are
validated before being used in SQL.

New imported platforms become selectable automatically, without code changes or
an application restart. Labels are derived from source names; known metadata only
provides optional display labels, links, and report prompt aliases. Selection
validation, Overall sources, and report platform resolution share the discovered
list. Discovery is cached only within the current request, not across requests.
It is independent of dashboard date filters.

Platform buttons are ordered by descending CMF Summary Open count, then descending
Implemented count, then descending Pending count, then descending Total CMFs count.
Complete ties are alphabetical.
The ranking follows the active dashboard date filter and the Summary's count
definitions, including duplicates. Overall is always last and aligned to the
right edge of the dashboard platform rail when there is available space.
Each fresh page load, including a reload, selects and displays the leftmost
ranked individual platform. Explicit platform selections persist during postbacks.

### Platform Membership

Platform reads use exact comma-separated `processor` tokens, not substring matches.
For example, `novalake_hx` belongs to NVL-Hx and does not match NVL-H;
`arrowlake_hx_816_refresh` belongs to ARL-Refresh rather than ARL-H or ARL-Hx.
`CmfPlatformCatalog.GetProcessorTokens` maps the current platform aliases and
processor variants. New platform codes default to their lower-case table code;
add aliases there when the HSD processor vocabulary differs from that code.

The shared read boundary applies this rule to platform rankings, dashboards,
Overall sources, issue lists and details, Pending, exports, Reports Assistant,
Insights and trends. Existing date, status and `cmf_duplicate` definitions are
unchanged. An issue explicitly tagged with multiple supported processors remains
in each corresponding platform. Blank, null and unassigned-only processor values
are retained because they do not establish a different platform membership.

Pending tables have no processor column, so their reads check matching issue IDs
in the corresponding platform issue table. Known mismatches are excluded;
pending-only records without processor evidence are retained. The filtering is
read-time only: it does not delete database rows, alter imports, or update HSD.

### Dashboard AI Insights

Individual platform dashboards use `CmfPlatformBriefingService` through the
snapshot-validated `GetPlatformDashboardSummaryBriefing` and
`GetPlatformDashboardCustomerBriefing` endpoints. Summary and Customer Issues have
separate evidence, jobs, provider-bound caches and approval identities:
`platform-summary-briefing-v1` and `platform-customer-briefing-v1`. Summary excludes
customer records/coverage; Customer Issues receives only those records/coverage.
Customer-only evidence changes do not invalidate Summary results. The browser
publishes the reviewed Summary first, then starts Customer Issues; an AI failure
in either panel does not clear or suppress the other panel's approved findings.
The legacy combined `GetPlatformDashboardBriefing` endpoint remains compatible.
Overall uses the same
generation-and-independent-review engine through `GetOverallDashboardBriefing`,
with a separate `overall-page-briefing-v1` result/cache identity. It analyzes its
own server-owned Overall snapshot, not platform-generated findings or summaries;
the active UI no longer calls the old aggregation/ranking/Summary endpoints.
Both panels share the latest one-prominent-observation Summary rules, uncapped
material findings, optional Open ingredient splits, separate pending/TPT topics,
Source controls and tab styling. Platform panels retain Summary and
Customer Issues tabs with independent loading, failure and empty states.
Overall is Summary-only: customer issue records and their
coverage metadata are excluded from its AI analysis and review, not merely hidden.
Component/ingredient AI Open observations use unique counts and unique
denominators only, labeled `(unique)`. Overall ingredient/platform Open totals
likewise exclude duplicates and do not add LOS subsets. Their strict status=open
population remains separate from headline and OEM Open counts. Design-based
count and coverage observations retain combined counts, labeled
`(unique+duplicates)`. Both generation and independent review require these
labels; local validation rejects missing or incorrect population labels.
Milestone summary Open cells use `unique(LOS)+duplicates`; duplicate LOS counts
are not collected, displayed or supplied as evidence. Overall heatmap duplicate
tooltips contain counts only, and LOS-based risk coloring subtracts unique LOS
only. Duplicate totals, issue links and unique LOS counts remain available.
C# normalizes the
selected dashboard's Summary/TPT metrics and all populated ingredient, pending,
milestone and design rows into typed evidence. It removes hidden issue-ID payloads,
excludes Total rows from denominators, separates unique/duplicate/LOS/aged counts,
and includes recognized SW image freeze dates without guessing unknown formats.
Both panels describe today's situation only, with optional significant
yesterday-to-today changes. Weekly chart history, weekly activity totals and
seven-day KPI estimates are excluded; chart view/range does not affect insights.
The existing persistent cache retains today's and the previous captured snapshot
per user, platform, configuration and date scope. A baseline qualifies only when
captured exactly yesterday in the same scope; missing or stale baselines produce
current-only insights, never invented changes or missing-history bullets.
Daily capture starts on first use, so yesterday comparisons are unavailable until
a valid previous-day snapshot exists. Numeric changes require both an absolute
difference of at least 2 units and the existing 10% relative threshold (at least
2 from zero); relative day-change percentages never appear in generated text.
Individual-platform Summary may show verified current population shares.
Summary/TPT and matching
table measurements are eligible, along with material captured design-field
changes. Aggregate row changes are not proof of individual CMF transitions.
Unchanged freeze countdown aging is not treated as a sudden change. Yesterday
values are observed snapshots, not estimated end-of-day balances. Hidden
comparisons remain excluded. Daily capture writes cache files, not database rows.
Closed carries an explicit Total CMFs denominator from the same accepted-record
summary population (including duplicates). Pending assessments are a separate
queue, not an additional disjoint status bucket to add to accepted summary counts.
Generation and review use these declared populations and denominators rather than
inferring shares from unrelated headline values. Review failures retain private
structured claim/reason diagnostics in the server cache; the public response and
UI never expose rejected draft text or reviewer explanations.

The LLM writes and ranks every significant nonredundant observation, with no
fixed target, maximum finding count or top-N selection. Larger evidence payloads
are batched by size and every batch is independently verified. All approved
findings retain their AI-generated batch order without another ranking-only call.
There is no final cross-batch reranking request. Numeric, date, schema,
citation and previous-day guards run before independent semantic verification.
`DayChangeEvidenceIds` identifies eligible significant day-over-day evidence;
`change` without such a citation and all `trend` findings are rejected. Current
concentrations and cross-measure observations remain `cluster` and `pattern`.
One local-validation correction and one independent-review correction are permitted
per batch, each with full rejection feedback and fresh verification. A local repair
does not consume the chance to address subsequent semantic rejection. At most three
generations and two semantic reviews run per batch. Malformed review JSON, missing
checks, invalid flags or stale hashes permit one additional review-only repair per
batch, with unchanged findings and approval hashes. This does not consume a draft
correction or publish the rejected response. A reviewer reporting omitted material
coverage must supply `coverageReason`; that reason drives fresh generation and
independent review instead of being treated as a transport failure. Within a server job,
provider failures do not trigger another generation correction. No unapproved
or canned prose is shown.
If a job ends with a known draft-validation, verification or transient-provider
failure, the browser keeps the panel loading and requests at most one replacement
job for that same panel and snapshot. Malformed draft JSON is an invalid schema;
known TPT, population, source-selection and wording rejections retain their checks
and use the existing recoverable failure categories. Unknown errors, authorization,
exhausted rate limits, cancellation and expired snapshots do not force automatic
regeneration. Transport retries poll existing work rather than restart generation;
stale replies cannot publish into another dashboard or replace the other panel.
Dashboard AI permits at most three concurrent requests across all panels. Starts
remain globally paced at least three seconds apart, including retries. Provider
`Retry-After` cooldowns are shared and cannot be shortened by another response;
backoff, cancellation and retry bounds remain enforced. Approved scoped caches
are reused without another model call.
Platform AI Insights cards provide separate Summary and Customer Issues views using
the existing assistant-section styling and expandable supporting evidence,
without pagination or a finding cap. Summary contains populated Highlights and
Lowlights boxes. Customer Issues contains separate populated Open and Pending
boxes, grouped using reviewed CustomerIssues Sources rather than title keywords;
queue aging, ownership and aggregate metrics remain in Summary. Empty
finding boxes remain hidden; each independent panel retains its tab and status
message after Summary finishes. Tabs support arrow/Home/End keys, preserve each
view's scroll position and Source expansion, and make no additional AI request.
The footer, progress and error message reflect the selected panel. Refresh retries
only that panel, retaining the other panel's approved content. Interrupted polling
of the other panel resumes without restarting its server AI job. Client responses
are bound to panel pipeline, platform snapshot and current request generation;
stale/wrong-panel responses and unreviewed findings are never published. Expired
snapshot requests require a dashboard reload rather than more provider work.
Source controls use distinct panel IDs, even when both jobs return `f1`.
The model's reviewed section classifications remain unchanged; the display grouping
does not require regeneration or weaken evidence approval. The LLM writes a short dynamic bold
topic subheading (at most 8 words/64 characters) plus exactly one sentence (at most
35 words/280 characters). Subheadings and bullet text are indented beneath the
heading; each item ends with a Source link that toggles its own backing data
immediately below it, preserving expanded state during redraws. Empty sections
are omitted. Each Source drawer identifies the section/row and exact fields
selected for that finding, explains the denominator population, and shows scope,
measurement dates and essential context. A short model-written justification
explains why those fields support the observation; unrelated milestones and
routine zero-valued fields are not dumped into the drawer. The full source rows
remain available to the independent reviewer. Field selections, explanations and
rendered backing text are validated and bound to the approval hash.
Priority order is retained within each section. Section choice,
tone, sentence format and title are included
in independent review and bound to the approval hash. Favorable/adverse judgments
such as strong closure, low backlog or fast turnaround need an explicit target or
supported comparison, not just an absolute value. Overall and individual-platform Summary
uses short topic labels, one data-first sentence and verified whole percentages
beside current count-of-total measurements with valid explicit denominators.
Its dedicated client-style contract is shared by generation and independent review:
Title Case labels, natural subject-led sentences, no table/field narration or minor
comparison tails. Highlights prioritize design coverage, qualifying Disposition TPT
and accepted-CMF closure (including duplicates). Lowlights prioritize qualifying
Overall TPT, aged assessments, material Open ingredient concentration, the exact
design with the largest Open backlog, and material pending ingredient backlog.
Only material source-backed items are included; no fixed finding quota is imposed.
Shares round to the nearest whole number, halfway away from zero, and Source
discloses the derived share. Generation and review packets include server-calculated
`VerifiedShares` keyed by evidence ID and aligned with each row's measurements to
avoid repeated arithmetic and rounding. Null shares remain unavailable, not zero;
the independent reviewer still checks the selected field, values and population.
Fresh generation still requires model generation and independent approval.
Category-style design labels are allowed, but exact
design identifiers remain in the sentence. Lowlights are labeled
`Lowlights`. Customer Issues retains its counts-only policy. Overall uses its
own complete dashboard tables and preserves OEM-column, dated-age-chart and
open-matrix populations, including material assignment coverage. Current Overall
aged/unassigned exposure still requires at least two assessments. The sample supplies style, never live facts or
unsupported Strong/Healthy judgments; independent approval is still required.
Overall and individual-platform Summary also support a numbered `Recommended Focus Areas`
section. Useful source-backed TPT investigations, named open-backlog priorities
and aged/pending assessment actions follow the factual Lowlights rather than
replace them. Every selected recommendation field must also support a factual
Lowlight. Brief references to the same gap, aged count, threshold or exact entities
are intentional; copying a full factual sentence or repeating statistical paragraphs
is not. Related ingredient/design open priorities may share one action,
without adding counts or implying common records or causes. Recommendations
retain Source links and independent review; they propose review/prioritization,
not proven causes, specific fixes, guaranteed improvements, owners or deadlines.
Action sentences may omit ratios/percentages while preserving essential counts,
thresholds and exact TPT target deviations. Empty sections are omitted.
Overall's later complete-table batches receive earlier approved actions for
generation and independent review, retaining distinct factual Lowlights without
repeating an already-addressed action. Batch-cache identity includes those prior
actions so an approval cannot be reused under different preceding recommendations.
Both panels check requested TPT, headline Open and pending-assessment coverage
before adding points. Positive current TPT averages at or below their own
user-provided references (Disposition 2 days, Resolution 18 days, Overall 21 days)
can qualify as Highlights. Equality is a neutral meets-target assessment, not
proof of fast or maintained handling; below-reference values use favorable
reference comparisons. Above-reference values qualify as adverse Lowlights only
when the gap is at least 20% of the reference and at least one day. Slight
above-reference gaps, zero and unavailable cards remain omitted. TPT titles stay
qualitative and sentences concise. Above-target sentences use plain `above target`
or `exceeds target` with the exact excess in days, even for large gaps.
Client Summary TPT sentences allow up to 35 words, including a short improvement
or review implication that does not assert a known cause. Other factual TPT paths
retain their 12-word limit. Source retains the actual average, its target and the
selected difference. Generation,
validation and independent review reject exaggerated qualifiers such as `well above`,
`far above` and `much beyond`, without changing eligibility or weakening source checks.
Stable or maintained claims require actual history; no SLA or invented temporal progress.
Milestone-share/ranking/distribution-only points are omitted; milestone context
remains available for distinct material open/LOS/pending concerns or eligible daily changes.
Dedicated LOS-only findings are omitted, including LOS-only daily changes. Relevant
LOS detail can qualify a broader Open or ingredient finding, without a separate
recap. Generation and independent review enforce this scope; omission does not
fail completeness. Titles prefer specific queue, backlog, ingredient and design
wording rather than repeated generic "exposure" labels.
Distinct measures are not added together. Open/pending balances are added only when their exact metric
and population are not already covered, including pending totals used in
age/assignment/concentration findings. Each Summary bullet covers one prominent
observation in the short bold-topic plus concise-sentence style. Material aging,
unassigned-iDST (Overall only), pending ingredient, closure/backlog, design breadth/named maxima
and each qualifying TPT measure remain distinct. Include all material nonredundant
observations without a count quota; do not add filler or repeat an observation.
Essential same-observation qualifiers and meaningful runners-up can stay together.
Customer Issues grouping is unchanged; no aged/unassigned overlap is inferred.
Standalone iDST assignment, missing-owner and assignment-coverage items are excluded
from individual platform AI insights; their omission does not fail completeness.
Overall AI insights retain material, evidence-supported iDST items. Dashboard
assignment data and necessary Source context remain available; material aging and
ingredient observations are not removed.
Only independently material backlog review needs qualify for attention-tone
Lowlights in platform and Overall Summary. A nonzero Open balance or small share
against supplied same-population Closed/Total counts is not enough: routine small
balances may be omitted without failing completeness. Meaningful relative-share
qualifiers can instead be neutral Highlights when supported by explicit current
counts and denominators, never interpreted as safe performance. Material concentrations, ingredient/design
exposure, aging, assignment gaps (Overall only) and qualifying adverse daily changes remain
eligible even with a small overall Open share. Generation and independent review
enforce materiality before section choice; attention means review priority, not
proven poor performance. Supported favorable changes and broad zero-open design
coverage can still qualify for Highlights.
Other Highlight candidates include broad complete-table coverage with zero or at
most one Open design-table record and, in Overall, pending iDST coverage. Exact zero/one/multiple
design counts include all non-Total rows; they do not prove unique CMFs, delivery
readiness or SLA compliance. Not being counted as aged does not establish valid
request dates or within-threshold ages; no such queue-wide complement is inferred.
Complementary coverage recaps are not separate findings of the same observation.
Open headline counts include accepted
duplicates; the pending queue and unique-only milestone/heatmap counts remain
separate. Independent review checks these baselines and rejects duplicate coverage,
unsupported comparisons and misleading zero-duration claims.
Open duplicate/unique counts are projected only from the server-owned Open card's
exact duplicate metadata, with duplicates bounded by Open. Missing, malformed or
other-population metadata stays unavailable; all-status or cross-table duplicates
are never subtracted from the headline. User examples guide qualifiers, never
actual counts, findings or a required number of Highlights.
The snapshot retains typed oldest-pending age for dashboard use, but briefing
bullets and selected Source fields omit it. Briefings use explicit cross-milestone
ingredient Open totals (unique only; duplicates excluded and LOS remains a
subset), and combined unique+duplicate complete-table design exposure counts,
including zero-Open designs.
These can strengthen existing findings without implying an SLA breach or design
readiness. Their Sources retain the calculation basis and exact populations.
Prominent Open ingredient bullets normally give the total and meaningful runners-up.
Duplicate component/heatmap counts are excluded from AI evidence; unique LOS
detail remains optional unless material to the claim. Sources select only
supporting fields. Pending ingredient findings retain material ingredient splits,
using explicit all-iDST ingredient totals when rows repeat; supported aging and
assignment detail stays within its own population. Generation and independent
review require these details without adding redundant findings.
Open and Pending customer briefings use scoped database customer/title pairs,
not invented symptoms or customer names inferred from design prefixes. Missing or
conflicting metadata is excluded, duplicate source-platform/issue keys are
deduplicated, and description coverage remains explicit. Reported symptoms are
qualitatively summarized in separate Open/Pending groups under Customer Issues
as issue-based bullets rather than one omnibus bulletin per status. Distinct
symptoms remain separate even for the same customer; only overlapping reports
of the same symptom, function and scenario are merged, retaining each customer
attribution without implying a common cause. All material distinct issues remain
eligible without a count quota. Independent review rejects unrelated bundled
issues and requires fresh reviewed regeneration, with source title text in Sources
(percentage expressions omitted to preserve count-only backing data);
issue IDs are not passed in the model evidence. Independent review must approve
customer attribution and symptom wording before anything is published.
Each complete Open/Pending customer population and its coverage metadata stay
together in a platform analysis batch, avoiding split-population analysis without
truncating evidence. Briefings do not decode unexplained abbreviations in titles.
Language follows a plain executive briefing: familiar 2-5-word topic labels,
direct verbs (closed, leads, accounts for, includes), and data-first sentences
of roughly 12-25 words when essential qualifications allow.
Subheadings prefer an evidence-backed modifier plus topic so they hint at the
finding: predominantly closed, concentrated pending assessments, leading or
joint-leading ingredients, aged exposure, or significant previous-day change.
Ranking, majority and exposure modifiers need supporting counts and correct
scope/ties; strong, low, limited and fast still require a target, benchmark or
supported comparison. The reviewer checks each modifier independently. A factual
topic label remains valid when no interpretive modifier is supported.
Numeric sequences, zero-valued row lists, repeated claims and methodology narration stay out of the
main bullet. The independent reviewer checks clarity without dropping scope,
units, comparison dates or estimated-history qualifications. Redundant current
capture dates and calendar conventions remain in Source. A writing-style
version in the evidence hash invalidates older wording without changing layout.
Measurement column names are supplied once, with complete
typed rows shared by the analysis and verification prompts. Batches use this
compact serialized size, not repeated per-measurement JSON property names.
Overall additionally sends repeated per-section context once, with exact row
overrides. Both generation and independent review receive the same lossless
representation; measurements, units, dates, populations and all rows remain intact.
Batch sizing includes the shared context itself.
Individual-platform Summary prefers one short, specific Source explanation per
cited row rather than repeating counts, ratios, rounding and scope already in
the backing fields. Essential qualifications, complete evidence and independent
review remain required; there is no new finding or evidence quota.
On an initial platform load, the first running Summary response starts a one-shot
Customer Issues prefetch for the same snapshot, allowing the independent jobs to
overlap. Prefetch never publishes data or forces regeneration; normal panel
requests still validate responses, handle failures and publish approved results.
It is aborted on panel reload/navigation and skipped for Overall and explicit
refreshes. Running platform Summary jobs are polled every 1.5 seconds; Customer
Issues and Overall retain their three-second interval. Provider concurrency and
global pacing are unchanged, so fresh generation still depends on model latency.
Successful results are cached for 30 minutes by evidence, writing style, platform, configuration,
scope, calendar date and provider, so unchanged same-day page reloads reuse work
instead of restarting it solely because the capture timestamp changed. Approved
results are also persisted through the existing assistant cache and reused after
application restarts only while fresh and matching the same source, scope,
pipeline and provider key. Drafts and failures are never restored as approved results. Failed
results are cached for one minute. Explicit Refresh retries the same page snapshot.
Overall checkpoints only independently approved batches for 30 minutes, keyed by
the complete source/policy/provider and exact batch evidence. Failed or interrupted
runs can resume that work, including after an application restart, without
regenerating approved batches. New batches still receive independent review, and
no partial result publishes. Refresh on a completed result bypasses batch reuse.
Expired, evicted or changed page snapshots still require a dashboard reload to
keep the analysis aligned with the visible page; the panel's refresh control
performs that reload after receiving `ReloadRequired`.

Platform polling retries transient transport failures, request timeouts and HTTP
408/429/5xx responses twice, without forcing a fresh analysis or resetting completed
progress. Invalid scope, snapshot or result-shape responses are not retried.
Both Overall and platform panels allow one fresh analysis per load after a known
recoverable generation/review failure, provider timeout, empty response or temporary
provider unavailability. That retry keeps the same snapshot and scope, hides rejected
findings, and stops on a scope change. Authorization, exhausted rate limits,
cancellation and unknown failures do not trigger automatic regeneration. A failed
retry leaves one concise user-facing notice; technical failure text is not rendered.
Provider failures are distinguished from evidence-verification failures. Safe
response/trace diagnostics include `Stage`, `Requests`, `ElapsedMilliseconds`,
`LastRequestMilliseconds` and controlled `FailureCode` values; raw provider errors,
credentials, prompts and unapproved findings are not exposed. Request durations
and controlled failure metadata are also saved privately for troubleshooting
provider, format and verification failures after application restarts. Durations
include queueing, pacing and any bounded provider retries. Each batch still needs
analysis and independent verification; corrections can add calls, and all dashboard
AI calls share the provider's serialized request queue. Two clean batches require
four calls rather than five because the extra ranking-only request is removed.
Cached approved results require no provider call; cold-run duration still depends
on provider response time and quota waits.
`AI:InsightsRequestTimeoutSeconds` defaults to 120 seconds per provider attempt,
excluding queue/cooldown time. No verification checks or finding-count guarantees
are relaxed to reduce latency.

Overall additionally projects its visible OEM counts and resolution TPT, current
pending-age buckets, and open-CMF heatmap cells and derived platform/ingredient
totals. Unique CMFs, duplicates and LOS subsets remain separate. OEM status
definitions and heatmap's strict Open population are explicit; pending-age
denominators exclude records with unknown ages and are not assumed to equal the
full pending queue. Historical OEM trend fields, predictions and hidden IDs are
excluded. Overall evidence tables remain intact within generation/review batches,
even when one complete table exceeds the nominal compact-size budget, so global
denominators and rankings are checked against the entire comparison population.
No rows or findings are capped. Snapshot tokens are user-bound and checked against current Overall
membership, configuration and date. Overall uses the same Highlights/Lowlights
boxes, concise bold titles, icon-only expandable justified sources, progress,
refresh, cache expiry and bounded transport retries as individual platforms.

#### Retained Legacy Insights APIs

The remainder of this section documents the retained
`CmfRenderedInsightsService` / `CmfDashboardSummaryService` APIs, not the active
Overall AI Insights panel. Their inputs are
projected from the same server-owned `HomeDashboardSnapshot` that supplies the
selected panel's KPI cards, component/ingredient summary, pending summary,
and milestone tables. Calendar-week chart buckets are not Insights inputs. Platform selection,
dashboard date filters and Overall exclusions apply. Hidden fields, raw HSD text,
forum enrichment and categorical issue grouping are not inputs.

Highlights is a short briefing grouped into Needs Attention and Progress.
Mixed Signals is a finding label within Needs Attention, not a separate group.
Current pending age and iDST coverage findings also belong in Needs Attention,
without claiming a proven bottleneck. Related measures become one conclusion,
such as Closed totals and Open backlog both being higher. Open, Pending and Closed changes require
both at least two requests and a 10% change (at least two requests when the
previous count is zero). Both components must qualify for a combined closure/backlog finding.
The rule applies before ranking and Overall aggregation; one-request changes are
omitted even when their percentage is large. Flat comparisons, routine totals and redundant
individual signals are suppressed. Each conclusion has a short implication;
numbers and source labels sit in expandable Supporting evidence. Summary
comparisons use only a rolling seven-day lookback: current snapshot values versus
reconstructed end-of-day estimates exactly seven dates earlier. Evidence names
both dates. These are balance/average changes, not event counts or averages for
only cases handled during the last seven days. Short date scopes that hide KPI
comparisons do not supply them.

TPT metrics moving in the same direction share one finding per category in both
platform and Overall Insights. Improvements and degradations remain separate.
Only changes of at least two days and 10% are included (two days when the
previous value is zero). Small or unchanged metrics are omitted before grouping.
Each grouped finding retains the individual
metric comparisons in Supporting evidence. Grouping happens before ranking and
pagination, and Overall preserves the per-platform comparisons without averaging
the different TPT metrics together.

Trends uses Direction Over Time and Concentration. Workload, pending-queue and
milestone distributions are labeled subtypes of Concentration, not extra groups.
Direction Over Time requires supported rolling-window history; two KPI endpoints
alone do not establish a sustained daily trend or reversal.
Only populated groups are rendered. This small, server-owned vocabulary changes
only when a finding represents a genuinely different decision; the ranker cannot
create categories. Concentration shares use the same table's
row population, exclude its Total row and do not count parenthesized LOS subsets
again. Unrecognized cell notation is not guessed. Pending findings can identify
missing iDST contacts and the displayed age-marked portion, without asserting a
cause or a fixed SLA. Missing-contact findings require at least two affected
requests. Age findings require at least two aged requests, at least half the queue,
and a known positive age threshold; zero-day and missing/invalid thresholds do
not produce delay highlights. Titles use actual counts, not "many" or "doubled".
Comparison titles say higher/lower than a week earlier rather than claiming a
sustained trend, acceleration or proven throughput improvement.
Component distributions are current, not historical trends.
Calendar-week flow, week-end snapshots and multi-week chart directions are not
used to infer seven-day findings. The dashboard charts themselves are unchanged.
There is no partial-calendar-week caveat or separate missing-history card.

Each platform makes one short ranking request per changed input/configuration,
plus bounded retries if throttled. The model may return only arrays of known
fact IDs; the server rejects unknown, duplicate or wrong-view IDs and unexpected
response fields. Every Highlights/Trends title, count, explanation and source label comes from
canonical server-generated facts, never model-written prose. No HSD retrieval,
technical-similarity analysis, reasoning, predictions or generated root causes
are performed by the active pipeline. Five findings are shown per page; remaining
findings stay accessible through pagination. Empty briefings skip the model call.
The ranking request includes compact finding summaries rather than full tables.

Overall Summary uses `CmfDashboardSummaryService` and the user-bound
`GetDashboardSummary` endpoint. A background LLM generation request receives only
eligible findings, including titles, summaries, scores, platform/date scope,
current/prior values, dates, units, population denominators where available and
the reconstructed-history flag. Missing denominators remain null, not zero.
The model writes up to three natural-language claims, each with a separate
verified platform scope, one to three cited fact IDs and an optional cautious
review suggestion. There are no C# sentence alternatives or exact prose matches.
Server checks enforce schema, citations, single-platform scope, text limits,
supported dates, numeric values and directly associated units. This legacy
rendered-fact Insights pipeline does not show percentages: its prose,
review suggestions, Highlights, Trends and
supporting evidence use counts, count differences and days instead. Generation
and verification prompts prohibit percentages; server validation rejects percent
symbols and percentage wording, including written-out values and percentage-point
changes. Internal materiality and ranking thresholds remain unchanged.
A draft remains unpublished in `ai-review`.
A second, separate LLM request checks every assertion against the cited evidence:
factual support, numeric roles (not just matching values), platform scope, units,
comparison direction, estimated-history qualifiers, citation relevance and review
suggestions. One clear history qualifier per paragraph can cover all reconstructed
prior values and their derived changes; it need not repeat "estimated" beside
each number. Summary uses "estimated", never "reconstructed"; server validation
rejects the latter in generated summaries and review suggestions. Unqualified
historical comparisons remain invalid. The verifier
must approve every check; missing, uncertain or negative checks
reject the whole draft. A validation rejection allows one corrected LLM draft
using the same source facts and safe rejection feedback, followed by fresh
verification. Repeated rejection remains unavailable; no draft or C# fallback is
rendered. Provider-level retry and cancellation policies remain unchanged.
Only controlled failure-stage and reason codes are exposed for diagnostics,
never drafts, provider errors or configuration values. Review results are bound to the exact claim text,
citations and source hash, preventing stale approvals. This semantic review is
model-based, not a formal proof; the numeric guards do not attempt to parse all
English. Unsupported causes, sustained trends, ownership bottlenecks and
cross-platform totals must be rejected. Evidence remains canonical source data,
not model-authored prose. Platform subheadings come from verified scope metadata.
Summary never substitutes canonical C# text. During generation it shows a loading
state; invalid or unavailable model output produces an unavailable state with no
claims. Only validated LLM responses can render summary claims. Empty inputs skip
the model call and show an empty state. Successful Summary results are
cached for 30 minutes per source/provider signature; failed results expire after
one minute so reloads do not remain stuck on a long-lived cached failure. Refresh
can retry immediately. Summary requests share the existing
provider pacing, retry and cancellation behavior. Each uncached Summary uses a
generation request followed by a verification request. Only opening Overall Summary
starts this analysis; Highlights and Trends keep their existing behavior.

The browser submits a user-bound snapshot token, not
raw DOM text or client-written metric values. The server validates token expiry,
platform, date and current scope before using its cached data. Legacy chart
arguments remain accepted for API compatibility but do not select weekly data.
Changing chart range/view does not restart or change Insights. Verified briefings are visible
while ranking runs and remain available if ranking fails; only completed rankings
receive the shared AI-ranked label. They are server-derived dashboard findings,
not fallback AI opinions. Caveats appear once under Scope & sources.
Each Insights model request defaults to a 120-second timeout, independently of
other assistants. `AI:InsightsRequestTimeoutSeconds` can set it between 15 and 300
seconds; this is a per-request timeout, not an issue-count or whole-job limit.

Insights model calls share one paced request slot across platform jobs, with a
three-second minimum gap between request chains. HTTP 429 triggers up to three
automatic retries, honoring numeric/date `Retry-After` or otherwise waiting
15, 30 and 60 seconds. Cooldown is shown in the status while the blue loading
strip and validated findings remain visible. Shutdown cancels waits, and a model
change stops old-config requests before retries. A cooldown longer than five
minutes or persistent throttling stops with a quota/rate-limit message rather
than retrying forever. Refresh cannot bypass the shared cooldown. Non-429 errors
and other assistants keep their previous behavior; provider quota exhaustion
still requires a quota reset or administrator action.

Dashboard GNAI model selection is stored in `App_Data/dashboard-ai-config.json`:

```json
{
  "gnaiModel": "claude-sonnet-5-5",
  "gnaiEndpoints": {
    "openai": "https://gnai.intel.com/api/providers/openai/v1/chat/completions",
    "anthropic": "https://gnai.intel.com/api/providers/anthropic/v1/messages"
  }
}
```

Changing only `gnaiModel` to a supported GNAI chat model changes the next backend
AI request without restarting IIS. Claude names select the Anthropic endpoint,
Messages payload and text-block parser. Other supported chat models (GPT,
DeepSeek and Grok) select the OpenAI-compatible endpoint and payload. Endpoint URLs
can be changed in the same JSON; HTTPS is required, and credentials stay in the
existing protected settings. With this JSON present, dashboard requests require
GNAI credentials and never silently substitute a GitHub model. Missing JSON retains
the previous shared provider settings. Malformed JSON and invalid values are rejected.

The override applies to dashboard Insights, executive summaries and blocker
forecasts, not issue assistants. The Claude Sonnet ID above is verified against
the GNAI catalog (`/meta?section=models`). Anthropic's required `max_tokens` is
16384 per request, an output budget rather than an issue/group analysis cap.
Model, endpoint and credential changes invalidate dashboard AI cache keys and
platform warm-up. Already-running Insights jobs stop further work when their
configuration changes; an already-sent provider call may finish, but its changed-
configuration result is discarded. If the panel has finished and stopped polling,
use its Refresh button to request new findings with the saved model.

Platform ranking results are cached by fact content, scope, date and provider
configuration. Polling preserves unchanged pages and updates the ordering when
ranking completes. A thin blue progress bar sits on the bottom edge of Insights
while work is running, takes no layout space and disappears on completion.
There is no normal-state ranking status box or badge. Failures retain the
unranked verified facts and show a notice with Refresh available.

Overall groups compatible findings by topic and direction/category across its
included platforms, with expandable platform-specific evidence. Repeated inputs
from the same platform are deduplicated; opposite directions remain separate.
Within Highlights and Trends, each completed platform ranking contributes the
reciprocal of a finding's position to its grouped topic's rank score. Overall
sorts by the combined rank scores, then fixed priority scores and finding IDs.
Before any ranking completes, the fixed scores provide the preliminary order;
pending or failed rankings contribute no AI rank votes and their findings remain
available. As platform rankings complete, Overall updates its priorities and
pagination without changing the verified finding text or evidence. Unchanged
ordering is possible when AI agrees with the preliminary priorities.
Platform issue totals are not added as unique HSD counts. It reuses cached
platform snapshot inputs/results; missing
inputs are built by the same dashboard snapshot builder used by that platform,
with the same seven-day comparison basis for unvisited panels. Ranking is only
queued for missing or changed platform inputs. Overall Highlights/Trends make no
additional LLM synthesis request; the separate Summary tab uses the bounded,
validated analysis described above. Neither path infers cross-platform root causes or deduplicates
aggregate counts as if they were unique HSD memberships. Pending platform rankings
are visible in its progress, and unranked facts remain available if one fails.
Opening an individual platform no longer warms unrelated platform analyses.

ASP.NET background work runs outside the polling request/session lock. The panel
shows briefing counts and AI-ranking progress separately; the model prioritizes
approved findings but does not write their text. Source preparation
is cached for five minutes and completed analysis for thirty minutes, keyed by
source, platform, prompt version and provider. Refresh bypasses completed AI results
but may reuse the five-minute source cache. Evidence tokens and paginated result
access are bound to the authenticated user. All findings remain accessible through
pages of five; pagination is display-only, not an analysis limit.

### Dashboard Date Filter

The controls at the right of the dashboard platform-selector row filter Overall and platform dashboards,
including their charts, summaries, and dashboard drill-downs. Issue List, CMF
Pending, and Reports & Analytics retain their independent scopes.
The date controls align with the AI Insights card's right edge in both Overall
and platform views, including menu expansion/collapse and horizontal scrolling.

The default range is **All dates**. **CMFs Accepted** is the fixed date basis;
there is no date-basis dropdown. Saved sessions also use this basis, regardless
of any previously selected request or submission basis.
It uses `date_cmf_decided` and includes accepted unique and
duplicate CMFs (`cmf_ok`, `cmf_duplicate`), excluding other decision states.
An active range excludes records without a decision date; All Time remains unfiltered.
Dashboard pending-request summaries show no matches for an acceptance-date range,
because pending requests have not been accepted. The CMF Pending tab is unchanged.
Today, Last 7 Days, and Last 30 Days include the current calendar day; Last 12
Months starts on the same calendar date twelve months earlier. Custom Range
includes both selected dates and is applied using the filter icon button.
Calendar boundaries use the web server's local date, consistent with the existing
portal. Date filtering itself does not reconstruct historical status or convert timezones.
Null dates remain visible under All Time and are excluded by an active range.
The selection persists in the session while switching dashboard platforms.
The existing dashboard snapshot's **Updated** date and time appear immediately
to the right of **Mode** in the shared navigation bar and remain visible on every
portal tab.

The header remains outside the workspace's native horizontal scroll container,
so it stays horizontally aligned without JavaScript scroll corrections. It stays
in normal vertical document flow and can scroll out of view.
Only the content column scrolls horizontally; the left menu stays outside it.
The menu uses native sticky positioning, following the header until it reaches
the viewport top, without JavaScript scroll-frame positioning.

### CMF Summary: Weekly Comparisons

Summary Implemented includes `status` values `implemented` and `future`; Open excludes
`complete`, `rejected`, `implemented`, and `future`. This split applies to Overall and
platform counts, duplicate notes, breakdowns, drilldowns, and summary-aligned balance
trends. Total, Closed, and TPT definitions are unchanged. Historical placement of
`future` records uses their retained implementation dates, with the same missing-date
exclusions as `implemented` records.

The same `future` grouping applies to OEM/customer summaries, ingredient/component
and design tables, Issue List counters and visibility, AI Insights Open balances,
analytics chatbot summaries/count answers, and matching drilldowns/exports. Existing
Impl/Verified tables retain `verified` and add `future`. Dated implementation activity
includes `future` only when its retained implementation date meets the existing window.
Stored status values, duplicate eligibility, Pending-request counts, Total, Closed,
and TPT calculations are not rewritten by this grouping policy.

Overall and platform-specific Summaries use the server's local date; today is partial.
Count cards compare their displayed current metric with an estimated balance
at the end of the date exactly seven days earlier, not a previous calendar-week total.
Historical reconstruction exclusions do not replace the current value with a lower
eligible-only count. Headline counts and detail tables remain unchanged; accessible
comparison labels disclose historical exclusions. TPT cards also compare today's displayed metric with
its estimated value at the end of the date exactly seven days earlier, in whole days.
Platform-specific indicators use only that platform's records, while Overall respects
the platforms included in its scope.

All CMF Summary trend indicators, including Pending and TPT, are hidden when the
applied dashboard date range is shorter than 30 days: Today, Last 7 days, or a
custom range of fewer than 30 inclusive calendar days. All dates, Last 30 days,
Last 12 months, and custom ranges of at least 30 days retain the indicators.
Headline metrics and dashboard charts are unchanged by this visibility rule.

Total CMFs, Closed, Implemented and Open compare current-state counts with reconstructed
historical balances, not weekly activity totals. Both sides use the selected acceptance-date
cohort and retain existing duplicate-row counting. Previous Total uses acceptances by
`date_cmf_decided`; implementation and closure dates place those accepted rows in their
estimated earlier states. A now-closed CMF can therefore count as Implemented or Open in
the earlier balance. Missing or inconsistent dates/status exclude a record from the
historical estimate for that metric and are reported in the accessible comparison label; the current
value remains the card's actual count. Rows accepted after the
historical cutoff remain eligible when their acceptance date establishes a zero earlier
balance, even if later lifecycle dates are incomplete. If all history is unusable, the indicator is blank. Empty cohorts retain
a valid zero change. Removed records, historical eligibility changes, and reopened or
repeated lifecycles cannot be recovered, so these are estimates, not saved snapshots.
Total and Open decreases are green and increases red; Closed and Implemented use the reverse.

TPT compares the displayed current headline with its estimated headline at the end of
the date seven days earlier, using the same selected dashboard scope. It does not
compare weekly cohorts, previous changes, or percentages. Disposition history averages
request-to-decision days for retained decisions made by that date. Resolution history
averages decision-to-implementation days for retained implementations made by that date.
Their existing headline formulas remain unchanged; missing or reversed historical date
pairs are excluded and disclosed. Disposition and Resolution retain their headline's
record eligibility, rather than inheriting Overall's accepted-only population.
Overall history averages estimated `days_active` for accepted unique and duplicate CMFs
already accepted by the comparison date. Rows already closed by that date retain their
recorded durations. For later closures or active rows, subtract the calendar days between
the comparison date and closure or today respectively. This assumes one active day per
calendar day with no pauses or reopenings; it is not an exact historical snapshot and
does not replace recorded durations with ask-to-close intervals. Missing closure dates,
nonnumeric/negative durations, inconsistent dates, and rollbacks exceeding recorded
durations are excluded and disclosed. Actual historical field updates cannot be recovered.
Both TPT averages are truncated to whole days like the headline before subtraction.
Indicators show the absolute integer day difference with a direction arrow: decreases
green, increases red, equal whole-day values a flat blue bar. Valid zero baselines support
integer differences. Missing historical samples leave the indicator blank, not zero.
The headline TPT day values remain unchanged.
Trend indicators do not show hover tooltips. Compared dates, counts, average days,
and estimation caveats remain in their accessible labels.
Avg Resolution has no trend indicator.

The Overall and platform-specific Pending cards also show a count change
between today's displayed pending count (partial day) and the reconstructed pending count
at the end of the date exactly seven days earlier. Both use the selected dashboard
date scope. The previous estimate includes still-pending requests made by that date
and retained accepted, duplicate, or rejected requests decided after that date.
Historical requests are deduplicated by platform and HSD ID; current pending records take
precedence over their component-table copies. Missing or reversed dates exclude the request
from historical reconstruction and are reported in the accessible comparison label. The current side of
the comparison uses the displayed Pending count with its existing row counting.
Removed records, closures without decision dates, and
reopened/repeated pending periods cannot be reconstructed, so this is not an exact
historical balance. No snapshots or recording tables are created. Increases are red,
decreases green, and equal counts blue. The display has no `Est.` prefix; the
tooltip identifies the historical count as an estimate. Each platform uses its
own pending and decision records. Wholly unusable history and active
acceptance-date filters leave the trend blank. Valid zero changes remain visible.

The Pending card's secondary line shows `Oldest: N days`, calculated in calendar
days from the oldest valid request date among the current scoped pending requests,
not from the last reopening. Missing, invalid and future request dates are excluded.
It shows `Oldest: N/A` when pending requests exist but none have usable dates;
the line is blank when there are no pending requests. The headline and trend are unchanged.

### Dashboard Line Trend: Week-End Balances

Overall and platform tabs share the same SVG-rendered line/bar chart, heading
styling, dark labels, and controls, using each tab's own data. Line charts stack
blue **Open** area above contrasting maroon **Implemented** area. A single blue
upper boundary with a marker at each weekly data point shows
their combined total; there is no separate line between the two areas.
The line tooltip lists Open above Implemented and shows their combined
total to the right of the work-week heading.
Each historical point is a balance at the end of a Monday-Sunday work week, not
the number of changes during that week. The current point uses the summary
cards' current-status counts minus their duplicate counts. Open follows the
card's broad definition: statuses other than complete, rejected, or implemented;
Implemented uses status implemented only. Dashboard charts and their weekly
drilldowns use the selected dashboard platform/date scope, never Issue List
milestone or column-filter sessions. Switching platforms or returning from Issue
List cannot carry a hidden filter into dashboard activity counts, and dashboard
rendering does not change Issue List filter selections.
Historical Open includes CMFs accepted before the cutoff and not yet implemented or closed at the
cutoff, with other active statuses retained in the Open bucket. Historical
Implemented includes implementations before the cutoff that were not yet closed.
Weekly drilldowns use the same cutoff and lifecycle predicates as the line chart.
Each dashboard's title dropdown selects **OPEN BACKLOG TREND BY WORK WEEK**
(line) or **WEEKLY ISSUE FLOW** (clustered bars). Both support 6- and 12-week
ranges. Clustered bars retain their weekly activity counts.
Weekly Closed bars and their click-through details group complete/rejected CMFs
by `closed_date`, not `implemented_date`. Both bar series count unique accepted
CMFs only (`cmf_ok`), excluding duplicate CMFs. Accepted is grouped by acceptance
week using `date_cmf_decided` and counts all acceptances in that week, including those implemented or closed
within the same week or later. It is an intake count, not the current Open status
or the entire week-end backlog. Missing, invalid and future acceptance dates are
excluded; request dates do not control this count. A same-week accepted/closed CMF contributes to both bars but is listed
only once in combined details. The chart and details share these date rules;
details default to unique CMFs only,
with duplicate records available only through the explicit popup filter.
Missing or invalid implementation/closure dates do not suppress a valid Accepted
intake entry. Missing or invalid closure dates are
excluded from Closed rather than assigned to an implementation week. Summary seven-day
balance comparisons and the Implemented series are unchanged.
The backlog chart's dark-blue contour is independent of the Open and Implemented
legend entries. It follows the sum of the selected areas and disappears when both
are deselected; it does not add a legend item or tooltip total.

Historical Open uses `date_cmf_decided` as its entry date, with `implemented_date`
and `closed_date` determining its earlier state. Historical Implemented retains
its existing `date_cmf_ask`, `implemented_date`, and `closed_date` rules.
These calculations assume a single acceptance-to-implementation-to-closure lifecycle.
They are not historical snapshots: reopened records, previous CMF eligibility,
and missing or incorrect transition dates cannot be reconstructed exactly.
Records without a valid acceptance date are excluded from historical Open balances;
historical Implemented still requires a request date. The current point retains
the summary card's current-status balance.

### Issue-Count Popup Filters

The Milestone CMF Summary's Total CMFs number opens the milestone issue table
across all milestones, using the current dashboard platform and date filter.
It excludes duplicate CMFs and records without a milestone, matching the total.
The popup and its Excel export share the same query.

Overall summary detail tables resolve ImageFreeze and duplicate ImageFreeze dates
from each issue's source-platform design table and customer detail. Missing
tables, unmatched designs, and empty dates retain the Unknown fallback. Grouped
design metadata prevents additional issue rows from duplicate design matches.

The shared issue-count popup for summary cards, heatmaps, and weekly charts
includes independent **Unique** and **Duplicates** checkboxes, styled like the
Open/Implemented status selectors. Line/bar graph popups open with Unique checked
and Duplicates unchecked, matching the graphs' nonduplicate counts. Other popups
select both by default. Unique selects `cmf_ok`; Duplicates selects
`cmf_duplicate`. Selecting neither returns no issues. The selections apply
before grouping and update the total, group counts, and linked issue lists.
They persist while changing grouping, sorting, or trend status filters.
Pending-card popups omit these controls: active pending requests use pending
request states such as `cmf_ask` and `cmf_incomplete`, rather than the approved
Unique/Duplicates classification. Their counts remain unfiltered by record type.
These popup filters do not change dashboard cards or chart counts.
 & AI Issue Details

- **AI Debug Summary** (top-right sparkle icon in the **Status** column): Opens a compact floating modal showing a crisp **1–2 sentence** executive debug summary (with **Refresh**, **Copy**, Sighting ID/HSD link, Status, CMF Ask Date, and a deterministic **5-day staleness note** when latest activity is older than 5 days). Full retrieval, prompt, and validation rules are documented in **`docs/ai-skills/Dbg_sum_Skill.md`**.
- **AI Issue Details** (top-right document icon in the **Title** column): Opens the slide-over drawer with a structured plain-language issue brief and sighting-scoped follow-up chat. Full specification is in **`docs/ai-skills/Issue_Details_Skill.md`**.

### Issue List: columns and export

The Issue List follows the reference portal's column order. Progress displays the
issue status against the database progress color, with black or white text chosen
for contrast. Title and Status show their full wrapped text in a horizontally
scrollable table. Inline **Edit** lives in the **S.No** column (with Save/Cancel while editing),
**AI Issue Details** appears as a compact `26×26` top-right icon button in the **Title** column,
and **AI Debug Summary** appears as a compact `26×26` top-right icon button in the **Status** column
(both with native hover tooltips). There is no separate Actions column; exports contain dataere while editing. There is no separate
Actions column; exports contain title text only, not action labels.
Short-value columns use compact widths; the filter row wraps
on smaller screens, keeping the Platform selector accessible.

Use **Columns** to open **Personalize List Columns**. Move columns between
Available and Selected with the left/right arrows; use the up/down arrows to
order the selected columns. **OK** saves the layout in this browser and applies
it across filtering and paging. **Cancel**, the close button, or Escape discards
unapplied changes. **Reset to column defaults** stages all columns in their
original order; select **OK** to save the reset. At least one column must remain
selected. Existing saved column visibility is retained when first using the
dialog. Row styling, editing, and text wrapping are unchanged.

The **Status** filter selects issue lifecycle states, independently of the debug
updates in the Status column.

**Export** downloads an `.xlsx` workbook containing all rows matching the current
platform, filters, and search, across every page. Only selected data columns are
exported, in table order; UI controls are excluded.

## First-Time Setup

> **Important Requirement:** Both **`App_Data/cmf-assistant-config.json`** and **`Web.config`** must be present and configured in the project folder to run the portal.

1. Clone or extract the project to a local folder.

2. Open the project folder in VS Code.

```powershell
code "C:\Path\To\CMF_Portal_Demo"
```

3. Confirm **`Web.config`** is present in the root folder (used for ASP.NET `.NET Framework 4.8` compilation, assemblies, and IIS pipeline settings). If missing, copy it from `Web.config.example`:

```powershell
Copy-Item .\Web.config.example .\Web.config
```

4. Configure shared infrastructure in **`Web.config`**:

- Set the portal-wide `GNAI:ApiKey`, shared proxy and request timeout in `appSettings`.
- Set the named `gfxitt` entry in `connectionStrings`; `Database:ConnectionName` selects that entry.
- Set `gnai.endpoint`, `gnai.anthropicEndpoint`, `gnai.primaryModel`, `gnai.fastSummaryModel` and the `gnai.fallbackModels` array in **`App_Data/cmf-assistant-config.json`**. Keep `hsd`, `reports.pythonExecutable`, `ui.syncfusionLicenseKey`, `plugins`, `scoringRules` and `jargonMappings` there too. JSON `gnai.apiKey` is not read; all GNAI features share the XML token.

The JSON `gnai.fallbackModels` and `hsd.providerOrder` arrays retain their listed order. ASP.NET restarts the application when `Web.config` changes; JSON feature settings retain their existing reload behavior. `ValidationSettings:UnobtrusiveValidationMode` remains in XML because ASP.NET reads it directly.

Do not commit real API keys, tokens, passwords, or internal connection strings. The example contains placeholders only; legacy `cmf-assistant-config.local.json` credential overrides are no longer read.

5. Confirm required assemblies exist in `bin/`.

The app expects its Web Forms dependencies to be available at runtime. If a runtime error mentions a missing assembly, restore or copy the required DLL into `bin/` based on the error message.

Owner display names use the real .NET Framework `System.DirectoryServices.AccountManagement` assembly configured in `Web.config`. Corporate directory access is required to resolve account aliases. CMF Pending preserves the original owner value if resolution is unavailable; do not replace the directory implementation with a no-op stub or infer names from aliases.

## Run Locally With IIS Express

Open a PowerShell terminal in the project root and run:

```powershell
& "C:\Program Files\IIS Express\iisexpress.exe" /path:"C:\Path\To\CMF_Portal_Demo" /port:8080
```

Replace `C:\Path\To\CMF_Portal_Demo` with your actual local path.

For this workspace, the command would look like:

```powershell
& "C:\Program Files\IIS Express\iisexpress.exe" /path:"C:\Users\vavnss\OneDrive - Intel Corporation\Desktop\CMF_Portal_Demo" /port:8080
```

Then open:

```text
http://localhost:8080/CMF_Web_portal.aspx
```

You can also open the root URL:

```text
http://localhost:8080/
```

## If Port 8080 Is Already Used

Use another port, for example `8081`:

```powershell
& "C:\Program Files\IIS Express\iisexpress.exe" /path:"C:\Path\To\CMF_Portal_Demo" /port:8081
```

Then open:

```text
http://localhost:8081/CMF_Web_portal.aspx
```

To check what is using port 8080:

```powershell
netstat -ano | findstr :8080
```

To stop an existing IIS Express process:

```powershell
taskkill /F /IM iisexpress.exe
```

## Quick Health Check

After starting IIS Express, verify that the page compiles and responds:

```powershell
curl.exe -I http://localhost:8080/CMF_Web_portal.aspx
```

A healthy response should include:

```text
HTTP/1.1 200 OK
```

If you receive `500 Internal Server Error`, capture the detailed ASP.NET error page:

```powershell
$resp = curl.exe -s http://localhost:8080/CMF_Web_portal.aspx
$resp | Out-File -FilePath page500.html -Encoding utf8
Select-String -Path page500.html -Pattern 'Parser Error Message|Compiler Error Message|Exception Details|CS[0-9]{4}' -CaseSensitive:$false
```

## Portal Entry Points

Main local page:

```text
http://localhost:8080/CMF_Web_portal.aspx
```

Primary views:

```text
Dashboard
Issue List
CMF Pending List
Reports & Analytics
Config/CMF Rules, visible in admin mode only
```

The portal resolves platform options dynamically from the shared platform catalog.

## Evidence-Led CMF Recommendations

Recommendation policy was changed on October 30, 2026 to assess fix ownership from technical evidence. The meanings below are the product-owner-specified meanings, not the previous score-band approval meanings:

- `CMF_OK`: evidence supports an OEM design/implementation fault that the OEM must correct.
- `CMF_REJECT`: evidence supports an Intel design/component/firmware/software fault that Intel must correct. This does not mean the problem is harmless or low severity.
- `CMF_REVIEW`: evidence is inconclusive/conflicting, ownership cannot be established, the two assessment passes disagree, or an AI/evidence check fails. Human judgment is required.
- `CMF_INCOMPLETE`: identified decision-critical factual inputs are genuinely absent. The initial assessment and evidence-review pass must corroborate the gap and explain its decision relevance. Missing causal analysis alone is review, not incomplete.

All six risk metrics remain part of the assessment and retain their weights. The weighted score is advisory: no numeric threshold or CX override assigns the tag. A score needs an exact source excerpt; an unverifiable metric is shown as `N/A`, not a fabricated low score. A complete overall score is shown only when all six metrics have supported numeric values. A citation-check failure does not establish that the source information is absent. Detection distinguishes spontaneous ordinary-use/idle failures (5), ordinary daily transitions such as resume (4), less-frequent workflows (3), stress-only cases (2), and special/debug-only setups (1). Visibility alone does not turn a triggered resume failure into level 5.

The service requests a structured assessment and then a separate evidence-review call using the same configured provider/model. This is a second AI check, not independent human verification. Final ownership tags require a quoted causal finding or a controlled comparison identifying responsibility; single-OEM scope, RVP reproduction, assigned contacts and component names alone are not sufficient. Reasoning remains short, complete, evidence-based bullets, with the final bullet explaining the tag rather than a score threshold. Model-proposed tags, risk considerations, citations and review status remain available in the response for inspection. The recommendation drawer exposes source-matched technical excerpts beneath the reasoning, HTML-escaped and only for completed evidence reviews. Finding an exact quote confirms its presence, not the truth or interpretation of the underlying finding.

Only recommendations use the full technical text returned by the HSD service, without the additional shared-summary truncation. Source retrieval can still omit older comments, attachment contents or other records. Bounded-source incompleteness therefore requires an explicit source statement supporting the absence, not merely a blank field or omitted history; failed HSD retrieval requires manual review instead of an asserted absence. Scores, ownership and absence claims remain fallible model judgments even when their quoted text exists. All tags remain recommendations requiring reviewer confirmation; no saved decision is updated automatically.

Both assessment passes must corroborate the same factual gap type and field, not just reuse a field name. A bounded-source absence quote must also address that fact type: a statement about missing reproduction conditions cannot confirm missing diagnostics. This conservative topic check uses English terminology and may require manual review for unfamiliar wording. The incomplete-reasoning guard rejects direct assertions of unrelated missing log, recovery, or business-impact information when no such critical gap was confirmed; inability to assess a risk is not by itself a missing-field claim. These conservative checks request manual review when validation fails rather than asserting ownership or evidence absence. Neither wording check is a comprehensive semantic verifier. The model contract specifies string fields and boolean confirmation flags; malformed value types also require manual review rather than silent repair.

Local deterministic regression checks (no model/database calls):

```powershell
(Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:8080/others/test_scripts/cmf_recommendation_contract.aspx').Content
```

The local-only test page also provides fixed synthetic end-to-end cases. The harness is in the existing Git-ignored `others/` folder and is not included in the versioned deployment. A POST intentionally makes model calls; use `oem`, `intel`, `review`, or `incomplete` as the scenario. `Match` reports tag agreement plus completed evidence review; `MetricMatrixMatches` separately reports agreement with the fixture's supporting metric rubric, so correct classification does not hide a scoring error:

```powershell
(Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:8080/others/test_scripts/cmf_recommendation_contract.aspx?scenario=oem' -Method POST).Content
```

TheCMF Analysis & AI Feature Specifications

Detailed retrieval rules, prompts, scoring mechanics, and UI specifications are maintained in dedicated skill documents under `docs/ai-skills/` (and active scoring rubrics/thresholds/models are read dynamically from `App_Data/cmf-assistant-config.json`):

- **`docs/ai-skills/CMF_Analysis_Skill.md`** — CMF Pending List 3-chapter Story Brief, 7-point SQA completeness gate, 5-category / 4-point weighted scoring, borderline `Low Confidence` calibration, and feedback memory.
- **`docs/ai-skills/Dbg_sum_Skill.md`** — Issue List 1–2 sentence AI Debug Summary, `sysdebug_forum` + latest 10 current/promoted comments retrieval (no OCR), and 5-day staleness note.
- **`docs/ai-skills/Issue_Details_Skill.md`** — Issue List structured AI Issue Details brief and sighting-scoped follow-up chat.

## Configuration Notes

> **Required Configuration Files:** Keep **`Web.config`** (see `Web.config.example` for template) for SQL, portal-wide GNAI credentials/proxy/timeout, optional `HSD:ApiToken`, and ASP.NET/IIS runtime settings. Keep **`App_Data/cmf-assistant-config.json`** for GNAI endpoints/models, HSD REST settings, Reports Python path, scoring rules, guardrails, feedback, and jargon. Keep **`App_Data/dashboard-ai-config.json`** for Dashboard AI Insights model overrides.

### Database (`Web.config`)

The app reads the named SQL connection from `connectionStrings` via `CmfAssistantConfigService.ResolveDatabaseConnectionString()`. `Database:ConnectionName` selects the entry (default `gfxitt`; provider `System.Data.SqlClient`). Platform tables are resolved dynamically via `App_Code/CmfPlatformCatalog.cs`.

### AI & HSD Enrichment (`App_Data/cmf-assistant-config.json` & `Web.config`)

- **GNAI Endpoints & Models:** Configured under `gnai` in `App_Data/cmf-assistant-config.json` (currently unified on `claude-sonnet-5-5` with `fallbackModels: []`). Shared `GNAI:ApiKey`, `GNAI:Proxy`, and `GNAI:RequestTimeoutSeconds` live in `Web.config` and are resolved via `CmfAssistantConfigService.ResolveGnaiToken()`.
- **HSD Live REST Enrichment:** Configured under `hsd` in `App_Data/cmf-assistant-config.json` (`providerOrder: ["rest"]`, `articleApiBaseUrl`, `timeoutSeconds`, `cacheRefreshSeconds`, `skipCommentEndpointsWhenHistoryPresent`). Authentication uses Windows Kerberos SSPI (with automatic local `klist` refresh on 401) or optional `HSD:ApiToken` in `Web.config` (documented in `Web.config.example`).
- **Response Caching:** Successful CMF Analysis responses are cached as JSON under `App_Data/cmf-assistant-cache` keyed by HSD source fingerprint, model config, and prompt version. Failed/error responses are not persisted; click **Refresh** in the modal/drawer to bypass cache and re-fetch live HSD data.

### Python Reports Assistant

Configured via `reports.pythonExecutable` in `App_Data/cmf-assistant-config.json`. Update that path if Python is installed in a different location on your machine
taskkill /F /IM iisexpress.exe
```

Then restart IIS Express.

### 500 Internal Server Error

Capture the server error details:

```powershell
$resp = curl.exe -s http://localhost:8080/CMF_Web_portal.aspx
$resp | Out-File -FilePath page500.html -Encoding utf8
Select-String -Path page500.html -Pattern 'Parser Error Message|Compiler Error Message|Exception Details|CS[0-9]{4}' -CaseSensitive:$false
```

Common causes:

```text
Missing server control referenced by code-behind
Invalid ASPX markup
Missing DLL in bin/
Invalid Web.config setting
Database connection failure
AI/HSD endpoint access issue
```

### Database Connection Fails

Check:

```text
The gfxitt connection string is present
Your account has access to the SQL Server/database
VPN or corporate network access is active if required
The target platform tables exist
```

### AI Buttons Fail Or Return Fallback

Check:

```text
gnai.endpoint is correct in App_Data/cmf-assistant-config.json
gnai.primaryModel is correct in the same JSON file
GNAI:ApiKey is populated in Web.config (shared by all portal GNAI features)
Network/proxy access is available
AI:RequestTimeoutSeconds is high enough for your environment
```

### HSD Context Is Missing

Check:

```text
hsd.enabled is true in App_Data/cmf-assistant-config.json
hsd.providerOrder is configured in the same JSON file
HSD:UseDefaultCredentials is correct for your environment
HSD API or GNAI HSD provider is reachable
```

## Generated Files

During development, runtime checks and report generation may create local artifacts such as:

```text
page*.html
rendered*.html
portal-after-*.html
App_Data/reports-assistant/*.csv
Content/generated-reports/*
```

These are development or generated outputs and generally should not be committed unless intentionally needed for a demo artifact.

## Recommended Local Validation Before Sharing Changes

Run:

```powershell
curl.exe -I http://localhost:8080/CMF_Web_portal.aspx
```

Confirm:

```text
HTTP/1.1 200 OK
```

Then manually verify the main flows in the browser:

```text
Dashboard loads for the selected/default platform context
Platform chips switch platform data
Overall dashboard summary cards, trends, OEM table, and heatmap load
CMF Summary loads for an individual platform
Issue List loads and filters work
Issue List paging and filters retain a consistent issue count
Issue AI Summary and AI Issue Details open
CMF Pending List loads
CMF Pending KPI cards, search, component/owner/customer/iDST filters, and Reset work
CMF Pending AI Insights opens for the visible rows
CMF Pending AI Recommendation, sighting quality assessment, and impact details open
Switching between Dashboard, Issue List, and CMF Pending hides the inactive views
Reports & Analytics opens
Admin Rules tab appears only in admin mode
```

The dashboard and list views share the same page and code-behind. When integrating
dashboard changes, preserve the list markup, client-side helpers, and matching
WebMethods together; a merge can compile while still removing visible features.
Platform handling must support both individual platforms and the Overall view.

To compile the current portal without the archived test pages:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\aspnet_compiler.exe" -v / -p "$PWD" -x /others -nologo
```

The archived pages under `others/` are not runtime entry points and may reference
old code-behind files or controls that are no longer available.

With Node.js installed, run the dependency-free drawer integration regression tests:

```powershell
node --test .\Scripts\tests\portal-integration.test.js
```

These tests cover drawer-mode visibility, Pending Insights success/error responses,
and impact details without contacting the AI service.

Run all four automated regression files with:

```powershell
node --test .\Scripts\tests\issue-list-features.test.js .\Scripts\tests\issue-list-presentation.test.js .\Scripts\tests\portal-integration.test.js .\Scripts\tests\debug-summary.test.js
```

The compiled debug test explicitly runs
`DebugSummaryServiceTests.CheckDebugSummaryEvidenceAndFormatting`, including
comment chronology, source isolation, staleness, output validation and explicit
merge-reference checks. It does not invoke the manual legacy `Main` integration
harness, which can write feedback, generate reports and contact configured
services. The optional live snapshot comparison remains skipped unless
`CMF_PORTAL_TEST_URL` is set.

When merging dashboard changes, also preserve the recommendation service's
`MatchConfidence` and `BorderlineNote` response fields, guideline-gap review
reasoning, and SQA evidence handling. The CMF Analysis client depends on them for
Low Confidence tooltips, AI Recommendation reasoning, and SQA details.
The following focused checks exercise the serialized confidence data and SQA
classification as well as drawer navigation, without contacting the AI service:

```powershell
node --test --test-name-pattern="compiled SQA|CMF Analysis recommendation displays|CMF Analysis exposes low-confidence|SQA details and Back" .\Scripts\tests\debug-summary.test.js .\Scripts\tests\portal-integration.test.js
```
