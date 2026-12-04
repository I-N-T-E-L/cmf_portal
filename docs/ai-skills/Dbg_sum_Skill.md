# AI Debug Summary — Skill & Specification

## Purpose
Provide a crisp **1–2 sentence executive Debug Summary** for any sighting in the **Issue List** tab (**Status** column), giving reviewers and management the latest, most accurate debugging status at a glance without reading through raw HSD threads.

---

## 1. Data Retrieval Rules
Whenever the **AI Debug Summary** button is clicked (or refreshed):

1. **Live HSDES REST API Only (Never Portal DB):** Retrieve both the primary sighting and any linked promoted ticket (`promoted_id` resolved directly from live HSDES) exclusively via the live HSDES REST API. Never query or fall back to the Portal SQL DB.
2. **No Image Reading / OCR:** Do **not** fetch, download, or run Vision/OCR on image attachments (`forDebugSummary = true` skips `TryFetchAndReadArticleImages` in `App_Code/HsdPortalService.cs`).
3. **Extract Strictly Allowed Debug Sources (No Source Priority / No 2-Week Cutoff):**
   - **Primary Sighting:** Extract **`sysdebug_forum`** (latest 5–6 `WW` entries, capped at ~1,500 chars) + **latest 10 discussion comments**.
   - **Linked Promoted Ticket** (when a valid numeric `promoted_id` is present in live HSDES): Extract **`sysdebug_forum`**, or **`internal_summary`** (including tenant-prefixed `*.internal_summary`) **only when `sysdebug_forum` is absent/empty on the promoted ticket**, + **latest 10 discussion comments**.
   - **String & Array Handling:** Both string and JSON-array/object formats are supported for `sysdebug_forum`, `internal_summary`, and `comments` without dropping data.
   - **Comments Ordering & Timestamp Lookup:**
     - When HSDES returns `comments` inline as a single string of `++++<comment_id> <author>` blocks (with non-incremental `comment_id`s), split on the `++++` block headers, strip HTML/CSS noise without altering technical values/versions/paths, and query `GET /rest/article/{comment_id}` for the first and last comment IDs (in parallel, for both primary and promoted sightings) to retrieve their exact `updated_date`/`submitted_date` timestamps.
     - Compare the first vs. last comment timestamps to deterministically order newest-first (never sorting by `comment_id` and immune to HSDES flipping oldest-first vs. newest-first), stamp the newest comment (`#1 (newest)`) with its exact UTC timestamp (which also powers the deterministic 5-day staleness check), and take the latest 10 blocks.
     - When comments are returned as structured JSON arrays/objects, sort newest-first by per-comment timestamp via `MergeDebugComments` and take the latest 10.
     - Comments are labeled newest-first (`Discussion Comment #1 (newest)`, `#2`, ...) so the model always knows `#1` supersedes older comments.
   - **Strict Field Scope:** Pass only `sysdebug_forum` (or `internal_summary` for promoted tickets when `sysdebug_forum` is absent) and `comments` as debug evidence — do not inject `fix_description`, `fixed_version`, or `closed_reason` into the debug summary evidence.
4. **Empty `sysdebug_forum` / `internal_summary` Handling:** If `sysdebug_forum` is empty on the primary sighting (or both `sysdebug_forum` and `internal_summary` are empty on the promoted ticket), pass only the comments section (current + promoted, up to 10 each) to the model.
5. **No Promoted-Ticket Status Override:** Do not override the sighting's status with the promoted ticket's status.
6. **Fetch-Failure Guardrail:** If live HSDES retrieval fails, surface the retrieval error to the user rather than summarizing a failed fetch as "no comments".

---

## 2. Model Prompt & Validation Rules
Implemented in `App_Code/AiSummaryService.cs` (`GenerateIssueSummary`, `BuildPrompt`, `TryValidateDebugSummary`):

- **No Field Priority, Sighting Scope & Drop Superseded Asks:** Never let `sysdebug_forum` / `internal_summary` override comments or vice versa. Compare chronology across all supplied entries (timestamps, `WW` tags, and newest-first `#1` comment order), focus strictly on this sighting's issue (ignoring unrelated issues in shared summaries), and drop earlier hypotheses or log/trace requests already resolved by newer updates.
- **Retain Relevant Details Verbatim:** Preserve relevant concrete facts verbatim when documented (e.g., exact driver/FW/IFWI/BIOS/patch versions, build IDs, fix paths, key numeric values, whether a fix is available, tested, or confirmed, and the immediate next step) without altering versions or values; avoid raw log column dumps or telegraphic shorthand.
- **Root Cause & Uncertainty:** Only mention a root cause when one is documented in the HSD data (clearly distinguishing confirmed vs. suspected, and proposed/available fixes vs. tested/verified fixes). When none is documented yet, never open with boilerplate like `"Root cause is not confirmed:"` — go straight to the current debug/fix state and immediate next step. Do not infer debugging or root cause from the title, priority, or attachment filenames.
- **No Debug Activity:** If neither `sysdebug_forum` nor comments contain any debugging activity, state directly:
  > `No debugging activity is documented in the available HSD updates.`
- **Output Format (Cohesive 1–2 Liner):**
  - Synthesize into **1–2 cohesive, well-formed plain-text sentences** (target ≤ 360 characters; validator enforces ≤ 2 sentences and ≤ 480 chars): Sentence 1 covers the root cause (if documented) and current debug/fix state; Sentence 2 covers the immediate next step.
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
