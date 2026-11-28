using System.IO;
using System.Windows;
using Microsoft.Win32;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Document Template dialog: attach a .dotx/.dotm template to the document
    /// and toggle style refresh on open. (Template style import itself is not
    /// implemented — the path and flag are stored in document metadata.)
    /// </summary>
    public partial class TemplateWindow : Window
    {
        private readonly EditorControl _editor;

        public TemplateWindow(EditorControl editor)
        {
            InitializeComponent();
            _editor = editor;
            Refresh();
        }

        private void Refresh()
        {
            PathBox.Text = string.IsNullOrEmpty(_editor.TemplatePath)
                ? "(none — based on Normal)"
                : _editor.TemplatePath;
            UpdateStyles.IsChecked = _editor.UpdateStylesOnOpen;
            NoteText.Text = _editor.TemplatePath is null
                ? "No template attached. Attach a .dotx/.dotm to record which template this document is based on."
                : "The template path is stored with the document. Style definitions are not imported from the template yet.";
        }

        private void Attach_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Attach Template",
                Filter = "Word templates (*.dotx;*.dotm;*.dot)|*.dotx;*.dotm;*.dot",
            };
            if (dlg.ShowDialog(this) != true) return;
            _editor.TemplatePath = dlg.FileName;
            _editor.MarkDirty();
            Refresh();
        }

        private void UpdateStyles_Click(object sender, RoutedEventArgs e)
        {
            _editor.UpdateStylesOnOpen = UpdateStyles.IsChecked == true;
            _editor.MarkDirty();
        }
    }
}
