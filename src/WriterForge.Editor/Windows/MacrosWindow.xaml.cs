using System.IO;
using System.Windows;
using Microsoft.Win32;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Word's Macros dialog equivalent: lists .wmacro action recordings and
    /// .vbmacro Visual Basic scripts in the library folder and offers
    /// Run / Edit / Delete.
    /// </summary>
    public partial class MacrosWindow : Window
    {
        public static string LibraryDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WriterForge", "Macros");

        private readonly EditorControl _editor;

        private sealed class Row
        {
            public required string Path { get; init; }
            public required string Name { get; init; }
            public required string Detail { get; init; }
            public bool IsVb { get; init; }
            public string? VbCode { get; set; }
            public List<MacroAction> Actions { get; set; } = new();
        }

        private readonly List<Row> _rows = new();

        public MacrosWindow(EditorControl editor)
        {
            InitializeComponent();
            _editor = editor;
            Refresh();
        }

        private void Refresh()
        {
            _rows.Clear();
            try
            {
                Directory.CreateDirectory(LibraryDirectory);
                foreach (var file in Directory.GetFiles(LibraryDirectory, "*.wmacro").OrderBy(f => f))
                {
                    var loaded = MacroRecorder.Load(file);
                    _rows.Add(new Row
                    {
                        Path = file,
                        Name = loaded?.Name ?? Path.GetFileNameWithoutExtension(file),
                        Detail = loaded is null ? "(unreadable)" : $"{loaded.Value.Actions.Count} action(s)",
                        Actions = loaded?.Actions ?? new List<MacroAction>(),
                    });
                }
                foreach (var file in Directory.GetFiles(LibraryDirectory, "*.vbmacro").OrderBy(f => f))
                {
                    _rows.Add(new Row
                    {
                        Path = file,
                        Name = Path.GetFileNameWithoutExtension(file),
                        Detail = "Visual Basic",
                        IsVb = true,
                        VbCode = SafeRead(file),
                    });
                }
            }
            catch { /* folder unreadable */ }

            MacroList.ItemsSource = null;
            MacroList.ItemsSource = _rows;
            StatusText.Text = _rows.Count == 0
                ? "No saved macros yet — record one or write VB in the Visual Basic editor."
                : $"{_rows.Count} macro(s) in library.";
        }

        private static string? SafeRead(string path)
        {
            try { return File.ReadAllText(path); } catch { return null; }
        }

        private Row? Selected => MacroList.SelectedItem as Row;

        private void Run_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is not { } row) { StatusText.Text = "Select a macro first."; return; }
            if (row.IsVb)
            {
                if (row.VbCode is null) { StatusText.Text = "Could not read that macro."; return; }
                var api = new MacroApi(_editor);
                var (ok, message) = VbMacroHost.Run(row.VbCode, api);
                StatusText.Text = ok ? $"Ran “{row.Name}”." : message;
                if (!ok) MessageBox.Show(this, message, "Macro Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            if (row.Actions.Count == 0) { StatusText.Text = "That macro has no actions."; return; }
            _editor.PlayMacro(row.Actions);
            StatusText.Text = $"Ran “{row.Name}” ({row.Actions.Count} action(s)).";
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is not { } row) { StatusText.Text = "Select a macro first."; return; }
            if (row.IsVb)
            {
                if (row.VbCode is null) { StatusText.Text = "Could not read that macro."; return; }
                new VbEditorWindow(_editor, row.VbCode, row.Path) { Owner = this }.ShowDialog();
                Refresh();
                return;
            }
            new MacroEditorWindow(row.Name, row.Actions) { Owner = this }.ShowDialog();
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is not { } row) { StatusText.Text = "Select a macro first."; return; }
            try { File.Delete(row.Path); } catch { /* ignore */ }
            Refresh();
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Open Macro",
                Filter = "Macros (*.vbmacro;*.wmacro)|*.vbmacro;*.wmacro",
                InitialDirectory = LibraryDirectory,
            };
            if (dlg.ShowDialog(this) != true) return;
            Directory.CreateDirectory(LibraryDirectory);
            var dest = Path.Combine(LibraryDirectory, Path.GetFileName(dlg.FileName));
            if (!string.Equals(dlg.FileName, dest, StringComparison.OrdinalIgnoreCase))
                File.Copy(dlg.FileName, dest, overwrite: true);
            StatusText.Text = $"Added “{Path.GetFileNameWithoutExtension(dest)}” to the library.";
            Refresh();
        }
    }
}
