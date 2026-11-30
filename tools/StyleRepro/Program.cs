using System.Windows;
using System.Windows.Documents;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Documents;

namespace StyleRepro;

/// <summary>
/// Headless repro for the "caret before text + apply style" crash.
/// Usage: StyleRepro &lt;scenario&gt;
///   para    — paragraph style (Heading 1) on collapsed caret before text
///   char    — character style on collapsed caret before text
///   list    — list style on collapsed caret before text
///   table   — table style inside a table, collapsed caret
///   sel     — same as para but with a non-empty selection
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var scenario = args.Length > 0 ? args[0] : "para";
        var app = new Application();
        var editor = new EditorControl();

        try
        {
            editor.NewDocument();
            var rtb = editor.DocumentSurface;
            var doc = rtb.Document;

            Paragraph caretPara;
            if (scenario == "table")
            {
                var cellPara = new Paragraph(new Run("cell text"));
                var cell = new TableCell { Blocks = { cellPara } };
                var row = new TableRow { Cells = { cell } };
                var group = new TableRowGroup { Rows = { row } };
                var table = new Table { RowGroups = { group } };
                doc.Blocks.Add(table);
                caretPara = cellPara;
            }
            else
            {
                caretPara = new Paragraph(new Run("hello world"));
                doc.Blocks.Add(caretPara);
            }

            // Collapsed caret BEFORE the first character.
            var start = caretPara.ContentStart;
            rtb.CaretPosition = start;
            rtb.Focus();
            rtb.Selection.Select(start, start);
            Console.WriteLine($"caret set: {scenario}, selection empty={rtb.Selection.IsEmpty}");

            string key;
            switch (scenario)
            {
                case "char":
                    key = editor.CreateStyleDefinition(new TemplateStyleRecord
                    {
                        Name = "Emphasis", StyleType = "Character", Bold = true,
                    });
                    break;
                case "list":
                    key = editor.CreateStyleDefinition(new TemplateStyleRecord
                    {
                        Name = "Bulleted", StyleType = "List", Numbering = "Disc",
                    });
                    break;
                case "table":
                    key = editor.CreateStyleDefinition(new TemplateStyleRecord
                    {
                        Name = "Grid", StyleType = "Table", TableBorder = 1.0,
                    });
                    break;
                case "sel":
                    rtb.Selection.Select(caretPara.ContentStart, caretPara.ContentEnd);
                    key = "StyleHeading1";
                    break;
                default:
                    key = "StyleHeading1";
                    break;
            }
            Console.WriteLine($"applying style key={key}");
            editor.SetStyle(key);
            Console.WriteLine("SetStyle returned — no crash");
            Console.WriteLine("done");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"EXCEPTION: {ex}");
            return 2;
        }
    }
}
