# AI Debug Summary — Skill & Specification

## Purpose
Provide a crisp **1–2 sentence executive Debug Summary** for any sighting in the **Issue List** tab (**Status** column), giving reviewers and management the latest, most accurate debugging status at a glance without reading through raw HSD threads.

---

## 1. Data Retrieval Rules
Whenever the **AI Debug Summary** button is clicked (or refreshed):

1. **No Image Reading / OCR:** Do **not** fetch, download, or run Vision/OCR on image attachments (`forDebugSummary = true` skips `TryFetchAndReadArticleImages` in `App_Code/HsdPortalService.cs`).
2. **Extract Both Sources (No Source Priority / No 2-Week Cutoff):**
   - **`sysdebug_forum`:** Extract the **latest 5–6 Work Week (`WW`) entries** (capped at ~1,500 characters via `ExtractLatestSysdebugForumEntries`).
   - **Comments Section:** Extract the **latest 10 discussion comments** (sorted newest-first by comment timestamp via `MergeDebugComments`) from:
     - The **current sighting** (always), **and**
     - The **linked promoted ticket** (when a valid numeric `promoted_id` is present; otherwise current sighting only).
3. **Empty `sysdebug_forum` Handling:** If the `sysdebug_forum` field is empty or absent, pass only the comments section (current + promoted, up to 10 each) to the model.
4. **No Promoted-Ticket Status Override:** Do not override the sighting's status with the promoted ticket's status.
5. **Fetch-Failure Guardrail:** If live HSDES retrieval fails, surface the retrieval error to the user rather than summarizing a failed fetch as "no comments".

---

## 2. Model Prompt & Validation Rules
Implemented in `App_Code/AiSummaryService.cs` (`GenerateIssueSummary`, `BuildPrompt`, `TryValidateDebugSummary`):

- **No Field Priority:** Never let `sysdebug_forum` override comments or vice versa. Compare chronology across all supplied entries (timestamps and `WW` tags) and summarize the most up-to-date, accurate engineering status.
- **Retain Critical Details:** Preserve important concrete facts when documented (e.g., root cause, build/driver/firmware version numbers, whether a fix is available, tested, or confirmed, and the immediate next step).
- **Accuracy & Uncertainty:** Clearly distinguish suspected causes from confirmed root causes, and proposed/available fixes from tested/verified fixes. Do not infer debugging or root cause from the title, priority, or attachment filenames.
- **No Debug Activity:** If neither `sysdebug_forum` nor comments contain any debugging activity, state directly:
  > `No debugging activity is documented in the available HSD updates.`
- **Output Format (1–2 Liner):**
  - Return **exactly 1–2 concise plain-text sentences** (target ≤ 360 characters; validator ceiling 480 chars) covering root cause (if known), current debug state, and immediate next step.
  - State facts directly. **Never** mention field names or use attribution prefixes (no `"Per WW49.2:"`, `"Per sysdebug_forum:"`, `"According to comments:"`, or `"Status:"`).
  - **No** Markdown bullets, **no** headings, **no** bold text, **no** `[Suggestion]` lines, and **no** source-coverage disclaimers.
  - Up to 1 corrective retry if the model output fails validation; on failure, return a retryable error (never a fabricated fallback).

---

## 3. 5-Day Staleness Note
- Computed deterministically in C# (`HsdPortalService.TryExtractLatestDebugActivityDate` + `AiSummaryService.BuildStalenessNote`) across:
  1. The latest timestamped comment (current sighting and promoted ticket), and
  2. The latest `WW<w>.<d>` or ISO date entry in `sysdebug_forum`.
- If the latest activity date is **more than 5 days older** than today's date, still display the 1–2 sentence AI Debug Summary **and** display a staleness note underneath:
  > `No recent updates — the latest debug entry is older than 5 days (last activity: YYYY-MM-DD, N days ago).`

---

## 4. UI / UX Specification
- **Placement:** Top-right `26×26` Intel-blue sparkle icon button (`✨`) inside the **Status** column of the Issue List table (tooltip: `AI Debug Summary`, no hover-expand overlap).
- **Container:** Compact centered floating modal card (`#aiDebugSummaryModal`, max-width `540px`, auto-height) instead of a full-height sidebar.
- **No Chat:** Follow-up chat is removed from AI Debug Summary.
- **Header & Metadata:**
  - Title (`AI Debug Summary`) with icon-only **Refresh** (calls `GetAiDebugSummary` with `forceRefresh: true`) and **Copy** (copies summary + staleness note to clipboard) buttons, plus Close (`×`).
  - Metadata strip showing **Sighting ID** (clickable HSD link), **Status** badge, and **CMF Ask Date**.
- **Body:** The 1–2 sentence plain-text debug summary, plus the amber 5-day staleness callout when applicable.

---

## 5. Configuration & Code References
- **Model & HSD Settings:** Managed centrally in `App_Data/cmf-assistant-config.json` (`gnai.*`, `hsd.*`) and `Web.config` (`GNAI:ApiKey`, `GNAI:Proxy`, `GNAI:RequestTimeoutSeconds`, optional `HSD:ApiToken`).
- **Key Files:** `App_Code/HsdPortalService.cs`, `App_Code/AiSummaryService.cs`, `CMF_Web_portal.aspx.cs` (`GetAiDebugSummary`, `RenderStatusWithAiSummaryButton`), `CMF_Web_portal.aspx` (`#aiDebugSummaryModal`), `Content/cmf-portal-theme.css`.
