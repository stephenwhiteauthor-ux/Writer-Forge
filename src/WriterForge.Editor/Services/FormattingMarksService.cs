using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Computes positions for Word-style formatting marks (¶ · →) using
    /// <see cref="TextPointer.GetCharacterRect"/>. Only paragraphs intersecting
    /// the visible viewport are processed, so cost stays bounded while scrolling.
    /// Coordinates are in the same space as GetCharacterRect results (document
    /// layout coordinates); the caller subtracts scroll offsets and adds padding.
    /// </summary>
    public static class FormattingMarksService
    {
        public readonly record struct Mark(double X, double Y, string Glyph);

        private const double VisibilityPad = 60;

        /// <summary>
        /// Collect marks for <paramref name="doc"/> intersecting
        /// <paramref name="visibleRect"/> (document-layout coordinates).
        /// </summary>
        public static List<Mark> Collect(
            FlowDocument doc, Rect visibleRect, bool showSpaces = true, bool showTabs = true,
            IReadOnlyList<WriterForge.Editor.Documents.BookmarkRecord>? bookmarks = null,
            bool showPilcrows = true)
        {
            var marks = new List<Mark>();
            var view = visibleRect;
            view.Inflate(VisibilityPad, VisibilityPad);

            foreach (var para in BlockTree.AllParagraphs(doc))
            {
                var startRect = para.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                var endRect = para.ContentEnd.GetCharacterRect(LogicalDirection.Forward);
                var paraRect = new Rect(
                    Math.Min(startRect.Left, endRect.Left), Math.Min(startRect.Top, endRect.Top),
                    Math.Max(startRect.Right, endRect.Right) - Math.Min(startRect.Left, endRect.Left),
                    Math.Max(startRect.Bottom, endRect.Bottom) - Math.Min(startRect.Top, endRect.Top));
                // Empty paragraphs have a zero-height rect; give them a line's worth.
                if (paraRect.Height < 4) paraRect.Height = 20;
                if (!view.IntersectsWith(paraRect)) continue;

                if (showPilcrows)
                {
                    CollectCharMarks(para, marks, showSpaces, showTabs);
                    var end = para.ContentEnd.GetCharacterRect(LogicalDirection.Forward);
                    marks.Add(new Mark(end.Right + 2, end.Top, "¶"));
                }
            }

            if (bookmarks is { Count: > 0 })
            {
                var paras = BlockTree.AllParagraphs(doc).ToList();
                foreach (var bm in bookmarks)
                {
                    if (bm.ParagraphIndex < 0 || bm.ParagraphIndex >= paras.Count) continue;
                    var para = paras[bm.ParagraphIndex];
                    var pos = para.ContentStart.GetPositionAtOffset(bm.Offset);
                    if (pos is null) continue;
                    var rect = pos.GetCharacterRect(LogicalDirection.Forward);
                    if (rect.IsEmpty) continue;
                    if (!view.IntersectsWith(new Rect(rect.Left, rect.Top, 12, Math.Max(rect.Height, 10)))) continue;
                    marks.Add(new Mark(rect.Left - 9, rect.Top, "⚑"));
                }
            }
            return marks;
        }

        private static void CollectCharMarks(
            Paragraph para, List<Mark> marks, bool showSpaces, bool showTabs)
        {
            var ptr = para.ContentStart;
            foreach (var c in ParagraphChars(para))
            {
                if ((c == ' ' && showSpaces) || (c == '\t' && showTabs))
                {
                    var rect = ptr.GetCharacterRect(LogicalDirection.Forward);
                    marks.Add(c == ' '
                        ? new Mark(rect.Left + rect.Width / 2 - 2, rect.Top + rect.Height * 0.72, "·")
                        : new Mark(rect.Left + 1, rect.Top + rect.Height * 0.55, "→"));
                }
                ptr = ptr.GetPositionAtOffset(1, LogicalDirection.Forward);
                if (ptr is null) break;
            }
        }

        /// <summary>
        /// Plain characters of the paragraph; InlineUIContainers yield '\0'
        /// placeholders so pointer offsets stay aligned.
        /// </summary>
        private static IEnumerable<char> ParagraphChars(Paragraph para)
        {
            foreach (var inline in para.Inlines)
            {
                switch (inline)
                {
                    case Run run:
                        foreach (var ch in run.Text) yield return ch;
                        break;
                    case LineBreak:
                        yield return '\n';
                        break;
                    case InlineUIContainer:
                        yield return '\0';
                        break;
                    case Span span:
                        foreach (var ch in SpanChars(span)) yield return ch;
                        break;
                }
            }
        }

        private static IEnumerable<char> SpanChars(Span span)
        {
            foreach (var inline in span.Inlines)
            {
                switch (inline)
                {
                    case Run run:
                        foreach (var ch in run.Text) yield return ch;
                        break;
                    case LineBreak:
                        yield return '\n';
                        break;
                    case InlineUIContainer:
                        yield return '\0';
                        break;
                    case Span s:
                        foreach (var ch in SpanChars(s)) yield return ch;
                        break;
                }
            }
        }
    }
}
