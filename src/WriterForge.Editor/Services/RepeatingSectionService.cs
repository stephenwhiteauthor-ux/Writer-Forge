using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Documents;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Persists RepeatingSectionControl blocks — same anchoring strategy as
    /// TreeBlockService (re-insert before the recorded paragraph index).
    /// </summary>
    internal static class RepeatingSectionService
    {
        public static List<RepeatingSectionRecord> Collect(FlowDocument document)
        {
            var records = new List<RepeatingSectionRecord>();
            var seen = 0;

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
                        case BlockUIContainer buc when buc.Child is RepeatingSectionControl rs:
                            records.Add(new RepeatingSectionRecord
                            {
                                BeforeParagraph = seen,
                                Title = rs.Title,
                                Fields = string.Join('|', rs.Fields),
                                RowsJson = rs.RowsToJson(),
                            });
                            break;
                    }
                }
            }
            Walk(document.Blocks);
            return records;
        }

        public static void Apply(FlowDocument document, IReadOnlyList<RepeatingSectionRecord> records)
        {
            var paragraphs = BlockTree.AllParagraphs(document).ToList();
            var valid = records
                .Where(r => r.BeforeParagraph >= 0 && r.BeforeParagraph <= paragraphs.Count)
                .OrderBy(r => r.BeforeParagraph)
                .ToList();
            foreach (var rec in valid)
            {
                var fields = (rec.Fields ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length == 0) fields = new[] { "Field 1" };
                string?[][] rows;
                try
                {
                    rows = JsonSerializer.Deserialize<string?[][]>(rec.RowsJson ?? "[]") ?? Array.Empty<string?[]>();
                }
                catch { rows = Array.Empty<string?[]>(); }

                var rs = new RepeatingSectionControl { Title = rec.Title };
                rs.SetData(fields, rows);
                var container = new BlockUIContainer(rs);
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
    }
}
