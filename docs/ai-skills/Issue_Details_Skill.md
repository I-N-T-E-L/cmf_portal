# AI Issue Details — Skill & Specification

## Purpose
Provide a quick, plain-language structured **Issue Brief** (plus sighting-scoped follow-up Q&A) for any sighting in the **Issue List** tab (**Title** column), enabling iDST users and reviewers to understand the defect, environment, investigation, and linked promoted ticket before opening HSD.

---

## 1. Data Retrieval Rules
Implemented in `CMF_Web_portal.aspx.cs` (`GetIssueAiSummary` with `mode = "AI issue details"`, `BuildIssueSummaryContext`) and `App_Code/AiSummaryService.cs` (`GenerateIssueDetails`):

1. **Combined DB + Live HSD Context:**
   - Pulls the CMF portal SQL database row for the sighting (~50 columns including title, component, owner, customer impact, priority, exposure, `sysdebug`, reproducibility, `repro_on_rvp`, `promoted_id`, `merge_id`).
   - Enriches with live HSDES article data (`HsdPortalService.FormatForAiContext`) for the primary sighting and any linked promoted ticket, including `sysdebug_forum`, description, repro steps, investigation history, fix notes, and discussion comments.
2. **Caching & Resilience:**
   - Caches generated briefs in memory for **5 minutes** keyed by provider signature + ticket context hash.
   - If the AI provider is unavailable, falls back to a deterministic structured brief (`BuildFallbackIssueDetails`) built from the retrieved DB/HSD fields so the user still sees available facts.

---

## 2. Model Prompt & Output Structure
Implemented in `App_Code/AiSummaryService.cs` (`BuildIssueDetailsPrompt`) and parsed into a card grid by `prepareIssueDetailsForDrawer` in `CMF_Web_portal.aspx`:

- **Tone & Grounding:** Plain English understandable to a layman; explain technical acronyms/terms in plain words; use only supplied evidence without inventing root causes, risks, or closures.
- **Required Output Sections & Fields:**
  - **`**Issue Details**`**
    - `Problem / Issue`
    - `Current State`
    - `Scenario / Trigger`
    - `Reproduction`
    - `Affected Platform / System`
    - `Environment`
    - `Current Investigation`
    - `Suspected Root Cause`
    - `Workaround`
    - `Evidence / Logs`
  - **`**Linked HSD / CMF Data**`**
    - `Promoted ID`
    - `Owner`
    - `Fixed Version / Closure`
    - `Latest Activity`
- **Follow-Up Chat (`AskIssueAiFollowUp` -> `GenerateFollowUpResponse`):**
  - Answers user questions in 1–3 factual sentences grounded in the ticket context and previously generated brief (stored in `ConversationStore` per `issueId`). If the answer is not in the data, responds with `"Insufficient information to answer"`.

---

## 3. UI / UX Specification
- **Placement:** Top-right `26×26` subtle slate document icon button (`fa-file-alt`) inside the **Title** column of the Issue List table (tooltip: `AI Issue Details`, no hover-expand overlap).
- **Container:** Right-hand slide-over drawer (`#aiSummaryDrawer`) displaying:
  - Header with `Issue Details`, **Sighting ID** + clickable HSD link, and Close (`×`).
  - Structured 2-column card grid with semantic status/repro/workaround badges and a separate **Linked HSD / CMF Data** block.
  - Inline **Regenerate (`↻`)** and **Copy** icons on the brief, plus an interactive follow-up Q&A chat input at the bottom.

---

## 4. Configuration & Code References
- **Model & HSD Settings:** Managed centrally in `App_Data/cmf-assistant-config.json` (`gnai.*`, `hsd.*`) and `Web.config` (`GNAI:ApiKey`, `GNAI:Proxy`, `GNAI:RequestTimeoutSeconds`, optional `HSD:ApiToken`).
- **Key Files:** `App_Code/AiSummaryService.cs` (`GenerateIssueDetails`, `BuildIssueDetailsPrompt`, `GenerateFollowUpResponse`, `BuildFollowUpPrompt`), `App_Code/HsdPortalService.cs`, `CMF_Web_portal.aspx.cs` (`GetIssueAiSummary`, `AskIssueAiFollowUp`, `BuildIssueSummaryContext`), `CMF_Web_portal.aspx` (`#aiSummaryDrawer`, `prepareIssueDetailsForDrawer`), `Content/cmf-portal-theme.css`.
