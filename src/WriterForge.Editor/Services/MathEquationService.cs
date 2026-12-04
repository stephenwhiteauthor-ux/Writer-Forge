using System.Windows.Documents;
using WFMath.Controls;
using WFMath.Serialization;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Persists math equations: collects each WFMathEditor equation hosted in an
    /// InlineUIContainer as (paragraph, offset, tree) and rebuilds them on
    /// load. The layout tree serializes via <see cref="MathSerializer"/>
    /// — no LaTeX, no atoms.
    /// </summary>
    internal static class MathEquationService
    {
        public static List<MathEquationRecord> Collect(FlowDocument document)
        {
            var records = new List<MathEquationRecord>();
            var paragraphs = BlockTree.AllParagraphs(document).ToList();
            for (var i = 0; i < paragraphs.Count; i++)
            {
                var p = paragraphs[i];
                foreach (var inline in p.Inlines)
                {
                    if (inline is not InlineUIContainer c) continue;
                    var offset = p.ContentStart.GetOffsetToPosition(inline.ContentStart);
                    if (offset < 0) continue;
                    if (c.Child is WFMathEditor w)
                    {
                        records.Add(new MathEquationRecord
                        {
                            ParagraphIndex = i,
                            Offset = offset,
                            Tree = MathSerializer.Write(w.Root ?? new WFMath.Model.MathRow()),
                            Mode = "inline",
                        });
                    }
                }
            }
            return records;
        }

        public static void Apply(FlowDocument document, IReadOnlyList<MathEquationRecord> records)
        {
            var paragraphs = BlockTree.AllParagraphs(document).ToList();
            var valid = records
                .Where(r => r.ParagraphIndex >= 0 && r.ParagraphIndex < paragraphs.Count)
                .OrderByDescending(r => r.ParagraphIndex)
                .ThenByDescending(r => r.Offset)
                .ToList();
            foreach (var rec in valid)
            {
                var p = paragraphs[rec.ParagraphIndex];
                WFMath.Model.MathNode root;
                try { root = string.IsNullOrEmpty(rec.Tree) ? new WFMath.Model.MathRow() : MathSerializer.Parse(rec.Tree); }
                catch { root = new WFMath.Model.MathRow(); }
                var container = new InlineUIContainer(new WFMathEditor { Root = root });

                Inline? before = null;
                foreach (Inline inline in p.Inlines)
                {
                    var start = p.ContentStart.GetOffsetToPosition(inline.ContentStart);
                    if (start < 0) continue;
                    if (start >= rec.Offset) { before = inline; break; }
                }
                if (before is not null) p.Inlines.InsertBefore(before, container);
                else p.Inlines.Add(container);
            }
        }
    }
}
