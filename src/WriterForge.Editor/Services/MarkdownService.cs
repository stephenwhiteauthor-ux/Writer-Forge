using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Markdown (.md) import/export for documents. Export covers headings,
    /// paragraphs with bold/italic, lists, pipe tables, and code blocks;
    /// import rebuilds the same subset plus fenced code and quotes.
    /// </summary>
    public static class MarkdownService
    {
        // ==================== EXPORT ====================

        public static string Export(FlowDocument document)
        {
            var sb = new StringBuilder();
            var first = document.Blocks.FirstOrDefault() as Section;
            var blocks = first?.Blocks ?? document.Blocks;
            WriteBlocks(blocks, sb);
            return sb.ToString().TrimEnd() + Environment.NewLine;
        }

        private static void WriteBlocks(IEnumerable<Block> blocks, StringBuilder sb)
        {
            foreach (var b in blocks) WriteBlock(b, sb);
        }

        private static void WriteBlock(Block b, StringBuilder sb)
        {
            switch (b)
            {
                case Section s:
                    WriteBlocks(s.Blocks, sb);
                    break;
                case Paragraph p:
                    WriteParagraph(p, sb);
                    break;
                case List list:
                    var n = 0;
                    var ordered = list.MarkerStyle is not (TextMarkerStyle.Disc or TextMarkerStyle.Circle
                        or TextMarkerStyle.Square or TextMarkerStyle.Box or TextMarkerStyle.None);
                    foreach (var item in list.ListItems)
                    {
                        n++;
                        var marker = ordered ? $"{n}. " : "- ";
                        foreach (var ib in item.Blocks)
                        {
                            if (ib is Paragraph ip)
                            {
                                sb.Append(marker);
                                WriteInlines(ip.Inlines, sb);
                                sb.Append('\n');
                            }
                            else WriteBlock(ib, sb);
                        }
                    }
                    sb.Append('\n');
                    break;
                case Table table:
                    WriteTable(table, sb);
                    break;
                case BlockUIContainer { Child: CodeBlockControl code }:
                    sb.Append("```").Append(LanguageTag(code.LanguageId)).Append('\n');
                    sb.Append(code.Text.TrimEnd('\r', '\n')).Append('\n');
                    sb.Append("```\n\n");
                    break;
                case BlockUIContainer { Child: DirectoryTreeControl tree }:
                    sb.Append("```\n").Append(tree.PlainText).Append("\n```\n\n");
                    break;
            }
        }

        private static void WriteParagraph(Paragraph p, StringBuilder sb)
        {
            var level = StyleKeys.HeadingLevel(EditorTags.GetStyleKey(p));
            if (level > 0)
            {
                sb.Append('#', level).Append(' ');
                WriteInlines(p.Inlines, sb);
                sb.Append("\n\n");
                return;
            }
            var key = EditorTags.GetStyleKey(p);
            if (key == "StyleQuote")
            {
                sb.Append("> ");
                WriteInlines(p.Inlines, sb);
                sb.Append("\n\n");
                return;
            }
            WriteInlines(p.Inlines, sb);
            sb.Append("\n\n");
        }

        private static void WriteInlines(IEnumerable<Inline> inlines, StringBuilder sb)
        {
            foreach (var inline in inlines)
            {
                switch (inline)
                {
                    case Run run:
                        WriteRun(run, sb);
                        break;
                    case LineBreak:
                        sb.Append("  \n");
                        break;
                    case Hyperlink link:
                        WriteInlines(link.Inlines, sb);
                        break;
                    case Span span:
                        WriteInlines(span.Inlines, sb);
                        break;
                    case InlineUIContainer { Child: TextBlock tb }:
                        sb.Append(tb.Text);
                        break;
                }
            }
        }

        private static void WriteRun(Run run, StringBuilder sb)
        {
            var text = run.Text.Replace("\\", "\\\\").Replace("*", "\\*");
            if (string.IsNullOrEmpty(text)) return;
            var bold = run.FontWeight.Equals(FontWeights.Bold);
            var italic = run.FontStyle == FontStyles.Italic;
            if (bold && italic) sb.Append("***").Append(text).Append("***");
            else if (bold) sb.Append("**").Append(text).Append("**");
            else if (italic) sb.Append('*').Append(text).Append('*');
            else sb.Append(text);
        }

        private static void WriteTable(Table table, StringBuilder sb)
        {
            var rows = table.RowGroups.SelectMany(g => g.Rows).ToList();
            if (rows.Count == 0) return;
            var colCount = rows.Max(r => r.Cells.Count);
            for (var ri = 0; ri < rows.Count; ri++)
            {
                var cells = new List<string>();
                for (var c = 0; c < colCount; c++)
                {
                    var cellText = c < rows[ri].Cells.Count
                        ? CellText(rows[ri].Cells[c])
                        : "";
                    cells.Add(cellText.Replace("|", "\\|").Replace("\n", " "));
                }
                sb.Append("| ").Append(string.Join(" | ", cells)).Append(" |\n");
                if (ri == 0)
                    sb.Append("|").Append(string.Concat(Enumerable.Repeat(" --- |", colCount))).Append('\n');
            }
            sb.Append('\n');
        }

        private static string CellText(TableCell cell)
        {
            var sb = new StringBuilder();
            foreach (var b in cell.Blocks)
            {
                if (b is Paragraph p) WriteInlines(p.Inlines, sb);
                else if (b is Table t) { /* nested tables flattened */ WriteTable(t, sb); }
                sb.Append(' ');
            }
            return sb.ToString().Trim();
        }

        private static string LanguageTag(string languageId) => languageId switch
        {
            "csharp" => "csharp",
            "python" => "python",
            "cpp" => "cpp",
            "javascript" or "js" or "typescript" or "ts" => "javascript",
            "json" => "json",
            "xml" => "xml",
            "html" => "html",
            "css" => "css",
            "sql" => "sql",
            "powershell" => "powershell",
            _ => "text",
        };

        // ==================== IMPORT ====================

        public static FlowDocument Import(string markdown)
        {
            var doc = new FlowDocument();
            var section = new Section();
            doc.Blocks.Add(section);

            var lines = markdown.Replace("\r\n", "\n").Split('\n');
            var i = 0;
            List? bulletList = null;
            List? numberList = null;
            var inCode = false;
            var codeLang = "";
            var codeText = new StringBuilder();

            void FlushLists()
            {
                if (bulletList is not null) { section.Blocks.Add(bulletList); bulletList = null; }
                if (numberList is not null) { section.Blocks.Add(numberList); numberList = null; }
            }

            while (i < lines.Length)
            {
                var line = lines[i];

                if (line.TrimStart().StartsWith("```"))
                {
                    if (inCode)
                    {
                        var code = new CodeBlockControl
                        {
                            LanguageId = MapLanguage(codeLang),
                            Text = codeText.ToString().TrimEnd('\n'),
                        };
                        section.Blocks.Add(new BlockUIContainer(code));
                        codeText.Clear();
                        inCode = false;
                    }
                    else
                    {
                        FlushLists();
                        inCode = true;
                        codeLang = line.Trim()[3..].Trim();
                    }
                    i++;
                    continue;
                }
                if (inCode)
                {
                    codeText.AppendLine(line);
                    i++;
                    continue;
                }

                var trimmed = line.TrimEnd();
                if (trimmed.Length == 0) { FlushLists(); i++; continue; }

                // headings
                var hashes = 0;
                while (hashes < trimmed.Length && trimmed[hashes] == '#') hashes++;
                if (hashes is >= 1 and <= 6 && hashes < trimmed.Length && trimmed[hashes] == ' ')
                {
                    FlushLists();
                    var level = Math.Min(6, hashes);
                    var p = new Paragraph();
                    AddInlineRuns(p.Inlines, trimmed[(hashes + 1)..].Trim());
                    EditorTags.SetStyleKey(p, $"StyleHeading{level}");
                    section.Blocks.Add(p);
                    i++;
                    continue;
                }

                // quote
                if (trimmed.StartsWith("> "))
                {
                    FlushLists();
                    var p = new Paragraph();
                    AddInlineRuns(p.Inlines, trimmed[2..]);
                    EditorTags.SetStyleKey(p, "StyleQuote");
                    section.Blocks.Add(p);
                    i++;
                    continue;
                }

                // bullet
                var bullet = Regex.Match(trimmed, @"^\s*[-*+]\s+(.*)$");
                if (bullet.Success)
                {
                    numberList = null;
                    bulletList ??= new List { MarkerStyle = TextMarkerStyle.Disc };
                    bulletList.ListItems.Add(new ListItem(MakePara(bullet.Groups[1].Value)));
                    i++;
                    continue;
                }

                // numbered
                var num = Regex.Match(trimmed, @"^\s*\d+[.)]\s+(.*)$");
                if (num.Success)
                {
                    bulletList = null;
                    numberList ??= new List { MarkerStyle = TextMarkerStyle.Decimal };
                    numberList.ListItems.Add(new ListItem(MakePara(num.Groups[1].Value)));
                    i++;
                    continue;
                }

                // pipe table
                if (trimmed.StartsWith('|') && i + 1 < lines.Length &&
                    Regex.IsMatch(lines[i + 1].Trim(), @"^\|?[\s\-:|]+\|?[\s\-:|]*$"))
                {
                    FlushLists();
                    var rows = new List<string[]>();
                    while (i < lines.Length && lines[i].Trim().StartsWith('|'))
                    {
                        if (!Regex.IsMatch(lines[i].Trim(), @"^\|?[\s\-:|]+\|?[\s\-:|]*$"))
                            rows.Add(SplitRow(lines[i].Trim()));
                        i++;
                    }
                    section.Blocks.Add(BuildTable(rows));
                    continue;
                }

                FlushLists();
                var para = new Paragraph();
                AddInlineRuns(para.Inlines, trimmed.Trim());
                section.Blocks.Add(para);
                i++;
            }
            FlushLists();
            if (inCode && codeText.Length > 0)
            {
                var code = new CodeBlockControl { LanguageId = MapLanguage(codeLang), Text = codeText.ToString().TrimEnd('\n') };
                section.Blocks.Add(new BlockUIContainer(code));
            }
            return doc;
        }

        private static Paragraph MakePara(string text)
        {
            var p = new Paragraph();
            AddInlineRuns(p.Inlines, text);
            return p;
        }

        private static string[] SplitRow(string line)
        {
            var t = line.Trim().Trim('|');
            return t.Split('|').Select(c => c.Trim()).ToArray();
        }

        private static Table BuildTable(List<string[]> rows)
        {
            var table = new Table { BorderThickness = new Thickness(1) };
            var group = new TableRowGroup();
            foreach (var cells in rows)
            {
                var row = new TableRow();
                foreach (var cellText in cells)
                {
                    var p = new Paragraph();
                    AddInlineRuns(p.Inlines, cellText);
                    row.Cells.Add(new TableCell(p)
                    {
                        BorderBrush = Brushes.LightGray,
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(4, 2, 4, 2),
                    });
                }
                group.Rows.Add(row);
            }
            table.RowGroups.Add(group);
            return table;
        }

        private static string MapLanguage(string tag) => tag.ToLowerInvariant() switch
        {
            "cs" or "c#" => "csharp",
            "py" => "python",
            "cpp" or "c++" => "cpp",
            "js" or "javascript" or "ts" or "typescript" => "javascript",
            "ps" or "ps1" or "powershell" => "powershell",
            "sh" or "bash" or "shell" => "powershell",
            "yml" => "yaml",
            "" or "text" or "txt" => "text",
            _ => tag.ToLowerInvariant(),
        };

        /// <summary>Parse **bold**, *italic*, `code` and [text](url) inline markup.</summary>
        private static void AddInlineRuns(InlineCollection inlines, string text)
        {
            var i = 0;
            var buf = new StringBuilder();
            void Flush()
            {
                if (buf.Length > 0)
                {
                    inlines.Add(new Run(buf.ToString()));
                    buf.Clear();
                }
            }

            while (i < text.Length)
            {
                if (text[i] == '`' && i + 1 < text.Length)
                {
                    var end = text.IndexOf('`', i + 1);
                    if (end > i + 1)
                    {
                        Flush();
                        var code = text[(i + 1)..end];
                        inlines.Add(new InlineUIContainer(new Border
                        {
                            Background = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)),
                            BorderBrush = new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)),
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(2),
                            Padding = new Thickness(2, 0, 2, 0),
                            Child = new TextBlock
                            {
                                Text = code,
                                FontFamily = new FontFamily("Consolas"),
                                FontSize = 11,
                            },
                        }) { BaselineAlignment = BaselineAlignment.TextBottom });
                        i = end + 1;
                        continue;
                    }
                }
                if (text[i] == '*' && i + 1 < text.Length && text[i + 1] != ' ')
                {
                    var triple = i + 2 < text.Length && text[i + 1] == '*' && text[i + 2] == '*';
                    var markerLen = triple ? 3 : 1;
                    var end = text.IndexOf(triple ? "***" : "*", i + markerLen);
                    // for single *, skip if next char is '*' (part of **)
                    if (!triple && i + 1 < text.Length && text[i + 1] == '*') { buf.Append('*'); i++; continue; }
                    if (end > i + markerLen)
                    {
                        Flush();
                        var inner = text[(i + markerLen)..end];
                        var run = new Run(inner)
                        {
                            FontWeight = FontWeights.Bold,
                            FontStyle = triple ? FontStyles.Italic : FontStyles.Normal,
                        };
                        if (!triple)
                        {
                            // could be bold or italic — bold if closing is '**'
                            var close2 = text.IndexOf("**", i + 1);
                            if (close2 > i + 1 && (end < 0 || close2 < end))
                            {
                                run.Text = text[(i + 2)..close2];
                                run.FontStyle = FontStyles.Normal;
                                inlines.Add(run);
                                i = close2 + 2;
                                continue;
                            }
                        }
                        inlines.Add(run);
                        i = end + markerLen;
                        continue;
                    }
                }
                if (text[i] == '[')
                {
                    var close = text.IndexOf(']');
                    var open = close >= 0 && close + 1 < text.Length && text[close + 1] == '('
                        ? text.IndexOf(')', close + 2) : -1;
                    if (close > i + 1 && open > close)
                    {
                        Flush();
                        var label = text[(i + 1)..close];
                        var url = text[(close + 2)..open];
                        var link = new Hyperlink(new Run(label)) { NavigateUri = new Uri(url, UriKind.RelativeOrAbsolute) };
                        inlines.Add(link);
                        i = open + 1;
                        continue;
                    }
                }
                if (text[i] == '\\' && i + 1 < text.Length && "\\`*_{}[]()#+-.!|".Contains(text[i + 1]))
                {
                    buf.Append(text[i + 1]);
                    i += 2;
                    continue;
                }
                buf.Append(text[i]);
                i++;
            }
            Flush();
        }
    }
}
