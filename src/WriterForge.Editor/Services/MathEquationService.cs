using System.Windows.Documents;
using NativeMath.Editor.Controls;
using WFMath.Controls;
using WFMath.Serialization;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Persists math equations: collects each equation control hosted in an
    /// InlineUIContainer as (paragraph, offset, payload, mode) and rebuilds
    /// them on load. Two engines coexist during migration — WFMathEditor
    /// equations serialize their layout tree via <see cref="MathSerializer"/>
    /// (no LaTeX); legacy MathEditorControl equations keep their LaTeX.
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
                    switch (c.Child)
                    {
                        case WFMathEditor w:
                            records.Add(new MathEquationRecord
                            {
                                ParagraphIndex = i,
                                Offset = offset,
                                Tree = MathSerializer.Write(w.Root ?? new WFMath.Model.MathRow()),
                                Mode = "inline",
                            });
                            break;
                        case MathEditorControl m:
                            records.Add(new MathEquationRecord
                            {
                                ParagraphIndex = i,
                                Offset = offset,
                                Latex = m.ToLatex(),
                                Mode = m.DisplayMode == MathDisplayMode.Display ? "display" : "inline",
                                Number = m.EquationNumber,
                                Framed = m.FrameEnabled,
                                Linear = m.LinearMode,
                            });
                            break;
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
                Inline container;
                if (!string.IsNullOrEmpty(rec.Tree))
                {
                    WFMath.Model.MathNode root;
                    try { root = MathSerializer.Parse(rec.Tree); }
                    catch { root = new WFMath.Model.MathRow(); }
                    container = new InlineUIContainer(new WFMathEditor { Root = root });
                }
                else
                {
                    var m = new MathEditorControl
                    {
                        Latex = rec.Latex,
                        DisplayMode = rec.Mode == "display" ? MathDisplayMode.Display : MathDisplayMode.Inline,
                        EquationNumber = rec.Number,
                        FrameEnabled = rec.Framed,
                        LinearMode = rec.Linear,
                    };
                    container = new InlineUIContainer(m);
                }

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
