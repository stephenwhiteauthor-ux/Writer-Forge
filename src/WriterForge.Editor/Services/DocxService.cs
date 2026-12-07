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
using WFDoc = WriterForge.Editor.Documents.DocumentMetadata;
using WFTable = System.Windows.Documents.Table;
using WFTableRow = System.Windows.Documents.TableRow;
using WFTableCell = System.Windows.Documents.TableCell;
using WFTableRowGroup = System.Windows.Documents.TableRowGroup;
using WfBorderValues = DocumentFormat.OpenXml.Wordprocessing.BorderValues;
using WfTableCellMargin = DocumentFormat.OpenXml.Wordprocessing.TableCellMargin;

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
            using var wordDoc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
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

            mainPart.Document.Save();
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

            foreach (var c in comments)
            {
                if (c.ParagraphIndex < 0 || c.ParagraphIndex >= paragraphs.Count) continue;
                var id = nextId++.ToString();
                var para = paragraphs[c.ParagraphIndex];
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

            if (wpComments.HasChildren == false) return null;
            var part = mainPart.AddNewPart<WpCommentsPart>();
            part.Comments = wpComments;
            part.Comments.Save();
            return map;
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
            tbl.Append(new WpTblPr(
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
                    new DocumentFormat.OpenXml.Wordprocessing.RightMargin { Width = "100", Type = WpTblWidthUnit.Dxa })));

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
                    tc.Append(new WpTblCellPr(
                        new WpTblWidth { Width = colWidth.ToString(), Type = WpTblWidthUnit.Dxa }));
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

            foreach (var inline in paragraph.Inlines)
                ExportInline(inline, wp, state);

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
                    parent.AppendChild(ExportRun(r));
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

        private static string? MapStyleKey(string? key, Paragraph paragraph)
        {
            if (key is not null)
            {
                return key switch
                {
                    "StyleHeading1" => "Heading1",
                    "StyleHeading2" => "Heading2",
                    "StyleHeading3" => "Heading3",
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
        }

        public static FlowDocument Import(string path, WFDoc? meta = null)
        {
            using var wordDoc = WordprocessingDocument.Open(path, false);
            var mainPart = wordDoc.MainDocumentPart;
            var body = mainPart?.Document?.Body
                ?? throw new InvalidDataException("The .docx file has no document body.");

            var state = new ImportState { Main = mainPart };
            LoadWordComments(mainPart, state);

            var document = new FlowDocument();
            var section = new Section();
            document.Blocks.Add(section);

            var imported = new List<Block>();
            ImportBlocks(body, imported, state);
            ApplySectionProperties(body, document);

            foreach (var block in ArrangeBlocks(imported, state))
                section.Blocks.Add(block);

            ApplyImportedComments(document, state, meta);
            return document;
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

        private static Paragraph ImportParagraph(WpParagraph wp, ImportState state)
        {
            var paragraph = new Paragraph();

            // Style
            var styleId = wp.ParagraphProperties?.ParagraphStyleId?.Val?.Value;
            var styleKey = styleId switch
            {
                "Heading1" or "Title" => "StyleHeading1",
                "Heading2" or "Subtitle" => "StyleHeading2",
                "Heading3" => "StyleHeading3",
                "Quote" or "IntenseQuote" => "StyleQuote",
                "Caption" => "StyleCaption",
                _ when styleId?.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) == true &&
                     int.TryParse(styleId["Heading".Length..], out var level) =>
                    level <= 1 ? "StyleHeading1" : level == 2 ? "StyleHeading2" : "StyleHeading3",
                _ => null,
            };
            EditorTags.SetStyleKey(paragraph, styleKey);

            // Alignment
            var jc = wp.ParagraphProperties?.Justification?.Val?.ToString();
            paragraph.TextAlignment = jc switch
            {
                "center" => TextAlignment.Center,
                "right" or "end" => TextAlignment.Right,
                "both" => TextAlignment.Justify,
                _ => TextAlignment.Left,
            };

            // Real Word list membership
            var numId = wp.ParagraphProperties?.NumberingProperties?.NumberingId?.Val?.Value;
            if (numId is > 0)
            {
                var ilvl = wp.ParagraphProperties?.NumberingProperties?.NumberingLevelReference?.Val?.Value ?? 0;
                state.ParaNums[paragraph] = (numId.Value, ilvl);
            }

            ImportInlineChildren(wp, paragraph.Inlines, paragraph, state);
            return paragraph;
        }

        /// <summary>
        /// Walk run-level children, descending into revision wrappers
        /// (w:ins / w:del / w:moveFrom / w:moveTo) so tracked text survives.
        /// </summary>
        private static void ImportInlineChildren(
            OpenXmlElement parent, InlineCollection inlines, Paragraph host,
            ImportState state, bool deleted = false)
        {
            foreach (var el in parent.ChildElements)
            {
                switch (el)
                {
                    case WpRun wpRun:
                        var run = ImportRun(wpRun, deleted);
                        if (run is not null) inlines.Add(run);
                        break;
                    case WpHyperlink wpLink:
                        ImportHyperlink(wpLink, inlines, host, state, deleted);
                        break;
                    case WpSdtRun sdtRun:
                        ImportSdtRun(sdtRun, inlines);
                        break;
                    case WpInsRun ins:
                        ImportInlineChildren(ins, inlines, host, state, deleted);
                        break;
                    case WpDelRun del:
                        ImportInlineChildren(del, inlines, host, state, true);
                        break;
                    case WpMoveFromRun mf:
                        ImportInlineChildren(mf, inlines, host, state, true);
                        break;
                    case WpMoveToRun mt:
                        ImportInlineChildren(mt, inlines, host, state, deleted);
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

        private static void ImportHyperlink(
            WpHyperlink wpLink, InlineCollection inlines, Paragraph host,
            ImportState state, bool deleted)
        {
            Hyperlink? link = null;
            var url = wpLink.Anchor?.Value;
            if (string.IsNullOrEmpty(url) && wpLink.Id?.Value is { } relId &&
                state.Main.GetReferenceRelationship(relId) is { } rel)
                url = rel.Uri?.ToString();
            if (!string.IsNullOrEmpty(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri))
                link = new Hyperlink { NavigateUri = uri };

            var target = link is not null ? link.Inlines : inlines;
            ImportInlineChildren(wpLink, target, host, state, deleted);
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

        private static Run? ImportRun(WpRun wpRun, bool deleted = false)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var node in wpRun.ChildElements)
            {
                switch (node)
                {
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
            if (content.Length == 0 && wpRun.RunProperties is null) return null;

            var run = new Run { Text = content };
            var rPr = wpRun.RunProperties;
            if (rPr is null)
            {
                if (content.Length == 0) return null;
                if (deleted)
                {
                    var dc = new TextDecorationCollection();
                    foreach (var d in TextDecorations.Strikethrough) dc.Add(d);
                    run.SetValue(Inline.TextDecorationsProperty, dc);
                }
                return run;
            }

            if (rPr.Bold is not null) run.FontWeight = FontWeights.Bold;
            if (rPr.Italic is not null) run.FontStyle = FontStyles.Italic;

            var decorations = new TextDecorationCollection();
            if (rPr.Underline is not null)
                foreach (var d in TextDecorations.Underline) decorations.Add(d);
            if (rPr.Strike is not null || rPr.DoubleStrike is not null)
                foreach (var d in TextDecorations.Strikethrough) decorations.Add(d);
            if (deleted)
                foreach (var d in TextDecorations.Strikethrough) decorations.Add(d);
            if (decorations.Count > 0) run.SetValue(Inline.TextDecorationsProperty, decorations);

            var vAlign = rPr.VerticalTextAlignment?.Val?.ToString();
            run.BaselineAlignment = vAlign == "superscript" ? BaselineAlignment.Superscript
                : vAlign == "subscript" ? BaselineAlignment.Subscript
                : BaselineAlignment.Baseline;

            var fontSize = rPr.FontSize?.Val?.Value;
            if (fontSize is not null && int.TryParse(fontSize, out var halfPoints) && halfPoints > 0)
                run.FontSize = halfPoints / 2.0;

            var font = rPr.RunFonts?.Ascii?.Value ?? rPr.RunFonts?.HighAnsi?.Value;
            if (!string.IsNullOrEmpty(font))
            {
                try { run.FontFamily = new FontFamily(font); } catch { /* unknown font name */ }
            }

            var color = rPr.Color?.Val?.Value;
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
