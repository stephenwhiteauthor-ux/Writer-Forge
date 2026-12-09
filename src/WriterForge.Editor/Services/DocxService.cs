using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using Color = System.Windows.Media.Color;
using Hyperlink = System.Windows.Documents.Hyperlink;
using Paragraph = System.Windows.Documents.Paragraph;
using Run = System.Windows.Documents.Run;
using WpAbstractNum = DocumentFormat.OpenXml.Wordprocessing.AbstractNum;
using WpAbstractNumId = DocumentFormat.OpenXml.Wordprocessing.AbstractNumId;
using WpAlignment = DocumentFormat.OpenXml.Wordprocessing.JustificationValues;
using WpBody = DocumentFormat.OpenXml.Wordprocessing.Body;
using WpBold = DocumentFormat.OpenXml.Wordprocessing.Bold;
using WpBookmarkEnd = DocumentFormat.OpenXml.Wordprocessing.BookmarkEnd;
using WpBookmarkStart = DocumentFormat.OpenXml.Wordprocessing.BookmarkStart;
using WpBreak = DocumentFormat.OpenXml.Wordprocessing.Break;
using WpDoubleStrike = DocumentFormat.OpenXml.Wordprocessing.DoubleStrike;
using WpDocDefaults = DocumentFormat.OpenXml.Wordprocessing.DocDefaults;
using WpParagraphPropertiesBaseStyle = DocumentFormat.OpenXml.Wordprocessing.ParagraphPropertiesBaseStyle;
using WpRunPropertiesBaseStyle = DocumentFormat.OpenXml.Wordprocessing.RunPropertiesBaseStyle;
using WpStyleParagraphProperties = DocumentFormat.OpenXml.Wordprocessing.StyleParagraphProperties;
using WpStyleRunProperties = DocumentFormat.OpenXml.Wordprocessing.StyleRunProperties;
using WpSpacingBetweenLines = DocumentFormat.OpenXml.Wordprocessing.SpacingBetweenLines;
using WpRStyle = DocumentFormat.OpenXml.Wordprocessing.RunStyle;
using WpStyle = DocumentFormat.OpenXml.Wordprocessing.Style;
using WpColor = DocumentFormat.OpenXml.Wordprocessing.Color;
using WpDocument = DocumentFormat.OpenXml.Wordprocessing.Document;
using WpFontSize = DocumentFormat.OpenXml.Wordprocessing.FontSize;
using WpHyperlink = DocumentFormat.OpenXml.Wordprocessing.Hyperlink;
using WpItalic = DocumentFormat.OpenXml.Wordprocessing.Italic;
using WpJustification = DocumentFormat.OpenXml.Wordprocessing.Justification;
using WpNumbering = DocumentFormat.OpenXml.Wordprocessing.Numbering;
using WpNumberingId = DocumentFormat.OpenXml.Wordprocessing.NumberingId;
using WpNumberingInstance = DocumentFormat.OpenXml.Wordprocessing.NumberingInstance;
using WpNumberingProperties = DocumentFormat.OpenXml.Wordprocessing.NumberingProperties;
using WpNumberingLevelReference = DocumentFormat.OpenXml.Wordprocessing.NumberingLevelReference;
using WpLevel = DocumentFormat.OpenXml.Wordprocessing.Level;
using WpIndentation = DocumentFormat.OpenXml.Wordprocessing.Indentation;
using WpLevelText = DocumentFormat.OpenXml.Wordprocessing.LevelText;
using WpNumberFormat = DocumentFormat.OpenXml.Wordprocessing.NumberingFormat;
using WpNumberFormatValues = DocumentFormat.OpenXml.Wordprocessing.NumberFormatValues;
using WpStart = DocumentFormat.OpenXml.Wordprocessing.StartNumberingValue;
using WpNoBreakHyphen = DocumentFormat.OpenXml.Wordprocessing.NoBreakHyphen;
using WpParagraph = DocumentFormat.OpenXml.Wordprocessing.Paragraph;
using WpParagraphProperties = DocumentFormat.OpenXml.Wordprocessing.ParagraphProperties;
using WpParagraphStyleId = DocumentFormat.OpenXml.Wordprocessing.ParagraphStyleId;
using WpRun = DocumentFormat.OpenXml.Wordprocessing.Run;
using WpRunFonts = DocumentFormat.OpenXml.Wordprocessing.RunFonts;
using WpRunProperties = DocumentFormat.OpenXml.Wordprocessing.RunProperties;
using WpSdtRun = DocumentFormat.OpenXml.Wordprocessing.SdtRun;
using WpSoftHyphen = DocumentFormat.OpenXml.Wordprocessing.SoftHyphen;
using WpStrike = DocumentFormat.OpenXml.Wordprocessing.Strike;
using WpTabChar = DocumentFormat.OpenXml.Wordprocessing.TabChar;
using WpText = DocumentFormat.OpenXml.Wordprocessing.Text;
using WpUnderline = DocumentFormat.OpenXml.Wordprocessing.Underline;
using WpUnderlineValues = DocumentFormat.OpenXml.Wordprocessing.UnderlineValues;
using WpVerticalPositionValues = DocumentFormat.OpenXml.Wordprocessing.VerticalPositionValues;
using WpVerticalTextAlignment = DocumentFormat.OpenXml.Wordprocessing.VerticalTextAlignment;
using OpenXmlComposite = DocumentFormat.OpenXml.OpenXmlCompositeElement;
using WpTbl = DocumentFormat.OpenXml.Wordprocessing.Table;
using WpTblPr = DocumentFormat.OpenXml.Wordprocessing.TableProperties;
using WpTblGrid = DocumentFormat.OpenXml.Wordprocessing.TableGrid;
using WpGridCol = DocumentFormat.OpenXml.Wordprocessing.GridColumn;
using WpTblRow = DocumentFormat.OpenXml.Wordprocessing.TableRow;
using WpTblCell = DocumentFormat.OpenXml.Wordprocessing.TableCell;
using WpTblCellPr = DocumentFormat.OpenXml.Wordprocessing.TableCellProperties;
using WpTblWidth = DocumentFormat.OpenXml.Wordprocessing.TableWidth;
using WpTblWidthUnit = DocumentFormat.OpenXml.Wordprocessing.TableWidthUnitValues;
using WpTblBorders = DocumentFormat.OpenXml.Wordprocessing.TableBorders;
using WpSdtPr = DocumentFormat.OpenXml.Wordprocessing.SdtProperties;
using WpSdtAlias = DocumentFormat.OpenXml.Wordprocessing.SdtAlias;
using WpSdtTag = DocumentFormat.OpenXml.Wordprocessing.Tag;
using WpSdtId = DocumentFormat.OpenXml.Wordprocessing.SdtId;
using WpSdtContentRun = DocumentFormat.OpenXml.Wordprocessing.SdtContentRun;
using WpDropDownList = DocumentFormat.OpenXml.Wordprocessing.SdtContentDropDownList;
using WpComboBox = DocumentFormat.OpenXml.Wordprocessing.SdtContentComboBox;
using WpListItem = DocumentFormat.OpenXml.Wordprocessing.ListItem;
using WpDate = DocumentFormat.OpenXml.Wordprocessing.SdtContentDate;
using WpCommentRangeStart = DocumentFormat.OpenXml.Wordprocessing.CommentRangeStart;
using WpCommentRangeEnd = DocumentFormat.OpenXml.Wordprocessing.CommentRangeEnd;
using WpCommentReference = DocumentFormat.OpenXml.Wordprocessing.CommentReference;
using WpComments = DocumentFormat.OpenXml.Wordprocessing.Comments;
using WpComment = DocumentFormat.OpenXml.Wordprocessing.Comment;
using WpCommentsPart = DocumentFormat.OpenXml.Packaging.WordprocessingCommentsPart;
using WpInserted = DocumentFormat.OpenXml.Wordprocessing.Inserted;
using WpDeleted = DocumentFormat.OpenXml.Wordprocessing.Deleted;
using WpMoveFrom = DocumentFormat.OpenXml.Wordprocessing.MoveFrom;
using WpMoveTo = DocumentFormat.OpenXml.Wordprocessing.MoveTo;
using WpInsRun = DocumentFormat.OpenXml.Wordprocessing.InsertedRun;
using WpDelRun = DocumentFormat.OpenXml.Wordprocessing.DeletedRun;
using WpMoveFromRun = DocumentFormat.OpenXml.Wordprocessing.MoveFromRun;
using WpMoveToRun = DocumentFormat.OpenXml.Wordprocessing.MoveToRun;
using WpSdtBlock = DocumentFormat.OpenXml.Wordprocessing.SdtBlock;
using WpSectPr = DocumentFormat.OpenXml.Wordprocessing.SectionProperties;
using WpPgSz = DocumentFormat.OpenXml.Wordprocessing.PageSize;
using WpPgMar = DocumentFormat.OpenXml.Wordprocessing.PageMargin;
using WpHeaderReference = DocumentFormat.OpenXml.Wordprocessing.HeaderReference;
using WpFooterReference = DocumentFormat.OpenXml.Wordprocessing.FooterReference;
using WpHeaderPart = DocumentFormat.OpenXml.Packaging.HeaderPart;
using WpFooterPart = DocumentFormat.OpenXml.Packaging.FooterPart;
using WpHeader = DocumentFormat.OpenXml.Wordprocessing.Header;
using WpFooter = DocumentFormat.OpenXml.Wordprocessing.Footer;
using WpSimpleField = DocumentFormat.OpenXml.Wordprocessing.SimpleField;
using WpFieldChar = DocumentFormat.OpenXml.Wordprocessing.FieldChar;
using WpFieldCode = DocumentFormat.OpenXml.Wordprocessing.FieldCode;
using WpFieldCharValues = DocumentFormat.OpenXml.Wordprocessing.FieldCharValues;
using WpTitlePage = DocumentFormat.OpenXml.Wordprocessing.TitlePage;
using WpEvenAndOddHeaders = DocumentFormat.OpenXml.Wordprocessing.EvenAndOddHeaders;
using WpTab = DocumentFormat.OpenXml.Wordprocessing.TabChar;
using WpHeaderFooterValues = DocumentFormat.OpenXml.Wordprocessing.HeaderFooterValues;
using WFDoc = WriterForge.Editor.Documents.DocumentMetadata;
using WFTable = System.Windows.Documents.Table;
using WFTableRow = System.Windows.Documents.TableRow;
using WFTableCell = System.Windows.Documents.TableCell;
using WFTableRowGroup = System.Windows.Documents.TableRowGroup;
using WfBorderValues = DocumentFormat.OpenXml.Wordprocessing.BorderValues;
using WfTableCellMargin = DocumentFormat.OpenXml.Wordprocessing.TableCellMargin;
using WpDrawing = DocumentFormat.OpenXml.Wordprocessing.Drawing;
using WpDrInline = DocumentFormat.OpenXml.Drawing.Wordprocessing.Inline;
using WpDrExtent = DocumentFormat.OpenXml.Drawing.Wordprocessing.Extent;
using WpDrDocProps = DocumentFormat.OpenXml.Drawing.Wordprocessing.DocProperties;
using AGraphic = DocumentFormat.OpenXml.Drawing.Graphic;
using AGraphicData = DocumentFormat.OpenXml.Drawing.GraphicData;
using APic = DocumentFormat.OpenXml.Drawing.Pictures.Picture;
using APicNv = DocumentFormat.OpenXml.Drawing.Pictures.NonVisualPictureProperties;
using APicCNv = DocumentFormat.OpenXml.Drawing.Pictures.NonVisualDrawingProperties;
using APicCNvPr = DocumentFormat.OpenXml.Drawing.Pictures.NonVisualPictureDrawingProperties;
using APicBlipFill = DocumentFormat.OpenXml.Drawing.Pictures.BlipFill;
using APicSpPr = DocumentFormat.OpenXml.Drawing.Pictures.ShapeProperties;
using ABlip = DocumentFormat.OpenXml.Drawing.Blip;
using WpImagePart = DocumentFormat.OpenXml.Packaging.ImagePart;
using ImagePartType = DocumentFormat.OpenXml.Packaging.ImagePartType;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Converts between FlowDocument and .docx (WordprocessingML) using
    /// DocumentFormat.OpenXml. Paragraph style keys round-trip via
    /// <see cref="EditorTags.StyleKeyProperty"/>; run formatting maps to
    /// standard Word run properties.
    /// </summary>
    public static class DocxService
    {
        // ---------- Export ----------

        public static void Export(string path, FlowDocument document, WFDoc? meta = null)
        {
            using (var wordDoc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document))
            {
                var mainPart = wordDoc.AddMainDocumentPart();
                mainPart.Document = new WpDocument();
                var body = mainPart.Document.AppendChild(new WpBody());

                var state = new NumberingState(mainPart);
                state.CommentIds = meta?.Comments is { Count: > 0 } comments
                    ? WriteCommentsPart(mainPart, document, comments)
                    : null;

                foreach (var block in document.Blocks)
                    ExportBlock(block, body, state);
                state.CommitNumbering();

                WriteHeaderFooters(mainPart, document, meta);

                mainPart.Document.Save();
            }

            // settings.xml (evenAndOddHeaders) isn't reachable through the
            // typed SDK API — inject it at the package level instead.
            if (meta?.DifferentOddEven == true) EnsureSettingsPart(path);
            RelocateImageParts(path);
        }

        /// <summary>Namespace for WriterForge extension attributes in .docx output.</summary>
        private const string WfExtNs = "http://writerforge.dev/docx";

        /// <summary>
        /// The SDK writes image parts to package-root /media/; Word expects
        /// them under /word/media/. Move the parts and rewrite relationship
        /// targets to match.
        /// </summary>
        private static void RelocateImageParts(string path)
        {
            using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Update);
            var media = zip.Entries
                .Where(e => e.FullName.StartsWith("media/", StringComparison.Ordinal))
                .ToList();
            if (media.Count == 0) return;

            foreach (var entry in media)
            {
                var target = "word/" + entry.FullName;
                if (zip.GetEntry(target) is not null) continue;
                byte[] bytes;
                using (var s = entry.Open())
                {
                    using var ms = new MemoryStream();
                    s.CopyTo(ms);
                    bytes = ms.ToArray();
                }
                entry.Delete();
                var replacement = zip.CreateEntry(target);
                using (var s = replacement.Open()) s.Write(bytes, 0, bytes.Length);
            }

            foreach (var rel in zip.Entries.Where(e =>
                         e.FullName.EndsWith(".rels", StringComparison.Ordinal)))
            {
                string xml;
                using (var r = new StreamReader(rel.Open())) xml = r.ReadToEnd();
                if (!xml.Contains("Target=\"/media/")) continue;
                xml = xml.Replace("Target=\"/media/", "Target=\"media/");
                rel.Delete();
                var replacement = zip.CreateEntry(rel.FullName);
                using var w = new StreamWriter(replacement.Open());
                w.Write(xml);
            }
        }

        /// <summary>Add word/settings.xml with w:evenAndOddHeaders if absent.</summary>
        private static void EnsureSettingsPart(string path)
        {
            using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Update);
            if (zip.GetEntry("word/settings.xml") is not null) return;

            var settings = zip.CreateEntry("word/settings.xml");
            using (var w = new StreamWriter(settings.Open()))
                w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<w:settings xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
                    "<w:evenAndOddHeaders/></w:settings>");

            PatchXmlEntry(zip, "[Content_Types].xml",
                "<Override PartName=\"/word/settings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.settings+xml\"/>",
                "</Types>");
            PatchXmlEntry(zip, "_rels/.rels",
                "<Relationship Id=\"rIdWFSettings\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/settings\" Target=\"word/settings.xml\"/>",
                "</Relationships>");
        }

        private static void PatchXmlEntry(
            System.IO.Compression.ZipArchive zip, string name, string insert, string closingTag)
        {
            var entry = zip.GetEntry(name);
            if (entry is null) return;
            string xml;
            using (var r = new StreamReader(entry.Open())) xml = r.ReadToEnd();
            if (xml.Contains(insert)) return;
            xml = xml.Replace(closingTag, insert + closingTag);
            entry.Delete();
            var replacement = zip.CreateEntry(name);
            using var w = new StreamWriter(replacement.Open());
            w.Write(xml);
        }

        // ---------- Header/footer export ----------

        /// <summary>
        /// Emit word/header*.xml and word/footer*.xml parts plus the sectPr
        /// references that bind them (default/even/first). WF {…} field
        /// tokens become real Word fields; {TITLE} becomes literal text.
        /// </summary>
        private static void WriteHeaderFooters(
            MainDocumentPart mainPart, FlowDocument document, WFDoc? meta)
        {
            var sectPr = new WpSectPr();

            void Emit(bool isHeader, string? text, string type)
            {
                if (string.IsNullOrEmpty(text)) return;
                var lines = text.Replace("\r\n", "\n").Split('\n');
                if (isHeader)
                {
                    var part = mainPart.AddNewPart<WpHeaderPart>();
                    var header = new WpHeader();
                    foreach (var line in lines) header.Append(HeaderFooterParagraph(line, meta));
                    part.Header = header;
                    var relId = mainPart.Parts
                        .Where(p => ReferenceEquals(p.OpenXmlPart, part))
                        .Select(p => p.RelationshipId).FirstOrDefault();
                    sectPr.Append(new WpHeaderReference
                    {
                        Type = type switch
                        {
                            "even" => WpHeaderFooterValues.Even,
                            "first" => WpHeaderFooterValues.First,
                            _ => WpHeaderFooterValues.Default,
                        },
                        Id = relId,
                    });
                }
                else
                {
                    var part = mainPart.AddNewPart<WpFooterPart>();
                    var footer = new WpFooter();
                    foreach (var line in lines) footer.Append(HeaderFooterParagraph(line, meta));
                    part.Footer = footer;
                    var relId = mainPart.Parts
                        .Where(p => ReferenceEquals(p.OpenXmlPart, part))
                        .Select(p => p.RelationshipId).FirstOrDefault();
                    sectPr.Append(new WpFooterReference
                    {
                        Type = type switch
                        {
                            "even" => WpHeaderFooterValues.Even,
                            "first" => WpHeaderFooterValues.First,
                            _ => WpHeaderFooterValues.Default,
                        },
                        Id = relId,
                    });
                }
            }

            if (meta is not null)
            {
                Emit(true, meta.Header, "odd");
                Emit(true, meta.HeaderEven, "even");
                Emit(true, meta.HeaderFirst, "first");
                Emit(false, meta.Footer, "odd");
                Emit(false, meta.FooterEven, "even");
                Emit(false, meta.FooterFirst, "first");
            }

            // Page geometry (DIPs → twips) so the section round-trips too.
            var w = document.PageWidth > 0 ? document.PageWidth : 816;
            var h = document.PageHeight > 0 ? document.PageHeight : 1056;
            var pad = document.PagePadding;
            static int Twips(double dips, double fallback = 96) =>
                (int)Math.Round((double.IsNaN(dips) || dips <= 0 ? fallback : dips) * 15);
            sectPr.Append(new WpPgSz { Width = (uint)(w * 15), Height = (uint)(h * 15) });
            sectPr.Append(new WpPgMar
            {
                Top = Twips(pad.Top), Bottom = Twips(pad.Bottom),
                Left = (uint)Twips(pad.Left), Right = (uint)Twips(pad.Right),
                Header = (uint)720, Footer = (uint)720, Gutter = 0,
            });
            if (meta?.DifferentFirstPage == true) sectPr.Append(new WpTitlePage());

            if (sectPr.HasChildren) mainPart.Document.Body!.Append(sectPr);
        }

        private static readonly System.Text.RegularExpressions.Regex HfToken = new(
            @"\{(PAGE|PAGES|NUMPAGES|DATE|TIME|TITLE)(?::([A-Za-z]+))?\}",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase |
            System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>One header/footer line → w:p with literal runs and w:fldSimple fields.</summary>
        private static WpParagraph HeaderFooterParagraph(string line, WFDoc? meta)
        {
            var para = new WpParagraph();
            var pos = 0;
            foreach (System.Text.RegularExpressions.Match m in HfToken.Matches(line))
            {
                if (m.Index > pos) para.Append(HfTextRun(line[pos..m.Index]));
                para.Append(HfField(m, meta));
                pos = m.Index + m.Length;
            }
            if (pos < line.Length) para.Append(HfTextRun(line[pos..]));
            if (!para.HasChildren) para.Append(new WpRun(new WpText(" ")));
            return para;
        }

        private static WpRun HfTextRun(string text) =>
            new(new WpText(text) { Space = SpaceProcessingModeValues.Preserve });

        private static OpenXmlElement HfField(System.Text.RegularExpressions.Match m, WFDoc? meta)
        {
            var name = m.Groups[1].Value.ToUpperInvariant();
            var fmt = m.Groups[2].Success ? m.Groups[2].Value : null;
            return name switch
            {
                "TITLE" => HfTextRun(meta?.Title ?? ""),
                _ => new WpSimpleField { Instruction = HfInstruction(name, fmt) },
            };
        }

        private static string HfInstruction(string name, string? fmt)
        {
            var instr = name switch
            {
                "PAGE" => " PAGE ",
                "PAGES" or "NUMPAGES" => " NUMPAGES ",
                "DATE" => " DATE ",
                "TIME" => " TIME ",
                _ => $" {name} ",
            };
            var sw = fmt?.ToLowerInvariant() switch
            {
                "lowerroman" => " \\* roman",
                "upperroman" => " \\* ROMAN",
                "lowerletter" => " \\* alphabetic",
                "upperletter" => " \\* ALPHABETIC",
                _ => "",
            };
            return instr.TrimEnd() + sw + " ";
        }

        /// <summary>
        /// Write comments.xml and return a paragraph → comment-id map.
        /// WriterForge anchors comments to whole paragraphs, so each mapped
        /// paragraph gets a commentRangeStart/End pair plus a reference run.
        /// </summary>
        private static Dictionary<Paragraph, List<string>>? WriteCommentsPart(
            MainDocumentPart mainPart, FlowDocument document, IReadOnlyList<WriterForge.Editor.Documents.CommentRecord> comments)
        {
            var paragraphs = BlockTree.AllParagraphs(document).ToList();
            var map = new Dictionary<Paragraph, List<string>>();
            var wpComments = new WpComments();
            var nextId = 1;

            // Object-anchored comments degrade to their containing paragraph —
            // Word comment ranges need run-level anchors we can't map cheaply.
            Dictionary<string, Paragraph>? objParas = null;
            if (comments.Any(c => c.ObjectId is not null))
            {
                objParas = new Dictionary<string, Paragraph>();
                foreach (var p in paragraphs)
                    foreach (var inline in p.Inlines)
                        CollectObjectParas(inline, p, objParas);
                CollectBlockObjectParas(document, objParas);
            }

            foreach (var c in comments)
            {
                var pi = c.ParagraphIndex;
                if (pi < 0 && c.ObjectId is not null && objParas is not null &&
                    objParas.TryGetValue(c.ObjectId, out var op))
                    pi = paragraphs.IndexOf(op);
                if (pi < 0 || pi >= paragraphs.Count) continue;
                var id = nextId++.ToString();
                var para = paragraphs[pi];
                if (!map.TryGetValue(para, out var ids)) map[para] = ids = new List<string>();
                ids.Add(id);

                var wc = new WpComment { Id = id, Author = c.Author, Date = DateTime.UtcNow };
                foreach (var line in (c.Text ?? "").Replace("\r\n", "\n").Split('\n'))
                {
                    var wp = new WpParagraph();
                    var run = new WpRun();
                    run.Append(new WpRunProperties());
                    run.Append(new WpText(line) { Space = SpaceProcessingModeValues.Preserve });
                    wp.Append(run);
                    wc.Append(wp);
                }
                wpComments.Append(wc);
            }

            static void CollectObjectParas(Inline inline, Paragraph p,
                Dictionary<string, Paragraph> map)
            {
                if (inline is InlineUIContainer c)
                {
                    var id = EditorTags.GetObjectId(c);
                    if (id is not null) map[id] = p;
                }
                else if (inline is Span s)
                    foreach (var child in s.Inlines) CollectObjectParas(child, p, map);
                else if (inline is Hyperlink h)
                    foreach (var child in h.Inlines) CollectObjectParas(child, p, map);
            }

            if (wpComments.HasChildren == false) return null;
            var part = mainPart.AddNewPart<WpCommentsPart>();
            part.Comments = wpComments;
            part.Comments.Save();
            return map;
        }

        /// <summary>
        /// Map object ids on block-level elements (BlockUIContainer, Table)
        /// to the nearest following paragraph — Word comment ranges need a
        /// paragraph anchor, so block-object comments degrade to it. Objects
        /// after the last paragraph fall back to the preceding one.
        /// </summary>
        private static void CollectBlockObjectParas(FlowDocument document,
            Dictionary<string, Paragraph> map)
        {
            var pending = new Queue<string>();
            Paragraph? last = null;

            void Flush(Paragraph p)
            {
                while (pending.Count > 0) map[pending.Dequeue()] = p;
                last = p;
            }

            void Walk(IEnumerable<Block> blocks)
            {
                foreach (var b in blocks)
                {
                    switch (b)
                    {
                        case Paragraph p:
                            Flush(p);
                            break;
                        case Section s:
                            Walk(s.Blocks);
                            break;
                        case List l:
                            foreach (var item in l.ListItems) Walk(item.Blocks);
                            break;
                        case Table t:
                            if (EditorTags.GetObjectId(t) is { } tableId) pending.Enqueue(tableId);
                            foreach (var group in t.RowGroups)
                            foreach (var row in group.Rows)
                            foreach (var cell in row.Cells)
                                Walk(cell.Blocks);
                            break;
                        case BlockUIContainer buc:
                            if (EditorTags.GetObjectId(buc) is { } id) pending.Enqueue(id);
                            break;
                    }
                }
            }
            Walk(document.Blocks);
            while (pending.Count > 0 && last is not null)
                map[pending.Dequeue()] = last;
        }

        /// <summary>
        /// Builds numbering.xml definitions for WPF lists so exported .docx
        /// files contain real Word lists (numPr) rather than literal markers.
        /// </summary>
        private sealed class NumberingState
        {
            private readonly MainDocumentPart _main;
            private NumberingDefinitionsPart? _part;
            private readonly List<WpAbstractNum> _abstracts = new();
            private readonly List<WpNumberingInstance> _instances = new();
            private int _nextAbstract = 1;
            private int _nextNum = 1;

            /// <summary>Paragraph → comment ids to wrap (set by <see cref="Export"/>).</summary>
            public Dictionary<Paragraph, List<string>>? CommentIds { get; set; }

            public NumberingState(MainDocumentPart main) => _main = main;

            /// <summary>The document part images/relationships are added to.</summary>
            public MainDocumentPart Part => _main;

            /// <summary>Create a hyperlink relationship; returns its r:id.</summary>
            public string AddHyperlinkId(string url)
            {
                var rel = _main.AddHyperlinkRelationship(new Uri(url, UriKind.Absolute), true);
                return rel.Id;
            }

            /// <summary>Register a list and return its numId (0 when unused).</summary>
            public int GetNumId(TextMarkerStyle markerStyle)
            {
                _part ??= _main.AddNewPart<NumberingDefinitionsPart>();
                var isBullet = markerStyle != TextMarkerStyle.Decimal;
                var abstractId = _nextAbstract++;
                var numId = _nextNum++;

                var abs = new WpAbstractNum { AbstractNumberId = abstractId };
                // Four levels, Word-style: numbered → decimal/lowerLetter/lowerRoman/decimal;
                // bullets → • ◦ ▪ · per level.
                for (var ilvl = 0; ilvl < 4; ilvl++)
                {
                    var lvl = new WpLevel { LevelIndex = ilvl };
                    lvl.Append(new WpStart { Val = 1 });
                    lvl.Append(new WpNumberFormat
                    {
                        Val = isBullet
                            ? WpNumberFormatValues.Bullet
                            : ilvl switch
                            {
                                1 => WpNumberFormatValues.LowerLetter,
                                2 => WpNumberFormatValues.LowerRoman,
                                _ => WpNumberFormatValues.Decimal,
                            },
                    });
                    lvl.Append(new WpLevelText
                    {
                        Val = isBullet
                            ? ilvl switch { 0 => "•", 1 => "◦", 2 => "▪", _ => "·" }
                            : $"%{ilvl + 1}.",
                    });
                    lvl.Append(new WpParagraphProperties
                    {
                        Indentation = new WpIndentation
                        {
                            Left = (720 + 360 * ilvl).ToString(),
                            Hanging = "360",
                        },
                    });
                    abs.Append(lvl);
                }
                _abstracts.Add(abs);

                var num = new WpNumberingInstance { NumberID = numId };
                num.Append(new WpAbstractNumId { Val = abstractId });
                _instances.Add(num);
                return numId;
            }

            /// <summary>Write abstract numbering before instances (schema order).</summary>
            public void CommitNumbering()
            {
                if (_part is null) return;
                var numbering = new WpNumbering();
                foreach (var a in _abstracts) numbering.Append(a);
                foreach (var n in _instances) numbering.Append(n);
                _part.Numbering = numbering;
                _part.Numbering.Save();
            }
        }

        private static void ExportBlock(Block block, OpenXmlComposite parent, NumberingState state, int listDepth = 0)
        {
            switch (block)
            {
                case Paragraph paragraph:
                    parent.AppendChild(ExportParagraph(paragraph, state));
                    break;
                case Section section:
                    foreach (var child in section.Blocks)
                        ExportBlock(child, parent, state, listDepth);
                    break;
                case List list:
                    var numId = state.GetNumId(list.MarkerStyle);
                    var ilvl = Math.Min(listDepth, 3);
                    foreach (var item in list.ListItems)
                    {
                        var first = true;
                        foreach (var child in item.Blocks)
                        {
                            if (child is Paragraph itemParagraph)
                                parent.AppendChild(ExportParagraph(itemParagraph, state, first ? numId : 0, ilvl));
                            else
                                ExportBlock(child, parent, state, child is List ? listDepth + 1 : listDepth);
                            first = false;
                        }
                    }
                    break;
                case WFTable table:
                    ExportTable(table, parent, state);
                    break;
                case BlockUIContainer buc when buc.Child is Controls.CodeBlockControl code:
                    ExportCodeBlock(code, parent);
                    break;
                case BlockUIContainer buc when ImageChild(buc.Child as DependencyObject) is { } blkImg:
                {
                    // Block-level image → own paragraph holding the drawing.
                    var bp = new WpParagraph();
                    ExportImageRun(blkImg, buc, bp, state);
                    parent.AppendChild(bp);
                    break;
                }
            }
        }

        /// <summary>WPF table → w:tbl with light borders; cell content reuses block export.</summary>
        private static void ExportTable(WFTable table, OpenXmlComposite parent, NumberingState state)
        {
            var rows = table.RowGroups.SelectMany(g => g.Rows).ToList();
            if (rows.Count == 0) return;
            var colCount = Math.Max(1, rows.Select(r => r.Cells.Count).DefaultIfEmpty(0).Max());
            var colWidth = Math.Max(500, 9360 / colCount);

            var tbl = new WpTbl();
            var tblPr = new WpTblPr(
                new WpTblWidth { Width = "5000", Type = WpTblWidthUnit.Pct },
                new WpTblBorders(
                    new DocumentFormat.OpenXml.Wordprocessing.TopBorder { Val = WfBorderValues.Single, Size = 4, Color = "BBBBBB" },
                    new DocumentFormat.OpenXml.Wordprocessing.BottomBorder { Val = WfBorderValues.Single, Size = 4, Color = "BBBBBB" },
                    new DocumentFormat.OpenXml.Wordprocessing.LeftBorder { Val = WfBorderValues.Single, Size = 4, Color = "BBBBBB" },
                    new DocumentFormat.OpenXml.Wordprocessing.RightBorder { Val = WfBorderValues.Single, Size = 4, Color = "BBBBBB" },
                    new DocumentFormat.OpenXml.Wordprocessing.InsideHorizontalBorder { Val = WfBorderValues.Single, Size = 4, Color = "BBBBBB" },
                    new DocumentFormat.OpenXml.Wordprocessing.InsideVerticalBorder { Val = WfBorderValues.Single, Size = 4, Color = "BBBBBB" }),
                new WfTableCellMargin(
                    new DocumentFormat.OpenXml.Wordprocessing.TopMargin { Width = "60", Type = WpTblWidthUnit.Dxa },
                    new DocumentFormat.OpenXml.Wordprocessing.BottomMargin { Width = "60", Type = WpTblWidthUnit.Dxa },
                    new DocumentFormat.OpenXml.Wordprocessing.LeftMargin { Width = "100", Type = WpTblWidthUnit.Dxa },
                    new DocumentFormat.OpenXml.Wordprocessing.RightMargin { Width = "100", Type = WpTblWidthUnit.Dxa }));
            // Word's table alt-text slot — decorative tables get an empty description.
            if (!EditorTags.GetObjectDecorative(table))
            {
                var desc = EditorTags.GetObjectAltText(table);
                if (!string.IsNullOrWhiteSpace(desc))
                    tblPr.Append(new DocumentFormat.OpenXml.Wordprocessing.TableDescription { Val = desc });
            }
            tbl.Append(tblPr);

            var grid = new WpTblGrid();
            for (var i = 0; i < colCount; i++)
                grid.Append(new WpGridCol { Width = colWidth.ToString() });
            tbl.Append(grid);

            foreach (var row in rows)
            {
                var tr = new WpTblRow();
                var ci = 0;
                foreach (var cell in row.Cells)
                {
                    var tc = new WpTblCell();
                    var tcPr = new WpTblCellPr(
                        new WpTblWidth { Width = colWidth.ToString(), Type = WpTblWidthUnit.Dxa });
                    if (CellShadingFill(cell) is { } fill)
                        tcPr.Append(new DocumentFormat.OpenXml.Wordprocessing.Shading
                        {
                            Val = DocumentFormat.OpenXml.Wordprocessing.ShadingPatternValues.Clear,
                            Fill = fill,
                        });
                    tc.Append(tcPr);
                    var wrote = false;
                    foreach (var block in cell.Blocks)
                    {
                        if (block is Paragraph cp)
                            tc.AppendChild(ExportParagraph(cp, state));
                        else if (block is Section cs)
                            foreach (var cb in cs.Blocks) ExportBlockToCell(cb, tc, state);
                        else
                            ExportBlockToCell(block, tc, state);
                        wrote = true;
                    }
                    if (!wrote) tc.AppendChild(new WpParagraph());
                    tr.Append(tc);
                    ci++;
                }
                for (; ci < colCount; ci++)
                {
                    var tc = new WpTblCell();
                    tc.Append(new WpTblCellPr(
                        new WpTblWidth { Width = colWidth.ToString(), Type = WpTblWidthUnit.Dxa }));
                    tc.AppendChild(new WpParagraph());
                    tr.Append(tc);
                }
                tbl.Append(tr);
            }
            parent.AppendChild(tbl);
        }

        /// <summary>Hex fill ("RRGGBB") for a cell's solid background, or null when unshaded.</summary>
        private static string? CellShadingFill(WFTableCell cell)
        {
            if (cell.Background is not SolidColorBrush { Color.A: > 0 } brush) return null;
            var c = brush.Color;
            return $"{c.R:X2}{c.G:X2}{c.B:X2}";
        }

        /// <summary>Export one block into a table cell (paragraphs, nested tables, lists flattened).</summary>
        private static void ExportBlockToCell(Block block, WpTblCell cell, NumberingState state)
        {
            switch (block)
            {
                case Paragraph p:
                    cell.AppendChild(ExportParagraph(p, state));
                    break;
                case Section s:
                    foreach (var b in s.Blocks) ExportBlockToCell(b, cell, state);
                    break;
                case List l:
                    foreach (var item in l.ListItems)
                        foreach (var b in item.Blocks) ExportBlockToCell(b, cell, state);
                    break;
                case WFTable t:
                    ExportTable(t, cell, state);
                    break;
                case BlockUIContainer buc when buc.Child is Controls.CodeBlockControl code:
                    ExportCodeBlock(code, cell);
                    break;
                case BlockUIContainer buc when ImageChild(buc.Child as DependencyObject) is { } cellImg:
                {
                    var bp = new WpParagraph();
                    ExportImageRun(cellImg, buc, bp, state);
                    cell.AppendChild(bp);
                    break;
                }
            }
        }

        /// <summary>Code listing → bordered single-cell table, one paragraph per line, Consolas.</summary>
        private static void ExportCodeBlock(Controls.CodeBlockControl code, OpenXmlComposite parent)
        {
            if (code.Caption.Length > 0)
            {
                var cap = new WpParagraph();
                var capRun = new WpRun();
                capRun.Append(new WpRunProperties(
                    new WpItalic(),
                    new WpColor { Val = "595959" },
                    new WpFontSize { Val = "20" }));
                capRun.Append(new WpText(code.Caption) { Space = SpaceProcessingModeValues.Preserve });
                cap.Append(capRun);
                parent.Append(cap);
            }

            var tbl = new DocumentFormat.OpenXml.Wordprocessing.Table();
            var tblPr = new DocumentFormat.OpenXml.Wordprocessing.TableProperties(
                new DocumentFormat.OpenXml.Wordprocessing.TableWidth { Width = "5000", Type = DocumentFormat.OpenXml.Wordprocessing.TableWidthUnitValues.Pct },
                new DocumentFormat.OpenXml.Wordprocessing.TableBorders(
                    new DocumentFormat.OpenXml.Wordprocessing.TopBorder { Val = DocumentFormat.OpenXml.Wordprocessing.BorderValues.Single, Size = 4, Color = "BBBBBB" },
                    new DocumentFormat.OpenXml.Wordprocessing.BottomBorder { Val = DocumentFormat.OpenXml.Wordprocessing.BorderValues.Single, Size = 4, Color = "BBBBBB" },
                    new DocumentFormat.OpenXml.Wordprocessing.LeftBorder { Val = DocumentFormat.OpenXml.Wordprocessing.BorderValues.Single, Size = 4, Color = "BBBBBB" },
                    new DocumentFormat.OpenXml.Wordprocessing.RightBorder { Val = DocumentFormat.OpenXml.Wordprocessing.BorderValues.Single, Size = 4, Color = "BBBBBB" },
                    new DocumentFormat.OpenXml.Wordprocessing.InsideHorizontalBorder { Val = DocumentFormat.OpenXml.Wordprocessing.BorderValues.Single, Size = 4, Color = "BBBBBB" },
                    new DocumentFormat.OpenXml.Wordprocessing.InsideVerticalBorder { Val = DocumentFormat.OpenXml.Wordprocessing.BorderValues.Single, Size = 4, Color = "BBBBBB" }),
                new DocumentFormat.OpenXml.Wordprocessing.TableCellMargin(
                    new DocumentFormat.OpenXml.Wordprocessing.TopMargin { Width = "60", Type = DocumentFormat.OpenXml.Wordprocessing.TableWidthUnitValues.Dxa },
                    new DocumentFormat.OpenXml.Wordprocessing.BottomMargin { Width = "60", Type = DocumentFormat.OpenXml.Wordprocessing.TableWidthUnitValues.Dxa },
                    new DocumentFormat.OpenXml.Wordprocessing.LeftMargin { Width = "100", Type = DocumentFormat.OpenXml.Wordprocessing.TableWidthUnitValues.Dxa },
                    new DocumentFormat.OpenXml.Wordprocessing.RightMargin { Width = "100", Type = DocumentFormat.OpenXml.Wordprocessing.TableWidthUnitValues.Dxa }),
                new DocumentFormat.OpenXml.Wordprocessing.Shading { Val = DocumentFormat.OpenXml.Wordprocessing.ShadingPatternValues.Clear, Fill = "F7F7F7" });
            tbl.Append(tblPr);
            tbl.Append(new DocumentFormat.OpenXml.Wordprocessing.TableGrid(
                new DocumentFormat.OpenXml.Wordprocessing.GridColumn { Width = "9000" }));

            var cell = new DocumentFormat.OpenXml.Wordprocessing.TableCell();
            var cellPr = new DocumentFormat.OpenXml.Wordprocessing.TableCellProperties(
                new DocumentFormat.OpenXml.Wordprocessing.TableCellWidth { Width = "9000", Type = DocumentFormat.OpenXml.Wordprocessing.TableWidthUnitValues.Dxa });
            cell.Append(cellPr);

            var lines = code.Text.Replace("\r\n", "\n").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var p = new WpParagraph();
                var pPr = new WpParagraphProperties(
                    new DocumentFormat.OpenXml.Wordprocessing.SpacingBetweenLines { Line = "240", LineRule = DocumentFormat.OpenXml.Wordprocessing.LineSpacingRuleValues.Auto });
                p.Append(pPr);
                var run = new WpRun();
                var rPr = new WpRunProperties(
                    new WpRunFonts { Ascii = "Consolas", HighAnsi = "Consolas" },
                    new WpFontSize { Val = "18" },
                    new WpColor { Val = code.Theme == "dark" ? "D4D4D4" : "1A1A1A" });
                run.Append(rPr);
                var text = lines[i];
                if (code.ShowLineNumbers)
                {
                    var numRun = new WpRun(new WpRunProperties(
                        new WpRunFonts { Ascii = "Consolas", HighAnsi = "Consolas" },
                        new WpFontSize { Val = "18" },
                        new WpColor { Val = "888888" }),
                        new WpText($"{i + 1,4}  ") { Space = SpaceProcessingModeValues.Preserve });
                    p.Append(numRun);
                }
                run.Append(new WpText(text) { Space = SpaceProcessingModeValues.Preserve });
                p.Append(run);
                cell.Append(p);
            }

            var row = new DocumentFormat.OpenXml.Wordprocessing.TableRow(cell);
            tbl.Append(row);
            parent.Append(tbl);
        }

        private static WpParagraph ExportParagraph(Paragraph paragraph, NumberingState state, int numId = 0, int ilvl = 0)
        {
            var wp = new WpParagraph();
            var pPr = new WpParagraphProperties();

            var styleId = MapStyleKey(EditorTags.GetStyleKey(paragraph), paragraph);
            if (styleId is not null)
                pPr.Append(new WpParagraphStyleId { Val = styleId });

            if (numId > 0)
            {
                pPr.Append(new WpNumberingProperties
                {
                    NumberingId = new WpNumberingId { Val = numId },
                    NumberingLevelReference = new WpNumberingLevelReference { Val = ilvl },
                });
            }

            var alignment = paragraph.TextAlignment switch
            {
                TextAlignment.Center => WpAlignment.Center,
                TextAlignment.Right => WpAlignment.Right,
                TextAlignment.Justify => WpAlignment.Both,
                _ => WpAlignment.Left,
            };
            pPr.Append(new WpJustification { Val = alignment });
            wp.Append(pPr);

            // Whole-paragraph comment anchors → commentRangeStart/End + reference runs.
            var cids = state.CommentIds is not null &&
                       state.CommentIds.TryGetValue(paragraph, out var ids) ? ids : null;
            if (cids is not null)
                foreach (var id in cids)
                    wp.AppendChild(new WpCommentRangeStart { Id = id });

            // Bibliography-entry paragraphs carry their field kind on the
            // Paragraph tag; wrap the whole entry in a complex Word field so
            // the marker survives a .docx round-trip (see ImportInlineChildren).
            var bibArg = EditorTags.GetFieldKind(paragraph) == "bibentry"
                ? EditorTags.GetFieldArg(paragraph) : null;
            var wrapBibEntry = !string.IsNullOrEmpty(bibArg);
            if (wrapBibEntry)
            {
                wp.AppendChild(WfFieldDelimiter(WpFieldCharValues.Begin));
                wp.AppendChild(WfFieldInstructionRun(WfFieldInstruction("bibentry", bibArg!)));
                wp.AppendChild(WfFieldDelimiter(WpFieldCharValues.Separate));
            }

            foreach (var inline in paragraph.Inlines)
                ExportInline(inline, wp, state);

            if (wrapBibEntry)
                wp.AppendChild(WfFieldDelimiter(WpFieldCharValues.End));

            if (cids is not null)
                foreach (var id in cids)
                {
                    wp.AppendChild(new WpCommentRangeEnd { Id = id });
                    var refRun = new WpRun();
                    refRun.Append(new WpCommentReference { Id = id });
                    wp.AppendChild(refRun);
                }

            return wp;
        }

        /// <summary>Export one inline (run, hyperlink, span, line break, content control).</summary>
        private static void ExportInline(Inline inline, OpenXmlComposite parent, NumberingState state)
        {
            switch (inline)
            {
                case Run r:
                    ExportPossiblyFieldedRun(r, parent);
                    break;
                case LineBreak:
                    parent.AppendChild(new WpRun(new WpBreak()));
                    break;
                case Hyperlink link:
                    ExportHyperlink(link, parent, state);
                    break;
                case Span span:
                    foreach (var nested in span.Inlines) ExportInline(nested, parent, state);
                    break;
                case InlineUIContainer c:
                    if (c.Child is System.Windows.Controls.Image docImg)
                        ExportImageRun(docImg, c, parent, state);
                    else
                        ExportContentControl(c, parent);
                    break;
            }
        }

        private static void ExportHyperlink(Hyperlink link, OpenXmlComposite parent, NumberingState state)
        {
            var url = link.NavigateUri?.ToString();
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out _))
            {
                foreach (var nested in link.Inlines) ExportInline(nested, parent, state);
                return;
            }
            var hl = new WpHyperlink { Id = state.AddHyperlinkId(url) };
            foreach (var nested in link.Inlines) ExportInline(nested, hl, state);
            parent.AppendChild(hl);
        }

        /// <summary>Inline UI content control → w:sdtRun carrying alias/tag and the current value.</summary>
        private static void ExportContentControl(InlineUIContainer container, OpenXmlComposite parent)
        {
            var root = ContentControlService.FindRoot(container.Child as DependencyObject);
            if (root is null || ControlProps.Get(root) is not { } props) return;

            var sdt = new WpSdtRun();
            var pr = new WpSdtPr();
            if (props.Title.Length > 0) pr.Append(new WpSdtAlias { Val = props.Title });
            if (props.Tag.Length > 0) pr.Append(new WpSdtTag { Val = props.Tag });
            pr.Append(new WpSdtId { Val = _sdtIdCounter++ });

            if ((props.Kind == ControlKind.ComboBox || props.Kind == ControlKind.DropDown) && props.Items.Length > 0)
            {
                OpenXmlCompositeElement list = props.Kind == ControlKind.ComboBox
                    ? new WpComboBox() : new WpDropDownList();
                foreach (var item in props.Items.Split('|', StringSplitOptions.RemoveEmptyEntries))
                    list.Append(new WpListItem { DisplayText = item, Value = item });
                pr.Append(list);
            }
            sdt.Append(pr);

            var value = ContentControlService.ReadValue(root) ?? "";
            var content = new WpSdtContentRun();
            var run = new WpRun();
            run.Append(new WpText(value) { Space = SpaceProcessingModeValues.Preserve });
            content.Append(run);
            sdt.Append(content);
            parent.AppendChild(sdt);
        }

        private static int _sdtIdCounter = 1;
        private static int _imageIdCounter = 1;

        /// <summary>
        /// Export an image as a w:drawing (wp:inline) with an image part and
        /// wp:docPr@descr carrying the alt text — Word's native alt-text slot,
        /// so accessibility metadata round-trips through .docx.
        /// </summary>
        private static void ExportImageRun(
            System.Windows.Controls.Image img, DependencyObject unit,
            OpenXmlComposite parent, NumberingState state)
        {
            if (img.Source is not System.Windows.Media.Imaging.BitmapSource bmp) return;
            var png = ImageStore.PngBytes(bmp);
            if (png is null) return;

            var part = state.Part.AddImagePart(ImagePartType.Png);
            using (var stream = part.GetStream(FileMode.Create))
                stream.Write(png, 0, png.Length);
            var relId = state.Part.GetIdOfPart(part);

            // Size in EMU (1 DIP = 9525 EMU); fall back to natural pixels.
            var w = !double.IsNaN(img.Width) ? img.Width : bmp.PixelWidth;
            var h = !double.IsNaN(img.Height) ? img.Height : bmp.PixelHeight;
            if (!double.IsNaN(img.MaxWidth) && img.MaxWidth > 0 && w > img.MaxWidth)
            { h *= img.MaxWidth / w; w = img.MaxWidth; }
            if (!double.IsNaN(img.MaxHeight) && img.MaxHeight > 0 && h > img.MaxHeight)
            { w *= img.MaxHeight / h; h = img.MaxHeight; }

            var id = _imageIdCounter++;
            var alt = EditorTags.GetObjectAltText(unit);
            var decorative = EditorTags.GetObjectDecorative(unit);
            var descr = decorative ? "" : alt ?? "";

            var inline = new WpDrInline();
            inline.Append(new WpDrExtent { Cx = (int)(w * 9525), Cy = (int)(h * 9525) });
            var docPr = new WpDrDocProps
            {
                Id = (uint)id,
                Name = $"Picture {id}",
                Description = descr,
            };
            // descr="" can't distinguish decorative from undescribed, so mark
            // decorative images with a namespaced extension attribute.
            if (decorative)
            {
                docPr.AddNamespaceDeclaration("wf", WfExtNs);
                docPr.SetAttribute(new OpenXmlAttribute("wf", "decorative", WfExtNs, "1"));
            }
            inline.Append(docPr);

            var pic = new APic();
            pic.Append(new APicNv(
                new APicCNv { Id = (uint)id, Name = $"Picture {id}", Description = descr },
                new APicCNvPr()));
            pic.Append(new APicBlipFill(new ABlip { Embed = relId }));
            pic.Append(new APicSpPr());

            var graphicData = new AGraphicData
            {
                Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture",
            };
            graphicData.Append(pic);
            inline.Append(new AGraphic(graphicData));

            var run = new WpRun();
            run.Append(new WpDrawing(inline));
            parent.AppendChild(run);
        }

        /// <summary>The Image inside an InlineUIContainer/BlockUIContainer child, if any.</summary>
        private static System.Windows.Controls.Image? ImageChild(DependencyObject? unitChild)
        {
            if (unitChild is System.Windows.Controls.Image img) return img;
            if (unitChild is System.Windows.Controls.Border { Child: System.Windows.Controls.Image bimg })
                return bimg;
            return null;
        }

        private static string? MapStyleKey(string? key, Paragraph paragraph)
        {
            if (key is not null)
            {
                if (key.StartsWith("StyleHeading", StringComparison.Ordinal) &&
                    int.TryParse(key["StyleHeading".Length..], out var hl) &&
                    hl is >= 1 and <= 9)
                    return $"Heading{hl}";
                return key switch
                {
                    "StyleQuote" => "Quote",
                    "StyleCaption" => "Caption",
                    _ => null,
                };
            }

            // Fallback: infer heading level from direct formatting.
            var firstRun = EnumerateRuns(paragraph.Inlines).OfType<Run>().FirstOrDefault();
            if (firstRun is not null &&
                firstRun.FontWeight == FontWeights.Bold &&
                firstRun.FontSize >= 16)
            {
                return firstRun.FontSize >= 23 ? "Heading1" : firstRun.FontSize >= 19 ? "Heading2" : "Heading3";
            }
            return null;
        }

        private static WpRun ExportRun(Run run)
        {
            var wpRun = new WpRun();
            var rPr = new WpRunProperties();

            if (run.FontWeight == FontWeights.Bold) rPr.Append(new WpBold());
            if (run.FontStyle == FontStyles.Italic) rPr.Append(new WpItalic());

            var decorations = GetRealDecorations(run);
            var hasUnderline = decorations.Any(d => d.Location == TextDecorationLocation.Underline);
            var hasStrike = decorations.Any(d => d.Location == TextDecorationLocation.Strikethrough);
            if (hasUnderline) rPr.Append(new WpUnderline { Val = WpUnderlineValues.Single });
            if (hasStrike) rPr.Append(new WpStrike());

            if (run.BaselineAlignment == BaselineAlignment.Superscript)
                rPr.Append(new WpVerticalTextAlignment { Val = WpVerticalPositionValues.Superscript });
            else if (run.BaselineAlignment == BaselineAlignment.Subscript)
                rPr.Append(new WpVerticalTextAlignment { Val = WpVerticalPositionValues.Subscript });

            if (!string.IsNullOrEmpty(run.FontFamily?.Source))
                rPr.Append(new WpRunFonts { Ascii = run.FontFamily.Source, HighAnsi = run.FontFamily.Source });

            if (run.FontSize > 0)
                rPr.Append(new WpFontSize { Val = ((int)(run.FontSize * 2)).ToString() });

            if (run.Foreground is SolidColorBrush brush)
                rPr.Append(new WpColor { Val = brush.Color.ToString().TrimStart('#') });

            if (rPr.HasChildren) wpRun.Append(rPr);
            wpRun.Append(new WpText(run.Text) { Space = SpaceProcessingModeValues.Preserve });
            return wpRun;
        }

        // ---------- WF reference fields (cite / xref / bibentry) ----------

        /// <summary>
        /// Runs tagged as live reference fields ("cite"/"xref") are wrapped in
        /// a complex Word field whose instruction carries the WF field kind
        /// and argument, so the metadata survives a .docx round-trip. Word
        /// displays the cached result text and ignores the unknown
        /// <c>WFFIELD</c> instruction; untagged runs export unchanged.
        /// </summary>
        private static void ExportPossiblyFieldedRun(Run run, OpenXmlComposite parent)
        {
            var kind = EditorTags.GetFieldKind(run);
            var arg = EditorTags.GetFieldArg(run);
            if ((kind is "cite" or "xref") && !string.IsNullOrEmpty(arg))
            {
                parent.AppendChild(WfFieldDelimiter(WpFieldCharValues.Begin));
                parent.AppendChild(WfFieldInstructionRun(WfFieldInstruction(kind, arg)));
                parent.AppendChild(WfFieldDelimiter(WpFieldCharValues.Separate));
                parent.AppendChild(ExportRun(run));
                parent.AppendChild(WfFieldDelimiter(WpFieldCharValues.End));
            }
            else
            {
                parent.AppendChild(ExportRun(run));
            }
        }

        /// <summary>
        /// Field instruction for a WF reference field, e.g.
        /// <c> WFFIELD cite "smith2020" </c>. Embedded quotes are doubled so
        /// <see cref="WfFieldInstrRegex"/> can recover them losslessly.
        /// </summary>
        private static string WfFieldInstruction(string kind, string arg) =>
            $" WFFIELD {kind} \"{arg.Replace("\"", "\"\"")}\" ";

        private static WpRun WfFieldDelimiter(WpFieldCharValues type) =>
            new(new WpFieldChar { FieldCharType = type });

        private static WpRun WfFieldInstructionRun(string instruction) =>
            new(new WpFieldCode(instruction) { Space = SpaceProcessingModeValues.Preserve });

        /// <summary>Text decorations excluding spell/grammar proof underlines.</summary>
        private static IEnumerable<TextDecoration> GetRealDecorations(Run run)
        {
            if (run.GetValue(Inline.TextDecorationsProperty) is not TextDecorationCollection decorations)
                yield break;
            foreach (var d in decorations)
                if (!ProofDecorations.IsProof(d))
                    yield return d;
        }

        // ---------- Import ----------

        /// <summary>State collected while walking a .docx (numbering, comments).</summary>
        private sealed class ImportState
        {
            public required MainDocumentPart Main { get; init; }
            /// <summary>Paragraph → (numId, ilvl) for real Word lists.</summary>
            public readonly Dictionary<Paragraph, (int NumId, int Ilvl)> ParaNums = new();
            /// <summary>Paragraph → comment ids anchored on it.</summary>
            public readonly Dictionary<Paragraph, List<string>> ParaCommentIds = new();
            /// <summary>Word comment id → (author, text).</summary>
            public readonly Dictionary<string, (string Author, string Text)> WordComments = new();
            /// <summary>numId → resolved marker style (cached).</summary>
            public readonly Dictionary<int, TextMarkerStyle> NumStyles = new();
            /// <summary>styleId → w:style element (styles.xml).</summary>
            public readonly Dictionary<string, WpStyle> Styles = new();
            /// <summary>Theme typefaces: "major" | "minor" → font name.</summary>
            public readonly Dictionary<string, string> ThemeFonts = new();
            /// <summary>styles.xml docDefaults run/paragraph properties.</summary>
            public OpenXmlElement? DocDefaultRunProps;
            public OpenXmlElement? DocDefaultParaProps;
            /// <summary>Paragraph style marked w:default="1" (Word's implicit Normal).</summary>
            public string? DefaultParagraphStyleId;
        }

        public static FlowDocument Import(string path, WFDoc? meta = null)
        {
            using var wordDoc = WordprocessingDocument.Open(path, false);
            var mainPart = wordDoc.MainDocumentPart;
            var body = mainPart?.Document?.Body
                ?? throw new InvalidDataException("The .docx file has no document body.");

            var state = new ImportState { Main = mainPart };
            LoadWordComments(mainPart, state);
            LoadWordStyles(mainPart, state);

            var document = new FlowDocument();
            var section = new Section();
            document.Blocks.Add(section);

            var imported = new List<Block>();
            ImportBlocks(body, imported, state);
            ApplySectionProperties(body, document);

            foreach (var block in ArrangeBlocks(imported, state))
                section.Blocks.Add(block);

            ApplyImportedComments(document, state, meta);
            if (meta is not null) ImportHeaderFooters(wordDoc, mainPart, body, meta);
            return document;
        }

        // ---------- Header/footer import ----------

        /// <summary>
        /// Read header/footer parts referenced by the body sectPr back into
        /// metadata templates ({PAGE}/{PAGES}/{DATE}/{TIME} tokens), plus the
        /// even/odd and first-page variant flags.
        /// </summary>
        private static void ImportHeaderFooters(
            WordprocessingDocument wordDoc, MainDocumentPart mainPart,
            OpenXmlCompositeElement body, WFDoc meta)
        {
            var sectPr = body.Elements<WpSectPr>().LastOrDefault();
            if (sectPr is not null)
            {
                foreach (var hr in sectPr.Elements<WpHeaderReference>())
                {
                    var hp = mainPart.Parts
                        .Where(p => p.RelationshipId == hr.Id?.Value)
                        .Select(p => p.OpenXmlPart).OfType<WpHeaderPart>().FirstOrDefault();
                    if (hp?.Header is { } h)
                        SetHeaderSlot(meta, HfSlotName(hr.Type?.InnerText), true, HeaderFooterText(h));
                }
                foreach (var fr in sectPr.Elements<WpFooterReference>())
                {
                    var fp = mainPart.Parts
                        .Where(p => p.RelationshipId == fr.Id?.Value)
                        .Select(p => p.OpenXmlPart).OfType<WpFooterPart>().FirstOrDefault();
                    if (fp?.Footer is { } f)
                        SetHeaderSlot(meta, HfSlotName(fr.Type?.InnerText), false, HeaderFooterText(f));
                }
                if (sectPr.Elements<WpTitlePage>().Any()) meta.DifferentFirstPage = true;
            }

            var settings = wordDoc.Parts
                .Select(p => p.OpenXmlPart)
                .OfType<DocumentSettingsPart>()
                .FirstOrDefault()?.Settings;
            if (settings?.Elements<WpEvenAndOddHeaders>().Any() == true)
                meta.DifferentOddEven = true;
        }

        private static string HfSlotName(string? type) => type?.ToLowerInvariant() switch
        {
            "even" => "even",
            "first" => "first",
            _ => "odd",
        };

        private static void SetHeaderSlot(WFDoc meta, string slot, bool isHeader, string text)
        {
            if (isHeader)
            {
                if (slot == "even") meta.HeaderEven = text;
                else if (slot == "first") meta.HeaderFirst = text;
                else meta.Header = text;
            }
            else
            {
                if (slot == "even") meta.FooterEven = text;
                else if (slot == "first") meta.FooterFirst = text;
                else meta.Footer = text;
            }
        }

        /// <summary>Flatten a header/footer part into a WF template with {…} field tokens.</summary>
        private static string HeaderFooterText(OpenXmlElement root)
        {
            var sb = new System.Text.StringBuilder();
            var first = true;
            foreach (var para in root.Elements<WpParagraph>())
            {
                if (!first) sb.Append('\n');
                first = false;
                var state = new HfParseState();
                CollectHfInline(para, state);
                sb.Append(state.Text.ToString().TrimEnd());
            }
            return sb.ToString();
        }

        /// <summary>Field-parse state for one header/footer paragraph.</summary>
        private sealed class HfParseState
        {
            public readonly System.Text.StringBuilder Text = new();
            public readonly System.Text.StringBuilder Instr = new();
            public readonly System.Text.StringBuilder Result = new();
            public bool InField, CollectingInstr, SkippingResult;
        }

        private static void CollectHfInline(OpenXmlElement el, HfParseState s)
        {
            foreach (var child in el.ChildElements)
            {
                switch (child)
                {
                    case WpText t:
                        (s.SkippingResult ? s.Result : s.Text).Append(t.Text);
                        break;
                    case WpTab _:
                        (s.SkippingResult ? s.Result : s.Text).Append('\t');
                        break;
                    case WpSimpleField sf:
                        if (HfInstrToToken(sf.Instruction?.Value) is { } tok) s.Text.Append(tok);
                        else s.Text.Append(sf.InnerText);
                        break;
                    case WpFieldChar fc:
                        // SDK 3.x: FieldCharValues is a struct — InnerText
                        // carries "begin"/"separate"/"end", ToString() doesn't.
                        switch (fc.FieldCharType?.InnerText?.ToLowerInvariant())
                        {
                            case "begin":
                                s.InField = true; s.CollectingInstr = true;
                                s.Instr.Clear(); s.Result.Clear();
                                break;
                            case "separate":
                                s.CollectingInstr = false; s.SkippingResult = true;
                                break;
                            case "end":
                                var tok2 = HfInstrToToken(s.Instr.ToString());
                                s.Text.Append(tok2 ?? s.Result.ToString());
                                s.InField = false; s.SkippingResult = false;
                                break;
                        }
                        break;
                    case WpFieldCode code when s.CollectingInstr:
                        s.Instr.Append(code.Text);
                        break;
                    default:
                        CollectHfInline(child, s);
                        break;
                }
            }
        }

        /// <summary>Word field instruction → WF token; null = unmapped (caller keeps cached result).</summary>
        private static string? HfInstrToToken(string? instr)
        {
            if (string.IsNullOrWhiteSpace(instr)) return null;
            var parts = instr.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return null;
            var name = parts[0].ToUpperInvariant();
            var fmtSwitch = parts.Skip(1)
                .Select((p, i) => (p, i))
                .Where(x => x.p.StartsWith("\\*", StringComparison.Ordinal))
                .Select(x => parts.ElementAtOrDefault(x.i + 1))
                .FirstOrDefault();
            return name switch
            {
                "NUMPAGES" => "{PAGES}",
                "PAGE" => fmtSwitch switch
                {
                    "roman" => "{PAGE:lowerRoman}",
                    "ROMAN" => "{PAGE:upperRoman}",
                    "alphabetic" => "{PAGE:lowerLetter}",
                    "ALPHABETIC" => "{PAGE:upperLetter}",
                    _ => "{PAGE}",
                },
                "DATE" => "{DATE}",
                "TIME" => "{TIME}",
                _ => null,
            };
        }

        /// <summary>Import block-level children (paragraphs, tables, sdt wrappers) in order.</summary>
        private static void ImportBlocks(OpenXmlElement parent, List<Block> output, ImportState state)
        {
            foreach (var el in parent.ChildElements)
            {
                switch (el)
                {
                    case WpParagraph wp:
                        output.Add(ImportParagraph(wp, state));
                        break;
                    case WpTbl tbl:
                        if (ImportTable(tbl, state) is { } t) output.Add(t);
                        break;
                    case WpDeleted or WpMoveFrom:
                        // Block-level deleted/moved-away content: keep hidden.
                        break;
                    case WpInserted or WpMoveTo:
                        // Block-level inserted/moved-in content: import normally.
                        ImportBlocks(el, output, state);
                        break;
                    case OpenXmlElement composite:
                        // w:sdt / w:sdtContent and other transparent wrappers
                        ImportBlocks(composite, output, state);
                        break;
                }
            }
        }

        /// <summary>w:tbl → WPF Table; cell content reuses the block importer.</summary>
        private static WFTable? ImportTable(WpTbl tbl, ImportState state)
        {
            var rows = tbl.Elements<WpTblRow>().ToList();
            if (rows.Count == 0) return null;

            var table = new WFTable();
            // w:tblDescription → object alt text (empty string = decorative in Word).
            var desc = tbl.GetFirstChild<DocumentFormat.OpenXml.Wordprocessing.TableProperties>()
                ?.GetFirstChild<DocumentFormat.OpenXml.Wordprocessing.TableDescription>()
                ?.Val?.Value;
            if (desc is not null)
            {
                EditorTags.SetObjectAltText(table, desc.Length > 0 ? desc : null);
                EditorTags.SetObjectDecorative(table, desc.Length == 0);
            }
            var gridCols = tbl.Elements<WpTblGrid>().FirstOrDefault()
                ?.Elements<WpGridCol>().ToList();
            if (gridCols is { Count: > 0 })
            {
                foreach (var gc in gridCols)
                {
                    var w = double.TryParse(gc.Width?.Value, out var tw) ? tw : 0;
                    table.Columns.Add(new TableColumn
                    {
                        Width = w > 0 ? new GridLength(w / 15.0) : new GridLength(1, GridUnitType.Star),
                    });
                }
            }

            var group = new WFTableRowGroup();
            foreach (var wr in rows)
            {
                var wrow = new WFTableRow();
                foreach (var wtc in wr.Elements<WpTblCell>())
                {
                    var wcell = new WFTableCell();
                    // w:shd@fill → cell background (solid hex colours only;
                    // theme references and "auto" are ignored).
                    var fill = wtc.TableCellProperties
                        ?.GetFirstChild<DocumentFormat.OpenXml.Wordprocessing.Shading>()
                        ?.Fill?.Value;
                    if (fill is { Length: >= 6 } &&
                        !fill.Equals("auto", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            var hex = fill.StartsWith('#') ? fill : "#" + fill;
                            if (hex.Length == 7 && hex.Skip(1).All(Uri.IsHexDigit))
                            {
                                var brush = new SolidColorBrush(
                                    (Color)ColorConverter.ConvertFromString(hex));
                                brush.Freeze();
                                wcell.Background = brush;
                            }
                        }
                        catch { /* unparseable fill — leave cell unshaded */ }
                    }
                    var cellBlocks = new List<Block>();
                    ImportBlocks(wtc, cellBlocks, state);
                    foreach (var b in cellBlocks) wcell.Blocks.Add(b);
                    if (wcell.Blocks.Count == 0) wcell.Blocks.Add(new Paragraph());
                    wrow.Cells.Add(wcell);
                }
                if (wrow.Cells.Count > 0) group.Rows.Add(wrow);
            }
            if (group.Rows.Count == 0) return null;
            table.RowGroups.Add(group);
            return table;
        }

        /// <summary>Body section properties → FlowDocument page size and margins (twips → DIPs).</summary>
        private static void ApplySectionProperties(OpenXmlCompositeElement body, FlowDocument document)
        {
            var sectPr = body.Elements<WpSectPr>().FirstOrDefault();
            if (sectPr is null) return;
            if (sectPr.Elements<WpPgSz>().FirstOrDefault() is { } pgSz)
            {
                var w = pgSz.Width?.Value ?? 0;
                var h = pgSz.Height?.Value ?? 0;
                if (w > 0) document.PageWidth = w / 15.0;
                if (h > 0) document.PageHeight = h / 15.0;
            }
            if (sectPr.Elements<WpPgMar>().FirstOrDefault() is { } pgMar)
            {
                // PageMargin values are twips; 1 twip = 1/15 DIP.
                static double Mar(double? v) => v is > 0 ? v.Value / 15.0 : 96;
                document.PagePadding = new Thickness(
                    Mar(pgMar.Left?.Value), Mar(pgMar.Top?.Value),
                    Mar(pgMar.Right?.Value), Mar(pgMar.Bottom?.Value));
            }
        }

        /// <summary>Read word/comments.xml into the import state.</summary>
        private static void LoadWordComments(MainDocumentPart mainPart, ImportState state)
        {
            var part = mainPart.GetPartsOfType<WpCommentsPart>().FirstOrDefault();
            if (part?.Comments is null) return;
            foreach (var c in part.Comments.Elements<WpComment>())
            {
                if (c.Id?.Value is not { } id) continue;
                var author = c.Author?.Value ?? "";
                var lines = c.Elements<WpParagraph>()
                    .Select(wp => string.Concat(wp.Descendants<DocumentFormat.OpenXml.Wordprocessing.Text>().Select(t => t.Text)));
                state.WordComments[id] = (author, string.Join("\n", lines).Trim());
            }
        }

        /// <summary>Turn captured comment anchors into WF CommentRecords on the metadata.</summary>
        private static void ApplyImportedComments(FlowDocument document, ImportState state, WFDoc? meta)
        {
            if (meta is null || state.ParaCommentIds.Count == 0 || state.WordComments.Count == 0) return;
            var ordinals = BlockTree.AllParagraphs(document)
                .Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i);
            var records = new List<WriterForge.Editor.Documents.CommentRecord>();
            var seen = new HashSet<(int Para, string Id)>();
            foreach (var (para, ids) in state.ParaCommentIds)
            {
                if (!ordinals.TryGetValue(para, out var idx)) continue;
                foreach (var id in ids)
                {
                    if (!state.WordComments.TryGetValue(id, out var wc) || !seen.Add((idx, id))) continue;
                    records.Add(new WriterForge.Editor.Documents.CommentRecord
                    {
                        ParagraphIndex = idx, Author = wc.Author, Text = wc.Text,
                    });
                }
            }
            if (records.Count > 0) meta.Comments = records;
        }

        private static readonly Regex ListMarkerPattern =
            new(@"^\s*([•·▪◦]|\d{1,3}[.)])(\s+)", RegexOptions.Compiled);

        /// <summary>
        /// Arrange imported blocks: real Word lists (numPr) and literal-marker
        /// paragraphs become List blocks; tables and other blocks pass through.
        /// </summary>
        private static IEnumerable<Block> ArrangeBlocks(List<Block> items, ImportState state)
        {
            var result = new List<Block>();
            List? literal = null;
            TextMarkerStyle? literalStyle = null;
            var numStack = new List<List>();
            var numStackId = -1;

            void FlushLiteral()
            {
                if (literal is not null) result.Add(literal);
                literal = null;
                literalStyle = null;
            }
            void FlushNumbered()
            {
                numStack.Clear();
                numStackId = -1;
            }
            void FlushAll() { FlushLiteral(); FlushNumbered(); }

            void AddNumbered(Paragraph p, int numId, int ilvl)
            {
                FlushLiteral();
                if (numStackId != numId) { FlushNumbered(); numStackId = numId; }
                var style = ResolveNumStyle(state, numId);
                var depth = Math.Min(ilvl, 3);

                // Ensure a list exists at every level down to `depth`.
                while (numStack.Count <= depth)
                {
                    var nl = new List { MarkerStyle = style };
                    if (numStack.Count == 0)
                    {
                        result.Add(nl);
                    }
                    else
                    {
                        var parent = numStack[^1];
                        var holder = parent.ListItems.LastOrDefault();
                        if (holder is null)
                        {
                            holder = new ListItem();
                            holder.Blocks.Add(new Paragraph());
                            parent.ListItems.Add(holder);
                        }
                        holder.Blocks.Add(nl);
                    }
                    numStack.Add(nl);
                }
                if (numStack.Count > depth + 1)
                    numStack.RemoveRange(depth + 1, numStack.Count - depth - 1);

                var item = new ListItem();
                item.Blocks.Add(p);
                numStack[depth].ListItems.Add(item);
            }

            void AddLiteral(Paragraph p, TextMarkerStyle style)
            {
                FlushNumbered();
                if (literal is null || literalStyle != style)
                {
                    FlushLiteral();
                    literal = new List { MarkerStyle = style };
                    literalStyle = style;
                }
                var item = new ListItem();
                item.Blocks.Add(p);
                literal.ListItems.Add(item);
            }

            foreach (var item in items)
            {
                if (item is WFTable)
                {
                    FlushAll();
                    result.Add(item);
                    continue;
                }
                if (item is not Paragraph p) { FlushAll(); result.Add(item); continue; }

                if (state.ParaNums.TryGetValue(p, out var num))
                {
                    AddNumbered(p, num.NumId, num.Ilvl);
                    continue;
                }
                var marker = StripListMarker(p);
                if (marker is { } ms) AddLiteral(p, ms);
                else { FlushAll(); result.Add(p); }
            }
            FlushAll();
            return result;
        }

        /// <summary>Resolve a Word numId to a WF marker style via numbering.xml.</summary>
        private static TextMarkerStyle ResolveNumStyle(ImportState state, int numId)
        {
            if (state.NumStyles.TryGetValue(numId, out var cached)) return cached;
            var style = TextMarkerStyle.Decimal;
            var numbering = state.Main.NumberingDefinitionsPart?.Numbering;
            if (numbering is not null)
            {
                var num = numbering.Elements<WpNumberingInstance>()
                    .FirstOrDefault(n => n.NumberID?.Value == numId);
                var absId = num?.Elements<WpAbstractNumId>().FirstOrDefault()?.Val?.Value;
                var abs = numbering.Elements<WpAbstractNum>()
                    .FirstOrDefault(a => a.AbstractNumberId?.Value == absId);
                var fmt = abs?.Elements<WpLevel>()
                    .Where(l => l.LevelIndex?.Value == 0)
                    .Select(l => l.Elements<WpNumberFormat>().FirstOrDefault()?.Val?.Value)
                    .FirstOrDefault();
                if (fmt == WpNumberFormatValues.Bullet)
                    style = TextMarkerStyle.Disc;
            }
            state.NumStyles[numId] = style;
            return style;
        }

        /// <summary>Remove a leading list marker from a paragraph; returns the marker style or null.</summary>
        private static TextMarkerStyle? StripListMarker(Paragraph paragraph)
        {
            var firstRun = paragraph.Inlines.OfType<Run>().FirstOrDefault();
            if (firstRun is null) return null;

            var match = ListMarkerPattern.Match(firstRun.Text);
            if (!match.Success) return null;

            firstRun.Text = firstRun.Text[match.Length..];
            if (firstRun.Text.Length == 0)
                paragraph.Inlines.Remove(firstRun);

            return match.Groups[1].Value.Any(char.IsDigit)
                ? TextMarkerStyle.Decimal
                : TextMarkerStyle.Disc;
        }

        // ---------- Word styles (styles.xml + theme) ----------

        /// <summary>
        /// Load styles.xml and theme fonts so style-based formatting
        /// (the normal case in real Word documents) resolves on import.
        /// </summary>
        private static void LoadWordStyles(MainDocumentPart mainPart, ImportState state)
        {
            if (mainPart.StyleDefinitionsPart?.Styles is { } styles)
            {
                foreach (var s in styles.Elements<WpStyle>())
                {
                    if (s.StyleId?.Value is { Length: > 0 } id) state.Styles[id] = s;
                    if (state.DefaultParagraphStyleId is null &&
                        s.Default?.Value == true &&
                        s.Type?.Value == DocumentFormat.OpenXml.Wordprocessing.StyleValues.Paragraph)
                        state.DefaultParagraphStyleId = s.StyleId?.Value;
                }
                var dd = styles.Elements<WpDocDefaults>().FirstOrDefault();
                state.DocDefaultRunProps = Child<WpRunPropertiesBaseStyle>(dd?.RunPropertiesDefault);
                state.DocDefaultParaProps = Child<WpParagraphPropertiesBaseStyle>(dd?.ParagraphPropertiesDefault);
            }
            LoadThemeFonts(mainPart, state);
        }

        /// <summary>major/minor theme typefaces from theme1.xml (w:rFonts theme attrs).</summary>
        private static void LoadThemeFonts(MainDocumentPart mainPart, ImportState state)
        {
            if (mainPart.ThemePart is not { } themePart) return;
            try
            {
                using var stream = themePart.GetStream();
                var doc = System.Xml.Linq.XDocument.Load(stream);
                // majorFont/minorFont nest under themeElements/fontScheme; the
                // typeface attribute itself is unqualified.
                foreach (var fontScheme in doc.Root!.Descendants()
                    .Where(e => e.Name.LocalName == "fontScheme"))
                {
                    foreach (var (key, el) in new[] { ("major", "majorFont"), ("minor", "minorFont") })
                    {
                        var face = fontScheme.Element(doc.Root.Name.Namespace + el)
                            ?.Element(doc.Root.Name.Namespace + "latin")
                            ?.Attribute("typeface")?.Value;
                        if (!string.IsNullOrWhiteSpace(face)) state.ThemeFonts[key] = face;
                    }
                }
            }
            catch { /* unreadable theme — theme font attrs just won't resolve */ }
        }

        /// <summary>First child element of type T — ChildElements.OfType works
        /// where SDK 3.x's typed GetFirstChild slots don't cover the parent.</summary>
        private static T? Child<T>(OpenXmlElement? parent) where T : OpenXmlElement =>
            parent?.ChildElements.OfType<T>().FirstOrDefault();

        /// <summary>styleId → chain self→basedOn (nearest first), cycle-safe.</summary>
        private static List<WpStyle> StyleChain(ImportState state, string? styleId)
        {
            var chain = new List<WpStyle>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (styleId is { Length: > 0 } && seen.Add(styleId) &&
                   state.Styles.TryGetValue(styleId, out var s))
            {
                chain.Add(s);
                styleId = s.BasedOn?.Val?.Value;
            }
            return chain;
        }

        /// <summary>
        /// Run-property fallback sources for a paragraph: the paragraph
        /// style's basedOn chain rPrs (StyleRunProperties), then docDefaults.
        /// Direct run rPr and character styles (w:rStyle) resolve per-run.
        /// </summary>
        private static List<OpenXmlElement> ParagraphRunFallbacks(ImportState state, string? styleId)
        {
            var fallbacks = new List<OpenXmlElement>();
            foreach (var s in StyleChain(state, styleId))
                if (Child<WpStyleRunProperties>(s) is { } rp) fallbacks.Add(rp);
            if (state.DocDefaultRunProps is { } dd) fallbacks.Add(dd);
            return fallbacks;
        }

        private static Paragraph ImportParagraph(WpParagraph wp, ImportState state)
        {
            var paragraph = new Paragraph();

            // Style — paragraphs without pStyle inherit Word's default
            // paragraph style (usually Normal).
            var styleId = wp.ParagraphProperties?.ParagraphStyleId?.Val?.Value
                ?? state.DefaultParagraphStyleId;
            var styleKey = styleId switch
            {
                "Heading1" or "Title" => "StyleHeading1",
                "Heading2" or "Subtitle" => "StyleHeading2",
                "Heading3" => "StyleHeading3",
                "Quote" or "IntenseQuote" => "StyleQuote",
                "Caption" => "StyleCaption",
                _ when styleId?.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) == true &&
                     int.TryParse(styleId["Heading".Length..], out var level) =>
                    level is >= 1 and <= 9 ? $"StyleHeading{level}" : null,
                _ => null,
            };
            EditorTags.SetStyleKey(paragraph, styleKey);

            // Style chain (self → basedOn) for property fallback.
            var chain = StyleChain(state, styleId);
            var runFallbacks = ParagraphRunFallbacks(state, styleId);

            // Paragraph-property fallback chain: style pPrs (StyleParagraphProperties)
            // then docDefaults — docDefaults appended last so it loses to styles.
            var paraChain = chain.Select(s => Child<WpStyleParagraphProperties>(s))
                .Where(x => x is not null).Cast<OpenXmlElement>().ToList();
            if (state.DocDefaultParaProps is { } dp) paraChain.Add(dp);

            // Alignment: direct pPr wins, then the chain.
            var jc = wp.ParagraphProperties?.Justification?.Val?.ToString()
                ?? paraChain.Select(p => Child<WpJustification>(p)?.Val?.ToString())
                    .FirstOrDefault(v => v is not null);
            paragraph.TextAlignment = jc switch
            {
                "center" => TextAlignment.Center,
                "right" or "end" => TextAlignment.Right,
                "both" => TextAlignment.Justify,
                _ => TextAlignment.Left,
            };

            // Spacing + indents: twips → DIPs (1 twip = 1/15 DIP).
            var pPrForProps = wp.ParagraphProperties;
            var spacing = Child<WpSpacingBetweenLines>(pPrForProps)
                ?? paraChain.Select(p => Child<WpSpacingBetweenLines>(p))
                    .FirstOrDefault(x => x is not null);
            var indent = Child<WpIndentation>(pPrForProps)
                ?? paraChain.Select(p => Child<WpIndentation>(p))
                    .FirstOrDefault(x => x is not null);
            static int Twips(string? s) => int.TryParse(s, out var v) ? v : 0;
            static int SpacingAttr(WpSpacingBetweenLines? sp, string name)
            {
                if (sp is null) return 0;
                foreach (var a in sp.GetAttributes())
                    if (a.LocalName == name) return Twips(a.Value);
                return 0;
            }
            var before = SpacingAttr(spacing, "before") / 15.0;
            var after = SpacingAttr(spacing, "after") / 15.0;
            var indLeft = Twips(indent?.Left?.InnerText) / 15.0;
            var indRight = Twips(indent?.Right?.InnerText) / 15.0;
            var firstLine = Twips(indent?.FirstLine?.InnerText) / 15.0;
            var hanging = Twips(indent?.Hanging?.InnerText) / 15.0;
            if (before > 0 || after > 0 || indLeft > 0 || indRight > 0)
                paragraph.Margin = new Thickness(indLeft, before, indRight, after);
            if (firstLine > 0) paragraph.TextIndent = firstLine;
            else if (hanging > 0) paragraph.TextIndent = -hanging;

            // Real Word list membership
            var numId = wp.ParagraphProperties?.NumberingProperties?.NumberingId?.Val?.Value;
            if (numId is > 0)
            {
                var ilvl = wp.ParagraphProperties?.NumberingProperties?.NumberingLevelReference?.Val?.Value ?? 0;
                state.ParaNums[paragraph] = (numId.Value, ilvl);
            }

            ImportInlineChildren(wp, paragraph.Inlines, paragraph, state, runFallbacks: runFallbacks);
            return paragraph;
        }

        /// <summary>
        /// Walk run-level children, descending into revision wrappers
        /// (w:ins / w:del / w:moveFrom / w:moveTo) so tracked text survives.
        /// </summary>
        /// <summary>
        /// One open complex Word field while walking run-level siblings.
        /// WriterForge reference fields are emitted as
        /// fldChar-begin / instrText / fldChar-separate / result / fldChar-end
        /// run sequences (see <see cref="ExportPossiblyFieldedRun"/>); the
        /// instruction and result runs are collected here so the WF field
        /// kind/argument can be restored on "end". A stack keeps nested
        /// fields (e.g. a cite inside a bibentry paragraph) sane.
        /// </summary>
        private sealed class WfFieldFrame
        {
            public readonly System.Text.StringBuilder Instr = new();
            public List<Inline>? Result;
            /// <summary>Between fldChar begin and separate — instrText lands here.</summary>
            public bool Collecting = true;
            /// <summary>Between separate and end — result runs land here.</summary>
            public bool AwaitingEnd;
        }

        private static void ImportInlineChildren(
            OpenXmlElement parent, InlineCollection inlines, Paragraph host,
            ImportState state, bool deleted = false,
            IReadOnlyList<OpenXmlElement>? runFallbacks = null)
        {
            var wfFields = new Stack<WfFieldFrame>();

            foreach (var el in parent.ChildElements)
            {
                switch (el)
                {
                    case WpRun wpRun:
                    {
                        var (fkind, finstr) = WfFieldRunInfo(wpRun);
                        if (fkind == "begin")
                        {
                            wfFields.Push(new WfFieldFrame());
                        }
                        else if (fkind == "instr" &&
                                 wfFields.Count > 0 && wfFields.Peek().Collecting)
                        {
                            wfFields.Peek().Instr.Append(finstr);
                        }
                        else if (fkind == "separate" &&
                                 wfFields.Count > 0 && wfFields.Peek().Collecting)
                        {
                            var f = wfFields.Peek();
                            f.Collecting = false;
                            f.AwaitingEnd = true;
                            f.Result = new List<Inline>();
                        }
                        else if (fkind == "end" && wfFields.Count > 0)
                        {
                            var f = wfFields.Pop();
                            ApplyWfField(f.Instr.ToString(), f.Result, host);
                        }
                        else
                        {
                            var run = ImportRun(wpRun, deleted, state, runFallbacks);
                            if (run is not null)
                            {
                                inlines.Add(run);
                                foreach (var f in wfFields)
                                    if (f.AwaitingEnd) f.Result?.Add(run);
                            }
                        }
                        break;
                    }
                    case WpHyperlink wpLink:
                        ImportHyperlink(wpLink, inlines, host, state, deleted, runFallbacks);
                        break;
                    case WpSdtRun sdtRun:
                        ImportSdtRun(sdtRun, inlines);
                        break;
                    case WpInsRun ins:
                        ImportInlineChildren(ins, inlines, host, state, deleted, runFallbacks);
                        break;
                    case WpDelRun del:
                        ImportInlineChildren(del, inlines, host, state, true, runFallbacks);
                        break;
                    case WpMoveFromRun mf:
                        ImportInlineChildren(mf, inlines, host, state, true, runFallbacks);
                        break;
                    case WpMoveToRun mt:
                        ImportInlineChildren(mt, inlines, host, state, deleted, runFallbacks);
                        break;
                    case WpCommentRangeStart crs:
                        if (crs.Id?.Value is { } cid)
                        {
                            if (!state.ParaCommentIds.TryGetValue(host, out var ids))
                                state.ParaCommentIds[host] = ids = new List<string>();
                            ids.Add(cid);
                        }
                        break;
                    case WpCommentRangeEnd:
                        break;
                    default:
                        // bookmarks, proofErr, permStart/End, customXml — skip
                        break;
                }
            }
        }

        /// <summary>
        /// Inspect a w:r for Word field markup: ("begin"|"separate"|"end", null)
        /// for fldChar runs, ("instr", text) for instrText runs, (null, null)
        /// for ordinary runs. Field delimiter runs carry no w:t, so skipping
        /// them here loses nothing.
        /// </summary>
        private static (string? Kind, string? Instr) WfFieldRunInfo(WpRun run)
        {
            string? fld = null;
            var instr = new System.Text.StringBuilder();
            var hasInstr = false;
            foreach (var node in run.ChildElements)
            {
                if (node is WpFieldChar fc)
                {
                    // SDK 3.x: FieldCharValues is a struct whose ToString() is
                    // useless — InnerText carries "begin"/"separate"/"end".
                    fld ??= fc.FieldCharType?.InnerText?.ToLowerInvariant();
                }
                else if (node is WpFieldCode code) // w:instrText
                {
                    hasInstr = true;
                    instr.Append(code.Text);
                }
            }
            if (fld is not null) return (fld, null);
            return hasInstr ? ("instr", instr.ToString()) : (null, null);
        }

        /// <summary>Matches a WF reference-field instruction emitted by
        /// <see cref="WfFieldInstruction"/>; embedded quotes arrive doubled.</summary>
        private static readonly Regex WfFieldInstrRegex = new(
            @"^\s*WFFIELD\s+(cite|xref|bibentry)\s+""((?:[^""]|"""")*)""\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Restore WriterForge reference-field tags from a completed field's
        /// instruction. cite/xref tag the field's result runs; bibentry tags
        /// the host paragraph. Real Word fields and malformed markers are
        /// left untouched, so plain .docx files import exactly as before.
        /// </summary>
        private static void ApplyWfField(string instruction, List<Inline>? resultInlines, Paragraph host)
        {
            var m = WfFieldInstrRegex.Match(instruction);
            if (!m.Success) return;
            var kind = m.Groups[1].Value.ToLowerInvariant();
            var arg = m.Groups[2].Value.Replace("\"\"", "\"");
            if (kind == "bibentry")
            {
                EditorTags.SetFieldKind(host, "bibentry");
                EditorTags.SetFieldArg(host, arg);
                return;
            }
            if (resultInlines is null) return;
            foreach (var inline in EnumerateRuns(resultInlines))
                if (inline is Run run)
                {
                    EditorTags.SetFieldKind(run, kind);
                    EditorTags.SetFieldArg(run, arg);
                }
        }

        private static void ImportHyperlink(
            WpHyperlink wpLink, InlineCollection inlines, Paragraph host,
            ImportState state, bool deleted,
            IReadOnlyList<OpenXmlElement>? runFallbacks = null)
        {
            Hyperlink? link = null;
            var url = wpLink.Anchor?.Value;
            if (string.IsNullOrEmpty(url) && wpLink.Id?.Value is { } relId &&
                state.Main.GetReferenceRelationship(relId) is { } rel)
                url = rel.Uri?.ToString();
            if (!string.IsNullOrEmpty(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri))
                link = new Hyperlink { NavigateUri = uri };

            var target = link is not null ? link.Inlines : inlines;
            ImportInlineChildren(wpLink, target, host, state, deleted, runFallbacks);
            if (link is not null) inlines.Add(link);
        }

        /// <summary>
        /// w:sdtRun → WF content control when it declares a known kind
        /// (drop-down, combo box, check box, date); otherwise a Plain Text
        /// control carrying the alias/tag so it stays a field, not flat text.
        /// </summary>
        private static void ImportSdtRun(WpSdtRun sdtRun, InlineCollection inlines)
        {
            var pr = sdtRun.SdtProperties;
            var alias = pr?.Elements<WpSdtAlias>().FirstOrDefault()?.Val?.Value ?? "";
            var tag = pr?.Elements<WpSdtTag>().FirstOrDefault()?.Val?.Value ?? "";

            ControlKind kind = ControlKind.PlainText;
            string items = "";
            if (pr?.Elements<WpDropDownList>().FirstOrDefault() is { } ddl)
            {
                kind = ControlKind.DropDown;
                items = JoinSdtItems(ddl);
            }
            else if (pr?.Elements<WpComboBox>().FirstOrDefault() is { } cb)
            {
                kind = ControlKind.ComboBox;
                items = JoinSdtItems(cb);
            }
            else if (pr?.ChildElements.Any(e => e.LocalName is "checkBox" or "checkbox") == true)
            {
                kind = ControlKind.CheckBox;
            }
            else if (pr?.Elements<WpDate>().FirstOrDefault() is not null)
            {
                kind = ControlKind.DatePicker;
            }

            var content = (OpenXmlElement?)sdtRun.Elements<WpSdtContentRun>().FirstOrDefault() ?? sdtRun;
            var text = string.Concat(content.ChildElements
                .OfType<WpRun>()
                .SelectMany(r => r.ChildElements)
                .OfType<DocumentFormat.OpenXml.Wordprocessing.Text>()
                .Select(t => t.Text));

            var el = ContentControlService.Build(kind, alias, tag, items);
            ContentControlService.RestoreValue(el, text.Length > 0 ? text : null);
            inlines.Add(new InlineUIContainer(el));
        }

        private static string JoinSdtItems(OpenXmlCompositeElement list) =>
            string.Join("|", list.Elements<WpListItem>()
                .Select(li => li.DisplayText?.Value ?? li.Value?.ToString() ?? "")
                .Where(s => s.Length > 0));

        /// <summary>
        /// w:drawing → InlineUIContainer(Image). Reads wp:inline/wp:anchor by
        /// local name so anchor positioning and future drawing types degrade
        /// gracefully; alt text comes from wp:docPr@descr (with pic:cNvPr@descr
        /// as fallback), matching what <see cref="ExportImageRun"/> writes.
        /// </summary>
        private static InlineUIContainer? TryImportDrawing(WpDrawing drawing, ImportState state)
        {
            var frame = drawing.ChildElements
                .FirstOrDefault(e => e.LocalName is "inline" or "anchor");
            if (frame is null) return null;

            string? alt = null, relId = null;
            long cx = 0, cy = 0;
            var decorative = false;
            foreach (var el in frame.Descendants())
            {
                switch (el.LocalName)
                {
                    case "docPr":
                        alt ??= Attr(el, "descr");
                        if (AttrNs(el, "decorative", WfExtNs) == "1") decorative = true;
                        break;
                    case "cNvPr" when alt is null:
                        alt = Attr(el, "descr");
                        break;
                    case "extent":
                        cx = AttrLong(el, "cx"); cy = AttrLong(el, "cy");
                        break;
                    case "blip":
                        relId ??= Attr(el, "embed") ?? Attr(el, "link");
                        break;
                }
            }
            if (relId is null || state.Main.GetPartById(relId) is not WpImagePart part)
                return null;

            System.Windows.Media.Imaging.BitmapImage bmp;
            try
            {
                bmp = new System.Windows.Media.Imaging.BitmapImage();
                bmp.BeginInit();
                // Package streams aren't seekable — decode from a copy.
                using (var s = part.GetStream())
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    ms.Position = 0;
                    bmp.StreamSource = ms;
                    bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    bmp.Freeze();
                }
            }
            catch { return null; }

            var img = new System.Windows.Controls.Image
            {
                Source = bmp,
                Stretch = Stretch.Uniform,
                MaxWidth = 480,
            };
            if (cx > 0 && cy > 0)
            {
                img.Width = cx / 9525.0;
                img.Height = cy / 9525.0;
            }
            var container = new InlineUIContainer(img);
            if (!string.IsNullOrEmpty(alt)) EditorTags.SetObjectAltText(container, alt);
            EditorTags.SetObjectDecorative(container, decorative);
            EditorTags.EnsureObjectId(container);
            return container;
        }

        private static string? Attr(OpenXmlElement el, string localName)
        {
            foreach (var a in el.GetAttributes())
                if (a.LocalName == localName) return a.Value;
            return null;
        }

        private static string? AttrNs(OpenXmlElement el, string localName, string ns)
        {
            foreach (var a in el.GetAttributes())
                if (a.LocalName == localName && a.NamespaceUri == ns) return a.Value;
            return null;
        }

        private static long AttrLong(OpenXmlElement el, string localName) =>
            long.TryParse(Attr(el, localName), out var v) ? v : 0;

        private static Inline? ImportRun(WpRun wpRun, bool deleted, ImportState state,
            IReadOnlyList<OpenXmlElement>? runFallbacks)
        {
            var sb = new System.Text.StringBuilder();
            InlineUIContainer? imageInline = null;
            foreach (var node in wpRun.ChildElements)
            {
                switch (node)
                {
                    case WpDrawing drawing:
                        imageInline ??= TryImportDrawing(drawing, state);
                        break;
                    case WpText text:
                        sb.Append(text.Text);
                        break;
                    case WpBreak:
                        sb.Append('\n');
                        break;
                    case WpTabChar:
                        sb.Append('\t');
                        break;
                    case WpNoBreakHyphen:
                        sb.Append('-');
                        break;
                    case WpSoftHyphen:
                        break;
                    default:
                        // w:delText carries deleted-run text inside w:del
                        if (node.LocalName == "delText" &&
                            node is DocumentFormat.OpenXml.OpenXmlLeafTextElement leaf)
                            sb.Append(leaf.Text);
                        break;
                }
            }

            var content = sb.ToString();

            // A run carrying only a drawing → the image itself.
            if (imageInline is not null && content.Length == 0) return imageInline;

            // rPr cascade: direct → character style (w:rStyle chain) →
            // paragraph style chain → docDefaults. First source wins per
            // property, matching Word's cascade.
            var sources = new List<OpenXmlElement?>(8) { wpRun.RunProperties };
            if (Child<WpRStyle>(wpRun.RunProperties) is { } rs &&
                rs.Val?.Value is { Length: > 0 } rsId)
                foreach (var s in StyleChain(state, rsId))
                    if (Child<WpStyleRunProperties>(s) is { } crp) sources.Add(crp);
            if (runFallbacks is not null) sources.AddRange(runFallbacks);

            if (content.Length == 0 && sources.All(s => s is null)) return null;

            var run = new Run { Text = content };
            T? First<T>() where T : OpenXmlElement =>
                sources.Select(s => Child<T>(s)).FirstOrDefault(e => e is not null);

            if (First<WpBold>() is not null) run.FontWeight = FontWeights.Bold;
            if (First<WpItalic>() is not null) run.FontStyle = FontStyles.Italic;

            var decorations = new TextDecorationCollection();
            if (First<WpUnderline>() is not null)
                foreach (var d in TextDecorations.Underline) decorations.Add(d);
            if (First<WpStrike>() is not null || First<WpDoubleStrike>() is not null)
                foreach (var d in TextDecorations.Strikethrough) decorations.Add(d);
            if (deleted)
                foreach (var d in TextDecorations.Strikethrough) decorations.Add(d);
            if (decorations.Count > 0) run.SetValue(Inline.TextDecorationsProperty, decorations);

            var vAlign = First<WpVerticalTextAlignment>()?.Val?.ToString();
            run.BaselineAlignment = vAlign == "superscript" ? BaselineAlignment.Superscript
                : vAlign == "subscript" ? BaselineAlignment.Subscript
                : BaselineAlignment.Baseline;

            var fontSize = First<WpFontSize>()?.Val?.Value;
            if (fontSize is not null && int.TryParse(fontSize, out var halfPoints) && halfPoints > 0)
                run.FontSize = halfPoints / 2.0;

            var fonts = First<WpRunFonts>();
            var font = fonts?.Ascii?.Value ?? fonts?.HighAnsi?.Value;
            if (string.IsNullOrEmpty(font) && fonts is not null)
            {
                // Theme-referenced fonts (majorHAnsi/minorHAnsi/…): resolve
                // through theme1.xml's major/minor typefaces.
                var themeAttr = fonts.AsciiTheme?.InnerText ?? fonts.HighAnsiTheme?.InnerText
                    ?? fonts.EastAsiaTheme?.InnerText ?? fonts.ComplexScriptTheme?.InnerText;
                if (themeAttr is { Length: > 0 })
                {
                    var slot = themeAttr.StartsWith("major", StringComparison.OrdinalIgnoreCase)
                        ? "major" : "minor";
                    if (state.ThemeFonts.TryGetValue(slot, out var tf)) font = tf;
                }
            }
            if (!string.IsNullOrEmpty(font))
            {
                try { run.FontFamily = FontManager.FontFamilyFor(font); } catch { /* unknown font name */ }
            }

            var color = First<WpColor>()?.Val?.Value;
            if (!string.IsNullOrEmpty(color) && color != "auto")
            {
                try
                {
                    var converted = ColorConverter.ConvertFromString("#" + color);
                    if (converted is Color c) run.Foreground = new SolidColorBrush(c);
                }
                catch { /* invalid color value */ }
            }

            return run;
        }

        // ---------- Shared inline enumeration ----------

        internal static IEnumerable<Inline> EnumerateRuns(IEnumerable<Inline> inlines)
        {
            foreach (var inline in inlines)
            {
                yield return inline;
                if (inline is Span span)
                    foreach (var nested in EnumerateRuns(span.Inlines))
                        yield return nested;
                else if (inline is Hyperlink hyperlink)
                    foreach (var nested in EnumerateRuns(hyperlink.Inlines))
                        yield return nested;
            }
        }
    }
}
