using System.IO;
using System.Windows;
using Microsoft.Win32;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Minimal VBA-style editor: write Visual Basic.NET macros against the
    /// <see cref="MacroApi"/> surface and run them through the Roslyn VB
    /// compiler. Saved as .vbmacro files (plain VB source).
    /// </summary>
    public partial class VbEditorWindow : Window
    {
        private readonly EditorControl _editor;
        private string? _filePath;

        private const string StarterCode =
@"Module Macro

    Sub Main(api As MacroApi)
        api.Bold()
        api.InsertText(""Hello from Visual Basic!"")
    End Sub

End Module";

        public VbEditorWindow(EditorControl editor, string? initialCode = null, string? path = null)
        {
            InitializeComponent();
            _editor = editor;
            if (initialCode is not null) CodeBox.Text = initialCode;
            _filePath = path;
            UpdateTitle();
        }

        private void UpdateTitle()
        {
            Title = "Visual Basic Editor" + (_filePath is null ? "" : $" — {Path.GetFileName(_filePath)}");
            FileText.Text = _filePath ?? "(unsaved macro)";
        }

        private void New_Click(object sender, RoutedEventArgs e)
        {
            CodeBox.Text = StarterCode;
            _filePath = null;
            UpdateTitle();
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Open Macro",
                Filter = "VB macro (*.vbmacro;*.vb;*.txt)|*.vbmacro;*.vb;*.txt",
                InitialDirectory = MacrosWindow.LibraryDirectory,
            };
            if (dlg.ShowDialog(this) != true) return;
            CodeBox.Text = File.ReadAllText(dlg.FileName);
            _filePath = dlg.FileName;
            UpdateTitle();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_filePath is not null) { File.WriteAllText(_filePath, CodeBox.Text); return; }
            SaveAs_Click(sender, e);
        }

        private void SaveAs_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Save Macro",
                Filter = "VB macro (*.vbmacro)|*.vbmacro",
                DefaultExt = ".vbmacro",
                FileName = Path.GetFileNameWithoutExtension(_filePath ?? "Macro1"),
                InitialDirectory = MacrosWindow.LibraryDirectory,
            };
            if (dlg.ShowDialog(this) != true) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dlg.FileName)!);
            File.WriteAllText(dlg.FileName, CodeBox.Text);
            _filePath = dlg.FileName;
            UpdateTitle();
        }

        private void Run_Click(object sender, RoutedEventArgs e)
        {
            OutputBox.Clear();
            var api = new MacroApi(_editor);
            var (ok, message) = VbMacroHost.Run(CodeBox.Text, api);
            OutputBox.Text = message;
            OutputBox.Foreground = ok
                ? System.Windows.Media.Brushes.Black
                : System.Windows.Media.Brushes.DarkRed;
        }
    }
}
