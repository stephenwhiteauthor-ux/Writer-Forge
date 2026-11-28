using System.Windows;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Generates a truth-table grid (2–5 variables) as a document table with
    /// T/F rows and an optional blank Result column.
    /// </summary>
    public partial class TruthTableWindow : Window
    {
        private readonly EditorControl _editor;

        public TruthTableWindow(EditorControl editor)
        {
            InitializeComponent();
            _editor = editor;
            VarCount.SelectionChanged += (_, _) => UpdatePreview();
            NamesBox.TextChanged += (_, _) => UpdatePreview();
            ResultCol.Click += (_, _) => UpdatePreview();
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            var n = VarCount.SelectedIndex + 2;
            var rows = 1 << n;
            PreviewText.Text = $"Will insert a {n + (ResultCol.IsChecked == true ? 1 : 0)}-column table with {rows} data rows.";
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            var n = VarCount.SelectedIndex + 2;
            var names = (NamesBox.Text ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var headers = Enumerable.Range(0, n)
                .Select(i => i < names.Length ? names[i] : $"p{i + 1}")
                .ToList();
            var cols = headers.Count + (ResultCol.IsChecked == true ? 1 : 0);

            var rows = new List<IReadOnlyList<string>> { headers.Concat(
                ResultCol.IsChecked == true ? new[] { "Result" } : Array.Empty<string>()).ToList() };

            for (var v = 0; v < (1 << n); v++)
            {
                var row = new List<string>();
                for (var i = 0; i < n; i++)
                {
                    // variable i toggles fastest-varying from the right
                    var bit = (v >> (n - 1 - i)) & 1;
                    row.Add(bit == 1 ? "T" : "F");
                }
                if (ResultCol.IsChecked == true) row.Add("");
                rows.Add(row);
            }

            _editor.InsertTableData(rows);
            DialogResult = true;
            Close();
        }
    }
}
