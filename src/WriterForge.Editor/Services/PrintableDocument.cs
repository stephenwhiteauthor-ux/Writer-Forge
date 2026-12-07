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
        /// <summary>Paginate once, then answer print-range questions and compose subsets.</summary>
        public static PrintInfo GetPrintInfo(FlowDocument source, DocumentMetadata? meta)
        {
            var pages = PaginationEngine.Paginate(source, meta?.Header, meta?.Footer, meta);
            return new PrintInfo(source, pages);
        }

        public static FixedDocument Compose(
            PrintInfo info, DocumentMetadata? meta,
            AppSettings? settings = null, IReadOnlySet<int>? sheetIds = null)
        {
            var fixedDocument = new FixedDocument();
            var pages = sheetIds is null
                ? info.Pages
                : info.Pages.Where(p => sheetIds.Contains(p.SheetId)).ToList();
            if (pages.Count == 0) pages = info.Pages;

            // Sheet sizes in page order (column-pages share a SheetId).
            var sheetSizes = new List<Size>();
            var seen = new HashSet<int>();
            foreach (var p in pages)
                if (seen.Add(p.SheetId)) sheetSizes.Add(p.Size);

            var preview = new PagedPreview { PrintMode = true };
            if (meta is not null) preview.ApplyChrome(meta);
            if (sheetIds is not null)
            {
                preview.PageNumberOffset = pages[0].SheetId;
                preview.PageCountOverride = info.SheetCount;
            }
            if (settings is not null)
                preview.PrintFilter = doc => PrintFilter.Apply(doc, settings);

            var ordinals = BlockTree.AllParagraphs(info.Source)
                .Select((p, i) => (p, i))
                .ToDictionary(x => x.p, x => x.i);
            preview.ShowPages(pages, info.Source, ordinals, editable: false);

            var sheets = preview.SheetElements.ToList();
            for (var i = 0; i < sheets.Count && i < sheetSizes.Count; i++)
            {
                var size = sheetSizes[i];
                var fixedPage = new FixedPage { Width = size.Width, Height = size.Height };
                // Sheets are already children of the preview's panel — detach first.
                if ((sheets[i] as FrameworkElement)?.Parent is Panel host) host.Children.Remove(sheets[i]);
                fixedPage.Children.Add(sheets[i]);
                fixedDocument.Pages.Add(new PageContent { Child = fixedPage });
            }
            return fixedDocument;
        }
    }

    /// <summary>
    /// A paginated snapshot of a document used to answer "which sheets does
    /// this paragraph/selection fall on" and to compose a subset for print.
    /// </summary>
    public sealed class PrintInfo
    {
        internal FlowDocument Source { get; }
        internal List<PageModel> Pages { get; }

        private readonly List<Block> _flowBlocks;
        private readonly Dictionary<Block, int> _seqOf;
        private readonly List<(int MinSeq, int MaxSeq, int SheetId)> _pageRanges = new();

        public int SheetCount { get; }

        internal PrintInfo(FlowDocument source, List<PageModel> pages)
        {
            Source = source;
            Pages = pages;
            SheetCount = pages.Select(p => p.SheetId).Distinct().Count();

            _flowBlocks = BlockTree.FlowBlocks(source).ToList();
            _seqOf = _flowBlocks.Select((b, i) => (b, i)).ToDictionary(x => x.b, x => x.i);

            // Per-sheet anchor range: min/max flow-block sequence touched by the sheet.
            var bySheet = pages
                .GroupBy(p => p.SheetId)
                .OrderBy(g => g.Key);
            foreach (var g in bySheet)
            {
                var min = int.MaxValue;
                var max = int.MinValue;
                void Touch(Block? b)
                {
                    var s = SeqOfBlock(b);
                    if (s >= 0)
                    {
                        if (s < min) min = s;
                        if (s > max) max = s;
                    }
                }
                foreach (var p in g)
                {
                    foreach (var line in p.Lines) Touch(line.Paragraph);
                    foreach (var t in p.Tables) Touch(t.Table);
                    foreach (var u in p.UiBlocks) Touch(u.Container);
                }
                if (max >= min) _pageRanges.Add((min, max, g.Key));
            }
        }

        /// <summary>Sheet containing the caret/selection start paragraph (-1 sheets = none).</summary>
        public int SheetAtParagraph(Paragraph? paragraph)
        {
            if (paragraph is null) return -1;
            var s = SeqOf(paragraph);
            return s < 0 ? -1 : SheetForSeq(s);
        }

        /// <summary>
        /// All sheet ids touched by the contiguous paragraph range [start, end].
        /// Because selections are contiguous in document order, every sheet
        /// between the first and last match is included.
        /// </summary>
        public IReadOnlySet<int> SheetsForParagraphs(Paragraph? start, Paragraph? end)
        {
            var a = SeqOf(start);
            var b = SeqOf(end);
            if (a < 0 || b < 0) return new HashSet<int>();
            if (a > b) (a, b) = (b, a);

            var first = -1;
            var last = -1;
            foreach (var r in _pageRanges)
            {
                if (r.MinSeq <= b && r.MaxSeq >= a)
                {
                    if (first < 0) first = r.SheetId;
                    last = r.SheetId;
                }
            }
            if (first < 0) return new HashSet<int>();
            var ids = new HashSet<int>();
            for (var s = first; s <= last; s++) ids.Add(s);
            return ids;
        }

        private int SheetForSeq(int seq)
        {
            foreach (var r in _pageRanges)
                if (seq >= r.MinSeq && seq <= r.MaxSeq) return r.SheetId;
            return -1;
        }

        private int SeqOf(Paragraph? paragraph) => SeqOfBlock(paragraph);

        /// <summary>
        /// Sequence index of the flow-level block containing <paramref name="block"/>:
        /// climbs through cells/list items until a Paragraph, Table or
        /// BlockUIContainer that participates in page flow is found.
        /// </summary>
        private int SeqOfBlock(Block? block)
        {
            for (DependencyObject? node = block; node is not null; node = ParentOf(node))
            {
                if (node is Paragraph or Table or BlockUIContainer &&
                    node is Block b && _seqOf.TryGetValue(b, out var s))
                    return s;
            }
            return -1;
        }

        private static DependencyObject? ParentOf(DependencyObject node) => node switch
        {
            TextElement te => te.Parent as DependencyObject,
            FrameworkContentElement fce => fce.Parent,
            _ => null,
        };
    }
}
