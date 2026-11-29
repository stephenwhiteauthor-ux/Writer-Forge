using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Microsoft.Win32;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Visual Basic Editor — a mini-VBE for writing and running WriterForge
    /// macros. Multi-module .vbmacro projects, VB syntax highlighting,
    /// Roslyn compile checking with an error list, and a run-target picker.
    /// </summary>
    public partial class VbEditorWindow : Window
    {
        private readonly EditorControl _editor;
        private string? _filePath;
        private readonly VbColorizer _colorizer;
        private readonly List<(string Name, int Start, int Length)> _modules = new();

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
            _colorizer = new VbColorizer(CodeEditor);
            CodeEditor.TextArea.TextView.LineTransformers.Add(_colorizer);
            CodeEditor.Text = initialCode ?? StarterCode;
            CodeEditor.TextChanged += (_, _) =>
            {
                _colorizer.Invalidate();
                RefreshModules();
                RefreshRunTargets();
            };
            CodeEditor.TextArea.Caret.PositionChanged += (_, _) => UpdateStatus();

            _filePath = path;
            RefreshModules();
            RefreshRunTargets();
            UpdateStatus();
            UpdateTitle();
        }

        // ---------------- title / file ----------------

        private void UpdateTitle()
        {
            Title = "Visual Basic Editor" + (_filePath is null ? "" : $" — {Path.GetFileName(_filePath)}");
            FileText.Text = _filePath ?? "(unsaved macro project)";
        }

        private void UpdateStatus()
        {
            var pos = CodeEditor.TextArea.Caret.Position;
            StatusText.Text = $"Ln {pos.Line}, Col {pos.Column}";
        }

        // ---------------- modules ----------------

        private static readonly Regex ModuleStart =
            new(@"^\s*Module\s+([A-Za-z_]\w*)", RegexOptions.Multiline | RegexOptions.Compiled);

        private void RefreshModules()
        {
            _modules.Clear();
            var text = CodeEditor.Text ?? "";
            var starts = ModuleStart.Matches(text);
            foreach (Match m in starts)
            {
                var name = m.Groups[1].Value;
                var endMatch = Regex.Match(text.Substring(m.Index), @"^\s*End\s+Module\b.*$",
                    RegexOptions.Multiline | RegexOptions.IgnoreCase);
                var length = endMatch.Success ? endMatch.Index + endMatch.Length : text.Length - m.Index;
                _modules.Add((name, m.Index, length));
            }

            var prev = ModuleList.SelectedItem as string;
            ModuleList.ItemsSource = null;
            ModuleList.ItemsSource = _modules.Select(m => m.Name).ToList();
            if (prev is not null)
            {
                var idx = _modules.FindIndex(m => m.Name.Equals(prev, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) ModuleList.SelectedIndex = idx;
            }
        }

        private void ModuleList_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ModuleList.SelectedIndex < 0 || ModuleList.SelectedIndex >= _modules.Count) return;
            var m = _modules[ModuleList.SelectedIndex];
            CodeEditor.Select(m.Start, m.Length);
            CodeEditor.Focus();
        }

        private void InsertModule_Click(object sender, RoutedEventArgs e)
        {
            var n = _modules.Count + 1;
            var name = $"Module{n}";
            while (_modules.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                name = $"Module{++n}";
            var snippet = $"\r\n\r\nModule {name}\r\n\r\n    Sub {name}Main(api As MacroApi)\r\n        api.Log(\"Hello from {name}\")\r\n    End Sub\r\n\r\nEnd Module\r\n";
            var doc = CodeEditor.Document;
            var offset = doc.TextLength;
            // trim trailing whitespace so the module sits cleanly at the end
            while (offset > 0 && char.IsWhiteSpace(doc.GetText(offset - 1, 1)[0])) offset--;
            doc.Insert(offset, snippet.TrimStart('\r', '\n'));
            RefreshModules();
            var idx = _modules.FindIndex(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) ModuleList.SelectedIndex = idx;
            CodeEditor.CaretOffset = doc.TextLength;
            CodeEditor.Focus();
        }

        // ---------------- run targets ----------------

        private void RefreshRunTargets()
        {
            RunButton.ContextMenu = null;
            var entries = VbMacroHost.EntryPoints(CodeEditor.Text ?? "");
            if (entries.Count == 0) return;
            var menu = new ContextMenu();
            foreach (var name in entries)
            {
                var item = new MenuItem { Header = name };
                var captured = name;
                item.Click += (_, _) => RunEntry(captured);
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var def = new MenuItem { Header = "(default: Main/Run)" };
            def.Click += (_, _) => RunEntry(null);
            menu.Items.Add(def);
            RunButton.ContextMenu = menu;
            RunButton.ToolTip = $"Right-click to pick a Sub — {entries.Count} found";
        }

        // ---------------- compile / run ----------------

        private void Compile_Click(object sender, RoutedEventArgs e)
        {
            var diags = VbMacroHost.Compile(CodeEditor.Text ?? "");
            ErrorList.ItemsSource = diags;
            var errors = diags.Count(d => d.Severity == "Error");
            var warns = diags.Count - errors;
            StatusText.Text = errors == 0
                ? $"Compile OK — {warns} warning(s)"
                : $"{errors} error(s), {warns} warning(s) — see Error List";
            if (diags.Count > 0) BottomTabs.SelectedIndex = 1;
        }

        private void Run_Click(object sender, RoutedEventArgs e) => RunEntry(null);

        private void RunEntry(string? entryName)
        {
            OutputBox.Clear();
            OutputBox.Foreground = Brushes.Black;
            var api = new MacroApi(_editor);
            var (ok, message) = VbMacroHost.Run(CodeEditor.Text ?? "", api, entryName);
            OutputBox.Text = message;
            OutputBox.Foreground = ok ? Brushes.Black : Brushes.DarkRed;
            StatusText.Text = ok ? "Macro completed." : "Macro failed — see Immediate window.";
        }

        private void ErrorList_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ErrorList.SelectedItem is not VbDiagnostic d) return;
            var doc = CodeEditor.Document;
            if (doc is null) return;
            var line = Math.Clamp(d.Line, 1, doc.LineCount);
            var lineObj = doc.GetLineByNumber(line);
            if (lineObj is null) return;
            var col = Math.Clamp(d.Column, 1, Math.Max(1, lineObj.Length + 1));
            var offset = doc.GetOffset(line, col);
            CodeEditor.Select(offset, 0);
            CodeEditor.CaretOffset = offset;
            CodeEditor.Focus();
        }

        // ---------------- file ops ----------------

        private void New_Click(object sender, RoutedEventArgs e)
        {
            CodeEditor.Text = StarterCode;
            _filePath = null;
            RefreshModules();
            RefreshRunTargets();
            UpdateTitle();
            UpdateStatus();
        }

        private void Open_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Open Macro Project",
                Filter = "VB macro project (*.vbmacro;*.vb;*.txt)|*.vbmacro;*.vb;*.txt",
                InitialDirectory = MacrosWindow.LibraryDirectory,
            };
            if (dlg.ShowDialog(this) != true) return;
            CodeEditor.Text = File.ReadAllText(dlg.FileName);
            _filePath = dlg.FileName;
            RefreshModules();
            RefreshRunTargets();
            UpdateTitle();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_filePath is not null) { File.WriteAllText(_filePath, CodeEditor.Text); UpdateTitle(); return; }
            SaveAs_Click(sender, e);
        }

        private void SaveAs_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Save Macro Project",
                Filter = "VB macro project (*.vbmacro)|*.vbmacro",
                DefaultExt = ".vbmacro",
                FileName = Path.GetFileNameWithoutExtension(_filePath ?? "MacroProject"),
                InitialDirectory = MacrosWindow.LibraryDirectory,
            };
            if (dlg.ShowDialog(this) != true) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dlg.FileName)!);
            File.WriteAllText(dlg.FileName, CodeEditor.Text);
            _filePath = dlg.FileName;
            UpdateTitle();
            StatusText.Text = $"Saved to {Path.GetFileName(dlg.FileName)}.";
        }
    }

    /// <summary>
    /// VB syntax highlighting for the macro editor, driven by the shared
    /// TextMate grammar ("vb" → source.asp.vb.net) and VS Code light theme.
    /// </summary>
    internal sealed class VbColorizer : DocumentColorizingTransformer
    {
        private readonly TextEditor _editor;
        private bool _dirty = true;
        private Dictionary<int, List<(int Start, int Len, Brush Brush)>>? _spans;
        private TextMateSharp.Grammars.IGrammar? _grammar;
        private TextMateSharp.Themes.Theme? _theme;
        private static readonly Dictionary<string, Brush?> BrushCache = new(StringComparer.OrdinalIgnoreCase);

        public VbColorizer(TextEditor editor) => _editor = editor;
        public void Invalidate() => _dirty = true;

        protected override void ColorizeLine(DocumentLine line)
        {
            EnsureTokenized();
            if (_spans is null || !_spans.TryGetValue(line.LineNumber, out var spans)) return;
            foreach (var s in spans)
            {
                var start = line.Offset + s.Start;
                var end = Math.Min(line.Offset + line.Length, start + s.Len);
                if (end <= start) continue;
                var brush = s.Brush;
                ChangeLinePart(start, end, el => el.TextRunProperties.SetForegroundBrush(brush));
            }
        }

        private void EnsureTokenized()
        {
            if (!_dirty) return;
            _dirty = false;
            _spans = null;
            var doc = _editor.Document;
            if (doc is null || doc.LineCount > 5000) return;
            _grammar ??= TextMateHighlighting.GetGrammar("vb");
            _theme ??= TextMateHighlighting.GetTheme("light");
            if (_grammar is null || _theme is null) return;

            var lines = new List<string>(doc.LineCount);
            for (var i = 1; i <= doc.LineCount; i++)
            {
                var l = doc.GetLineByNumber(i);
                lines.Add(l is null ? "" : doc.GetText(l.Offset, l.Length));
            }
            var raw = TextMateHighlighting.Tokenize(_grammar, _theme, lines);
            if (raw is null) return;
            _spans = new Dictionary<int, List<(int, int, Brush)>>(raw.Count);
            for (var i = 0; i < raw.Count; i++)
            {
                var list = new List<(int, int, Brush)>();
                foreach (var (st, len, color) in raw[i])
                {
                    var brush = BrushFor(color);
                    if (brush is not null) list.Add((st, len, brush));
                }
                _spans[i + 1] = list;
            }
        }

        private static Brush? BrushFor(string color)
        {
            if (BrushCache.TryGetValue(color, out var cached)) return cached;
            Brush? b = null;
            try { b = (Brush)new BrushConverter().ConvertFromString(color); }
            catch { }
            BrushCache[color] = b;
            return b;
        }
    }
}
