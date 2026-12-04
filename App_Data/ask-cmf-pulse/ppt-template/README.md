# Ask CMF Pulse PowerPoint Template

Keep exactly one `.pptx` in this folder. The filename can change; Office `~$` lock files are ignored. New exports read the current file without restarting the portal.

## Portal Upload

Open **Ask CMF Pulse > PPT Generation > Upload PPT template** for the guide. At its bottom, enter the full local file path on the portal server and click **Upload template**. A remote browser's local files are not accessible through this field. The portal account needs source-file read access and target-folder write access; network paths and URLs are rejected.

- Exactly two slides are required, counting hidden slides. Slide 1 supplies the cover; slide 2 supplies every report content page.
- Both slides must be blank except for an optional footer. Remove all Title, Subtitle, and Body/Content placeholders, token text boxes, sample text, pictures, charts, and tables, including empty report placeholders. Report values come from portal data; fixed wording comes from the PPTX metadata described below.
- Both slides must retain valid layouts, masters, and a theme. Non-footer slide content, broken packages, extra slides, and unusable footer geometry fail with specific on-screen feedback.
- Standard `.pptx` only, up to 20 MB; not legacy `.ppt` or macro-enabled `.pptm`.
- Validation and report-generation preflight finish before atomic replacement. Rejected uploads leave the active template unchanged. The change applies to subsequent reports.

## Template Fields

- Only a footer may be supplied; it is optional. Do not add title, subtitle, content, or token fields to either source slide.
- The code renders template-defined headings and places charts, tables, and findings automatically above any footer. It does not supply fixed presentation wording or replace footer text.
- Optional footer text on the cover/content slide, layout, or master is carried forward literally with its formatting and position. Use a Footer placeholder or bottom-left text. No footer is added if none is supplied.
- Masters, layouts, backgrounds, embedded logos, artwork, and slide dimensions are retained. Generated report text follows the template's theme font.
- Newly uploaded source slides cannot contain non-footer text or embedded pictures/charts/tables. Keep slide backgrounds and themes separate from report content. Legacy installed/manual templates retain their existing field and artwork compatibility.
- Each populated selected table/platform has a dedicated 34-point section-title slide followed by table-only pages without section headings. Platforms form separate contiguous blocks ordered Component/Milestone Summary, Design/SW Image Freeze Summary, combined Open and Implemented/Future CMF Issues, then Pending Review. Every data page contains one full-width table with all columns; columns are never split into repeated-row groups. Fixed widths and shared measured/rendered adaptive fonts fit wide tables. Wrapped row heights determine the minimum row-continuation page count (subject to the 50-row safety cap), then height-aware balancing chooses breaks without changing order. Component/Milestone Summary and Design Summary tables always expand proportionally into the available area above the footer, including on a single data page. Single-page Issues and Pending tables use only their measured header and row-content heights, leaving unused space below. Tables spanning multiple data pages keep proportional row expansion into the available area above the footer on every page. Column headings are centered. Issue tables keep all ten columns with 8-point body text. Pending tables contain all fourteen screenshot fields listed below. Numeric issue and pending IDs, table web URLs, and template web links remain clickable. The download count includes the cover, retained titles and table pages. The uploaded visual template still requires exactly two slides. Legacy presets can still render KPI cards, findings and charts.
- Table fills match the supplied sample: blue `3659AE` headers with white text, light-blue `E6F1FA` / `CDE0F5` body rows, and gold `E7A737` total rows with bold black text. Issue-ID risk fills remain red/orange/yellow.

- Empty selected table/platform sections are omitted entirely, including their section-title slides, legends, and no-data messages. Blank-only rows are ignored, while valid zero-count summary rows remain. If every selected table is empty, only the cover is retained. The reported slide count reflects these omissions.
- Issue rows sort red (no LOS), orange (LOS), then yellow (Implemented/Future, taking precedence), with alphabetical Component grouping within each color and Sighting ID as a tie-breaker. Their matching three-swatch legend appears only at the bottom right of a populated issue section's dedicated title page; no legends appear on table-only pages.

## Embedded Wording

Fixed presentation wording lives only inside the PPTX, in a presentation-related Custom XML part whose root is `content` in namespace `urn:cmf:pulse:ppt-content:v1`. It contains `text` elements with a `key` attribute and the wording as their text value. This is package metadata, not visible source-slide content; PowerPoint's normal text-editing view does not expose it.

Inspect or edit this part with an Open XML-aware package editor. Locate it by namespace rather than assuming a `customXml/itemN.xml` filename. Preserve its relationship to the presentation. Values must be XML-escaped, or assigned through an XML API. There is no separate runtime wording file or C# copy of the default text.

- `cover.title` is a composite format: argument 0 lists the selected families once in selected-platform order (for example, NVL, PTL, ARL), 1 is workweek number, and 2 is Monday-based weekday. Individual-platform labels are retained on content slides. A newline separates title lines. `cover.name` supplies the editable name placeholder.
- `section.*`, `heading.*`, `callout.0.title` through `callout.2.title`, `series.*`, and `kpi.*.label` supply slide titles and labels.
- `legend.issues.no_los`, `legend.issues.los`, and `legend.issues.implemented` supply the red, orange, and yellow issue title-page legend labels.
- `headers.*` contains newline-separated table headings, in the same order as the corresponding data columns. Preserve the column count and order.
- `section.component_summary`, `section.design_summary`, `section.open_cmf_issues`, `section.implemented_cmf_issues`, and `section.pending_cmf_review` accept the platform label as argument 0. `section.table_page` accepts title, current page and total pages.
- `headers.portal_issues` contains exactly ten headings in this order: Sighting ID, Promoted ID, Days Open, Customer Detail, Image Freeze, Duplicate ID | Customer Detail | ImageFreezeDate, Title, Component, RVP Repro, Status. Only unique issues form rows; linked duplicates are grouped in the sixth column. Customer Company is not exported. `headers.portal_pending` contains fourteen headings in this order: ID, Title, Customer Detail, Component, Component Group, iDST, Customer Owner, RVP Repro, Reproducibility, Date CMF Ask, CMF Request, Why CMF Change, Pending Reason, Justification. Justification uses the pending record's `impact`; Why CMF Change and Pending Reason use its stored `why_cmf_change` and `reason`, without derived substitutes. `headers.portal_component.open` and `headers.portal_component.implemented` accept the real milestone name and describe the matrix's count notation. Design/milestone labels and values are copied from the authoritative portal snapshot rather than the sample presentation.
- `empty.*` supplies no-data messages; `data.missing` and `data.unassigned` supply missing-value display text. Absent entries render empty, without English defaults.
- `kpi.total.detail` accepts the real open count. `component.metrics` accepts total, approved, pending, and duplicate counts. `highlight.*` formats combine real metric values; missing AI findings do not trigger canned commentary.
- `report.*`, `cover.fallback`, `cover.subtitle`, and `metadata.*` supply remaining fixed report/document wording. Date-bearing subtitle formats receive the query/scope and generation date.

On portal upload, a plain blank PPTX without this part inherits it from the active template into the staged installed copy. A PPTX already carrying this part retains its own wording. Neither workflow modifies the original source file. Each export snapshots the installed template so design and labels cannot come from different upload versions. Footer text is always read directly from the slide/layout/master and is never replaced from this metadata.

## Manual Compatibility

The legacy-named `Scripts/Extract-CmfPulsePptxTemplate.ps1 -SourcePath <workspace-template.pptx>` checks the first two layouts and installs a replacement atomically. Run it from the portal root. This installer and direct file replacement bypass the portal upload's strict acceptance policy and wording inheritance; preserve the embedded wording part yourself or fixed labels will be empty. For backward compatibility, the exporter ignores extra manually installed source slides, creates missing fields, and retains position/font-size fallbacks for ordinary text boxes. Prefer the portal upload for full validation. Back up the current template outside this folder before manual replacement.