using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Builds a FixedDocument for printing/print-preview by rendering the
    /// same paginated sheets the page view shows — so columns, sections,
    /// headers/footers, footnotes, page numbers and page chrome all match
    /// what the user sees.
    /// </summary>
    public static class PrintableDocument
    {
        public static FixedDocument Compose(FlowDocument source, DocumentMetadata? meta)
        {
            var fixedDocument = new FixedDocument();
            var pages = PaginationEngine.Paginate(source, meta?.Header, meta?.Footer, meta);

            // Sheet sizes in page order (column-pages share a SheetId).
            var sheetSizes = new List<Size>();
            var seen = new HashSet<int>();
            foreach (var p in pages)
                if (seen.Add(p.SheetId)) sheetSizes.Add(p.Size);

            var preview = new PagedPreview { PrintMode = true };
            if (meta is not null) preview.ApplyChrome(meta);
            var ordinals = BlockTree.AllParagraphs(source)
                .Select((p, i) => (p, i))
                .ToDictionary(x => x.p, x => x.i);
            preview.ShowPages(pages, source, ordinals, editable: false);

            var sheets = preview.SheetElements.ToList();
            for (var i = 0; i < sheets.Count && i < sheetSizes.Count; i++)
            {
                var size = sheetSizes[i];
                var fixedPage = new FixedPage { Width = size.Width, Height = size.Height };
                fixedPage.Children.Add(sheets[i]);
                fixedDocument.Pages.Add(new PageContent { Child = fixedPage });
            }
            return fixedDocument;
        }
    }
}
