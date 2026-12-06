using System.IO;
using System.Text;
using System.Windows.Controls;
using System.Windows.Documents;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Mail merge: CSV data source + tagged content controls as fields.
    /// Any content control whose Tag matches a CSV column name (case-insensitive)
    /// is treated as a merge field; on merge it is replaced by plain text.
    /// Other controls are flattened to their current value (or blank).
    /// </summary>
    public static class MailMergeService
    {
        public sealed class CsvTable
        {
            public List<string> Headers { get; } = new();
            public List<Dictionary<string, string>> Rows { get; } = new();
            /// <summary>Case-insensitive column lookup.</summary>
            public string? Value(int row, string column)
            {
                if (row < 0 || row >= Rows.Count) return null;
                var dict = Rows[row];
                foreach (var kv in dict)
                    if (string.Equals(kv.Key, column, StringComparison.OrdinalIgnoreCase))
                        return kv.Value;
                return null;
            }
        }

        /// <summary>Parse a CSV file (quoted fields, embedded commas/newlines, BOM).</summary>
        public static CsvTable LoadCsv(string path)
        {
            var table = new CsvTable();
            var lines = ParseCsv(File.ReadAllText(path));
            if (lines.Count == 0) return table;
            table.Headers.AddRange(lines[0]);
            for (var i = 1; i < lines.Count; i++)
            {
                var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (var c = 0; c < table.Headers.Count; c++)
                    row[table.Headers[c]] = c < lines[i].Count ? lines[i][c] : "";
                table.Rows.Add(row);
            }
            return table;
        }

        private static List<List<string>> ParseCsv(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var field = new StringBuilder();
            var inQuotes = false;
            var i = 0;
            // Skip UTF-8 BOM.
            if (text.Length > 0 && text[0] == '﻿') i = 1;
            for (; i < text.Length; i++)
            {
                var ch = text[i];
                if (inQuotes)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else field.Append(ch);
                }
                else if (ch == '"') inQuotes = true;
                else if (ch == ',') { row.Add(field.ToString()); field.Clear(); }
                else if (ch == '\r') { /* handled by \n */ }
                else if (ch == '\n')
                {
                    row.Add(field.ToString()); field.Clear();
                    if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                    row = new List<string>();
                }
                else field.Append(ch);
            }
            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
            }
            return rows;
        }

        /// <summary>Content-control records in the document that carry a Tag.</summary>
        public static List<ContentControlRecord> FindFields(FlowDocument document) =>
            ContentControlService.Collect(document).Where(r => !string.IsNullOrWhiteSpace(r.Tag)).ToList();

        /// <summary>Which tagged fields match CSV columns (case-insensitive).</summary>
        public static (List<ContentControlRecord> Matched, List<ContentControlRecord> Unmatched)
            MatchFields(IEnumerable<ContentControlRecord> fields, CsvTable table)
        {
            var matched = new List<ContentControlRecord>();
            var unmatched = new List<ContentControlRecord>();
            foreach (var f in fields)
                (table.Headers.Any(h => string.Equals(h, f.Tag, StringComparison.OrdinalIgnoreCase))
                    ? matched : unmatched).Add(f);
            return (matched, unmatched);
        }

        /// <summary>
        /// Produce a merged copy of <paramref name="template"/> for one CSV row.
        /// Merge-field controls become plain text; every other control flattens
        /// to its current value (blank when untouched).
        /// </summary>
        public static FlowDocument MergeRow(FlowDocument template, CsvTable table, int rowIndex)
        {
            var copy = DocumentCopier.Copy(template);
            var records = ContentControlService.Collect(template);
            if (records.Count == 0) return copy;

            var copyParas = BlockTree.AllParagraphs(copy).ToList();
            var byPara = records
                .GroupBy(r => r.ParagraphIndex)
                .ToDictionary(g => g.Key, g => g.OrderBy(r => r.Offset).ToList());

            foreach (var (paraIndex, recs) in byPara)
            {
                if (paraIndex < 0 || paraIndex >= copyParas.Count) continue;
                var para = copyParas[paraIndex];
                // Controls were dropped by the copier: each leaves an empty
                // InlineUIContainer. Pair them in document order.
                var empties = para.Inlines
                    .OfType<InlineUIContainer>()
                    .Where(c => c.Child is null)
                    .ToList();
                var n = Math.Min(recs.Count, empties.Count);
                for (var k = 0; k < n; k++)
                {
                    var rec = recs[k];
                    var value = table.Value(rowIndex, rec.Tag ?? "") ?? rec.Value ?? "";
                    var run = new Run(value);
                    var container = empties[k];
                    para.Inlines.InsertBefore(container, run);
                    para.Inlines.Remove(container);
                }
            }
            return copy;
        }

        /// <summary>
        /// Merge every CSV row into one FlowDocument — each record starts on a
        /// fresh page (page break before the first block of records 2..N).
        /// </summary>
        public static FlowDocument MergeLetters(FlowDocument template, CsvTable table)
        {
            var result = new FlowDocument
            {
                PageWidth = template.PageWidth,
                PageHeight = template.PageHeight,
                PagePadding = template.PagePadding,
                ColumnWidth = template.ColumnWidth,
                IsColumnWidthFlexible = template.IsColumnWidthFlexible,
                FlowDirection = template.FlowDirection,
            };
            for (var row = 0; row < table.Rows.Count; row++)
            {
                var merged = MergeRow(template, table, row);
                var copies = merged.Blocks.Select(CopyBlockShallow).Where(b => b is not null).Cast<Block>().ToList();
                if (row > 0 && !copies.Any(MarkBreakBefore))
                    copies.Insert(0, new Paragraph { BreakPageBefore = true });
                foreach (var b in copies) result.Blocks.Add(b);
            }
            return result;
        }

        /// <summary>Set BreakPageBefore on the first paragraph reachable inside a block.</summary>
        private static bool MarkBreakBefore(Block block)
        {
            switch (block)
            {
                case Paragraph p:
                    p.BreakPageBefore = true;
                    return true;
                case Section s:
                    foreach (var b in s.Blocks) if (MarkBreakBefore(b)) return true;
                    return false;
                case List l:
                    foreach (ListItem item in l.ListItems)
                        foreach (var b in item.Blocks) if (MarkBreakBefore(b)) return true;
                    return false;
                case Table t:
                    foreach (TableRowGroup g in t.RowGroups)
                        foreach (TableRow r in g.Rows)
                            foreach (TableCell c in r.Cells)
                                foreach (var b in c.Blocks) if (MarkBreakBefore(b)) return true;
                    return false;
                default:
                    return false;
            }
        }

        private static Block? CopyBlockShallow(Block b) => b switch
        {
            Paragraph p => DocumentCopier.CopyParagraph(p),
            Section s => CopySectionShallow(s),
            List l => CopyListShallow(l),
            Table t => DocumentCopier.Copy(t),
            _ => null,
        };

        private static Section CopySectionShallow(Section s)
        {
            var copy = new Section();
            foreach (var b in s.Blocks)
                if (CopyBlockShallow(b) is { } cb) copy.Blocks.Add(cb);
            return copy;
        }

        private static List CopyListShallow(List l)
        {
            var copy = new List { MarkerStyle = l.MarkerStyle, StartIndex = l.StartIndex };
            foreach (ListItem item in l.ListItems)
            {
                var li = new ListItem();
                foreach (var b in item.Blocks)
                    if (CopyBlockShallow(b) is { } cb) li.Blocks.Add(cb);
                copy.ListItems.Add(li);
            }
            return copy;
        }
    }
}
