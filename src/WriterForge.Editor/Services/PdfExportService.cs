using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using WriterForge.Editor.Controls;
using WFDoc = WriterForge.Editor.Documents.DocumentMetadata;
using WFSize = System.Windows.Size;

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

    /// <summary>Render one sheet visual to a PNG byte array at RenderScale.</summary>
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
