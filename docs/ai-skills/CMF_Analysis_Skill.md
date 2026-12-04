# CMF Analysis (AI CMF Assistant) — Skill & Specification

## Purpose
Assist CMF committee reviewers in the **CMF Pending List** tab by producing an evidence-grounded **Sighting Story Brief**, **7-Point Sighting Quality Assessment (SQA)**, and **4-Point Weighted CMF Disposition Recommendation** (`CMF_OK`, `CMF_REVIEW`, `CMF_REJECT`, `CMF_INCOMPLETE`, or `CMF_DUPLICATE`), plus sighting-scoped Q&A and reviewer feedback learning.

---

## 1. Data Retrieval Rules
Implemented in `CMF_Web_portal.aspx.cs` (`BuildPendingRecommendationContext`) and `App_Code/HsdPortalService.cs`:

1. **Live HSDES Required (No Stale DB-Only Fallback):**
   - Fetches the **primary sighting**, linked **promoted ticket** (if any), and **merged/duplicated target sighting** (if `merge_id` / duplicate reference is present) via live HSDES REST (`hsd.providerOrder` in config).
   - If the live HSDES API is unavailable (e.g., HTTP 401 Kerberos/token expiry, 403, or timeout), returns an actionable error message (`BuildLiveHsdUnavailableMessage`) and sets a short 8-second negative cache (cleared immediately on **Refresh**) rather than scoring incomplete SQL rows.
2. **Article Fields, Comments & Image OCR:**
   - Extracts full HSD fields (description, repro steps, impact, priority, exposure, `repro_on_rvp`, `sysdebug_forum` — falling back to `internal_summary` on promoted tickets when `sysdebug_forum` is absent — investigation history, fix description, fixed version, and up to 15 newest-first comments per article for both primary and promoted sightings, verifying inline `++++<comment_id>` chronology via `GET /rest/article/{comment_id}` timestamps).
   - Runs Vision/OCR on article image attachments (`TryFetchAndReadArticleImages`) when present to capture screenshot-only evidence.
3. **Merged Sighting Isolation:**
   - Merged/duplicated target sighting fields are kept isolated from the primary sighting's SQA fields (e.g., a merged target's `SoC Stepping` must not leak into the current sighting's SQA checklist).

---

## 2. Multi-Stage Pipeline & Scoring Rules
Triggered sequentially in `CMF_Web_portal.aspx` (`openCmfPendingRecommendationModal`) via dedicated WebMethods:

1. **Sighting Story Brief** (`AiSummaryService.cs`):
   - Generates three plain-English sections:
     - **Problem Description:** Opening symptom sentence with `[Component]` prefix, `**Frequency & recovery:**` bullet, and `**Repro details:**` bullet with strict `RVP repro: Yes/No` prefix (strips raw hex pointers and debug analysis from Repro details).
     - **Current Status:** `**Fix & workaround:**` and `**Validation status:**` bullets (attributing promoted ticket progress where applicable).
     - **Impact Summary:** `**Validation & customer blockage:**` and `**Real-world & program risk:**` bullets (strips prototype/occurrence counts).
2. **7-Point Sighting Quality Assessment (SQA)** (`CmfRecommendationService.GenerateSightingQualityAssessment`):
   - Evaluates 7 core fields (`Title`, `Reproducibility / Failure Rate`, `Processor`, `SoC Stepping`, `Impact`, `Steps to Reproduce`, `Exposure / Priority`; `ME SKU` is excluded from scoring) as `Present` (1.0), `Partial` (0.5), `Missing` (0.0), or `Conflicting` (0.0).
   - **Completeness Gate:** Any `Missing` core field automatically gates the disposition to **`CMF_INCOMPLETE`** citing the missing field(s).
3. **4-Point Weighted Recommendation & Guardrails** (`CmfRecommendationService.GenerateCmfPendingRecommendation`):
   - **Dimensions, Weights, Rubrics, Thresholds & Disposition Table:** Driven dynamically by `App_Data/cmf-assistant-config.json` -> `scoringRules` (not duplicated here — includes `S`, `O`, `D`, `B`, `RVP` weights, rubrics, `cmfOkMinScore` / `cmfReviewMinScore`, and the 5-tag disposition table).
   - **Borderline Guideline Confidence:** Flags metrics where the scenario is not explicitly covered by the active guidelines (`MatchConfidence = "Borderline"`) and routes decision-critical gaps to `CMF_REVIEW` with an explanation tooltip.
   - **Contributing Factor Filtering (`IsVagueMetricFactor`):** Preserves specific LLM factors (e.g., `"P1-showstopper with 1-critical customer impact"`) and only replaces truly vague generic placeholders.
   - **Scenario Feedback Learning:** Uses few-shot reviewer feedback stored via `CmfFeedbackMemoryService` (configured under `plugins.feedbackMemory` in `cmf-assistant-config.json`).

---

## 3. UI / UX Specification
- **Placement:** `CMF Analysis` button in the **AI Recommendation** column of the **CMF Pending List** tab.
- **Container:** Right-hand slide-over drawer (`#cmfRecDrawer`) with header **Refresh** (evicts server/HSD cache and re-runs live) and Close (`×`) buttons.
- **Sections:** Sighting/Promoted/Merge ID header links + recommended CMF tag badge, Problem Description, Current Status, Impact Summary, SQA 7-point score & checklist, 4-point weighted score + metric chips + 2-bullet plain-English reasoning, Reviewer Feedback capture, and sighting-scoped Q&A chat (`AskCmfSightingQuestion`).

---

## 4. Configuration & Code References
- **Config-Driven Rules:** All scoring rubrics, dimension weights, thresholds, mandatory requirements, jargon mappings, GNAI model settings, HSD settings, and feedback memory settings live in `App_Data/cmf-assistant-config.json` (and can be updated via the **Config/CMF Rules** tab or Excel import). Infrastructure credentials/timeouts live in `Web.config`.
- **Key Files:** `App_Code/CmfRecommendationService.cs`, `App_Code/AiSummaryService.cs`, `App_Code/HsdPortalService.cs`, `App_Code/CmfAssistantConfigService.cs`, `App_Code/CmfFeedbackMemoryService.cs`, `App_Code/CmfAssistantResponseCache.cs`, `CMF_Web_portal.aspx.cs`, `CMF_Web_portal.aspx`.
