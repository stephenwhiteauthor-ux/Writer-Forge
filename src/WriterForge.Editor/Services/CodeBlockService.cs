using System.Windows.Controls;
using System.Windows.Documents;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Persists block-level code listings. RTF cannot carry a BlockUIContainer,
    /// so each CodeBlockControl is recorded in metadata keyed by the index of
    /// the paragraph that follows it (AllParagraphs order); on load the control
    /// is re-inserted before that paragraph.
    /// </summary>
    internal static class CodeBlockService
    {
        public static List<CodeBlockRecord> Collect(FlowDocument document)
        {
            var records = new List<CodeBlockRecord>();
            var paraCount = BlockTree.AllParagraphs(document).Count();
            var seen = 0; // paragraphs encountered so far == index of next paragraph

            void Walk(IEnumerable<Block> blocks)
            {
                foreach (var b in blocks)
                {
                    switch (b)
                    {
                        case Paragraph:
                            seen++;
                            break;
                        case Section section:
                            Walk(section.Blocks);
                            break;
                        case List list:
                            foreach (var item in list.ListItems) Walk(item.Blocks);
                            break;
                        case BlockUIContainer buc when buc.Child is CodeBlockControl code:
                            records.Add(MakeRecord(code, buc, seen));
                            break;
                    }
                }
            }
            Walk(document.Blocks);
            return records;
        }

        private static CodeBlockRecord MakeRecord(CodeBlockControl c, BlockUIContainer buc, int beforeParagraph)
        {
            static string Flat(Dictionary<int, int> d)
                => string.Join(';', d.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}:{kv.Value}"));
            return new CodeBlockRecord
            {
                BeforeParagraph = beforeParagraph,
                Kind = c.Kind.ToString().ToLowerInvariant(),
                LanguageId = c.LanguageId,
                Theme = c.Theme,
                Text = c.Text,
                ShowLineNumbers = c.ShowLineNumbers,
                WordWrap = c.WordWrapEnabled,
                IndentSize = c.IndentSize,
                Caption = c.Caption,
                CaptionBelow = c.CaptionBelow,
                LineHighlights = Flat(c.LineHighlights),
                Callouts = Flat(c.Callouts),
                ElisionsJson = c.ElisionsJson,
                KeepTogether = c.KeepTogether,
                GuideColumn = c.GuideColumn,
                GuideWarn = c.GuideWarn,
                AltText = EditorTags.GetObjectAltText(buc),
                Decorative = EditorTags.GetObjectDecorative(buc),
                Id = EditorTags.EnsureObjectId(buc),
            };
        }

        public static void Apply(FlowDocument document, IReadOnlyList<CodeBlockRecord> records)
        {
            var paragraphs = BlockTree.AllParagraphs(document).ToList();
            var valid = records
                .Where(r => r.BeforeParagraph >= 0 && r.BeforeParagraph <= paragraphs.Count)
                .OrderBy(r => r.BeforeParagraph)
                .ToList();
            foreach (var rec in valid)
            {
                var code = new CodeBlockControl
                {
                    Kind = Enum.TryParse<CodeBlockKind>(rec.Kind, true, out var k) ? k : CodeBlockKind.Code,
                    LanguageId = rec.LanguageId,
                    Theme = rec.Theme,
                    Text = rec.Text,
                    ShowLineNumbers = rec.ShowLineNumbers,
                    WordWrapEnabled = rec.WordWrap,
                    IndentSize = rec.IndentSize,
                    Caption = rec.Caption,
                    CaptionBelow = rec.CaptionBelow,
                };
                code.RestoreAnnotations(ParseFlat(rec.LineHighlights), ParseFlat(rec.Callouts));
                code.KeepTogether = rec.KeepTogether;
                code.GuideColumn = rec.GuideColumn;
                code.GuideWarn = rec.GuideWarn;
                code.RestoreElisions(rec.ElisionsJson);

                var container = new BlockUIContainer(code);
                if (rec.AltText is not null) EditorTags.SetObjectAltText(container, rec.AltText);
                EditorTags.SetObjectDecorative(container, rec.Decorative);
                if (rec.Id is not null) EditorTags.SetObjectId(container, rec.Id);
                if (rec.BeforeParagraph < paragraphs.Count)
                {
                    var target = paragraphs[rec.BeforeParagraph];
                    if (target.Parent is Section sec) sec.Blocks.InsertBefore(target, container);
                    else if (target.Parent is ListItem item) item.Blocks.InsertBefore(target, container);
                    else document.Blocks.InsertBefore(target, container);
                }
                else document.Blocks.Add(container);
            }
        }

        private static Dictionary<int, int> ParseFlat(string? flat)
        {
            var d = new Dictionary<int, int>();
            if (string.IsNullOrEmpty(flat)) return d;
            foreach (var part in flat.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split(':');
                if (kv.Length == 2 && int.TryParse(kv[0], out var k) && int.TryParse(kv[1], out var v))
                    d[k] = v;
            }
            return d;
        }
    }
}
