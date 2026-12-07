using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Applies the Options → Print settings to a rendered page slice before
    /// it goes to the printer: background shading, comment highlights and
    /// block-level drawing objects (code listings, directory trees).
    /// </summary>
    internal static class PrintFilter
    {
        private static readonly SolidColorBrush CommentHighlight =
            new(Color.FromRgb(0xFF, 0xF2, 0xCC));

        public static FlowDocument Apply(FlowDocument doc, AppSettings settings)
        {
            if (!settings.PrintBackgroundColors || !settings.PrintComments || !settings.PrintMarkup)
                ApplyBackgroundRules(doc, settings);
            if (!settings.PrintDrawingObjects)
                ReplaceDrawingObjects(doc);
            return doc;
        }

        private static void ApplyBackgroundRules(FlowDocument doc, AppSettings settings)
        {
            var commented = new HashSet<Paragraph>();
            var paragraphs = BlockTree.AllParagraphs(doc)
                .Concat(BlockTree.FlowTables(doc).SelectMany(BlockTree.CellParagraphs));
            foreach (var p in paragraphs)
            {
                if (IsCommentHighlight(p.GetValue(TextElement.BackgroundProperty) as Brush))
                    commented.Add(p);

                if (!settings.PrintBackgroundColors)
                {
                    p.SetValue(TextElement.BackgroundProperty, null);
                    foreach (var run in p.Inlines.OfType<Run>())
                        run.SetValue(TextElement.BackgroundProperty, null);
                }
                else if (!settings.PrintComments && commented.Contains(p))
                {
                    p.SetValue(TextElement.BackgroundProperty, null);
                }
            }
            // Comment markup is controlled separately from shading: when both
            // are off backgrounds were cleared above; re-apply the highlight
            // only for paragraphs that actually carry comments.
            if (settings.PrintComments && !settings.PrintBackgroundColors)
                foreach (var p in commented)
                    p.SetValue(TextElement.BackgroundProperty, CommentHighlight);

            // Track-changes markup (green added-paragraph highlight) prints
            // only when markup printing is enabled.
            if (!settings.PrintMarkup)
                foreach (var p in paragraphs)
                    if (IsTrackMarkup(p.GetValue(TextElement.BackgroundProperty) as Brush))
                        p.SetValue(TextElement.BackgroundProperty, null);
        }

        /// <summary>
        /// Screen variant of "show background colors" off: strip paragraph/run
        /// shading but keep comment highlights and track-changes markup.
        /// </summary>
        public static FlowDocument StripShading(FlowDocument doc)
        {
            var paragraphs = BlockTree.AllParagraphs(doc)
                .Concat(BlockTree.FlowTables(doc).SelectMany(BlockTree.CellParagraphs));
            foreach (var p in paragraphs)
            {
                if (KeepHighlight(p.GetValue(TextElement.BackgroundProperty) as Brush)) continue;
                p.SetValue(TextElement.BackgroundProperty, null);
                foreach (var run in p.Inlines.OfType<Run>())
                    if (!KeepHighlight(run.GetValue(TextElement.BackgroundProperty) as Brush))
                        run.SetValue(TextElement.BackgroundProperty, null);
            }
            return doc;
        }

        private static bool KeepHighlight(Brush? brush) =>
            brush is SolidColorBrush scb &&
            (scb.Color == Color.FromRgb(0xFF, 0xF2, 0xCC) ||
             scb.Color == Color.FromRgb(0xE6, 0xF4, 0xEA));

        private static bool IsCommentHighlight(Brush? brush) =>
            brush is SolidColorBrush scb &&
            scb.Color == Color.FromRgb(0xFF, 0xF2, 0xCC);

        private static bool IsTrackMarkup(Brush? brush) =>
            brush is SolidColorBrush scb &&
            scb.Color == Color.FromRgb(0xE6, 0xF4, 0xEA);

        /// <summary>
        /// Swap block-level UI objects for plain monospace text so code
        /// listings and trees still print their content when drawing objects
        /// are disabled.
        /// </summary>
        private static void ReplaceDrawingObjects(FlowDocument doc) =>
            ReplaceIn(doc.Blocks);

        private static void ReplaceIn(BlockCollection blocks)
        {
            var replacement = new List<Block>();
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case BlockUIContainer buc:
                        var para = ToTextParagraph(buc.Child);
                        if (para is not null) replacement.Add(para);
                        break;
                    case Section section:
                        ReplaceIn(section.Blocks);
                        replacement.Add(section);
                        break;
                    case List list:
                        foreach (var item in list.ListItems)
                            ReplaceIn(item.Blocks);
                        replacement.Add(list);
                        break;
                    default:
                        replacement.Add(block);
                        break;
                }
            }
            blocks.Clear();
            foreach (var b in replacement) blocks.Add(b);
        }

        private static Paragraph? ToTextParagraph(UIElement? child) => child switch
        {
            CodeBlockControl code => new Paragraph(new Run(code.Text))
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10,
            },
            DirectoryTreeControl tree => string.IsNullOrWhiteSpace(tree.PlainText)
                ? null
                : new Paragraph(new Run(tree.PlainText))
                {
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10,
                },
            _ => null,
        };
    }
}
