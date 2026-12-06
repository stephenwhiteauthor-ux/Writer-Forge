using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Win32;
using WriterForge.Editor.Documents;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Mail merge dialog: pick a CSV data source, preview rows, see which
    /// tagged content controls in the document act as merge fields, then
    /// produce one combined document or a folder of per-record files.
    /// </summary>
    public partial class MailMergeWindow : Window
    {
        private readonly FlowDocument _template;
        private readonly DocumentMetadata? _meta;
        private MailMergeService.CsvTable? _table;

        public MailMergeWindow(FlowDocument template, DocumentMetadata? meta = null)
        {
            InitializeComponent();
            _template = template;
            _meta = meta;
            RefreshFields();
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Choose data source",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                _table = MailMergeService.LoadCsv(dlg.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not read the CSV file:\n{ex.Message}",
                    "Mail Merge", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            CsvPathBox.Text = dlg.FileName;
            ShowPreview();
            RefreshFields();
            StatusText.Text = $"{_table.Rows.Count} record(s), {_table.Headers.Count} column(s).";
        }

        private void FolderBrowse_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FolderPickerWindow { Owner = this };
            if (picker.ShowDialog() == true && picker.SelectedPath is { } path)
                FolderPathBox.Text = path;
        }

        private void Mode_Changed(object sender, RoutedEventArgs e)
        {
            var folder = ModeFolder.IsChecked == true;
            FolderLabel.Visibility = folder ? Visibility.Visible : Visibility.Collapsed;
            FolderPathBox.Visibility = folder ? Visibility.Visible : Visibility.Collapsed;
            FolderBrowseBtn.Visibility = folder ? Visibility.Visible : Visibility.Collapsed;
            NameColLabel.Visibility = folder ? Visibility.Visible : Visibility.Collapsed;
            NameColBox.Visibility = folder ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowPreview()
        {
            PreviewGrid.ItemsSource = null;
            if (_table is null || _table.Headers.Count == 0) return;
            var dt = new System.Data.DataTable();
            foreach (var h in _table.Headers) dt.Columns.Add(h);
            foreach (var row in _table.Rows.Take(5))
            {
                var dr = dt.NewRow();
                for (var c = 0; c < _table.Headers.Count; c++)
                    dr[c] = row.TryGetValue(_table.Headers[c], out var v) ? v : "";
                dt.Rows.Add(dr);
            }
            PreviewGrid.ItemsSource = dt.DefaultView;

            NameColBox.ItemsSource = null;
            NameColBox.ItemsSource = _table.Headers.ToList();
            NameColBox.SelectedIndex = 0;
        }

        private void RefreshFields()
        {
            var fields = MailMergeService.FindFields(_template);
            if (_table is null)
            {
                FieldSummary.Text = fields.Count == 0
                    ? "No tagged fields found. Insert merge fields from the Developer tab (Controls → field Tag = column name)."
                    : $"{fields.Count} tagged field(s) found — load a CSV to match them to columns.";
                FieldList.Text = string.Join(", ", fields.Select(f => f.Tag).Distinct());
                return;
            }
            var (matched, unmatched) = MailMergeService.MatchFields(fields, _table);
            var groups = matched.GroupBy(f => f.Tag)
                .Select(g => $"{g.Key} ×{g.Count()}");
            FieldSummary.Text = $"{matched.Count} field(s) matched to columns; {unmatched.Count} unmatched.";
            FieldList.Text = string.Join(",  ", groups);
            if (unmatched.Count > 0)
                FieldList.Text += $"\nUnmatched (left as typed): {string.Join(", ", unmatched.Select(f => f.Tag).Distinct())}";
        }

        private void Merge_Click(object sender, RoutedEventArgs e)
        {
            if (_table is null || _table.Rows.Count == 0)
            {
                StatusText.Text = "Choose a CSV data source first.";
                return;
            }
            var format = (FormatBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "docx";
            try
            {
                if (ModeFolder.IsChecked == true)
                    MergeToFolder(format);
                else
                    MergeToSingle(format);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Merge failed:\n{ex.Message}", "Mail Merge",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void MergeToSingle(string format)
        {
            var letters = MailMergeService.MergeLetters(_template, _table!);
            var dlg = new SaveFileDialog
            {
                Title = "Save merged document",
                FileName = "MergedLetters",
                Filter = format switch
                {
                    "pdf" => "PDF (*.pdf)|*.pdf",
                    "wforge" => "WriterForge (*.wforge)|*.wforge",
                    _ => "Word (*.docx)|*.docx",
                },
            };
            if (dlg.ShowDialog(this) != true) return;
            Export(letters, dlg.FileName, format);
            StatusText.Text = $"Saved {Path.GetFileName(dlg.FileName)} ({_table!.Rows.Count} records).";
        }

        private void MergeToFolder(string format)
        {
            if (string.IsNullOrWhiteSpace(FolderPathBox.Text))
            {
                StatusText.Text = "Choose an output folder.";
                return;
            }
            var dir = FolderPathBox.Text;
            Directory.CreateDirectory(dir);
            var nameCol = NameColBox.SelectedItem as string;
            var ext = format;
            for (var i = 0; i < _table!.Rows.Count; i++)
            {
                var doc = MailMergeService.MergeRow(_template, _table, i);
                var raw = nameCol is not null ? _table.Value(i, nameCol) : null;
                var name = string.IsNullOrWhiteSpace(raw) ? $"Record_{i + 1:000}" : raw!;
                name = string.Concat(name.Split(Path.GetInvalidFileNameChars()));
                var path = Path.Combine(dir, $"{name}.{ext}");
                var n = 1;
                while (File.Exists(path))
                    path = Path.Combine(dir, $"{name}_{++n}.{ext}");
                Export(doc, path, format);
            }
            StatusText.Text = $"Wrote {_table.Rows.Count} file(s) to {dir}.";
        }

        private void Export(FlowDocument doc, string path, string format)
        {
            switch (format)
            {
                case "pdf":
                    PdfExportService.Export(doc, path, _meta);
                    break;
                case "wforge":
                    WforgePackage.Save(path, doc, _meta ?? new DocumentMetadata());
                    break;
                default:
                    DocxService.Export(path, doc);
                    break;
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
