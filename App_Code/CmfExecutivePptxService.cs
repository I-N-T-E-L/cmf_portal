using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Hosting;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

public sealed class CmfExecutiveKpiItem
{
    public string Label { get; set; }
    public string Value { get; set; }
    public string Subtext { get; set; }
    public string AccentHex { get; set; }
}

public sealed class CmfExecutiveChartSeriesItem
{
    public string Category { get; set; }
    public int PrimaryValue { get; set; }
    public int SecondaryValue { get; set; }
    public int TertiaryValue { get; set; }
    public string PrimaryLabel { get; set; }
    public string SecondaryLabel { get; set; }
    public string TertiaryLabel { get; set; }
}

public sealed class CmfExecutiveDataSection
{
    public string PlatformKey { get; set; }
    public string ContentKey { get; set; }
    public string Title { get; set; }
    public List<string> Headers { get; set; }
    public List<string[]> Rows { get; set; }
    public int RowsPerSlide { get; set; }
    public int MaxColumnsPerSlide { get; set; }
    public int RepeatedColumnCount { get; set; }
    public Dictionary<string, string> IssueColors { get; set; }
    internal bool IsSectionTitle { get; set; }
    internal bool IsSinglePageTable { get; set; }
    internal List<long> ColumnWidths { get; set; }
}

public sealed class CmfExecutiveDeckSpec
{
    public CmfPptxContent Content { get; set; }
    internal double TableWidthScale { get; set; }
    internal double TableHeightScale { get; set; }
    internal string TableFontFamily { get; set; }
    internal int SummaryTableBodyFontSize { get; set; }
    public string Title { get; set; }
    public string Subtitle { get; set; }
    public string CoverPlatform { get; set; }
    public DateTime? GeneratedAt { get; set; }
    public string ScopeSummary { get; set; }
    public string ExecutiveTakeaway { get; set; }
    public List<CmfExecutiveKpiItem> Kpis { get; set; }
    public List<string> ExecutiveBullets { get; set; }
    public List<string> HighlightBoxes { get; set; }
    public string ChartTitle { get; set; }
    public string PrimarySeriesName { get; set; }
    public string SecondarySeriesName { get; set; }
    public string TertiarySeriesName { get; set; }
    public List<CmfExecutiveChartSeriesItem> ChartItems { get; set; }
    public List<string> ComparisonTableHeaders { get; set; }
    public List<string[]> ComparisonTableRows { get; set; }
    public string Slide4Title { get; set; }
    public List<CmfExecutiveChartSeriesItem> ComponentChartItems { get; set; }
    public List<string> TopIssuesTableHeaders { get; set; }
    public List<string[]> TopIssuesTableRows { get; set; }
    public List<string> SelectedContent { get; set; }
    public List<CmfExecutiveDataSection> DataSections { get; set; }
}

public sealed class CmfPptxContent
{
    private readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);

    public string this[string key]
    {
        get { string value; return values.TryGetValue(key, out value) ? value : string.Empty; }
        set { values[key] = value ?? string.Empty; }
    }

    public string Format(string key, params object[] arguments)
    {
        return string.Format(CultureInfo.InvariantCulture, this[key], arguments);
    }

    public List<string> Lines(string key)
    {
        return this[key].Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
    }
}

public sealed class CmfPulseTemplateUploadResult
{
    public bool Success { get; set; }
    public string Message { get; set; }
    public string FileName { get; set; }
    public List<string> Errors { get; set; }

    public CmfPulseTemplateUploadResult()
    {
        Errors = new List<string>();
    }
}

public static class CmfExecutivePptxService
{
    public const int SlideCount = 5;

    private const long SlideWidth = 12192000L;
    private const int SummaryTableDefaultBodyFontSize = 1000;
    private static readonly object TemplateInstallLock = new object();
    private const string ContentNamespace = "urn:cmf:pulse:ppt-content:v1";

    private sealed class TemplateContentRegion
    {
        public long X;
        public long Y;
        public long Width;
        public long Height;
        public bool UsesPlaceholder;
    }

    public static string ResolveTemplatePath(string templateDirectory = null)
    {
        string directory = templateDirectory ?? HostingEnvironment.MapPath("~/App_Data/ask-cmf-pulse/ppt-template")
            ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "App_Data", "ask-cmf-pulse", "ppt-template");
        string[] candidates = Directory.Exists(directory)
            ? Directory.GetFiles(directory, "*.pptx").Where(path => !Path.GetFileName(path).StartsWith("~$", StringComparison.Ordinal)).ToArray()
            : new string[0];
        if (candidates.Length == 0) throw new FileNotFoundException("Place one PowerPoint template (.pptx) in the Ask CMF Pulse template folder.", directory);
        if (candidates.Length != 1) throw new InvalidDataException("Keep exactly one .pptx file in the Ask CMF Pulse template folder: " + directory);
        return candidates[0];
    }

    public static CmfPptxContent ReadTemplateContent(string templatePath = null, byte[] templateSnapshot = null)
    {
        using (Stream stream = templateSnapshot == null ? (Stream)File.OpenRead(templatePath ?? ResolveTemplatePath()) : new MemoryStream(templateSnapshot, false))
        using (PresentationDocument template = PresentationDocument.Open(stream, false))
            return ReadTemplateContent(template.PresentationPart);
    }

    private static CmfPptxContent ReadTemplateContent(PresentationPart presentation)
    {
        var content = new CmfPptxContent();
        foreach (CustomXmlPart part in presentation.CustomXmlParts) {
            using (Stream stream = part.GetStream())
            using (XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1048576 })) {
                var document = new XmlDocument { XmlResolver = null };
                document.Load(reader);
                if (document.DocumentElement == null || document.DocumentElement.NamespaceURI != ContentNamespace) continue;
                foreach (XmlElement entry in document.DocumentElement.ChildNodes.OfType<XmlElement>())
                    if (entry.LocalName == "text" && entry.HasAttribute("key")) content[entry.GetAttribute("key")] = entry.InnerText;
            }
        }
        return content;
    }

    public static List<string> ValidateTemplateForUpload(string templatePath)
    {
        var errors = new List<string>();
        try {
            if (!File.Exists(templatePath)) return new List<string> { "The template file was not found or is not accessible to the portal." };
            if (new FileInfo(templatePath).Length > 20L * 1024 * 1024) return new List<string> { "The template must be no larger than 20 MB." };
            using (var stream = File.OpenRead(templatePath))
            using (var package = System.IO.Packaging.Package.Open(stream, FileMode.Open, FileAccess.Read)) {
                long total = 0;
                int count = 0;
                byte[] buffer = new byte[8192];
                foreach (System.IO.Packaging.PackagePart part in package.GetParts()) {
                    if (++count > 2000) return new List<string> { "The template contains too many package parts." };
                    using (Stream contents = part.GetStream(FileMode.Open, FileAccess.Read)) {
                        int read;
                        while ((read = contents.Read(buffer, 0, buffer.Length)) != 0) {
                            total += read;
                            if (total > 100L * 1024 * 1024) return new List<string> { "The template's expanded contents exceed the 100 MB safety limit." };
                        }
                    }
                }
            }
            using (PresentationDocument template = PresentationDocument.Open(templatePath, false)) {
                PresentationPart presentation = template.PresentationPart;
                if (template.DocumentType != PresentationDocumentType.Presentation || presentation == null || presentation.Presentation == null || presentation.Presentation.SlideIdList == null)
                    return new List<string> { "Select a standard PowerPoint .pptx presentation, not a macro-enabled file." };
                List<P.SlideId> ids = presentation.Presentation.SlideIdList.Elements<P.SlideId>().ToList();
                if (ids.Count != 2) return new List<string> { "Exactly 2 slides are required: cover first, content second. Found " + ids.Count + " slides, including hidden slides." };
                if (presentation.SlideParts.Count() != 2) return new List<string> { "The template must contain exactly two distinct slide parts, without unused extra slides." };
                P.SlideSize size = presentation.Presentation.SlideSize;
                if (size == null || size.Cx == null || size.Cy == null || size.Cx.Value <= 0 || size.Cy.Value <= 0)
                    return new List<string> { "The template is missing valid slide dimensions." };
                foreach (P.SlideId id in ids) {
                    SlidePart slide = presentation.GetPartById(id.RelationshipId) as SlidePart;
                    if (slide == null || slide.Slide == null || slide.Slide.CommonSlideData == null || slide.Slide.CommonSlideData.ShapeTree == null || slide.SlideLayoutPart == null || slide.SlideLayoutPart.SlideMasterPart == null || slide.SlideLayoutPart.SlideMasterPart.ThemePart == null)
                        return new List<string> { "Both slides need a valid slide layout, master, theme, and shape tree." };
                }
                SlidePart cover = (SlidePart)presentation.GetPartById(ids[0].RelationshipId);
                SlidePart content = (SlidePart)presentation.GetPartById(ids[1].RelationshipId);
                foreach (var page in new[] { new { Slide = cover, Label = "Slide 1 (cover)" }, new { Slide = content, Label = "Slide 2 (content)" } }) {
                    P.ShapeTree tree = page.Slide.Slide.CommonSlideData.ShapeTree;
                    P.Shape footer = FindTemplateFooter(tree, page.Slide, size.Cx, size.Cy);
                    if (tree.Descendants<P.Shape>().Any(shape => shape != footer) || tree.Descendants<P.Picture>().Any() ||
                        tree.Descendants<P.GraphicFrame>().Any() || tree.Descendants<P.ConnectionShape>().Any())
                        errors.Add(page.Label + " must be blank except for an optional footer. Remove titles, subtitles, body placeholders, text boxes, pictures, charts, and tables.");
                    if (footer != null) {
                        A.Transform2D bounds = TemplateShapeTransform(footer, page.Slide, 0, 0, size.Cx, size.Cy);
                        if (bounds.Offset.X < 0 || bounds.Offset.Y < 0 || bounds.Extents.Cx <= 0 || bounds.Extents.Cy <= 0 || bounds.Offset.X.Value + bounds.Extents.Cx.Value > size.Cx.Value || bounds.Offset.Y.Value + bounds.Extents.Cy.Value > size.Cy.Value)
                            errors.Add(page.Label + " footer must fit inside the slide.");
                    }
                }
                if (errors.Count != 0) return errors;
                if (new DocumentFormat.OpenXml.Validation.OpenXmlValidator(FileFormatVersions.Office2013).Validate(template).Any())
                    errors.Add("The PowerPoint file has invalid XML or missing package relationships. Repair and save it in PowerPoint before uploading.");
                if (errors.Count == 0) {
                    using (var buffer = new MemoryStream())
                    using (PresentationDocument preview = PresentationDocument.Create(buffer, PresentationDocumentType.Presentation)) {
                        PresentationPart target = preview.AddPresentationPart();
                        target.Presentation = new P.Presentation(new P.SlideMasterIdList(), new P.SlideIdList());
                        SlidePart candidate = ImportTemplateSlide(target, content, new Dictionary<string, SlideMasterPart>());
                        PrepareTemplateSlide(candidate, false, size.Cx.Value, size.Cy.Value);
                    }
                }
            }
        } catch (InvalidDataException ex) {
            errors.Add(ex.Message);
        } catch (Exception) {
            errors.Add("The file could not be read as a valid PowerPoint template. Check access permissions and save it as .pptx in PowerPoint.");
        }
        return errors;
    }

    public static CmfPulseTemplateUploadResult InstallTemplateFromPath(string sourcePath, string templateDirectory = null)
    {
        var result = new CmfPulseTemplateUploadResult();
        string stagedPath = null;
        string backupPath = null;
        string validationDirectory = null;
        try {
            sourcePath = (sourcePath ?? string.Empty).Trim().Trim('"');
            if (sourcePath.Length == 0) result.Errors.Add("Enter the full local file path of a .pptx file on the portal server.");
            else if (!System.Text.RegularExpressions.Regex.IsMatch(sourcePath, @"^[A-Za-z]:[\\/]") || sourcePath.StartsWith(@"\\", StringComparison.Ordinal)) result.Errors.Add("Use a full local drive path on the portal server, not a network path or URL.");
            else if (!string.Equals(Path.GetExtension(sourcePath), ".pptx", StringComparison.OrdinalIgnoreCase)) result.Errors.Add("Only .pptx files can be uploaded.");
            if (result.Errors.Count != 0) return result;
            string directory = templateDirectory ?? HostingEnvironment.MapPath("~/App_Data/ask-cmf-pulse/ppt-template")
                ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "App_Data", "ask-cmf-pulse", "ppt-template");
            Directory.CreateDirectory(directory);
            stagedPath = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".upload");
            using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                if (source.Length > 20L * 1024 * 1024) {
                    result.Errors.Add("The template must be no larger than 20 MB.");
                    return result;
                }
                using (var staged = new FileStream(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) source.CopyTo(staged);
            }
            result.Errors.AddRange(ValidateTemplateForUpload(stagedPath));
            if (result.Errors.Count != 0) return result;
            using (PresentationDocument staged = PresentationDocument.Open(stagedPath, true)) {
                if (!staged.PresentationPart.CustomXmlParts.Any(IsContentPart)) {
                    string[] donors = Directory.GetFiles(directory, "*.pptx").Where(path => !Path.GetFileName(path).StartsWith("~$", StringComparison.Ordinal)).ToArray();
                    if (donors.Length == 1) {
                        using (PresentationDocument donor = PresentationDocument.Open(donors[0], false))
                            foreach (CustomXmlPart part in donor.PresentationPart.CustomXmlParts.Where(IsContentPart)) staged.PresentationPart.AddPart(part);
                    }
                }
            }
            validationDirectory = Path.Combine(directory, "validation-" + Guid.NewGuid().ToString("N"));
            string previewPath = GenerateExecutiveDeck(new CmfExecutiveDeckSpec(), validationDirectory, "preflight", stagedPath);
            using (PresentationDocument preview = PresentationDocument.Open(previewPath, false)) {
                if (new DocumentFormat.OpenXml.Validation.OpenXmlValidator(FileFormatVersions.Office2013).Validate(preview).Any()) {
                    result.Errors.Add("The template cannot produce a valid report deck. Repair its layouts and relationships in PowerPoint.");
                    return result;
                }
            }
            lock (TemplateInstallLock) {
                string[] active = Directory.GetFiles(directory, "*.pptx").Where(path => !Path.GetFileName(path).StartsWith("~$", StringComparison.Ordinal)).ToArray();
                if (active.Length > 1) {
                    result.Errors.Add("The active template folder contains multiple .pptx files. Keep only one before uploading.");
                    return result;
                }
                string destination = active.Length == 1 ? active[0] : Path.Combine(directory, "template.pptx");
                if (File.Exists(destination)) {
                    backupPath = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".bak");
                    File.Replace(stagedPath, destination, backupPath);
                } else File.Move(stagedPath, destination);
                result.FileName = Path.GetFileName(destination);
                result.Success = true;
                result.Message = "Template uploaded successfully. New Ask CMF Pulse reports will use this design.";
            }
        } catch (FileNotFoundException) {
            result.Errors.Add("The template file was not found on the portal server. Check the full path.");
        } catch (UnauthorizedAccessException) {
            result.Errors.Add("The portal cannot read that file or update its template folder. Check file permissions.");
        } catch (IOException) {
            result.Errors.Add("The file is unavailable or the active template is in use. Close the file and try again.");
        } catch (Exception) {
            result.Errors.Add("The template could not be uploaded. Check the path and save the file as .pptx in PowerPoint.");
        } finally {
            foreach (string path in new[] { stagedPath, backupPath }) {
                try { if (path != null && File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            try { if (validationDirectory != null && Directory.Exists(validationDirectory)) Directory.Delete(validationDirectory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (!result.Success) result.Message = "Upload failed. The active template was not changed.";
        }
        return result;
    }

    public static string GenerateExecutiveDeck(CmfExecutiveDeckSpec spec, string outputDirectory, string filePrefix = "CMF_Pulse_Executive_Deck", string templatePath = null, byte[] templateSnapshot = null)
    {
        if (spec == null) throw new ArgumentNullException("spec");
        if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("Output directory is required.", "outputDirectory");
        string resolvedTemplatePath = templatePath ?? (templateSnapshot == null ? ResolveTemplatePath() : string.Empty);
        if (templateSnapshot == null && !File.Exists(resolvedTemplatePath)) throw new FileNotFoundException("The CMF Pulse cover/content template is missing.", resolvedTemplatePath);
        Directory.CreateDirectory(outputDirectory);
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        string safePrefix = System.Text.RegularExpressions.Regex.Replace(string.IsNullOrWhiteSpace(filePrefix) ? "CMF_Pulse_Deck" : filePrefix, @"[^A-Za-z0-9_-]+", "_");
        string fileName = safePrefix + "_" + stamp + ".pptx";
        string fullPath = Path.Combine(outputDirectory, fileName);

        try
        {
            using (Stream templateStream = templateSnapshot == null ? (Stream)File.OpenRead(resolvedTemplatePath) : new MemoryStream(templateSnapshot, false))
            using (PresentationDocument source = PresentationDocument.Open(templateStream, false))
            using (PresentationDocument doc = PresentationDocument.Create(fullPath, PresentationDocumentType.Presentation))
            {
                PresentationPart presentationPart = doc.AddPresentationPart();
                spec.Content = ReadTemplateContent(source.PresentationPart);
                presentationPart.Presentation = new P.Presentation(new P.SlideMasterIdList(), new P.SlideIdList());
                P.SlideSize size = source.PresentationPart.Presentation.SlideSize;
                if (size == null || size.Cx.Value <= 0 || size.Cy.Value <= 0) throw new InvalidDataException("The PowerPoint template must have valid slide dimensions.");
                presentationPart.Presentation.Append(size.CloneNode(true));
                P.NotesSize notesSize = source.PresentationPart.Presentation.NotesSize;
                presentationPart.Presentation.Append(notesSize == null ? new P.NotesSize { Cx = 6858000, Cy = 9144000 } : notesSize.CloneNode(true));
                List<P.SlideId> templateSlides = source.PresentationPart.Presentation.SlideIdList.Elements<P.SlideId>().Take(2).ToList();
                if (templateSlides.Count != 2) throw new InvalidDataException("The CMF Pulse template needs at least two slides: cover first, content second.");
                var masters = new Dictionary<string, SlideMasterPart>();
                SlidePart cover = ImportTemplateSlide(presentationPart, (SlidePart)source.PresentationPart.GetPartById(templateSlides[0].RelationshipId), masters);
                SlidePart scorecard = ImportTemplateSlide(presentationPart, (SlidePart)source.PresentationPart.GetPartById(templateSlides[1].RelationshipId), masters);
                PrepareTemplateSlide(cover, true, size.Cx.Value, size.Cy.Value);
                TemplateContentRegion contentRegion = PrepareTemplateSlide(scorecard, false, size.Cx.Value, size.Cy.Value);
                if (spec.DataSections != null && spec.DataSections.Count > 0)
                {
                    long footerTop = size.Cy.Value;
                    var footerRoots = new OpenXmlElement[] { scorecard.Slide.CommonSlideData.ShapeTree,
                        scorecard.SlideLayoutPart.SlideLayout.CommonSlideData.ShapeTree, scorecard.SlideLayoutPart.SlideMasterPart.SlideMaster.CommonSlideData.ShapeTree };
                    foreach (OpenXmlElement transform in footerRoots.SelectMany(root => root.Descendants()).Where(element => element is A.Transform2D || element is A.TransformGroup || element is P.Transform))
                    {
                        A.Offset offset = transform.GetFirstChild<A.Offset>();
                        A.Extents extents = transform.GetFirstChild<A.Extents>();
                        if (offset != null && extents != null && extents.Cy.Value > 0 && offset.Y.Value >= size.Cy.Value * 4 / 5)
                            footerTop = Math.Min(footerTop, offset.Y.Value);
                    }
                    long margin = size.Cy.Value / 30;
                    contentRegion = new TemplateContentRegion {
                        X = contentRegion.X, Y = margin, Width = contentRegion.Width,
                        Height = footerTop - margin * 2, UsesPlaceholder = contentRegion.UsesPlaceholder
                    };
                }
                spec.TableWidthScale = contentRegion.Width / (double)(contentRegion.UsesPlaceholder ? SlideWidth - 1100000L : SlideWidth);
                spec.TableHeightScale = contentRegion.Height / 5150000.0;
                var fontScheme = scorecard.SlideLayoutPart.SlideMasterPart.ThemePart.Theme.ThemeElements.FontScheme;
                spec.TableFontFamily = fontScheme != null && fontScheme.MinorFont != null && fontScheme.MinorFont.LatinFont != null
                    ? (string)fontScheme.MinorFont.LatinFont.Typeface : null;
                List<CmfExecutiveDataSection> sections = BuildContentSlidePlan(spec);
                spec.SummaryTableBodyFontSize = sections.Where(section => !section.IsSectionTitle
                    && (section.ContentKey == "component_summary" || section.ContentKey == "design_summary"))
                    .Select(section => GetFittingSummaryTableFontSize(section.Headers, section.Rows,
                        MeasureSelectedTable(section.Headers, section.Rows, SlideWidth - 1100000L, spec, section), spec,
                        (int)Math.Round(GetSelectedTableBodyFontSize(section.Headers.Count, false) * 100)))
                    .DefaultIfEmpty(SummaryTableDefaultBodyFontSize).Min();
                P.Slide contentTemplate = (P.Slide)scorecard.Slide.CloneNode(true);
                List<HyperlinkRelationship> contentTemplateLinks = scorecard.HyperlinkRelationships.ToList();
                List<OpenXmlElement> templateElements = scorecard.Slide.CommonSlideData.ShapeTree.ChildElements.ToList();
                string coverTitle = string.IsNullOrWhiteSpace(spec.Title) ? spec.Content["cover.fallback"] : spec.Title;
                bool platformCover = !string.IsNullOrWhiteSpace(spec.CoverPlatform);
                if (platformCover) {
                    DateTime date = spec.GeneratedAt ?? DateTime.Now;
                    int week = CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(date, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
                    int workday = ((int)date.DayOfWeek + 6) % 7 + 1;
                    coverTitle = spec.Content.Format("cover.title", spec.CoverPlatform.Trim(), week, workday);
                }
                int coverTitleSize = (int)(5400 * Math.Sqrt(48.0 / Math.Max(48, coverTitle.Length)));
                int coverPlatformSize = platformCover ? (int)(7200 * Math.Sqrt(24.0 / Math.Max(24, coverTitle.Split('\n')[0].Length))) : 0;
                SetTemplateText(cover.Slide.CommonSlideData.ShapeTree, "CmfPulseTitle", coverTitle, coverTitleSize, platformCover, coverPlatformSize);
                SetTemplateText(cover.Slide.CommonSlideData.ShapeTree, "CmfPulseSubtitle",
                    platformCover ? spec.Content["cover.name"] : string.IsNullOrWhiteSpace(spec.Subtitle) ? spec.Content.Format("cover.subtitle", spec.ScopeSummary, DateTime.UtcNow) : spec.Subtitle);
                cover.Slide.Save();

                if (sections.Count > 0) {
                    BuildContentSection(scorecard.Slide.CommonSlideData.ShapeTree, spec, sections[0].ContentKey, sections[0]);
                    FitContentToTemplate(scorecard.Slide.CommonSlideData.ShapeTree, templateElements, contentRegion);
                    scorecard.Slide.Save();
                } else {
                    presentationPart.Presentation.SlideIdList.Elements<P.SlideId>().Single(reference => reference.RelationshipId == presentationPart.GetIdOfPart(scorecard)).Remove();
                    presentationPart.DeletePart(scorecard);
                }

                uint slideId = 258U;
                foreach (CmfExecutiveDataSection section in sections.Skip(1))
                {
                    SlidePart slide = presentationPart.AddNewPart<SlidePart>();
                    slide.Slide = (P.Slide)contentTemplate.CloneNode(true);
                    foreach (IdPartPair part in scorecard.Parts) slide.AddPart(part.OpenXmlPart, part.RelationshipId);
                    foreach (ExternalRelationship relationship in scorecard.ExternalRelationships)
                        slide.AddExternalRelationship(relationship.RelationshipType, relationship.Uri, relationship.Id);
                    foreach (HyperlinkRelationship relationship in contentTemplateLinks)
                        slide.AddHyperlinkRelationship(relationship.Uri, true, relationship.Id);
                    List<OpenXmlElement> clonedElements = slide.Slide.CommonSlideData.ShapeTree.ChildElements.ToList();
                    BuildContentSection(slide.Slide.CommonSlideData.ShapeTree, spec, section.ContentKey, section);
                    FitContentToTemplate(slide.Slide.CommonSlideData.ShapeTree, clonedElements, contentRegion);
                    slide.Slide.Save();
                    presentationPart.Presentation.SlideIdList.Append(new P.SlideId {
                        Id = slideId++, RelationshipId = presentationPart.GetIdOfPart(slide)
                    });
                }
                presentationPart.Presentation.Save();
                doc.PackageProperties.Title = spec.Title ?? spec.Content["metadata.title"];
                doc.PackageProperties.Creator = spec.Content["metadata.creator"];
                doc.PackageProperties.Modified = DateTime.UtcNow;
            }
        }
        catch
        {
            File.Delete(fullPath);
            throw;
        }

        return fullPath;
    }

    private static SlidePart ImportTemplateSlide(PresentationPart target, SlidePart source, Dictionary<string, SlideMasterPart> masters)
    {
        if (source.SlideLayoutPart == null) throw new InvalidDataException("Each template slide must have a PowerPoint layout.");
        SlideMasterPart sourceMaster = source.SlideLayoutPart.SlideMasterPart;
        string key = sourceMaster.Uri.ToString();
        SlideMasterPart master;
        if (!masters.TryGetValue(key, out master)) {
            master = target.AddPart(sourceMaster);
            masters.Add(key, master);
            target.Presentation.SlideMasterIdList.Append(new P.SlideMasterId {
                Id = (uint)(2147483647L + masters.Count), RelationshipId = target.GetIdOfPart(master)
            });
        }
        SlidePart slide = target.AddNewPart<SlidePart>();
        slide.Slide = (P.Slide)source.Slide.CloneNode(true);
        SlideLayoutPart layout = (SlideLayoutPart)master.GetPartById(sourceMaster.GetIdOfPart(source.SlideLayoutPart));
        slide.AddPart(layout, source.GetIdOfPart(source.SlideLayoutPart));
        var webLinks = new HashSet<string>(source.HyperlinkRelationships.Where(relationship => relationship.Uri.IsAbsoluteUri
            && (relationship.Uri.Scheme == Uri.UriSchemeHttp || relationship.Uri.Scheme == Uri.UriSchemeHttps)).Select(relationship => relationship.Id), StringComparer.Ordinal);
        foreach (OpenXmlElement link in slide.Slide.Descendants().Where(element => element is A.HyperlinkOnClick || element is A.HyperlinkOnMouseOver).ToList())
            if (!webLinks.Contains(link.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships").Value)) link.Remove();
        HashSet<string> references = new HashSet<string>(slide.Slide.Descendants().SelectMany(element => element.GetAttributes())
            .Where(attribute => attribute.NamespaceUri == "http://schemas.openxmlformats.org/officeDocument/2006/relationships")
            .Select(attribute => attribute.Value), StringComparer.Ordinal);
        foreach (IdPartPair part in source.Parts)
            if (!(part.OpenXmlPart is SlideLayoutPart) && !(part.OpenXmlPart is NotesSlidePart) && references.Contains(part.RelationshipId))
                slide.AddPart(part.OpenXmlPart, part.RelationshipId);
        foreach (ExternalRelationship relationship in source.ExternalRelationships)
            if (references.Contains(relationship.Id)) slide.AddExternalRelationship(relationship.RelationshipType, relationship.Uri, relationship.Id);
        foreach (HyperlinkRelationship relationship in source.HyperlinkRelationships)
            if (webLinks.Contains(relationship.Id) && references.Contains(relationship.Id)) slide.AddHyperlinkRelationship(relationship.Uri, true, relationship.Id);
        target.Presentation.SlideIdList.Append(new P.SlideId { Id = (uint)(256 + target.Presentation.SlideIdList.ChildElements.Count), RelationshipId = target.GetIdOfPart(slide) });
        return slide;
    }

    private static P.Shape FindTemplateShape(P.ShapeTree tree, string name, string token, params P.PlaceholderValues[] placeholderTypes)
    {
        List<P.Shape> shapes = tree.Descendants<P.Shape>().Where(shape => shape.TextBody != null).ToList();
        return shapes.FirstOrDefault(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == name || shape.TextBody.InnerText.Contains(token))
            ?? shapes.FirstOrDefault(shape => {
                P.PlaceholderShape placeholder = shape.NonVisualShapeProperties.ApplicationNonVisualDrawingProperties.GetFirstChild<P.PlaceholderShape>();
                return placeholder != null && placeholderTypes.Contains(placeholder.Type == null ? P.PlaceholderValues.Object : placeholder.Type.Value);
            });
    }

    private static A.Transform2D TemplateShapeTransform(P.Shape shape, SlidePart slide, long x, long y, long width, long height)
    {
        A.Transform2D transform = shape.ShapeProperties == null ? null : shape.ShapeProperties.Transform2D;
        if (transform != null && transform.Offset != null && transform.Extents != null) return (A.Transform2D)transform.CloneNode(true);
        P.PlaceholderShape placeholder = shape.Descendants<P.PlaceholderShape>().FirstOrDefault();
        if (placeholder != null) {
            P.Shape inherited = slide.SlideLayoutPart.SlideLayout.Descendants<P.Shape>().FirstOrDefault(candidate => {
                P.PlaceholderShape other = candidate.Descendants<P.PlaceholderShape>().FirstOrDefault();
                return other != null && (placeholder.Index == null
                    ? (other.Index == null || other.Index.Value == 0) && (placeholder.Type == null || other.Type != null && other.Type.Value == placeholder.Type.Value)
                    : other.Index != null && other.Index.Value == placeholder.Index.Value);
            });
            if (inherited != null && inherited.ShapeProperties != null && inherited.ShapeProperties.Transform2D != null)
                return (A.Transform2D)inherited.ShapeProperties.Transform2D.CloneNode(true);
        }
        return new A.Transform2D(new A.Offset { X = x, Y = y }, new A.Extents { Cx = width, Cy = height });
    }

    private static TemplateContentRegion PrepareTemplateSlide(SlidePart slide, bool cover, long width, long height)
    {
        P.ShapeTree tree = slide.Slide.CommonSlideData.ShapeTree;
        P.Shape title = FindTemplateShape(tree, "CmfPulseTitle", "{{TITLE}}", P.PlaceholderValues.Title, P.PlaceholderValues.CenteredTitle);
        P.Shape footer = FindTemplateFooter(tree, slide, width, height);
        SlideLayoutPart layout = slide.SlideLayoutPart;
        P.Shape inheritedFooter = FindTemplateFooter(layout.SlideLayout.CommonSlideData.ShapeTree, slide, width, height)
            ?? FindTemplateFooter(layout.SlideMasterPart.SlideMaster.CommonSlideData.ShapeTree, slide, width, height);
        long footerBoundary = footer == null ? height : TemplateShapeTransform(footer, slide, 0, height * 9 / 10, width, height / 20).Offset.Y.Value;
        bool legacyReportFooter = title != null && footer != null && inheritedFooter != null &&
            footer.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseFooter";
        if (inheritedFooter != null && legacyReportFooter) {
            footer.Remove();
            footer = null;
        }
        layout.SlideLayout.Save();
        layout.SlideMasterPart.SlideMaster.Save();
        P.Shape secondary = cover ? FindTemplateShape(tree, "CmfPulseSubtitle", "{{SUBTITLE}}", P.PlaceholderValues.SubTitle) : footer;
        if (cover && secondary == title) secondary = null;
        P.Shape content = cover ? null : FindTemplateShape(tree, "CmfPulseContent", "{{CONTENT}}", P.PlaceholderValues.Body, P.PlaceholderValues.Object);
        TemplateContentRegion region = null;
        if (content != null) {
            A.Transform2D bounds = TemplateShapeTransform(content, slide, width / 22, height / 5, width * 10 / 11, height * 3 / 5);
            region = new TemplateContentRegion { X = bounds.Offset.X, Y = bounds.Offset.Y, Width = bounds.Extents.Cx, Height = bounds.Extents.Cy, UsesPlaceholder = true };
        }
        if (title == null) title = tree.Descendants<P.Shape>().Where(shape => shape.TextBody != null && !string.IsNullOrWhiteSpace(shape.TextBody.InnerText) && shape != secondary && shape != footer)
            .OrderByDescending(shape => shape.Descendants<A.RunProperties>().Where(properties => properties.FontSize != null).Select(properties => properties.FontSize.Value).DefaultIfEmpty(0).Max())
            .ThenBy(shape => shape.ShapeProperties != null && shape.ShapeProperties.Transform2D != null && shape.ShapeProperties.Transform2D.Offset != null ? shape.ShapeProperties.Transform2D.Offset.Y.Value : height).FirstOrDefault();
        if (cover && secondary == null) secondary = tree.Descendants<P.Shape>().FirstOrDefault(shape => shape != title && shape != footer && shape.TextBody != null && !string.IsNullOrWhiteSpace(shape.TextBody.InnerText));
        uint id = NextShapeId(tree);
        if (title == null) {
            AddTextBox(tree, ref id, "CmfPulseTitle", width / 22, cover ? height / 3 : height / 15, width * 10 / 11, cover ? height / 3 : height / 8, "{{TITLE}}", cover ? 4400 : 2800, false, "184A86");
            title = tree.Elements<P.Shape>().Last();
        }
        if (cover && secondary == null) {
            AddTextBox(tree, ref id, "CmfPulseSubtitle", width / 22, height * 7 / 10, width * 10 / 11, height / 18,
                "{{SUBTITLE}}", 1800, false, "475569");
            secondary = tree.Elements<P.Shape>().Last();
        }
        foreach (P.Shape shape in tree.Descendants<P.Shape>().ToList()) {
            if (shape == title || shape == secondary || shape == footer) continue;
            if (shape == content || shape.TextBody != null && (!string.IsNullOrWhiteSpace(shape.TextBody.InnerText) || shape.Descendants<P.PlaceholderShape>().Any())) shape.Remove();
        }
        foreach (P.GraphicFrame frame in tree.Descendants<P.GraphicFrame>().ToList()) frame.Remove();
        foreach (P.Shape shape in new[] { title, secondary, footer }.Where(shape => shape != null).Distinct()) {
            A.Transform2D transform = TemplateShapeTransform(shape, slide, width / 22, height / 15, width * 10 / 11, height / 8);
            if (shape.ShapeProperties == null) shape.ShapeProperties = new P.ShapeProperties();
            shape.ShapeProperties.Transform2D = transform;
            shape.Remove();
            tree.Append(shape);
        }
        title.NonVisualShapeProperties.NonVisualDrawingProperties.Name = "CmfPulseTitle";
        if (secondary != null) secondary.NonVisualShapeProperties.NonVisualDrawingProperties.Name = cover ? "CmfPulseSubtitle" : "CmfPulseFooter";
        if (cover && footer != null) footer.NonVisualShapeProperties.NonVisualDrawingProperties.Name = "CmfPulseCoverFooter";
        slide.Slide.RemoveAllChildren<P.Timing>();
        HashSet<string> references = new HashSet<string>(slide.Slide.Descendants().SelectMany(element => element.GetAttributes())
            .Where(attribute => attribute.NamespaceUri == "http://schemas.openxmlformats.org/officeDocument/2006/relationships").Select(attribute => attribute.Value));
        foreach (IdPartPair part in slide.Parts.ToList())
            if (!(part.OpenXmlPart is SlideLayoutPart) && !references.Contains(part.RelationshipId)) slide.DeletePart(part.RelationshipId);
        if (!cover) {
            if (region == null) {
                A.Transform2D titleBounds = title.ShapeProperties.Transform2D;
                long top = Math.Max(1480000L * height / 6858000L, titleBounds.Offset.Y.Value + titleBounds.Extents.Cy.Value + height / 50);
                P.Shape effectiveFooter = footer ?? inheritedFooter;
                long footerTop = effectiveFooter == null ? height : TemplateShapeTransform(effectiveFooter, slide, 0, height * 9 / 10, width, height / 20).Offset.Y.Value;
                long bottom = Math.Min(Math.Min(footerTop, footerBoundary) - 180000L * height / 6858000L, height * 88 / 100);
                region = new TemplateContentRegion { X = 0, Y = top, Width = width, Height = bottom - top };
            }
            if (region.X < 0 || region.Y < 0 || region.Width <= 0 || region.Height < height / 10 || region.X + region.Width > width || region.Y + region.Height > height)
                throw new InvalidDataException("The template content area must fit inside the slide and leave room for report content. Use a body placeholder or {{CONTENT}} text box.");
        }
        return region;
    }

    private static P.Shape FindTemplateFooter(P.ShapeTree tree, SlidePart slide, long width, long height)
    {
        P.Shape footer = FindTemplateShape(tree, "CmfPulseFooter", "{{FOOTER}}", P.PlaceholderValues.Footer);
        if (footer != null) return footer;
        return tree.Descendants<P.Shape>().FirstOrDefault(shape => {
            if (shape.TextBody == null || string.IsNullOrWhiteSpace(shape.TextBody.InnerText)) return false;
            if (shape.Descendants<P.PlaceholderShape>().Any(placeholder => placeholder.Type != null && placeholder.Type.Value != P.PlaceholderValues.Footer)) return false;
            A.Transform2D bounds = TemplateShapeTransform(shape, slide, width, 0, 0, 0);
            return bounds.Offset.X.Value < width / 3 && bounds.Offset.Y.Value >= height * 4 / 5;
        });
    }

    private static uint NextShapeId(P.ShapeTree tree)
    {
        return tree.Descendants<P.NonVisualDrawingProperties>().Select(item => item.Id.Value).DefaultIfEmpty(1U).Max() + 1U;
    }

    private static bool IsContentPart(CustomXmlPart part)
    {
        using (Stream stream = part.GetStream())
        using (XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1048576 })) {
            reader.MoveToContent();
            return reader.NamespaceURI == ContentNamespace;
        }
    }

    private static void SetTemplateText(P.ShapeTree tree, string name, string text, int fontSize = 0, bool center = false, int firstLineFontSize = 0)
    {
        P.Shape shape = tree.Elements<P.Shape>().FirstOrDefault(item => item.NonVisualShapeProperties.NonVisualDrawingProperties.Name == name);
        if (shape == null || shape.TextBody == null) throw new InvalidDataException("Missing template text shape: " + name);
        A.Paragraph original = shape.TextBody.Elements<A.Paragraph>().FirstOrDefault(item => item.Descendants<A.Text>().Any());
        A.RunProperties originalProperties = original == null ? null : original.Descendants<A.RunProperties>().FirstOrDefault();
        A.RunProperties properties = originalProperties == null ? new A.RunProperties() : (A.RunProperties)originalProperties.CloneNode(true);
        if (fontSize > 0) properties.FontSize = properties.FontSize == null ? fontSize : Math.Min(properties.FontSize.Value, fontSize);
        List<A.Paragraph> prefix = shape.TextBody.Elements<A.Paragraph>().TakeWhile(item => item != original).Select(item => (A.Paragraph)item.CloneNode(true)).ToList();
        shape.TextBody.RemoveAllChildren<A.Paragraph>();
        foreach (A.Paragraph blank in prefix) shape.TextBody.Append(blank);
        string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++) {
            A.Paragraph paragraph = new A.Paragraph();
            A.ParagraphProperties paragraphProperties = original != null && original.ParagraphProperties != null
                ? (A.ParagraphProperties)original.ParagraphProperties.CloneNode(true) : new A.ParagraphProperties();
            if (center) paragraphProperties.Alignment = A.TextAlignmentTypeValues.Center;
            paragraph.Append(paragraphProperties);
            A.RunProperties lineProperties = (A.RunProperties)properties.CloneNode(true);
            if (lineIndex == 0 && firstLineFontSize > 0) lineProperties.FontSize = firstLineFontSize;
            paragraph.Append(new A.Run(lineProperties, new A.Text(lines[lineIndex])));
            shape.TextBody.Append(paragraph);
        }
        shape.TextBody.BodyProperties.RemoveAllChildren<A.NormalAutoFit>();
        shape.TextBody.BodyProperties.RemoveAllChildren<A.ShapeAutoFit>();
        shape.TextBody.BodyProperties.RemoveAllChildren<A.NoAutoFit>();
        shape.TextBody.BodyProperties.Append(new A.NormalAutoFit());
    }

    private static void FitContentToTemplate(P.ShapeTree tree, List<OpenXmlElement> templateElements, TemplateContentRegion region)
    {
        P.GroupShape group = new P.GroupShape(
            new P.NonVisualGroupShapeProperties(
                new P.NonVisualDrawingProperties { Id = NextShapeId(tree), Name = "CmfPulseReportContent" },
                new P.NonVisualGroupShapeDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()),
            new P.GroupShapeProperties(new A.TransformGroup(
                new A.Offset { X = region.X, Y = region.Y }, new A.Extents { Cx = region.Width, Cy = region.Height },
                new A.ChildOffset { X = region.UsesPlaceholder ? 550000L : 0, Y = 1220000L },
                new A.ChildExtents { Cx = region.UsesPlaceholder ? SlideWidth - 1100000L : SlideWidth, Cy = 5150000L })));
        foreach (OpenXmlElement element in tree.ChildElements.ToList())
        {
            if (templateElements.Contains(element)) continue;
            element.Remove();
            group.Append(element);
        }
        foreach (A.TableRow row in group.Descendants<A.TableRow>())
            row.Height = (long)(row.Height.Value * (double)region.Height / 5150000.0);
        foreach (A.GridColumn column in group.Descendants<A.GridColumn>())
            column.Width = (long)(column.Width.Value * (double)region.Width / (region.UsesPlaceholder ? SlideWidth - 1100000L : SlideWidth));
        tree.Append(group);
    }

    public static List<string> NormalizeContentSelection(IEnumerable<string> contentSections)
    {
        if (contentSections == null) return null;
        var supported = new HashSet<string>(new[] { "component_summary", "design_summary", "open_cmf_issues", "implemented_cmf_issues", "pending_cmf_review", "kpis", "highlights", "platform_comparison", "component_breakdown", "top_sightings", "design_freeze", "oem_readiness", "turnaround_time", "owner_backlog", "pending_triage" }, StringComparer.Ordinal);
        List<string> selected = contentSections.Select(value => (value ?? string.Empty).Trim().ToLowerInvariant()).Distinct().ToList();
        if (selected.Count == 0) throw new ArgumentException("Select at least one PowerPoint content section.");
        if (selected.Any(value => !supported.Contains(value))) throw new ArgumentException("The PowerPoint content selection contains an unsupported section.");
        return selected.Select(value => value == "implemented_cmf_issues" ? "open_cmf_issues" : value).Distinct().ToList();
    }

    public static int GetSlideCount(CmfExecutiveDeckSpec spec)
    {
        return BuildContentSlidePlan(spec).Count + 1;
    }

    private sealed class SelectedTableLayout
    {
        public List<long> ColumnWidths { get; set; }
        public long HeaderHeight { get; set; }
        public List<long> RowHeights { get; set; }
    }

    private static SelectedTableLayout MeasureSelectedTable(List<string> headers, List<string[]> rows, long width, CmfExecutiveDeckSpec sizing, CmfExecutiveDataSection section = null)
    {
        int columnCount = Math.Max(1, headers.Count);
        bool issueTable = section != null && section.IssueColors != null && (columnCount == 9 || columnCount == 10 || columnCount == 12 || columnCount == 13);
        int sightingIdColumn = Math.Max(0, headers.FindIndex(header => string.Equals(header, "Sighting ID", StringComparison.OrdinalIgnoreCase)));
        bool pendingTable = section != null && section.ContentKey == "pending_cmf_review";
        int pendingIdColumn = Math.Max(0, headers.FindIndex(header => string.Equals(header, "ID", StringComparison.OrdinalIgnoreCase)));
        double widthScale = sizing != null && sizing.TableWidthScale > 0 ? sizing.TableWidthScale : 1;
        double heightScale = sizing != null && sizing.TableHeightScale > 0 ? sizing.TableHeightScale : 1;
        string fontFamily = sizing != null && !string.IsNullOrWhiteSpace(sizing.TableFontFamily)
            ? sizing.TableFontFamily : System.Drawing.FontFamily.GenericSansSerif.Name;
        double[] weights = Enumerable.Range(0, columnCount).Select(column => {
            int longest = Math.Max(column < headers.Count ? (headers[column] ?? string.Empty).Length : 0,
                rows.Select(row => row != null && column < row.Length && row[column] != null ? row[column].Length : 0).DefaultIfEmpty(0).Max());
            return Math.Min(3.0, Math.Max(1.0, Math.Sqrt(longest / 14.0)));
        }).ToArray();
        if (issueTable) weights = columnCount == 13
            ? new double[] { 4, 10, 11, 11, 6, 10, 7, 18, 18, 11, 10, 6, 23 }
            : columnCount == 12
            ? new double[] { 4, 10, 10, 6, 10, 6, 18, 18, 11, 10, 6, 23 }
            : columnCount == 10
            ? new double[] { 10, 10, 7, 11, 6, 20, 18, 12, 5, 25 }
            : new double[] { 8, 8, 11, 6, 7, 18, 12, 5, 25 };
        if (pendingTable && (columnCount == 14 || columnCount == 15))
        {
            if (columnCount == 15) weights[0] = 0.75;
            weights[pendingIdColumn] = Math.Max(weights[pendingIdColumn],
                weights.Where((weight, column) => column != pendingIdColumn).Sum() / (columnCount - 1));
        }
        var layout = new SelectedTableLayout { ColumnWidths = new List<long>(), RowHeights = new List<long>() };
        long allocated = 0;
        for (int column = 0; column < columnCount; column++)
        {
            long columnWidth = column == columnCount - 1 ? width - allocated
                : section != null && section.ColumnWidths != null ? section.ColumnWidths[column] : (long)(width * weights[column] / weights.Sum());
            layout.ColumnWidths.Add(columnWidth);
            allocated += columnWidth;
        }
        using (var bitmap = new System.Drawing.Bitmap(1, 1))
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
        using (var bodyFont = new System.Drawing.Font(fontFamily, GetSelectedTableBodyFontSize(columnCount, issueTable), System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point))
        using (var boldFont = new System.Drawing.Font(fontFamily, GetSelectedTableBodyFontSize(columnCount, issueTable), System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point))
        using (var headerFont = new System.Drawing.Font(fontFamily, GetSelectedTableBodyFontSize(columnCount, issueTable) + 0.5f, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point))
        using (var format = new System.Drawing.StringFormat(System.Drawing.StringFormat.GenericTypographic))
        {
            graphics.PageUnit = System.Drawing.GraphicsUnit.Point;
            Func<string[], bool, long> measureRow = (values, header) => {
                double height = 0;
                bool total = !header && IsTotalTableRow(values);
                for (int column = 0; column < columnCount; column++)
                {
                    string text = column < values.Length ? values[column] ?? string.Empty : string.Empty;
                    float availableWidth = (float)Math.Max(12, layout.ColumnWidths[column] * widthScale / 12700.0 - 130000.0 / 12700.0 - 2);
                    var font = header ? headerFont : column == 0 || issueTable && column == sightingIdColumn
                        || pendingTable && column == pendingIdColumn || total ? boldFont : bodyFont;
                    var measured = graphics.MeasureString(text.Length == 0 ? " " : text, font, new System.Drawing.SizeF(availableWidth, 100000), format);
                    height = Math.Max(height, measured.Height * 1.08 + 50000.0 / 12700.0 + 1.5);
                }
                return (long)Math.Ceiling(height * 12700 / heightScale);
            };
            layout.HeaderHeight = measureRow(headers.ToArray(), true);
            foreach (string[] row in rows) layout.RowHeights.Add(measureRow(row ?? new string[0], false));
        }
        return layout;
    }

    private static float GetSelectedTableBodyFontSize(int columns, bool issueTable)
    {
        return issueTable ? 8.0f : Math.Max(6.5f, 9.0f - Math.Max(0, columns - 9) * 0.35f);
    }

    private static int GetFittingSummaryTableFontSize(List<string> headers, List<string[]> rows, SelectedTableLayout layout, CmfExecutiveDeckSpec sizing, int baselineSize)
    {
        double widthScale = sizing != null && sizing.TableWidthScale > 0 ? sizing.TableWidthScale : 1;
        double heightScale = sizing != null && sizing.TableHeightScale > 0 ? sizing.TableHeightScale : 1;
        string fontFamily = sizing != null && !string.IsNullOrWhiteSpace(sizing.TableFontFamily)
            ? sizing.TableFontFamily : System.Drawing.FontFamily.GenericSansSerif.Name;
        using (var bitmap = new System.Drawing.Bitmap(1, 1))
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
        using (var format = new System.Drawing.StringFormat(System.Drawing.StringFormat.GenericTypographic))
        {
            graphics.PageUnit = System.Drawing.GraphicsUnit.Point;
            for (int candidate = Math.Min(SummaryTableDefaultBodyFontSize, baselineSize + 150); candidate > baselineSize; candidate -= 25)
            {
                using (var bodyFont = new System.Drawing.Font(fontFamily, candidate / 100.0f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point))
                using (var boldFont = new System.Drawing.Font(fontFamily, candidate / 100.0f, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point))
                using (var headerFont = new System.Drawing.Font(fontFamily, (candidate + 50) / 100.0f, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point))
                {
                    bool fits = true;
                    for (int row = -1; row < rows.Count && fits; row++)
                    {
                        string[] values = row < 0 ? headers.ToArray() : rows[row] ?? new string[0];
                        bool total = row >= 0 && IsTotalTableRow(values);
                        long rowHeight = row < 0 ? layout.HeaderHeight : layout.RowHeights[row];
                        double availableHeight = rowHeight * heightScale / 12700.0 - 50000.0 / 12700.0 - 1;
                        for (int column = 0; column < headers.Count; column++)
                        {
                            string text = column < values.Length ? values[column] ?? string.Empty : string.Empty;
                            if (string.IsNullOrWhiteSpace(text)) continue;
                            float availableWidth = (float)Math.Max(1, layout.ColumnWidths[column] * widthScale / 12700.0 - 130000.0 / 12700.0 - 2);
                            var font = row < 0 ? headerFont : column == 0 || total ? boldFont : bodyFont;
                            var measured = graphics.MeasureString(text, font, new System.Drawing.SizeF(availableWidth, 100000), format);
                            if (measured.Width > availableWidth || measured.Height > availableHeight)
                            {
                                fits = false;
                                break;
                            }
                        }
                    }
                    if (fits) return candidate;
                }
            }
        }
        return baselineSize;
    }

    private static bool IsTotalTableRow(string[] row)
    {
        return row != null && row.Length > 0 && System.Text.RegularExpressions.Regex.IsMatch(row[0] ?? string.Empty, @"^\s*(?:grand\s+)?total(?:\b|\s*\()", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    private static string FormatPortalTableCell(string rawValue)
    {
        switch ((rawValue ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "N/A":
            case "NA":
            case "UNKNOWN":
            case "UNASSIGNED":
                return string.Empty;
            default:
                return rawValue ?? string.Empty;
        }
    }

    private static string FormatComponentSummaryMetric(string rawValue)
    {
        var match = System.Text.RegularExpressions.Regex.Match((rawValue ?? string.Empty).Trim(), @"^([0-9]+)(?:\(([0-9]+)\))?\+([0-9]+)$");
        if (!match.Success) return rawValue;
        long unique;
        long uniqueLos;
        long duplicates;
        if (!long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out unique)
            || !long.TryParse(match.Groups[2].Success ? match.Groups[2].Value : "0", NumberStyles.None, CultureInfo.InvariantCulture, out uniqueLos)
            || !long.TryParse(match.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out duplicates)) return rawValue;
        string left = unique.ToString(CultureInfo.InvariantCulture) + (uniqueLos == 0 ? string.Empty : "(" + uniqueLos.ToString(CultureInfo.InvariantCulture) + ")");
        return duplicates == 0 ? left : left + "+" + duplicates.ToString(CultureInfo.InvariantCulture);
    }

    private static Tuple<int, int, int, string> GetIssueMilestoneSortKey(string rawValue)
    {
        string value = (rawValue ?? string.Empty).Trim();
        string[] phases = { "Alpha", "Beta", "QS", "PV" };
        int phase = 6;
        int release = 0;
        for (int index = 0; index < phases.Length; index++)
        {
            if (value.IndexOf(phases[index], StringComparison.OrdinalIgnoreCase) < 0) continue;
            phase = index;
            break;
        }
        if (phase == 6)
        {
            string[] releases = { "PR", "MR" };
            for (int index = 0; index < releases.Length; index++)
            {
                var match = System.Text.RegularExpressions.Regex.Match(value,
                    releases[index] + @"\s*(?<release>[0-9]+|X)|" + releases[index] + @"(?=$|[^A-Za-z0-9])",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (!match.Success) continue;
                phase = index + 4;
                if (match.Groups["release"].Success && !int.TryParse(match.Groups["release"].Value,
                    NumberStyles.None, CultureInfo.InvariantCulture, out release)) release = int.MaxValue;
                break;
            }
        }
        bool hotfix = phase < 6 && (value.IndexOf("HF", StringComparison.OrdinalIgnoreCase) >= 0
            || value.IndexOf("PVHV", StringComparison.OrdinalIgnoreCase) >= 0
            || System.Text.RegularExpressions.Regex.IsMatch(value, @"hot[\s_-]*fix", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        return Tuple.Create(phase, release, hotfix ? 1 : 0, value);
    }

    private static List<CmfExecutiveDataSection> BuildContentSlidePlan(CmfExecutiveDeckSpec spec)
    {
        var plan = new List<CmfExecutiveDataSection>();
        var keys = NormalizeContentSelection(spec.SelectedContent) ?? new List<string> { "kpis", "highlights", "platform_comparison", "components_and_sightings" };
        foreach (string key in keys)
        {
            var sections = (spec.DataSections ?? new List<CmfExecutiveDataSection>()).Where(section => section.ContentKey == key).ToList();
            if (sections.Count == 0) {
                if (key == "component_summary" || key == "design_summary" || key == "open_cmf_issues" || key == "pending_cmf_review") continue;
                plan.Add(new CmfExecutiveDataSection { ContentKey = key });
                continue;
            }
            foreach (CmfExecutiveDataSection section in sections)
            {
                List<string> headers = section.Headers ?? new List<string>();
                List<string[]> rows = (section.Rows ?? new List<string[]>()).Where(row => row != null && row.Any(value => !string.IsNullOrWhiteSpace(value))).ToList();
                if (headers.Count == 0 || rows.Count == 0) continue;
                if (key == "component_summary" || key == "design_summary" || key == "open_cmf_issues" || key == "pending_cmf_review")
                {
                    int naColumn = headers.FindIndex(header =>
                        key == "open_cmf_issues" && string.Equals(header, "Duplicate ID | Customer Detail | ImageFreezeDate", StringComparison.OrdinalIgnoreCase));
                    rows = rows.Select(row => Enumerable.Range(0, headers.Count).Select(column => {
                        string value = FormatPortalTableCell(column < row.Length ? row[column] : null);
                        return column == naColumn && string.IsNullOrWhiteSpace(value) ? "NA" : value;
                    }).ToArray()).ToList();
                }
                if (key == "component_summary")
                    rows = rows.Select(row => row == null ? null : row.Select((value, column) => column == 0 ? value : FormatComponentSummaryMetric(value)).ToArray()).ToList();
                bool issueTable = section.IssueColors != null;
                int sightingIdColumn = Math.Max(0, headers.FindIndex(header => string.Equals(header, "Sighting ID", StringComparison.OrdinalIgnoreCase)));
                int componentColumn = headers.FindIndex(header => string.Equals(header, "Component", StringComparison.OrdinalIgnoreCase));
                if (componentColumn < 0) componentColumn = headers.Count == 10 ? 7 : 6;
                int mustFixForColumn = headers.FindIndex(header => string.Equals(header, "must_fix_for", StringComparison.OrdinalIgnoreCase));
                if (issueTable)
                    rows = rows.Select(row => new { Row = row, Milestone = GetIssueMilestoneSortKey(
                        mustFixForColumn >= 0 && row != null && row.Length > mustFixForColumn ? row[mustFixForColumn] : string.Empty) })
                        .OrderBy(item => item.Milestone.Item1).ThenBy(item => item.Milestone.Item2)
                        .ThenBy(item => item.Milestone.Item3).ThenBy(item => item.Milestone.Item4, StringComparer.OrdinalIgnoreCase).ThenBy(item => {
                        string color;
                        return item.Row != null && item.Row.Length > sightingIdColumn && section.IssueColors.TryGetValue(item.Row[sightingIdColumn] ?? string.Empty, out color)
                            ? color == "FF0000" ? 0 : color == "FFC000" ? 1 : color == "FFFF00" ? 2 : 3 : 3;
                    }).ThenBy(item => item.Row != null && item.Row.Length > componentColumn ? (item.Row[componentColumn] ?? string.Empty).Trim() : string.Empty, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(item => item.Row != null && item.Row.Length > sightingIdColumn ? item.Row[sightingIdColumn] : string.Empty, StringComparer.OrdinalIgnoreCase)
                        .Select(item => item.Row).ToList();
                int serialColumn = headers.FindIndex(header => string.Equals(header, "Sl. No.", StringComparison.OrdinalIgnoreCase));
                if ((issueTable || key == "pending_cmf_review") && serialColumn >= 0)
                    rows = rows.Select((row, index) => Enumerable.Range(0, headers.Count).Select(column => column == serialColumn
                        ? (index + 1).ToString(CultureInfo.InvariantCulture) : column < row.Length ? row[column] : string.Empty).ToArray()).ToList();
                int rowLimit = section.RowsPerSlide > 0 ? section.RowsPerSlide : 10;
                plan.Add(new CmfExecutiveDataSection {
                    PlatformKey = section.PlatformKey, ContentKey = key, Title = section.Title, Headers = headers, Rows = new List<string[]>(),
                    IssueColors = section.IssueColors, IsSectionTitle = true
                });
                var group = new CmfExecutiveDataSection {
                    PlatformKey = section.PlatformKey, ContentKey = key, Title = section.Title, Headers = headers,
                    Rows = rows.Select(row => Enumerable.Range(0, headers.Count).Select(index => index < row.Length ? row[index] : string.Empty).ToArray()).ToList(),
                    RowsPerSlide = rowLimit, IssueColors = section.IssueColors
                };
                plan.AddRange(BuildBalancedTablePages(group, spec));
            }
        }
        var platforms = (spec.DataSections ?? new List<CmfExecutiveDataSection>()).Select(section => section.PlatformKey ?? string.Empty).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string[] tableOrder = { "component_summary", "design_summary", "open_cmf_issues", "pending_cmf_review" };
        return plan.OrderBy(page => platforms.FindIndex(platform => string.Equals(platform, page.PlatformKey ?? string.Empty, StringComparison.OrdinalIgnoreCase)))
            .ThenBy(page => Array.IndexOf(tableOrder, page.ContentKey)).ToList();
    }

    private static List<CmfExecutiveDataSection> BuildBalancedTablePages(CmfExecutiveDataSection section, CmfExecutiveDeckSpec spec)
    {
        var layout = MeasureSelectedTable(section.Headers, section.Rows, SlideWidth - 1100000L, spec, section);
        section.ColumnWidths = layout.ColumnWidths;
        if (section.Rows.Count == 0) return new List<CmfExecutiveDataSection> { section };
        long capacity = 5150000L - layout.HeaderHeight;
        if (layout.RowHeights.Any(height => height > capacity)) throw new InvalidDataException("A table row is taller than the available slide area. Reduce the table font or increase the template's usable area.");
        int count = section.Rows.Count;
        var prefixHeights = new long[count + 1];
        var pageCounts = Enumerable.Repeat(int.MaxValue, count + 1).ToArray();
        var costs = Enumerable.Repeat(double.PositiveInfinity, count + 1).ToArray();
        var breaks = new int[count + 1];
        pageCounts[0] = 0;
        costs[0] = 0;
        for (int end = 1; end <= count; end++)
        {
            prefixHeights[end] = prefixHeights[end - 1] + layout.RowHeights[end - 1];
            for (int start = end - 1; start >= Math.Max(0, end - section.RowsPerSlide); start--)
            {
                long height = prefixHeights[end] - prefixHeights[start];
                if (height > capacity) break;
                if (pageCounts[start] == int.MaxValue) continue;
                int pages = pageCounts[start] + 1;
                double cost = costs[start] + (double)height * height;
                if (pages < pageCounts[end] || pages == pageCounts[end] && cost < costs[end])
                {
                    pageCounts[end] = pages;
                    costs[end] = cost;
                    breaks[end] = start;
                }
            }
        }
        var result = new List<CmfExecutiveDataSection>();
        for (int end = count; end > 0; end = breaks[end])
            result.Insert(0, new CmfExecutiveDataSection {
                PlatformKey = section.PlatformKey, ContentKey = section.ContentKey, Title = section.Title, Headers = section.Headers,
                Rows = section.Rows.Skip(breaks[end]).Take(end - breaks[end]).ToList(), RowsPerSlide = section.RowsPerSlide,
                IssueColors = section.IssueColors, ColumnWidths = section.ColumnWidths, IsSinglePageTable = pageCounts[count] == 1
            });
        return result;
    }

    private static void BuildContentSection(P.ShapeTree tree, CmfExecutiveDeckSpec spec, string contentKey, CmfExecutiveDataSection page = null)
    {
        switch (contentKey) {
            case "kpis": BuildSlide1CoverAndKpis(tree, spec); return;
            case "highlights": BuildSlide2ExecutiveHighlights(tree, spec); return;
            case "platform_comparison": BuildSlide3ChartAndComparisonTable(tree, spec); return;
            case "components_and_sightings": BuildSlide4ComponentsAndTopIssues(tree, spec); return;
            case "component_breakdown":
                uint componentId = NextShapeId(tree);
                AddStandardSlideHeader(tree, ref componentId, spec.Content["section.component_breakdown"], spec.ScopeSummary);
                DrawHorizontalComponentBars(tree, ref componentId, 750000L, 1600000L, SlideWidth - 1500000L, 4000000L, spec.ComponentChartItems ?? new List<CmfExecutiveChartSeriesItem>(), spec.Content);
                return;
            case "top_sightings":
                uint sightingId = NextShapeId(tree);
                AddStandardSlideHeader(tree, ref sightingId, spec.Content["section.top_sightings"], spec.ScopeSummary);
                AddStyledTable(tree, ref sightingId, "SelectedTopSightings", 550000L, 1400000L, SlideWidth - 1100000L, 4800000L,
                    spec.TopIssuesTableHeaders ?? spec.Content.Lines("headers.sightings"), spec.TopIssuesTableRows ?? new List<string[]>(), 6, spec.Content);
                return;
        }
        CmfExecutiveDataSection section = page ?? (spec.DataSections == null ? null : spec.DataSections.FirstOrDefault(item => item.ContentKey == contentKey));
        if (section == null || section.Headers == null) throw new InvalidDataException("The selected PowerPoint section is unavailable: " + contentKey);
        uint id = NextShapeId(tree);
        foreach (P.Shape title in tree.Descendants<P.Shape>().Where(shape => shape.NonVisualShapeProperties.NonVisualDrawingProperties.Name == "CmfPulseTitle").ToList()) title.Remove();
        if (section.IsSectionTitle)
        {
            AddTextBox(tree, ref id, "SelectedSectionTitle", 1100000L, 2700000L, SlideWidth - 2200000L, 1200000L, section.Title, 3400, true, "184A86");
            if (section.IssueColors != null)
            {
                string[] legendKeys = { "legend.issues.no_los", "legend.issues.los", "legend.issues.implemented" };
                string[] legendColors = { "FF0000", "FFC000", "FFFF00" };
                long left = SlideWidth - 3800000L;
                for (int legendIndex = 0; legendIndex < legendKeys.Length; legendIndex++)
                {
                    long top = 5250000L + legendIndex * 320000L;
                    AddRectangle(tree, ref id, "IssueLegendColor_" + legendIndex, left, top + 75000L, 150000L, 150000L, legendColors[legendIndex], null);
                    AddTextBox(tree, ref id, "IssueLegendLabel_" + legendIndex, left + 230000L, top, 3000000L, 300000L, spec.Content[legendKeys[legendIndex]], 1200, false, "1E293B", A.TextAlignmentTypeValues.Left, true);
                }
            }
            return;
        }
        if (section.Rows == null || section.Rows.Count == 0)
            AddTextBox(tree, ref id, "SelectedSectionEmpty", 750000L, 2700000L, SlideWidth - 1500000L, 1000000L, spec.Content["empty.data"], 1800, false, "475569");
        else
            AddStyledTable(tree, ref id, "SelectedContentTable", 550000L, 1220000L, SlideWidth - 1100000L, 5150000L, section.Headers, section.Rows, section.Rows.Count, spec.Content, true, spec, section);
    }

    private static void BuildSlide1CoverAndKpis(P.ShapeTree tree, CmfExecutiveDeckSpec spec)
    {
        uint id = NextShapeId(tree);
        AddStandardSlideHeader(tree, ref id, spec.Content["section.kpis"], spec.ScopeSummary);
        AddTextBox(tree, ref id, "KpiSectionHeading", 550000L, 1220000L, 11000000L, 360000L, spec.Content["heading.kpis"], 1300, true, "184A86");

        List<CmfExecutiveKpiItem> kpis = spec.Kpis ?? new List<CmfExecutiveKpiItem>();
        if (kpis.Count == 0)
        {
            AddTextBox(tree, ref id, "EmptyKpis", 550000L, 1700000L, SlideWidth - 1100000L, 1000000L, spec.Content["empty.data"], 1800, false, "475569");
            return;
        }

        int count = Math.Min(5, kpis.Count);
        long gap = 220000L;
        long totalWidth = SlideWidth - 1100000L;
        long cardWidth = (totalWidth - (gap * (count - 1))) / count;
        long cardY = 1700000L;
        long cardH = 1950000L;

        for (int i = 0; i < count; i++)
        {
            CmfExecutiveKpiItem item = kpis[i];
            long cardX = 550000L + i * (cardWidth + gap);
            string accent = string.IsNullOrWhiteSpace(item.AccentHex) ? "0F5EA8" : item.AccentHex;

            AddRectangle(tree, ref id, "KpiCard_" + i, cardX, cardY, cardWidth, cardH, "FFFFFF", "CBD5E1");
            AddRectangle(tree, ref id, "KpiTopBar_" + i, cardX, cardY, cardWidth, 75000L, accent, null);
            AddTextBox(tree, ref id, "KpiLabel_" + i, cardX + 140000L, cardY + 180000L, cardWidth - 280000L, 340000L, (item.Label ?? string.Empty).ToUpperInvariant(), 1050, true, "475569");
            AddTextBox(tree, ref id, "KpiVal_" + i, cardX + 140000L, cardY + 560000L, cardWidth - 280000L, 760000L, item.Value ?? string.Empty, 3200, true, accent);
            AddTextBox(tree, ref id, "KpiSub_" + i, cardX + 140000L, cardY + 1400000L, cardWidth - 280000L, 420000L, item.Subtext ?? string.Empty, 1050, false, "64748B");
        }

        if (spec.SelectedContent != null && !spec.SelectedContent.Contains("highlights")) return;

        // Bottom Executive Takeaway Banner
        AddRectangle(tree, ref id, "TakeawayBox", 550000L, 3950000L, SlideWidth - 1100000L, 2200000L, "FFFFFF", "93C5FD");
        AddRectangle(tree, ref id, "TakeawayLeftStripe", 550000L, 3950000L, 95000L, 2200000L, "0F5EA8", null);
        AddTextBox(tree, ref id, "TakeawayHeader", 760000L, 4100000L, 10600000L, 320000L, spec.Content["heading.takeaway"], 1200, true, "0F5EA8");
        string takeaway = spec.ExecutiveTakeaway ?? string.Empty;
        AddTextBox(tree, ref id, "TakeawayBody", 760000L, 4500000L, 10600000L, 1450000L, takeaway, 1350, false, "1E293B");
    }

    private static void BuildSlide2ExecutiveHighlights(P.ShapeTree tree, CmfExecutiveDeckSpec spec)
    {
        uint id = NextShapeId(tree);
        AddStandardSlideHeader(tree, ref id, spec.Content["section.highlights"], spec.ScopeSummary);

        // Left Card: Executive Bullet Points
        long leftX = 550000L;
        long topY = 1220000L;
        long leftW = 6500000L;
        long cardH = 5150000L;

        AddRectangle(tree, ref id, "LeftNarrativeCard", leftX, topY, leftW, cardH, "FFFFFF", "CBD5E1");
        AddRectangle(tree, ref id, "LeftCardHeaderBar", leftX, topY, leftW, 440000L, "0F355C", null);
        AddTextBox(tree, ref id, "LeftCardHeaderTitle", leftX + 180000L, topY + 70000L, leftW - 360000L, 300000L, spec.Content["heading.findings"], 1250, true, "FFFFFF");

        List<string> bullets = spec.ExecutiveBullets ?? new List<string>();
        long bulletY = topY + 600000L;
        long bulletStep = bullets.Count > 4 ? 850000L : 1020000L;
        for (int i = 0; i < bullets.Count && i < 5; i++)
        {
            string bText = CleanMarkdownMarkers(bullets[i]);
            AddRectangle(tree, ref id, "BulletDot_" + i, leftX + 200000L, bulletY + 80000L, 120000L, 120000L, "00A6B2", null);
            AddTextBox(tree, ref id, "BulletText_" + i, leftX + 400000L, bulletY, leftW - 580000L, bulletStep - 60000L, bText, 1250, false, "1E293B");
            bulletY += bulletStep;
        }

        // Right Column: 3 Highlight Callout Cards
        long rightX = 7300000L;
        long rightW = SlideWidth - rightX - 550000L;
        List<string> callouts = spec.HighlightBoxes ?? new List<string>();
        string[] calloutColors = new[] { "0F5EA8", "D97706", "059669" };
        string[] calloutBgs = new[] { "F0F9FF", "FFFBEB", "ECFDF5" };

        long boxH = 1580000L;
        long boxGap = 200000L;
        for (int i = 0; i < 3; i++)
        {
            long boxY = topY + i * (boxH + boxGap);
            string body = i < callouts.Count ? CleanMarkdownMarkers(callouts[i]) : string.Empty;
            AddRectangle(tree, ref id, "CalloutCard_" + i, rightX, boxY, rightW, boxH, calloutBgs[i], calloutColors[i]);
            AddRectangle(tree, ref id, "CalloutStripe_" + i, rightX, boxY, 85000L, boxH, calloutColors[i], null);
            AddTextBox(tree, ref id, "CalloutTitle_" + i, rightX + 180000L, boxY + 120000L, rightW - 300000L, 280000L, spec.Content["callout." + i + ".title"], 1100, true, calloutColors[i]);
            AddTextBox(tree, ref id, "CalloutBody_" + i, rightX + 180000L, boxY + 420000L, rightW - 300000L, boxH - 500000L, body, 1200, false, "1E293B");
        }
    }

    private static void BuildSlide3ChartAndComparisonTable(P.ShapeTree tree, CmfExecutiveDeckSpec spec)
    {
        uint id = NextShapeId(tree);
        string header = string.IsNullOrWhiteSpace(spec.ChartTitle) ? spec.Content["section.platform_comparison"] : spec.ChartTitle;
        AddStandardSlideHeader(tree, ref id, header, spec.ScopeSummary);

        // Left side: Native Vector Grouped Bar Chart Card
        long chartX = 550000L;
        long chartY = 1220000L;
        long chartW = 5650000L;
        long chartH = 5150000L;
        AddRectangle(tree, ref id, "ChartCard", chartX, chartY, chartW, chartH, "FFFFFF", "CBD5E1");
        AddTextBox(tree, ref id, "ChartBoxTitle", chartX + 160000L, chartY + 110000L, chartW - 320000L, 300000L, spec.Content["heading.chart"], 1150, true, "0F355C");

        DrawVectorBarChart(
            tree,
            ref id,
            chartX + 220000L,
            chartY + 520000L,
            chartW - 440000L,
            chartH - 740000L,
            spec.ChartItems ?? new List<CmfExecutiveChartSeriesItem>(),
            spec.PrimarySeriesName ?? spec.Content["series.pending"],
            spec.SecondarySeriesName ?? spec.Content["series.approved"],
            spec.TertiarySeriesName ?? spec.Content["series.other"], spec.Content);

        // Right side: Styled Comparison Matrix Table
        long tableX = 6420000L;
        long tableY = 1220000L;
        long tableW = SlideWidth - tableX - 550000L;
        long tableH = 5150000L;

        AddRectangle(tree, ref id, "TableCard", tableX, tableY, tableW, tableH, "FFFFFF", "CBD5E1");
        AddTextBox(tree, ref id, "TableBoxTitle", tableX + 160000L, tableY + 110000L, tableW - 320000L, 300000L, spec.Content["heading.matrix"], 1150, true, "0F355C");

        List<string> headers = spec.ComparisonTableHeaders ?? spec.Content.Lines("headers.platform");
        List<string[]> rows = spec.ComparisonTableRows ?? new List<string[]>();
        AddStyledTable(tree, ref id, "ComparisonMatrixTable", tableX + 140000L, tableY + 480000L, tableW - 280000L, tableH - 640000L, headers, rows, 10, spec.Content);
    }

    private static void BuildSlide4ComponentsAndTopIssues(P.ShapeTree tree, CmfExecutiveDeckSpec spec)
    {
        uint id = NextShapeId(tree);
        string header = string.IsNullOrWhiteSpace(spec.Slide4Title) ? spec.Content["section.components_and_sightings"] : spec.Slide4Title;
        AddStandardSlideHeader(tree, ref id, header, spec.ScopeSummary);

        // Top section: Horizontal / Grouped Component Bars
        long topX = 550000L;
        long topY = 1220000L;
        long fullW = SlideWidth - 1100000L;
        long compH = 1600000L;

        AddRectangle(tree, ref id, "CompCard", topX, topY, fullW, compH, "FFFFFF", "CBD5E1");
        AddTextBox(tree, ref id, "CompTitle", topX + 160000L, topY + 90000L, fullW - 320000L, 280000L, spec.Content["heading.component_distribution"], 1100, true, "0F355C");

        List<CmfExecutiveChartSeriesItem> compItems = spec.ComponentChartItems ?? new List<CmfExecutiveChartSeriesItem>();
        DrawHorizontalComponentBars(tree, ref id, topX + 200000L, topY + 420000L, fullW - 400000L, compH - 520000L, compItems, spec.Content);

        // Bottom section: Top Actionable Sightings Table
        long botY = 3000000L;
        long botH = 3370000L;
        AddRectangle(tree, ref id, "IssuesCard", topX, botY, fullW, botH, "FFFFFF", "CBD5E1");
        AddTextBox(tree, ref id, "IssuesTitle", topX + 160000L, botY + 90000L, fullW - 320000L, 280000L, spec.Content["heading.sightings"], 1100, true, "0F355C");

        List<string> headers = spec.TopIssuesTableHeaders ?? spec.Content.Lines("headers.sightings");
        List<string[]> rows = spec.TopIssuesTableRows ?? new List<string[]>();
        AddStyledTable(tree, ref id, "TopSightingsTable", topX + 140000L, botY + 400000L, fullW - 280000L, botH - 520000L, headers, rows, 6, spec.Content);
    }

    private static void DrawVectorBarChart(
        P.ShapeTree tree,
        ref uint id,
        long x,
        long y,
        long w,
        long h,
        List<CmfExecutiveChartSeriesItem> items,
        string s1Name,
        string s2Name,
        string s3Name,
        CmfPptxContent content)
    {
        // Legend row
        AddRectangle(tree, ref id, "Leg1", x, y, 160000L, 140000L, "F59E0B", null);
        AddTextBox(tree, ref id, "Leg1Txt", x + 190000L, y - 30000L, 1500000L, 220000L, s1Name, 950, true, "334155");
        AddRectangle(tree, ref id, "Leg2", x + 1750000L, y, 160000L, 140000L, "10B981", null);
        AddTextBox(tree, ref id, "Leg2Txt", x + 1940000L, y - 30000L, 1500000L, 220000L, s2Name, 950, true, "334155");
        AddRectangle(tree, ref id, "Leg3", x + 3500000L, y, 160000L, 140000L, "6366F1", null);
        AddTextBox(tree, ref id, "Leg3Txt", x + 3690000L, y - 30000L, 1500000L, 220000L, s3Name, 950, true, "334155");

        long plotY = y + 340000L;
        long plotH = h - 820000L;
        long baselineY = plotY + plotH;

        // Baseline axis
        AddRectangle(tree, ref id, "AxisLine", x, baselineY, w, 18000L, "94A3B8", null);

        int count = Math.Min(6, items.Count);
        if (count == 0)
        {
            AddTextBox(tree, ref id, "NoChartData", x + 300000L, plotY + 600000L, w - 600000L, 400000L, content["empty.chart"], 1100, false, "64748B");
            return;
        }

        int maxVal = 1;
        for (int i = 0; i < count; i++)
        {
            if (items[i].PrimaryValue > maxVal) maxVal = items[i].PrimaryValue;
            if (items[i].SecondaryValue > maxVal) maxVal = items[i].SecondaryValue;
            if (items[i].TertiaryValue > maxVal) maxVal = items[i].TertiaryValue;
        }

        long groupW = w / count;
        long barW = Math.Min(260000L, (groupW - 240000L) / 3);
        string[] colors = new[] { "F59E0B", "10B981", "6366F1" };

        for (int i = 0; i < count; i++)
        {
            CmfExecutiveChartSeriesItem item = items[i];
            int[] vals = new[] { item.PrimaryValue, item.SecondaryValue, item.TertiaryValue };
            long groupStartX = x + (i * groupW) + ((groupW - (barW * 3 + 60000L)) / 2);

            for (int b = 0; b < 3; b++)
            {
                long barH = vals[b] <= 0 ? 25000L : Math.Max(60000L, (long)((double)vals[b] / maxVal * (plotH - 260000L)));
                long bx = groupStartX + b * (barW + 30000L);
                long by = baselineY - barH;
                AddRectangle(tree, ref id, "Bar_" + i + "_" + b, bx, by, barW, barH, colors[b], null);
                AddTextBox(tree, ref id, "BarVal_" + i + "_" + b, bx - 40000L, by - 230000L, barW + 80000L, 210000L, vals[b].ToString(), 850, true, "1E293B", A.TextAlignmentTypeValues.Center);
            }

            AddTextBox(tree, ref id, "CatLbl_" + i, x + (i * groupW), baselineY + 40000L, groupW, 360000L, item.Category ?? string.Empty, 950, true, "0F355C", A.TextAlignmentTypeValues.Center);
        }
    }

    private static void DrawHorizontalComponentBars(P.ShapeTree tree, ref uint id, long x, long y, long w, long h, List<CmfExecutiveChartSeriesItem> items, CmfPptxContent content)
    {
        int count = Math.Min(5, items != null ? items.Count : 0);
        if (count == 0)
        {
            AddTextBox(tree, ref id, "NoCompBars", x, y + 300000L, w, 300000L, content["empty.components"], 1100, false, "64748B");
            return;
        }

        int maxTotal = 1;
        for (int i = 0; i < count; i++)
        {
            int sum = Math.Max(0, items[i].PrimaryValue) + Math.Max(0, items[i].SecondaryValue) + Math.Max(0, items[i].TertiaryValue);
            if (sum > maxTotal) maxTotal = sum;
        }

        long rowStep = h / count;
        long labelW = 2100000L;
        long metricW = 3100000L;
        long maxBarW = w - labelW - metricW - 100000L;

        for (int i = 0; i < count; i++)
        {
            CmfExecutiveChartSeriesItem item = items[i];
            long ry = y + i * rowStep;
            int total = Math.Max(0, item.PrimaryValue) + Math.Max(0, item.SecondaryValue) + Math.Max(0, item.TertiaryValue);
            long barW = total <= 0 ? 60000L : Math.Max(140000L, (long)((double)total / maxTotal * maxBarW));

            AddTextBox(tree, ref id, "CompRowLbl_" + i, x, ry, labelW - 80000L, rowStep - 20000L, item.Category ?? string.Empty, 1000, true, "1E293B");
            AddRectangle(tree, ref id, "CompRowBar_" + i, x + labelW, ry + 55000L, barW, Math.Min(185000L, rowStep - 90000L), "0F5EA8", null);
            string metricDetail = content.Format("component.metrics", total, item.SecondaryValue, item.PrimaryValue, item.TertiaryValue);
            AddTextBox(tree, ref id, "CompRowVal_" + i, x + labelW + maxBarW + 100000L, ry, metricW, rowStep - 20000L, metricDetail, 950, false, "334155");
        }
    }

    private static void AddStandardSlideHeader(P.ShapeTree tree, ref uint id, string title, string scope)
    {
        SetTemplateText(tree, "CmfPulseTitle", title ?? string.Empty);
    }

    private static void AddStyledTable(
        P.ShapeTree tree,
        ref uint id,
        string name,
        long x,
        long y,
        long w,
        long h,
        List<string> headers,
        List<string[]> rows,
        int maxRows,
        CmfPptxContent content,
        bool preserveCellText = false,
        CmfExecutiveDeckSpec sizing = null,
        CmfExecutiveDataSection section = null)
    {
        int colCount = Math.Max(1, headers.Count);
        bool issueTable = section != null && section.IssueColors != null && (colCount == 9 || colCount == 10 || colCount == 12 || colCount == 13);
        int sightingIdColumn = Math.Max(0, headers.FindIndex(header => string.Equals(header, "Sighting ID", StringComparison.OrdinalIgnoreCase)));
        bool pendingTable = section != null && section.ContentKey == "pending_cmf_review";
        int pendingIdColumn = Math.Max(0, headers.FindIndex(header => string.Equals(header, "ID", StringComparison.OrdinalIgnoreCase)));
        bool summaryTable = section != null && (section.ContentKey == "component_summary" || section.ContentKey == "design_summary");
        int bodyFontSize = (int)Math.Round(GetSelectedTableBodyFontSize(colCount, issueTable) * 100);
        P.Slide owner = tree.Ancestors<P.Slide>().FirstOrDefault();
        SlidePart slidePart = owner == null ? null : owner.SlidePart;
        A.Table table = new A.Table(
            new A.TableProperties { FirstRow = true, BandRow = true });

        A.TableGrid grid = new A.TableGrid();
        long standardWidth = name == "TopSightingsTable" && colCount >= 5 ? (w * 66 / 100) / (colCount - 1) : w / colCount;
        int count = Math.Min(maxRows, rows != null ? rows.Count : 0);
        SelectedTableLayout layout = preserveCellText ? MeasureSelectedTable(headers, (rows ?? new List<string[]>()).Take(count).ToList(), w, sizing, section) : null;
        if (preserveCellText && count > 0 && (section == null || !section.IsSinglePageTable))
        {
            long naturalBodyHeight = layout.RowHeights.Sum();
            long allocatedHeight = layout.HeaderHeight;
            long naturalAllocated = 0;
            for (int row = 0; row < count; row++)
            {
                naturalAllocated += layout.RowHeights[row];
                long boundary = row == count - 1 ? h
                    : layout.HeaderHeight + (long)((h - layout.HeaderHeight) * (double)naturalAllocated / naturalBodyHeight);
                layout.RowHeights[row] = boundary - allocatedHeight;
                allocatedHeight = boundary;
            }
        }
        if (summaryTable && preserveCellText && count > 0)
            bodyFontSize = sizing != null && sizing.SummaryTableBodyFontSize > 0 ? sizing.SummaryTableBodyFontSize
                : GetFittingSummaryTableFontSize(headers, rows.Take(count).ToList(), layout, sizing, bodyFontSize);
        long allocatedWidth = 0;
        for (int c = 0; c < colCount; c++)
        {
            long colW = c == colCount - 1 ? w - allocatedWidth
                : preserveCellText ? layout.ColumnWidths[c] : standardWidth;
            grid.AppendChild(new A.GridColumn { Width = colW });
            allocatedWidth += colW;
        }
        table.AppendChild(grid);

        // Header Row
        A.TableRow headerRow = new A.TableRow { Height = preserveCellText ? layout.HeaderHeight : 340000L };
        for (int c = 0; c < colCount; c++)
        {
            headerRow.AppendChild(CreateStyledCell(c < headers.Count ? headers[c] : string.Empty, "3659AE", "FFFFFF", true, bodyFontSize + 50, preserveCellText, null, null, A.TextAlignmentTypeValues.Center));
        }
        table.AppendChild(headerRow);

        long rowHeight = Math.Min(330000L, (h - headerRow.Height.Value) / Math.Max(1, count));
        if (count == 0)
        {
            A.TableRow emptyRow = new A.TableRow { Height = rowHeight };
            for (int c = 0; c < colCount; c++)
            {
                emptyRow.AppendChild(CreateStyledCell(c == 0 ? content["empty.table"] : string.Empty, "FFFFFF", "64748B", false, 900));
            }
            table.AppendChild(emptyRow);
        }
        else
        {
            for (int r = 0; r < count; r++)
            {
                string[] vals = rows[r] ?? new string[0];
                bool total = IsTotalTableRow(vals);
                string bg = total ? "E7A737" : (r % 2 == 0) ? "E6F1FA" : "CDE0F5";
                A.TableRow tr = new A.TableRow { Height = preserveCellText ? layout.RowHeights[r] : rowHeight };
                for (int c = 0; c < colCount; c++)
                {
                    string cellText = c < vals.Length ? (vals[c] ?? string.Empty) : string.Empty;
                    if (!preserveCellText && cellText.Length > 72) cellText = cellText.Substring(0, 69) + "...";
                    string fill = bg;
                    if (issueTable && c == sightingIdColumn) section.IssueColors.TryGetValue(cellText, out fill);
                    bool issueId = issueTable && (c == sightingIdColumn || c == sightingIdColumn + 1)
                        || pendingTable && c == pendingIdColumn;
                    string hyperlink = issueId && System.Text.RegularExpressions.Regex.IsMatch(cellText, @"^\d+$")
                        ? "https://hsdes.intel.com/appstore/article/#/" + cellText : null;
                    tr.AppendChild(CreateStyledCell(cellText, string.IsNullOrEmpty(fill) ? bg : fill,
                        fill == "FF0000" ? "FFFFFF" : total ? "000000" : "262626", c == 0 || issueTable && c == sightingIdColumn || pendingTable && c == pendingIdColumn || total, bodyFontSize, preserveCellText, slidePart, hyperlink,
                        summaryTable && c > 0 ? A.TextAlignmentTypeValues.Center : A.TextAlignmentTypeValues.Left, summaryTable,
                        issueTable && (colCount == 10 && c == 5 || colCount == 12 && c == 6 || colCount == 13 && c == 7)));
                }
                table.AppendChild(tr);
            }
        }

        long tableHeight = preserveCellText ? headerRow.Height.Value + layout.RowHeights.Sum() : h;
        if (summaryTable) y += Math.Max(0L, h - tableHeight) / 2;
        P.GraphicFrame frame = new P.GraphicFrame(
            new P.NonVisualGraphicFrameProperties(
                new P.NonVisualDrawingProperties { Id = id++, Name = name },
                new P.NonVisualGraphicFrameDrawingProperties(),
                new P.ApplicationNonVisualDrawingProperties()),
            new P.Transform(
                new A.Offset { X = x, Y = y },
                new A.Extents { Cx = w, Cy = tableHeight }),
            new A.Graphic(
                new A.GraphicData(table) { Uri = "http://schemas.openxmlformats.org/drawingml/2006/table" }));

        tree.AppendChild(frame);
    }

    private static A.TableCell CreateStyledCell(string text, string fillHex, string fontHex, bool bold, int fontSizeHundredths, bool compact = false, SlidePart slidePart = null, string hyperlink = null, A.TextAlignmentTypeValues alignment = A.TextAlignmentTypeValues.Left, bool centerVertically = false, bool linkIssueIds = false)
    {
        A.RunProperties runProps = new A.RunProperties { Language = "en-US", FontSize = fontSizeHundredths, Bold = bold };
        runProps.Append(new A.SolidFill(new A.RgbColorModelHex { Val = fontHex }));
        runProps.Append(new A.LatinFont { Typeface = "+mn-lt" });

        A.Paragraph para = new A.Paragraph(
            new A.ParagraphProperties { Alignment = alignment });
        AppendLinkedTableText(para, runProps, text ?? string.Empty, slidePart, hyperlink, linkIssueIds);

        A.TableCellProperties cellProps = new A.TableCellProperties(
            new A.SolidFill(new A.RgbColorModelHex { Val = fillHex }))
        {
            Anchor = compact && alignment != A.TextAlignmentTypeValues.Center && !centerVertically ? A.TextAnchoringTypeValues.Top : A.TextAnchoringTypeValues.Center,
            LeftMargin = 65000,
            RightMargin = 65000,
            TopMargin = compact ? 25000 : 35000,
            BottomMargin = compact ? 25000 : 35000
        };

        return new A.TableCell(
            new A.TextBody(new A.BodyProperties(), new A.ListStyle(), para),
            cellProps);
    }

    private static void AppendLinkedTableText(A.Paragraph paragraph, A.RunProperties properties, string text, SlidePart slidePart, string hyperlink, bool linkIssueIds = false)
    {
        Action<string, string> append = (value, address) => {
            var runProperties = (A.RunProperties)properties.CloneNode(true);
            Uri uri;
            if (slidePart != null && Uri.TryCreate(address, UriKind.Absolute, out uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)) {
                runProperties.Append(new A.HyperlinkOnClick { Id = slidePart.AddHyperlinkRelationship(uri, true).Id });
                runProperties.Underline = A.TextUnderlineValues.Single;
            }
            paragraph.Append(new A.Run(runProperties, new A.Text(value)));
        };
        if (hyperlink != null) { append(text, hyperlink); return; }
        int offset = 0;
        string pattern = (linkIssueIds ? @"(?<!\w)\d{10,}(?=\s*\|)|" : string.Empty) + @"https?://[^\s<>""']+";
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(text, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase)) {
            if (match.Index > offset) append(text.Substring(offset, match.Index - offset), null);
            string address = match.Value.TrimEnd('.', ',', ';', ':', '!');
            while (address.EndsWith(")", StringComparison.Ordinal) && address.Count(character => character == ')') > address.Count(character => character == '('))
                address = address.Substring(0, address.Length - 1);
            append(address, linkIssueIds && address.All(char.IsDigit) ? "https://hsdes.intel.com/appstore/article/#/" + address : address);
            offset = match.Index + address.Length;
        }
        if (offset < text.Length || text.Length == 0) append(text.Substring(offset), null);
    }

    private static void AddRectangle(
        P.ShapeTree tree,
        ref uint id,
        string name,
        long x,
        long y,
        long w,
        long h,
        string fillHex,
        string borderHex,
        string text = null,
        int fontSize = 1200,
        bool bold = false,
        string fontHex = "1E293B",
        A.TextAlignmentTypeValues align = A.TextAlignmentTypeValues.Left)
    {
        P.ShapeProperties spPr = new P.ShapeProperties(
            new A.Transform2D(
                new A.Offset { X = x, Y = y },
                new A.Extents { Cx = w, Cy = h }),
            new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle });

        if (!string.IsNullOrWhiteSpace(fillHex))
        {
            spPr.Append(new A.SolidFill(new A.RgbColorModelHex { Val = fillHex }));
        }
        else
        {
            spPr.Append(new A.NoFill());
        }

        if (!string.IsNullOrWhiteSpace(borderHex))
        {
            spPr.Append(new A.Outline(new A.SolidFill(new A.RgbColorModelHex { Val = borderHex })) { Width = 12700 });
        }
        else
        {
            spPr.Append(new A.Outline(new A.NoFill()));
        }

        A.Paragraph para = new A.Paragraph(new A.ParagraphProperties { Alignment = align });
        if (!string.IsNullOrEmpty(text))
        {
            A.RunProperties rp = new A.RunProperties { Language = "en-US", FontSize = fontSize, Bold = bold };
            rp.Append(new A.SolidFill(new A.RgbColorModelHex { Val = fontHex }));
            rp.Append(new A.LatinFont { Typeface = "+mn-lt" });
            para.Append(new A.Run(rp, new A.Text(text)));
        }

        P.Shape shape = new P.Shape(
            new P.NonVisualShapeProperties(
                new P.NonVisualDrawingProperties { Id = id++, Name = name },
                new P.NonVisualShapeDrawingProperties(),
                new P.ApplicationNonVisualDrawingProperties()),
            spPr,
            new P.TextBody(
                new A.BodyProperties { Wrap = A.TextWrappingValues.Square, Anchor = A.TextAnchoringTypeValues.Center },
                new A.ListStyle(),
                para));

        tree.AppendChild(shape);
    }

    private static void AddTextBox(
        P.ShapeTree tree,
        ref uint id,
        string name,
        long x,
        long y,
        long w,
        long h,
        string text,
        int fontSize,
        bool bold,
        string fontHex,
        A.TextAlignmentTypeValues align = A.TextAlignmentTypeValues.Left,
        bool centerVertically = false)
    {
        P.ShapeProperties spPr = new P.ShapeProperties(
            new A.Transform2D(
                new A.Offset { X = x, Y = y },
                new A.Extents { Cx = w, Cy = h }),
            new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle },
            new A.NoFill(),
            new A.Outline(new A.NoFill()));

        A.RunProperties rp = new A.RunProperties { Language = "en-US", FontSize = fontSize, Bold = bold };
        rp.Append(new A.SolidFill(new A.RgbColorModelHex { Val = fontHex }));
        rp.Append(new A.LatinFont { Typeface = "+mn-lt" });

        A.Paragraph para = new A.Paragraph(
            new A.ParagraphProperties { Alignment = align },
            new A.Run(rp, new A.Text(text ?? string.Empty)));

        A.BodyProperties bodyProperties = new A.BodyProperties { Wrap = A.TextWrappingValues.Square, LeftInset = 45000, RightInset = 45000, TopInset = 25000, BottomInset = 25000 };
        if (centerVertically) bodyProperties.Anchor = A.TextAnchoringTypeValues.Center;

        P.Shape shape = new P.Shape(
            new P.NonVisualShapeProperties(
                new P.NonVisualDrawingProperties { Id = id++, Name = name },
                new P.NonVisualShapeDrawingProperties { TextBox = true },
                new P.ApplicationNonVisualDrawingProperties()),
            spPr,
            new P.TextBody(
                bodyProperties,
                new A.ListStyle(),
                para));

        tree.AppendChild(shape);
    }

    private static string CleanMarkdownMarkers(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string text = value.Replace("**", string.Empty).Replace("__", string.Empty).Trim();
        text = System.Text.RegularExpressions.Regex.Replace(text, @"^\s*[-*•]\s+", string.Empty);
        return text.Trim();
    }

}
