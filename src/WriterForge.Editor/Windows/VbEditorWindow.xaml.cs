using System.IO;
using System.Reflection;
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
    /// Visual Basic Editor — a VBE-style window for writing and running
    /// WriterForge macros: menu bar, toolbar, Project Explorer, Properties,
    /// code pane with VB highlighting, and docked Immediate/Error panes.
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
                RefreshRunSubs();
            };
            CodeEditor.TextArea.Caret.PositionChanged += (_, _) => UpdatePosition();

            _filePath = path;
            RefreshModules();
            RefreshRunSubs();
            UpdateTitle();
            UpdatePosition();
        }

        // ---------------- shared helpers ----------------

        private void UpdateTitle()
        {
            Title = "Microsoft Visual Basic for Applications" +
                    (_filePath is null ? "" : $" — {Path.GetFileName(_filePath)}");
            FileText.Text = _filePath ?? "(unsaved macro project)";
        }

        private void UpdatePosition()
        {
            var pos = CodeEditor.TextArea.Caret.Position;
            PosText.Text = $"Ln {pos.Line}, Col {pos.Column}";
        }

        private void SetStatus(string text) => StatusText.Text = text;

        private void LoadText(string text, string? path)
        {
            CodeEditor.Text = text;
            _filePath = path;
            RefreshModules();
            RefreshRunSubs();
            UpdateTitle();
        }

        // ---------------- modules / project tree ----------------

        private static readonly Regex ModuleStart =
            new(@"^\s*Module\s+([A-Za-z_]\w*)", RegexOptions.Multiline | RegexOptions.Compiled);

        private void RefreshModules()
        {
            _modules.Clear();
            var text = CodeEditor.Text ?? "";
            foreach (Match m in ModuleStart.Matches(text))
            {
                var name = m.Groups[1].Value;
                var endMatch = Regex.Match(text.Substring(m.Index), @"^\s*End\s+Module\b.*$",
                    RegexOptions.Multiline | RegexOptions.IgnoreCase);
                var length = endMatch.Success ? endMatch.Index + endMatch.Length : text.Length - m.Index;
                _modules.Add((name, m.Index, length));
            }
            RebuildProjectTree();
        }

        private void RebuildProjectTree()
        {
            var prev = PropName.Text;
            ModulesNode.Items.Clear();
            foreach (var m in _modules)
                ModulesNode.Items.Add(new TreeViewItem { Header = m.Name, Tag = m.Name });
            if (prev is { Length: > 0 })
            {
                foreach (var item in ModulesNode.Items.OfType<TreeViewItem>())
                    if (item.Header as string == prev) { ProjectTree.UpdateLayout(); break; }
            }
            PropName.Text = _modules.Count == 1 ? _modules[0].Name : $"({ _modules.Count } modules)";
        }

        private void ModuleTree_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is not FrameworkElement fe || fe.DataContext is not null) { }
            // TreeViewItems carry the module name in Header; find the selected item.
            var item = FindSelectedTreeItem(ProjectTree);
            var name = item?.Header as string;
            if (name is null) return;
            var idx = _modules.FindIndex(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return;
            var m = _modules[idx];
            CodeEditor.Select(m.Start, m.Length);
            CodeEditor.Focus();
            PropName.Text = name;
        }

        private static TreeViewItem? FindSelectedTreeItem(ItemsControl parent)
        {
            foreach (var item in parent.Items.OfType<object>())
            {
                if (parent.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem tvi)
                {
                    if (tvi.IsSelected) return tvi;
                    var found = FindSelectedTreeItem(tvi);
                    if (found is not null) return found;
                }
            }
            return null;
        }

        private void SelectModule(string name)
        {
            var idx = _modules.FindIndex(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return;
            var m = _modules[idx];
            CodeEditor.Select(m.Start, m.Length);
            PropName.Text = name;
        }

        // ---------------- run subs ----------------

        private void RefreshRunSubs()
        {
            RunSubMenu.Items.Clear();
            foreach (var name in VbMacroHost.EntryPoints(CodeEditor.Text ?? ""))
            {
                var item = new MenuItem { Header = name };
                var captured = name;
                item.Click += (_, _) => RunEntry(captured);
                RunSubMenu.Items.Add(item);
            }
            if (RunSubMenu.Items.Count == 0)
                RunSubMenu.Items.Add(new MenuItem { Header = "(no Subs found)", IsEnabled = false });
            RunSubMenu.IsEnabled = RunSubMenu.Items.Count > 0;
        }

        // ---------------- file menu ----------------

        private void New_Click(object sender, RoutedEventArgs e)
        {
            LoadText(StarterCode, null);
            SetStatus("New macro project.");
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
            try
            {
                LoadText(File.ReadAllText(dlg.FileName), dlg.FileName);
                SetStatus($"Opened {Path.GetFileName(dlg.FileName)}.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not open file:\n{ex.Message}", "Open",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_filePath is not null)
            {
                try
                {
                    File.WriteAllText(_filePath, CodeEditor.Text);
                    SetStatus($"Saved {Path.GetFileName(_filePath)}.");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, $"Save failed:\n{ex.Message}", "Save",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
                return;
            }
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
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dlg.FileName)!);
                File.WriteAllText(dlg.FileName, CodeEditor.Text);
                _filePath = dlg.FileName;
                UpdateTitle();
                SetStatus($"Saved to {Path.GetFileName(dlg.FileName)}.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Save failed:\n{ex.Message}", "Save",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        // ---------------- edit menu ----------------

        private void Undo_Click(object sender, RoutedEventArgs e) => CodeEditor.Undo();
        private void Redo_Click(object sender, RoutedEventArgs e) => CodeEditor.Redo();
        private void Cut_Click(object sender, RoutedEventArgs e) => CodeEditor.Cut();
        private void Copy_Click(object sender, RoutedEventArgs e) => CodeEditor.Copy();
        private void Paste_Click(object sender, RoutedEventArgs e) => CodeEditor.Paste();
        private void Delete_Click(object sender, RoutedEventArgs e) => CodeEditor.Delete();
        private void SelectAll_Click(object sender, RoutedEventArgs e) => CodeEditor.SelectAll();

        private void CommentBlock_Click(object sender, RoutedEventArgs e)
        {
            var doc = CodeEditor.Document;
            if (doc is null) return;
            var sel = CodeEditor.SelectionStart;
            var len = Math.Max(1, CodeEditor.SelectionLength);
            doc.Insert(sel, "'");
            CodeEditor.Select(sel + 1, len);
        }

        private void UncommentBlock_Click(object sender, RoutedEventArgs e)
        {
            var doc = CodeEditor.Document;
            if (doc is null) return;
            var text = CodeEditor.Text;
            var selStart = CodeEditor.SelectionStart;
            var selLen = Math.Max(1, CodeEditor.SelectionLength);
            var end = Math.Min(text.Length, selStart + selLen);
            var region = text.Substring(selStart, end - selStart);
            var lines = region.Split('\n');
            var sb = new System.Text.StringBuilder();
            var removed = 0;
            foreach (var line in lines)
            {
                var t = line.TrimStart('\r');
                if (t.StartsWith("'"))
                {
                    var idx = line.IndexOf('\'');
                    sb.Append(line.Remove(idx, 1));
                    removed++;
                }
                else sb.Append(line);
                sb.Append('\n');
            }
            if (removed == 0) { SetStatus("No comment markers in selection."); return; }
            var replacement = sb.ToString().TrimEnd('\n');
            doc.Replace(selStart, end - selStart, replacement);
            SetStatus($"Removed {removed} comment marker(s).");
        }

        // ---------------- view menu ----------------

        private void ToggleProject_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem mi)
            {
                ProjectCol.Width = mi.IsChecked == true ? new GridLength(210) : new GridLength(0);
                mi.IsChecked = ProjectCol.Width.Value > 0;
            }
        }

        private void ToggleProperties_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem mi)
                PropsRow.Height = mi.IsChecked == true ? new GridLength(150) : new GridLength(0);
        }

        private void ToggleBottom_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem mi)
            {
                BottomRow.Height = mi.IsChecked == true ? new GridLength(180) : new GridLength(0);
                mi.IsChecked = BottomRow.Height.Value > 0;
            }
        }

        private void ShowErrorList_Click(object sender, RoutedEventArgs e)
        {
            Compile_Click(sender, e);
            BottomTabs.SelectedIndex = 1;
        }

        // ---------------- insert menu ----------------

        private void InsertModule_Click(object sender, RoutedEventArgs e)
        {
            var n = _modules.Count + 1;
            var name = $"Module{n}";
            while (_modules.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                name = $"Module{++n}";
            var snippet = $"Module {name}\r\n\r\n    Sub {name}Main(api As MacroApi)\r\n        api.Log(\"Hello from {name}\")\r\n    End Sub\r\n\r\nEnd Module\r\n\r\n";
            var doc = CodeEditor.Document;
            if (doc is null) return;
            var offset = doc.TextLength;
            while (offset > 0 && char.IsWhiteSpace(doc.GetText(offset - 1, 1)[0])) offset--;
            doc.Insert(offset, "\r\n\r\n" + snippet);
            RefreshModules();
            SelectModule(name);
            CodeEditor.CaretOffset = doc.TextLength;
            CodeEditor.Focus();
            SetStatus($"Inserted module '{name}'.");
        }

        private void InsertSub_Click(object sender, RoutedEventArgs e) => InsertProcedure("Sub");
        private void InsertFunction_Click(object sender, RoutedEventArgs e) => InsertProcedure("Function");

        private void InsertProcedure(string kind)
        {
            var dlg = new TextInputWindow($"Insert {kind}", $"Name of the {kind.ToLower()}:", "MyProc") { Owner = this };
            if (dlg.ShowDialog() != true) return;
            var name = dlg.Value;
            if (name.Length == 0) return;
            var snippet = kind == "Sub"
                ? $"\r\n    Sub {name}()\r\n        ' TODO: macro code here\r\n    End Sub\r\n"
                : $"\r\n    Function {name}() As String\r\n        ' TODO: return value here\r\n        Return \"\"\r\n    End Function\r\n";
            var doc = CodeEditor.Document;
            if (doc is null) return;
            doc.Insert(CodeEditor.CaretOffset, snippet);
            SetStatus($"Inserted {kind.ToLower()} '{name}'.");
        }

        // ---------------- run menu ----------------

        private void Run_Click(object sender, RoutedEventArgs e) => RunEntry(null);

        private void RunEntry(string? entryName)
        {
            OutputBox.Clear();
            OutputBox.Foreground = Brushes.Black;
            SetStatus("Running...");
            var api = new MacroApi(_editor);
            var (ok, message) = VbMacroHost.Run(CodeEditor.Text ?? "", api, entryName);
            OutputBox.Text = message;
            OutputBox.Foreground = ok ? Brushes.Black : Brushes.DarkRed;
            SetStatus(ok ? "Macro completed." : "Macro failed — see Immediate window.");
            BottomTabs.SelectedIndex = 0;
        }

        private void Compile_Click(object sender, RoutedEventArgs e)
        {
            var diags = VbMacroHost.Compile(CodeEditor.Text ?? "");
            ErrorList.ItemsSource = diags;
            var errors = diags.Count(d => d.Severity == "Error");
            var warns = diags.Count - errors;
            SetStatus(errors == 0
                ? $"Compile OK — {warns} warning(s)"
                : $"{errors} error(s), {warns} warning(s) — see Error List");
            if (diags.Count > 0) BottomTabs.SelectedIndex = 1;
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

        // ---------------- tools / window / help ----------------

        private void MacroSecurity_Click(object sender, RoutedEventArgs e)
        {
            var enabled = MessageBox.Show(this,
                "Allow macros stored in this document to run?\n\n" +
                "Macros run with full access to WriterForge and your files.\n" +
                "Only enable macros from sources you trust.",
                "Macro Security", MessageBoxButton.YesNo, MessageBoxImage.Question)
                == MessageBoxResult.Yes;
            SetStatus(enabled ? "Macros enabled for this session." : "Macros disabled for this session.");
        }

        private void References_Click(object sender, RoutedEventArgs e)
        {
            var refs = string.Join("\n",
                "Available to macros (auto-referenced):",
                "  • WriterForge.Editor — document API (EditorControl)",
                "  • WriterForge.Editor.Services — MacroApi (api parameter)",
                "  • PresentationFramework / WindowsBase — WPF",
                "  • mscorlib / System — .NET base class library",
                "",
                "In code, the api object exposes: Text, Selection, InsertText,",
                "Bold/Italic/Underline, Font/Size/Color, Align*, Bullets,",
                "Numbering, Indent, PageBreak, NewDocument, Open/Save,",
                "InsertTable/Image/Hyperlink, Log, Say.");
            MessageBox.Show(this, refs, "References", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void Cascade_Click(object sender, RoutedEventArgs e)
        {
            // Single-document VBE — cascade just recenters.
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        private void ObjectModel_Click(object sender, RoutedEventArgs e)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("WriterForge Macro Object Model — MacroApi members");
            sb.AppendLine(new string('─', 50));
            foreach (var m in typeof(MacroApi).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (m.IsSpecialName) continue;
                var ps = string.Join(", ", m.GetParameters().Select(p => $"{p.ParameterType.Name} {p.Name}"));
                var ret = m.ReturnType == typeof(void) ? "" : $" → {m.ReturnType.Name}";
                sb.AppendLine($"  {m.Name}({ps}){ret}");
            }
            MessageBox.Show(this, sb.ToString(), "WriterForge Object Model",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void About_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(this,
                "WriterForge Visual Basic Editor\n\n" +
                "Write Visual Basic macros against the WriterForge document.\n" +
                "Macros are compiled with Roslyn and run with full document access.\n\n" +
                "Save projects as .vbmacro files.",
                "About WriterForge VBA", MessageBoxButton.OK, MessageBoxImage.Information);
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
