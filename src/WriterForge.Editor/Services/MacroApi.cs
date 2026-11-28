using System.Text;
using System.Windows;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// The object a Visual Basic macro receives as its parameter. Methods are
    /// deliberately VBA-flavoured (Bold, InsertText, AlignLeft…) so recorded
    /// Word macros translate naturally.
    /// </summary>
    public sealed class MacroApi
    {
        private readonly EditorControl _editor;
        private readonly StringBuilder _output = new();

        public MacroApi(EditorControl editor) => _editor = editor;

        /// <summary>Text the macro writes via Log/Say — shown in the editor window.</summary>
        public string Output => _output.ToString();

        // ---------- document text ----------

        /// <summary>Entire document as plain text (get) / replace contents (set).</summary>
        public string Text
        {
            get
            {
                var range = new System.Windows.Documents.TextRange(
                    _editor.DocumentSurface.Document.ContentStart,
                    _editor.DocumentSurface.Document.ContentEnd);
                return range.Text;
            }
            set
            {
                _editor.DocumentSurface.Document.Blocks.Clear();
                _editor.DocumentSurface.Document.Blocks.Add(new System.Windows.Documents.Paragraph());
                _editor.DocumentSurface.CaretPosition = _editor.DocumentSurface.Document.ContentStart;
                _editor.InsertTextAtCaret(value ?? "");
            }
        }

        /// <summary>Currently selected text.</summary>
        public string Selection
        {
            get
            {
                var sel = _editor.DocumentSurface.Selection;
                return sel.IsEmpty ? "" : sel.Text;
            }
        }

        public bool HasSelection => !_editor.DocumentSurface.Selection.IsEmpty;

        public void InsertText(string text) => _editor.InsertTextAtCaret(text ?? "");

        // ---------- character formatting ----------

        public void Bold() => _editor.ToggleBold();
        public void Italic() => _editor.ToggleItalic();
        public void Underline() => _editor.ToggleUnderline();
        public void StrikeThrough() => _editor.ToggleStrikethrough();
        public void Subscript() => _editor.ToggleSubscript();
        public void Superscript() => _editor.ToggleSuperscript();
        public void ClearFormatting() => _editor.ClearFormatting();

        public void Font(string name) => _editor.SetFontFamily(name);
        public void Size(double points) => _editor.SetFontSize(points);
        public void Highlight(string hex) => _editor.SetHighlightHex(hex);
        public void Color(string hex) => _editor.SetFontColorHex(hex);

        // ---------- paragraph formatting ----------

        public void AlignLeft() => _editor.SetAlignment(System.Windows.TextAlignment.Left);
        public void AlignCenter() => _editor.SetAlignment(System.Windows.TextAlignment.Center);
        public void AlignRight() => _editor.SetAlignment(System.Windows.TextAlignment.Right);
        public void AlignJustify() => _editor.SetAlignment(System.Windows.TextAlignment.Justify);

        public void Bullets() => _editor.ToggleBullets();
        public void Numbering() => _editor.ToggleNumbered();

        public void Indent(double points) => _editor.Indent(points);

        public void PageBreak() => _editor.InsertPageBreak();

        // ---------- document operations ----------

        public void NewDocument() => _editor.NewDocument();
        public void Open(string path) => _editor.LoadDocument(path);
        public void Save(string path) => _editor.SaveDocument(path);
        public void SaveAs(string path) => _editor.SaveDocument(path);

        public void InsertTable(int rows, int cols) => _editor.InsertTable(rows, cols);
        public void InsertImage(string path) => _editor.InsertImage(path);
        public void InsertHyperlink(string url, string text) => _editor.InsertHyperlink(url, text);

        // ---------- output ----------

        /// <summary>Write a line to the macro output pane.</summary>
        public void Log(object? message)
        {
            _output.AppendLine(message?.ToString() ?? "");
        }

        /// <summary>Write a line and show it in a message box.</summary>
        public void Say(object? message)
        {
            var text = message?.ToString() ?? "";
            _output.AppendLine(text);
            MessageBox.Show(text, "WriterForge Macro", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
