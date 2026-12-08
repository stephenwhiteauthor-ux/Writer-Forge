using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Documents;

namespace WriterForge.Editor.Documents
{
    /// <summary>Per-paragraph style annotation: which paragraphs carry a named style key.</summary>
    public sealed class ParaStyleRecord
    {
        /// <summary>Index into the flattened paragraph order (BlockTree.AllParagraphs).</summary>
        public int Index { get; set; }
        public string StyleKey { get; set; } = "";
        /// <summary>Footnote/endnote id when the paragraph is a note (0 otherwise).</summary>
        public int FootnoteId { get; set; }
        /// <summary>TOC inclusion level for non-heading paragraphs (0 = excluded).</summary>
        public int TocLevel { get; set; }
        /// <summary>Stable object id (cross-reference targets like captions).</summary>
        public string? ObjectId { get; set; }
    }

    /// <summary>Footnote marker location: paragraph ordinal + char offset + id.</summary>
    public sealed class FootnoteMarkerRecord
    {
        public int ParagraphIndex { get; set; }
        public int Offset { get; set; }
        public int Id { get; set; }
    }

    /// <summary>
    /// Live reference field location: paragraph ordinal + char offset (Run
    /// fields like citations) — paragraph-level fields (bibliography entries)
    /// use Offset = -1. Kind: "cite" | "bibentry"; Arg = source tag.
    /// </summary>
    public sealed class FieldRecord
    {
        public int ParagraphIndex { get; set; }
        public int Offset { get; set; }
        public string Kind { get; set; } = "";
        public string Arg { get; set; } = "";
    }

    /// <summary>
    /// Per-paragraph format state that RTF cannot carry: the Paragraph
    /// dialog's line/page-break flags, line-spacing rule, tab stops, and
    /// Auto (NaN) before/after spacing. Only emitted for paragraphs that
    /// need it — keyed by BlockTree.AllParagraphs ordinal like
    /// <see cref="ParaStyleRecord"/>.
    /// </summary>
    public sealed class ParaFormatRecord
    {
        public int Index { get; set; }
        public bool WidowOrphan { get; set; } = true;
        public bool KeepWithNext { get; set; }
        public bool KeepLinesTogether { get; set; }
        public bool PageBreakBefore { get; set; }
        public bool SuppressLineNumbers { get; set; }
        public bool NoHyphenate { get; set; }
        public bool MirrorIndents { get; set; }
        public bool ContextualSpacing { get; set; }
        /// <summary>0 = multiple, 1 = at least, 2 = exactly.</summary>
        public int LineHeightRule { get; set; }
        /// <summary>Absolute line height in DIPs (only meaningful when LineHeightRule != 0).</summary>
        public double? LineHeight { get; set; }
        /// <summary>Space before in DIPs; null = Auto (resolved from style).</summary>
        public double? SpaceBefore { get; set; }
        /// <summary>Space after in DIPs; null = Auto (resolved from style).</summary>
        public double? SpaceAfter { get; set; }
        public List<TabStop>? TabStops { get; set; }
    }

    /// <summary>
    /// One embedded image's restore record. RTF cannot carry UI containers, so
    /// images are re-created on load from these records: PNG bytes are embedded
    /// (base64) making .wforge self-contained, plus enough layout/metadata to
    /// rebuild the element and its accessibility tags.
    /// </summary>
    public sealed class ImageRecord
    {
        /// <summary>Anchor paragraph ordinal (BlockTree.AllParagraphs). -1 = end of document.</summary>
        public int ParaIndex { get; set; }
        /// <summary>Text-char offset inside the anchor paragraph (each object counts as 1).</summary>
        public int TextOffset { get; set; }
        /// <summary>True = BlockUIContainer (own paragraph); false = InlineUIContainer.</summary>
        public bool IsBlock { get; set; }
        /// <summary>Block images: true = insert before the anchor paragraph, false = after it.</summary>
        public bool BeforeAnchor { get; set; }
        /// <summary>Block image horizontal alignment: left|center|right.</summary>
        public string? Align { get; set; }
        public double? Width { get; set; }
        public double? Height { get; set; }
        /// <summary>Null = unconstrained (WPF default is +Infinity, not JSON-safe).</summary>
        public double? MaxWidth { get; set; }
        public double? MaxHeight { get; set; }
        public string Stretch { get; set; } = "Uniform";
        /// <summary>Base64-encoded PNG of the image pixels.</summary>
        public string? Png { get; set; }
        /// <summary>Original file path (informational; pixels come from Png).</summary>
        public string? SourcePath { get; set; }
        public string? AltText { get; set; }
        public bool Decorative { get; set; }
        public string? Id { get; set; }
    }

    /// <summary>
    /// Object metadata for one table (alt text, decorative flag, stable id),
    /// keyed by table ordinal in document order (pre-order, nested included).
    /// RTF cannot carry attached properties on Table elements.
    /// </summary>
    public sealed class TableRecord
    {
        public int Index { get; set; }
        public string? AltText { get; set; }
        public bool Decorative { get; set; }
        public string? Id { get; set; }
    }

    /// <summary>Metadata stored alongside the document inside a .wforge package.</summary>
    public sealed class DocumentMetadata
    {
        public string Format { get; set; } = "wforge";
        public int Version { get; set; } = 1;
        public string? Title { get; set; }
        public string? Author { get; set; }
        public string? Header { get; set; }
        public string? Footer { get; set; }
        public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset ModifiedUtc { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>Named-style tags per paragraph (RTF doesn't preserve attached properties).</summary>
        public List<ParaStyleRecord>? ParagraphStyles { get; set; }
        /// <summary>Paragraph dialog flags/tab stops/auto-spacing per paragraph (RTF can't carry them).</summary>
        public List<ParaFormatRecord>? ParaFormats { get; set; }
        /// <summary>Footnote/endnote marker positions.</summary>
        public List<FootnoteMarkerRecord>? FootnoteMarkers { get; set; }
        /// <summary>Live reference fields (citations, bibliography entries).</summary>
        public List<FieldRecord>? Fields { get; set; }
        /// <summary>User-created paragraph styles (rich records, same shape as template defs).</summary>
        public List<TemplateStyleRecord>? CustomStyles { get; set; }
        /// <summary>Named bookmark positions (paragraph index + offset + context hint).</summary>
        public List<BookmarkRecord>? Bookmarks { get; set; }

        // ---------- Design tab ----------
        public string? ThemeName { get; set; }
        public string? StyleSet { get; set; }
        public string? HeadingFont { get; set; }
        public string? BodyFont { get; set; }
        /// <summary>Theme accent color, hex RRGGBB.</summary>
        public string? AccentColor { get; set; }
        public string? ParagraphSpacing { get; set; }
        /// <summary>Page background color, hex RRGGBB (null = white).</summary>
        public string? PageColor { get; set; }
        public string? PageBorderColor { get; set; }
        public double? PageBorderWidth { get; set; }
        /// <summary>"single" | "double" | "dashed".</summary>
        public string? PageBorderStyle { get; set; }
        public string? WatermarkText { get; set; }
        public string? WatermarkFont { get; set; }
        public double? WatermarkSize { get; set; }
        public string? WatermarkColor { get; set; }
        /// <summary>"diagonal" | "horizontal".</summary>
        public string? WatermarkLayout { get; set; }

        // Page geometry (dips). Null = app defaults.
        public double? PageWidth { get; set; }
        public double? PageHeight { get; set; }
        public double? MarginLeft { get; set; }
        public double? MarginTop { get; set; }
        public double? MarginRight { get; set; }
        public double? MarginBottom { get; set; }

        // ---------- References tab ----------
        /// <summary>Bibliography sources saved with the document.</summary>
        public List<SourceRecord>? Sources { get; set; }
        /// <summary>"APA" | "MLA" | "Chicago" | "IEEE".</summary>
        public string? BibliographyStyle { get; set; }
        /// <summary>Marked index entries (term + position).</summary>
        public List<IndexEntryRecord>? IndexEntries { get; set; }

        /// <summary>Marked legal citations for the Table of Authorities.</summary>
        public List<AuthorityRecord>? Authorities { get; set; }

        // ---------- Page-level features ----------
        /// <summary>Page number position: top-left|top-center|top-right|bottom-left|bottom-center|bottom-right (null = legacy footer).</summary>
        public string? PageNumberPosition { get; set; }
        /// <summary>decimal|lowerLetter|upperLetter|lowerRoman|upperRoman.</summary>
        public string? PageNumberFormat { get; set; }
        /// <summary>continuous|restart-page (null = off).</summary>
        public string? LineNumbering { get; set; }
        /// <summary>top|center|bottom (null/"top" = top).</summary>
        public string? VerticalAlignment { get; set; }
        /// <summary>Extra inside (left) margin for binding, in DIPs.</summary>
        public double? Gutter { get; set; }
        public bool DifferentOddEven { get; set; }
        public bool DifferentFirstPage { get; set; }
        public string? HeaderEven { get; set; }
        public string? FooterEven { get; set; }
        public string? HeaderFirst { get; set; }
        public string? FooterFirst { get; set; }

        /// <summary>Embedded images to re-create on load (RTF drops UI containers).</summary>
        public List<ImageRecord>? Images { get; set; }

        /// <summary>Per-table object metadata (alt text/decorative/id), by table ordinal.</summary>
        public List<TableRecord>? TableMeta { get; set; }

        /// <summary>Paragraph-anchored comments (Review tab).</summary>
        public List<CommentRecord>? Comments { get; set; }

        // ---------- Columns & sections (Layout tab) ----------
        /// <summary>Document-wide column count (1 = single column).</summary>
        public int Columns { get; set; } = 1;
        /// <summary>Draw a vertical rule between columns.</summary>
        public bool ColumnRule { get; set; }
        /// <summary>Per-section layout overrides, applied after marked section breaks.</summary>
        public List<SectionRecord>? Sections { get; set; }

        // ---------- Developer tab ----------
        /// <summary>Content controls (form fields) anchored in the document.</summary>
        public List<ContentControlRecord>? ContentControls { get; set; }
        /// <summary>Path of the attached document template (.dotx/.dotm), if any.</summary>
        public string? TemplatePath { get; set; }
        /// <summary>Re-apply template styles when the document opens.</summary>
        public bool UpdateStylesOnOpen { get; set; }

        // ---------- Coding tab ----------
        /// <summary>Block-level code listings (RTF can't carry the editor control).</summary>
        public List<CodeBlockRecord>? CodeBlocks { get; set; }
        /// <summary>Directory/architecture tree blocks.</summary>
        public List<DirectoryTreeRecord>? DirectoryTrees { get; set; }
        /// <summary>Repeating-section blocks (Developer tab).</summary>
        public List<RepeatingSectionRecord>? RepeatingSections { get; set; }
        /// <summary>Custom XML part bound via the XML Mapping pane.</summary>
        public string? CustomXml { get; set; }

        /// <summary>
        /// AllParas-space paragraph boundary (paragraphs seen so far, table
        /// cells included) for every BlockUIContainer in document order.
        /// RTF drops each BUC to an empty paragraph, so these mark where
        /// paragraph ordinals shift on load. Null on pre-fix packages.
        /// </summary>
        public List<int>? BlockPlaceholders { get; set; }

        // ---------- Templates (.forgedotm) ----------
        /// <summary>Typing default font size in points (null = app default 10.5/14px).</summary>
        public double? DefaultFontSize { get; set; }
        /// <summary>
        /// Paragraph style definitions captured from the document's template.
        /// When present they override the theme-generated built-in styles.
        /// </summary>
        public List<TemplateStyleRecord>? StyleDefinitions { get; set; }

        /// <summary>
        /// Copy the presentation/page-setup fields from another metadata object
        /// (used to apply template defaults to a fresh document). Content lists
        /// and identity fields are not copied.
        /// </summary>
        public void CopyPresentationFrom(DocumentMetadata src)
        {
            ThemeName = src.ThemeName;
            StyleSet = src.StyleSet;
            HeadingFont = src.HeadingFont;
            BodyFont = src.BodyFont;
            AccentColor = src.AccentColor;
            ParagraphSpacing = src.ParagraphSpacing;
            PageColor = src.PageColor;
            PageBorderColor = src.PageBorderColor;
            PageBorderWidth = src.PageBorderWidth;
            PageBorderStyle = src.PageBorderStyle;
            WatermarkText = src.WatermarkText;
            WatermarkFont = src.WatermarkFont;
            WatermarkSize = src.WatermarkSize;
            WatermarkColor = src.WatermarkColor;
            WatermarkLayout = src.WatermarkLayout;
            PageWidth = src.PageWidth;
            PageHeight = src.PageHeight;
            MarginLeft = src.MarginLeft;
            MarginTop = src.MarginTop;
            MarginRight = src.MarginRight;
            MarginBottom = src.MarginBottom;
            PageNumberPosition = src.PageNumberPosition;
            PageNumberFormat = src.PageNumberFormat;
            LineNumbering = src.LineNumbering;
            VerticalAlignment = src.VerticalAlignment;
            Gutter = src.Gutter;
            DifferentOddEven = src.DifferentOddEven;
            DifferentFirstPage = src.DifferentFirstPage;
            HeaderEven = src.HeaderEven;
            FooterEven = src.FooterEven;
            HeaderFirst = src.HeaderFirst;
            FooterFirst = src.FooterFirst;
            Header = src.Header;
            Footer = src.Footer;
            Columns = src.Columns;
            ColumnRule = src.ColumnRule;
            DefaultFontSize = src.DefaultFontSize;
        }
    }

    /// <summary>A repeating-section block anchored before a paragraph.</summary>
    public sealed class RepeatingSectionRecord
    {
        public int BeforeParagraph { get; set; }
        public string Title { get; set; } = "Repeating Section";
        /// <summary>Column headers, '|'-separated.</summary>
        public string Fields { get; set; } = "";
        /// <summary>Rows as JSON string[][].</summary>
        public string RowsJson { get; set; } = "[]";
    }

    /// <summary>A directory tree block anchored before a paragraph.</summary>
    public sealed class DirectoryTreeRecord
    {
        public int BeforeParagraph { get; set; }
        /// <summary>TreeNode forest serialized as JSON.</summary>
        public string NodesJson { get; set; } = "";
        public string Caption { get; set; } = "";
        /// <summary>box | vector connector style.</summary>
        public string Style { get; set; } = "box";
        /// <summary>Block must not split across pages.</summary>
        public bool KeepTogether { get; set; } = true;
        /// <summary>Real folder this tree mirrors; empty = static tree.</summary>
        public string SourcePath { get; set; } = "";
        /// <summary>Scan depth used when re-importing SourcePath.</summary>
        public int SourceDepth { get; set; } = 4;
        /// <summary>Object alt text (accessibility).</summary>
        public string? AltText { get; set; }
        public bool Decorative { get; set; }
        public string? Id { get; set; }
    }

    /// <summary>A code listing anchored before a paragraph (AllParagraphs index).</summary>
    public sealed class CodeBlockRecord
    {
        /// <summary>Index of the paragraph the block precedes; == paragraph count means end of document.</summary>
        public int BeforeParagraph { get; set; }
        /// <summary>code | terminal | diff | tree.</summary>
        public string Kind { get; set; } = "code";
        public string LanguageId { get; set; } = "csharp";
        public string Theme { get; set; } = "print-light";
        /// <summary>Listing text, lines joined by \n.</summary>
        public string Text { get; set; } = "";
        public bool ShowLineNumbers { get; set; } = true;
        public bool WordWrap { get; set; }
        public int IndentSize { get; set; } = 4;
        public string Caption { get; set; } = "";
        public bool CaptionBelow { get; set; }
        /// <summary>Line highlights "line:kind;…" (1 focus, 2 added, 3 removed).</summary>
        public string LineHighlights { get; set; } = "";
        /// <summary>Callout badges "line:number;…".</summary>
        public string Callouts { get; set; } = "";
        /// <summary>Elided (folded) line content, JSON [{line,text(base64)}].</summary>
        public string ElisionsJson { get; set; } = "";
        /// <summary>Block must not split across pages.</summary>
        public bool KeepTogether { get; set; } = true;
        /// <summary>Vertical guide column (0 = off).</summary>
        public int GuideColumn { get; set; }
        /// <summary>Tint text beyond GuideColumn.</summary>
        public bool GuideWarn { get; set; }
        /// <summary>Object alt text (accessibility).</summary>
        public string? AltText { get; set; }
        public bool Decorative { get; set; }
        public string? Id { get; set; }
    }

    /// <summary>A content control (form field) anchored to a paragraph + offset.</summary>
    public sealed class ContentControlRecord
    {
        public int ParagraphIndex { get; set; }
        public int Offset { get; set; }
        /// <summary>richText | plainText | picture | checkBox | comboBox | dropDown | datePicker.</summary>
        public string Kind { get; set; } = "";
        /// <summary>Current value (text, checked state, selected item, or date).</summary>
        public string? Value { get; set; }
        /// <summary>Display title shown in Design Mode.</summary>
        public string? Title { get; set; }
        /// <summary>Tag for scripting/mapping.</summary>
        public string? Tag { get; set; }
        /// <summary>List items for combo/drop-down, '|'-separated.</summary>
        public string? Items { get; set; }
        /// <summary>Group name for protected groups (Developer tab).</summary>
        public string? Group { get; set; }
    }

    /// <summary>Layout settings in effect after a section break marker.</summary>
    public sealed class SectionRecord
    {
        /// <summary>nextPage | continuous | evenPage | oddPage.</summary>
        public string BreakType { get; set; } = "nextPage";
        public int Columns { get; set; } = 1;
        public bool ColumnRule { get; set; }
        public double? PageWidth { get; set; }
        public double? PageHeight { get; set; }
        public double? MarginLeft { get; set; }
        public double? MarginTop { get; set; }
        public double? MarginRight { get; set; }
        public double? MarginBottom { get; set; }
    }

    /// <summary>A comment anchored to a paragraph (index into AllParagraphs order).</summary>
    public sealed class CommentRecord
    {
        /// <summary>Paragraph ordinal anchor; -1 when anchored to an object.</summary>
        public int ParagraphIndex { get; set; }
        /// <summary>Object anchor (EditorTags.ObjectId) for comments on images/tables/etc.</summary>
        public string? ObjectId { get; set; }
        public string Author { get; set; } = "";
        public string Text { get; set; } = "";
        public DateTimeOffset? Timestamp { get; set; }
        /// <summary>Review workflow: resolved comments are dimmed/filterable.</summary>
        public bool Resolved { get; set; }
    }

    /// <summary>A bibliographic source for citations/bibliography.</summary>
    public sealed class SourceRecord
    {
        public string Tag { get; set; } = "";
        public string Author { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Year { get; set; }
    }

    /// <summary>A marked index entry: term plus where it occurs.</summary>
    public sealed class IndexEntryRecord
    {
        public string Term { get; set; } = "";
        public int ParagraphIndex { get; set; }
        public int Offset { get; set; }
    }

    /// <summary>A marked legal citation (TA field equivalent) for Tables of Authorities.</summary>
    public sealed class AuthorityRecord
    {
        /// <summary>Category heading in the TOA (Cases, Statutes, Secondary Sources…).</summary>
        public string Category { get; set; } = "";
        /// <summary>Full citation text shown in the TOA.</summary>
        public string LongForm { get; set; } = "";
        /// <summary>Short form used after first reference.</summary>
        public string ShortForm { get; set; } = "";
        /// <summary>The text marked at the citation site.</summary>
        public string Citation { get; set; } = "";
        public int ParagraphIndex { get; set; }
        public int Offset { get; set; }
    }

    /// <summary>A named bookmark: paragraph index, char offset, and a text hint for relocation.</summary>
    public sealed class BookmarkRecord
    {
        public string Name { get; set; } = "";
        public int ParagraphIndex { get; set; }
        public int Offset { get; set; }
        public string? Context { get; set; }
    }

    /// <summary>
    /// The native WriterForge document format: a ZIP package containing the
    /// document body (RTF) and a JSON metadata file.
    /// </summary>
    public static class WforgePackage
    {
        private const string DocumentEntry = "document.rtf";
        private const string MetadataEntry = "metadata.json";
        private const string VersionsDir = "versions/";

        /// <summary>Maximum embedded version snapshots kept per document.</summary>
        public const int MaxVersions = 25;

        /// <summary>A saved version snapshot inside the package.</summary>
        public sealed record VersionEntry(string Name, DateTimeOffset Timestamp, long Size);

        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        /// <param name="recordVersions">When false, no version snapshot is taken
        /// and existing embedded versions are not carried forward.</param>
        public static void Save(string path, FlowDocument document, DocumentMetadata metadata,
            bool recordVersions = true)
        {
            metadata.ModifiedUtc = DateTimeOffset.UtcNow;

            // Snapshot the outgoing file and carry its version entries forward
            // before the archive is truncated.
            byte[]? previous = recordVersions && File.Exists(path) ? File.ReadAllBytes(path) : null;
            var carried = new List<(string Name, byte[] Bytes)>();
            if (previous is not null)
            {
                try
                {
                    using var oldStream = new MemoryStream(previous);
                    using var oldArchive = new ZipArchive(oldStream, ZipArchiveMode.Read);
                    foreach (var e in oldArchive.Entries.Where(e =>
                                 e.FullName.StartsWith(VersionsDir, StringComparison.Ordinal) &&
                                 e.Name.EndsWith(".wforge", StringComparison.OrdinalIgnoreCase)))
                    {
                        using var es = e.Open();
                        using var buf = new MemoryStream();
                        es.CopyTo(buf);
                        carried.Add((e.FullName, buf.ToArray()));
                    }
                }
                catch { /* unreadable previous package — versions just start fresh */ }
            }

            using var stream = File.Create(path);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

            var documentEntry = archive.CreateEntry(DocumentEntry);
            using (var entryStream = documentEntry.Open())
            {
                var range = new TextRange(document.ContentStart, document.ContentEnd);
                range.Save(entryStream, DataFormats.Rtf);
            }

            var metadataEntry = archive.CreateEntry(MetadataEntry);
            using (var writer = new StreamWriter(metadataEntry.Open()))
            {
                writer.Write(JsonSerializer.Serialize(metadata, JsonOptions));
            }

            if (previous is not null)
            {
                var stamp = DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss");
                var used = new HashSet<string>(carried.Select(c => c.Name), StringComparer.Ordinal);
                var name = VersionsDir + stamp + ".wforge";
                for (var n = 2; used.Contains(name); n++)
                    name = $"{VersionsDir}{stamp}-{n}.wforge";
                carried.Add((name, previous));
            }

            foreach (var (name, bytes) in carried
                         .OrderByDescending(c => c.Name, StringComparer.Ordinal)
                         .Take(MaxVersions))
            {
                var entry = archive.CreateEntry(name);
                using var es = entry.Open();
                es.Write(bytes, 0, bytes.Length);
            }
        }

        /// <summary>List embedded version snapshots, newest first.</summary>
        public static List<VersionEntry> ListVersions(string path)
        {
            var list = new List<VersionEntry>();
            if (!File.Exists(path)) return list;
            try
            {
                using var stream = File.OpenRead(path);
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                foreach (var e in archive.Entries.Where(e =>
                             e.FullName.StartsWith(VersionsDir, StringComparison.Ordinal) &&
                             e.Name.EndsWith(".wforge", StringComparison.OrdinalIgnoreCase)))
                {
                    // entry name: versions/20261206-093045[-N].wforge
                    var stamp = e.Name[..^".wforge".Length];
                    var when = stamp.Length >= 15 &&
                        DateTimeOffset.TryParseExact(stamp[..15], "yyyyMMdd-HHmmss",
                            System.Globalization.CultureInfo.InvariantCulture,
                            System.Globalization.DateTimeStyles.AssumeUniversal,
                            out var dto)
                        ? dto : DateTimeOffset.MinValue;
                    list.Add(new VersionEntry(e.FullName, when, e.Length));
                }
            }
            catch { /* not a package or unreadable */ }
            return list.OrderByDescending(v => v.Name, StringComparer.Ordinal).ToList();
        }

        /// <summary>Read a version snapshot's bytes; null when absent.</summary>
        public static byte[]? GetVersion(string path, string entryName)
        {
            try
            {
                using var stream = File.OpenRead(path);
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                var entry = archive.GetEntry(entryName);
                if (entry is null) return null;
                using var es = entry.Open();
                using var buf = new MemoryStream();
                es.CopyTo(buf);
                return buf.ToArray();
            }
            catch { return null; }
        }

        public static (FlowDocument Document, DocumentMetadata Metadata) Load(string path)
        {
            using var stream = File.OpenRead(path);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

            var documentEntry = archive.GetEntry(DocumentEntry)
                ?? throw new InvalidDataException("Not a WriterForge document: missing document.rtf");

            var document = new FlowDocument();
            using (var entryStream = documentEntry.Open())
            {
                var range = new TextRange(document.ContentStart, document.ContentEnd);
                range.Load(entryStream, DataFormats.Rtf);
            }

            var metadata = new DocumentMetadata();
            var metadataEntry = archive.GetEntry(MetadataEntry);
            if (metadataEntry is not null)
            {
                try
                {
                    using var reader = new StreamReader(metadataEntry.Open());
                    metadata = JsonSerializer.Deserialize<DocumentMetadata>(reader.ReadToEnd(), JsonOptions) ?? metadata;
                }
                catch (JsonException)
                {
                    // Corrupt metadata shouldn't block opening the document.
                }
            }

            return (document, metadata);
        }
    }
}
