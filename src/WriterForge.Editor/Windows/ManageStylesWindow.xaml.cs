using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Manage Styles dialog: the administrative view of every style in the
    /// document — edit, rename, delete, gallery membership, visibility, and
    /// JSON import/export of style definitions.
    /// </summary>
    public partial class ManageStylesWindow : Window
    {
        private readonly EditorControl _editor;
        private bool _loading = true;
        private string? _selectedKey;

        public ManageStylesWindow(EditorControl editor)
        {
            InitializeComponent();
            _editor = editor;
            Reload();
            _loading = false;
        }

        private void Reload()
        {
            StylesBox.Items.Clear();
            foreach (var s in _editor.GetStyleSummaries()
                         .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var text = $"{s.Name}   —   {s.Type}" +
                           (s.IsCustom ? " (custom)" : "") +
                           (s.Hidden ? "  [hidden]" : "");
                StylesBox.Items.Add(new ListBoxItem { Content = text, Tag = s.Key });
            }
        }

        private void StylesBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selectedKey = (StylesBox.SelectedItem as ListBoxItem)?.Tag as string;
            _loading = true;
            try
            {
                if (_selectedKey is { } key)
                {
                    var s = _editor.GetStyleSummaries()
                        .FirstOrDefault(x => x.Key == key);
                    GalleryCheck.IsChecked = s?.IsInGallery == true;
                    GalleryCheck.IsEnabled = s?.IsCustom == true;   // built-ins always show
                    HiddenCheck.IsChecked = s?.Hidden == true;
                }
            }
            finally { _loading = false; }
        }

        private void Option_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading || _selectedKey is not { } key) return;
            if (sender == GalleryCheck)
                _editor.SetStyleInGallery(key, GalleryCheck.IsChecked == true);
            else if (sender == HiddenCheck)
                _editor.SetStyleHidden(key, HiddenCheck.IsChecked == true);
            Reload();
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey is { } key)
            {
                _editor.ModifyStyle(key);
                Reload();
            }
        }

        private void Rename_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey is not { } key) return;
            var name = _editor.GetStyleSummaries()
                .FirstOrDefault(s => s.Key == key)?.Name ?? key;
            var dlg = new TextInputWindow("Rename Style", "Style name:", name)
            { Owner = this };
            if (dlg.ShowDialog() == true && dlg.Value.Trim().Length > 0)
            {
                _editor.RenameStyle(key, dlg.Value.Trim());
                Reload();
            }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey is { } key && _editor.DeleteStyle(key))
                Reload();
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Export styles",
                Filter = "Style definitions (*.json)|*.json",
                FileName = "styles.json",
            };
            if (dlg.ShowDialog() != true) return;

            var records = _editor.GetStyleSummaries()
                .Select(s => _editor.GetStyleRecordSnapshot(s.Key))
                .Where(r => r is not null)
                .Select(r => r!)
                .ToList();
            File.WriteAllText(dlg.FileName,
                JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true }));
            MessageBox.Show(this, $"Exported {records.Count} style(s).",
                "Manage Styles", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void Import_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Import styles",
                Filter = "Style definitions (*.json)|*.json|All files (*.*)|*.*",
            };
            if (dlg.ShowDialog() != true) return;

            List<TemplateStyleRecord> records;
            try
            {
                records = JsonSerializer
                    .Deserialize<List<TemplateStyleRecord>>(File.ReadAllText(dlg.FileName))
                    ?? new List<TemplateStyleRecord>();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not read styles file:\n{ex.Message}",
                    "Manage Styles", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var n = _editor.ImportStyleRecords(records);
            Reload();
            MessageBox.Show(this, $"Imported {n} style(s).",
                "Manage Styles", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
