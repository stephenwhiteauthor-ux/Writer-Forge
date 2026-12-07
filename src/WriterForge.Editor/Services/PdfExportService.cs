using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WriterForge.Editor.Controls;
using WFDoc = WriterForge.Editor.Documents.DocumentMetadata;
using WFSize = System.Windows.Size;
using QColors = QuestPDF.Helpers.Colors;

namespace WriterForge.Editor.Services;

/// <summary>
/// Exports the document to PDF by rendering the same paginated sheets the
/// page view shows (columns, sections, headers/footers, footnotes, page
/// numbers, watermarks) to high-resolution images — one PDF page per sheet.
/// Output is visually identical to Print Layout; text is not selectable.
/// </summary>
public static class PdfExportService
{
    static PdfExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        // WriterForge runs on Windows desktops — system fonts (Segoe UI,
        // Consolas, document fonts) are always present, and the tagged-PDF
        // text path needs them since 2026.9 stopped auto-registering them.
        QuestPDF.Settings.UseSystemFonts = true;
    }

    private const double RenderScale = 3.0; // ~288 dpi

    public static void Export(FlowDocument document, string path, WFDoc? meta)
    {
        var pages = PaginationEngine.Paginate(document, meta?.Header, meta?.Footer, meta);

        var sheetSizes = new List<WFSize>();
        var seen = new HashSet<int>();
        foreach (var p in pages)
            if (seen.Add(p.SheetId)) sheetSizes.Add(p.Size);

        var preview = new PagedPreview { PrintMode = true };
        if (meta is not null) preview.ApplyChrome(meta);
        var ordinals = BlockTree.AllParagraphs(document)
            .Select((p, i) => (p, i))
            .ToDictionary(x => x.p, x => x.i);
        preview.ShowPages(pages, document, ordinals, editable: false);

        var images = new List<(byte[] Png, WFSize Size)>();
        var sheets = preview.SheetElements.ToList();
        for (var i = 0; i < sheets.Count && i < sheetSizes.Count; i++)
            images.Add((RenderSheet(sheets[i], sheetSizes[i]), sheetSizes[i]));

        Document.Create(container =>
        {
            foreach (var (png, size) in images)
            {
                container.Page(page =>
                {
                    // QuestPDF works in points; our layout is in DIPs (1/96").
                    page.Size((float)(size.Width * 0.75), (float)(size.Height * 0.75));
                    page.Margin(0);
                    page.Content().Image(png).FitArea();
                });
            }
        }).GeneratePdf(path);
    }

    // ==================== Tagged (accessible) PDF ====================

    /// <summary>
    /// Export a real-text, semantically tagged PDF (PDF/UA-1): selectable text,
    /// heading structure, lists and tables exposed to screen readers. Unlike
    /// <see cref="Export"/> this reflows content through QuestPDF's text
    /// engine rather than rendering page images, so the visual layout differs
    /// (same page size and margins).
    /// </summary>
    public static void ExportTagged(FlowDocument document, string path, WFDoc? meta)
    {
        var docW = document.PageWidth > 0 ? document.PageWidth : 816;
        var docH = document.PageHeight > 0 ? document.PageHeight : 1056;
        // FlowDocument page metrics are NaN until the document is laid out or
        // loaded — NaN margins make QuestPDF emit a blank page, so sanitize.
        var pad = document.PagePadding;
        double Side(double v) => double.IsFinite(v) && v > 0 ? v : 96;
        var padL = Side(pad.Left); var padT = Side(pad.Top);
        var padR = Side(pad.Right); var padB = Side(pad.Bottom);
        var blocks = document.Blocks;
        var first = blocks.FirstOrDefault() as Section;
        var content = first?.Blocks ?? blocks;

        Document.Create(d => d.Page(page =>
        {
            page.Size((float)(docW * 0.75), (float)(docH * 0.75));
            page.Margin(0);
            page.DefaultTextStyle(x => x.FontSize(11).FontFamily("Segoe UI"));

            if (meta?.Header is { Length: > 0 } header)
                page.Header().PaddingBottom(8).Text(header).FontSize(9).FontColor(QColors.Grey.Darken1);
            if (meta?.Footer is { Length: > 0 } footer)
                page.Footer().PaddingTop(8).Text(footer).FontSize(9).FontColor(QColors.Grey.Darken1);

            page.Content()
                .PaddingLeft((float)(padL * 0.75))
                .PaddingTop((float)(padT * 0.75))
                .PaddingRight((float)(padR * 0.75))
                .PaddingBottom((float)(padB * 0.75))
                .Column(col =>
                {
                    col.Spacing(4);
                    WriteBlocks(content, col);
                });
        }))
        .WithMetadata(new DocumentMetadata
        {
            Language = "en-US",
            Title = meta?.Title ?? "WriterForge Document",
            Author = meta?.Author,
            Subject = "Exported from WriterForge",
        })
        .WithSettings(new DocumentSettings
        {
#pragma warning disable CS0618
            PdfA = true,
#pragma warning restore CS0618
            PDFA_Conformance = PDFA_Conformance.PDFA_3A,
            PDFUA_Conformance = PDFUA_Conformance.PDFUA_1,
        })
        .GeneratePdf(path);
    }

    private static IEnumerable<Block> ContentBlocks(IEnumerable<Block> blocks) =>
        blocks.SelectMany(b => b is Section s
            ? s.Blocks.Cast<Block>()
            : new[] { b });

    private static void WriteBlocks(IEnumerable<Block> blocks, ColumnDescriptor col)
    {
        foreach (var block in ContentBlocks(blocks))
        {
            switch (block)
            {
                case Paragraph p: WriteParagraph(p, col); break;
                case List list: WriteList(list, col); break;
                case Table table: WriteTable(table, col); break;
                case BlockUIContainer buc: WriteUiBlock(buc, col); break;
            }
        }
    }

    private static string ParaText(Paragraph p) =>
        string.Concat(DocumentTextMap.EnumerateRuns(p.Inlines).Select(r => r.Text));

    private static void WriteParagraph(Paragraph p, ColumnDescriptor col)
    {
        var text = ParaText(p).TrimEnd('\n', '\r');
        var styleKey = EditorTags.GetStyleKey(p);
        var level = StyleKeys.HeadingLevel(styleKey);
        var isQuote = styleKey?.Contains("Quote", StringComparison.OrdinalIgnoreCase) == true;
        var isTitle = styleKey?.Equals("Title", StringComparison.OrdinalIgnoreCase) == true;

        var sizePt = (float)((p.GetValue(TextElement.FontSizeProperty) as double? ?? 14) * 0.75);
        var bold = p.GetValue(TextElement.FontWeightProperty) is System.Windows.FontWeight w && w >= FontWeights.Bold;
        var italic = p.GetValue(TextElement.FontStyleProperty) is FontStyle fs && fs == FontStyles.Italic;

        var images = ParagraphImages(p);
        if (images.Count > 0)
        {
            // Mixed text+images: text keeps its semantic paragraph, each image
            // becomes a tagged figure beneath (tagged export reflows anyway).
            var mixed = col.Item();
            if (EditorTags.GetPageBreakBefore(p)) mixed.PageBreak();
            mixed.Column(mc =>
            {
                var ti = mc.Item();
                WriteParaText(ti, level, isTitle, isQuote, text, sizePt, bold, italic, p);
                foreach (var (unit, img) in images)
                    WriteImage(img, unit, mc);
            });
            return;
        }

        var item = col.Item();
        if (EditorTags.GetPageBreakBefore(p)) item.PageBreak();

        WriteParaText(item, level, isTitle, isQuote, text, sizePt, bold, italic, p);
    }

    private static void WriteParaText(IContainer item, int level, bool isTitle, bool isQuote,
        string text, float sizePt, bool bold, bool italic, Paragraph p)
    {
        IContainer tagged = level > 0 || isTitle
            ? (level <= 1 || isTitle ? item.SemanticHeading1() : Heading(item, level))
            : isQuote ? item.SemanticQuote() : item.SemanticParagraph();

        var t = tagged.Text(string.IsNullOrEmpty(text) ? " " : text);
        if (sizePt > 0) t.FontSize(sizePt);
        if (bold) t.Bold();
        if (italic) t.Italic();
        if (p.GetValue(TextElement.FontFamilyProperty) is FontFamily ff)
            t.FontFamily(ff.Source);
    }

    /// <summary>Image inlines inside a paragraph: (metadata unit, Image) pairs.</summary>
    private static List<(DependencyObject Unit, System.Windows.Controls.Image Img)> ParagraphImages(Paragraph p)
    {
        var list = new List<(DependencyObject, System.Windows.Controls.Image)>();
        void Walk(IEnumerable<Inline> inlines)
        {
            foreach (var inline in inlines)
            {
                if (inline is InlineUIContainer c && c.Child is System.Windows.Controls.Image img)
                    list.Add((c, img));
                else if (inline is Span s) Walk(s.Inlines);
                else if (inline is Hyperlink h) Walk(h.Inlines);
            }
        }
        Walk(p.Inlines);
        return list;
    }

    /// <summary>Render one image as a tagged figure (alt text) or plain image (decorative).</summary>
    private static void WriteImage(System.Windows.Controls.Image img, DependencyObject unit, ColumnDescriptor col)
    {
        if (img.Source is not System.Windows.Media.Imaging.BitmapSource bmp) return;
        var png = ImageStore.PngBytes(bmp);
        if (png is null) return;

        var decorative = EditorTags.GetObjectDecorative(unit);
        var alt = decorative ? "" : EditorTags.GetObjectAltText(unit) ?? "";

        var item = col.Item();
        var container = decorative || alt.Length == 0
            ? item
            : item.SemanticFigure(alt);

        var wPt = (!double.IsNaN(img.Width) ? img.Width : bmp.PixelWidth) * 0.75;
        var hPt = (!double.IsNaN(img.Height) ? img.Height : bmp.PixelHeight) * 0.75;
        if (wPt <= 0 || hPt <= 0 || wPt > 500 || hPt > 500)
        {
            var scale = Math.Min(1.0, 500.0 / Math.Max(bmp.PixelWidth, bmp.PixelHeight) * 0.75);
            wPt = bmp.PixelWidth * 0.75 * scale;
            hPt = bmp.PixelHeight * 0.75 * scale;
        }
        container
            .Width((float)wPt, Unit.Point)
            .Height((float)hPt, Unit.Point)
            .Image(png).FitArea();
    }

    private static IContainer Heading(IContainer c, int level) => level switch
    {
        2 => c.SemanticHeading2(),
        3 => c.SemanticHeading3(),
        4 => c.SemanticHeading4(),
        5 => c.SemanticHeading5(),
        _ => c.SemanticHeading6(),
    };

    private static void WriteList(List list, ColumnDescriptor col)
    {
        var n = 0;
        col.Item().SemanticList().Column(lc =>
        {
            lc.Spacing(2);
            foreach (ListItem item in list.ListItems)
            {
                n++;
                var marker = list.MarkerStyle switch
                {
                    TextMarkerStyle.Decimal => $"{list.StartIndex + n - 1}.",
                    TextMarkerStyle.Disc => "•",
                    TextMarkerStyle.Circle => "◦",
                    TextMarkerStyle.Square or TextMarkerStyle.Box => "▪",
                    _ => "–",
                };
                var body = string.Join(" ", item.Blocks.SelectMany(b => ContentBlocks(new[] { b }))
                    .OfType<Paragraph>().Select(ParaText)).Trim();
                lc.Item().SemanticListItem().Row(row =>
                {
                    row.ConstantItem(28).SemanticListLabel().Text(marker);
                    row.RelativeItem().SemanticListItemBody().Text(body.Length > 0 ? body : " ");
                });
            }
        });
    }

    private static void WriteTable(Table table, ColumnDescriptor col)
    {
        var rows = table.RowGroups.SelectMany(g => g.Rows).ToList();
        var colCount = rows.Select(r => r.Cells.Count).DefaultIfEmpty(1).Max();
        if (colCount == 0) return;

        col.Item().SemanticTable().Table(t =>
        {
            t.ColumnsDefinition(cd =>
            {
                for (var i = 0; i < colCount; i++) cd.RelativeColumn();
            });
            foreach (var row in rows)
            {
                var ci = 0;
                foreach (TableCell cell in row.Cells)
                {
                    var cellText = string.Join("\n", cell.Blocks.SelectMany(b => ContentBlocks(new[] { b }))
                        .OfType<Paragraph>().Select(ParaText)).Trim();
                    t.Cell().Border(0.5f).BorderColor(QColors.Grey.Lighten2)
                        .Padding(4).Text(cellText.Length > 0 ? cellText : " ");
                    ci++;
                }
                for (; ci < colCount; ci++)
                    t.Cell().Border(0.5f).BorderColor(QColors.Grey.Lighten2).Padding(4).Text(" ");
            }
        });
    }

    private static void WriteUiBlock(BlockUIContainer buc, ColumnDescriptor col)
    {
        switch (buc.Child)
        {
            case CodeBlockControl code:
                var item = col.Item().SemanticSection()
                    .Background(QColors.Grey.Lighten4)
                    .Padding(8);
                if (!string.IsNullOrEmpty(code.Caption) && !code.CaptionBelow)
                    item.Column(c =>
                    {
                        c.Item().SemanticCaption().Text(code.Caption).FontSize(9).Italic();
                        c.Item().Text(code.Text).FontFamily("Consolas").FontSize(9);
                    });
                else
                    item.Column(c =>
                    {
                        c.Item().Text(code.Text).FontFamily("Consolas").FontSize(9);
                        if (!string.IsNullOrEmpty(code.Caption))
                            c.Item().SemanticCaption().Text(code.Caption).FontSize(9).Italic();
                    });
                break;
            case DirectoryTreeControl tree:
                col.Item().SemanticSection().Column(c =>
                {
                    if (!string.IsNullOrEmpty(tree.Caption))
                        c.Item().SemanticCaption().Text(tree.Caption).FontSize(9).Italic();
                    c.Item().Text(TreeText(tree.Root)).FontFamily("Consolas").FontSize(9);
                });
                break;
            default:
                var img = buc.Child switch
                {
                    System.Windows.Controls.Image i => i,
                    System.Windows.Controls.Border { Child: System.Windows.Controls.Image bi } => bi,
                    _ => null,
                };
                if (img is not null) WriteImage(img, buc, col);
                else col.Item().SemanticParagraph().Text("[embedded content]");
                break;
        }
    }

    private static string TreeText(object? root)
    {
        var sb = new System.Text.StringBuilder();
        void Walk(object? node, int depth)
        {
            if (node is null) return;
            var nameProp = node.GetType().GetProperty("Name") ?? node.GetType().GetProperty("Label");
            var name = nameProp?.GetValue(node)?.ToString() ?? "";
            if (name.Length > 0) sb.Append(' ', depth * 2).AppendLine(name);
            var children = node.GetType().GetProperty("Children")?.GetValue(node)
                as System.Collections.IEnumerable;
            if (children is not null)
                foreach (var child in children) Walk(child, depth + 1);
        }
        Walk(root, 0);
        return sb.ToString().TrimEnd();
    }
    private static byte[] RenderSheet(UIElement sheet, WFSize size)
    {
        sheet.Measure(size);
        sheet.Arrange(new Rect(size));
        sheet.UpdateLayout();

        var pxW = (int)Math.Ceiling(size.Width * RenderScale);
        var pxH = (int)Math.Ceiling(size.Height * RenderScale);
        var bitmap = new RenderTargetBitmap(
            pxW, pxH, 96 * RenderScale, 96 * RenderScale, PixelFormats.Pbgra32);
        bitmap.Render(sheet);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }
}
