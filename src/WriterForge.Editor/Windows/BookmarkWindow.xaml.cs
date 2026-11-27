using System.Windows;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Windows;

namespace WriterForge.Editor.Windows
{
    /// <summary>Manage named bookmarks: add at caret, jump to, or delete.</summary>
    public partial class BookmarkWindow : Window
    {
        private readonly EditorControl _editor;

        public BookmarkWindow(EditorControl editor)
        {
            _editor = editor;
            InitializeComponent();
            Refresh();
            Loaded += (_, _) => BookmarkList.Focus();
        }

        private void Refresh()
        {
            BookmarkList.Items.Clear();
            foreach (var name in _editor.GetBookmarks())
                BookmarkList.Items.Add(name);
        }

        private string? SelectedName => BookmarkList.SelectedItem as string;

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new TextInputWindow("New Bookmark", "Bookmark name (letters, numbers, underscores — no spaces):")
            { Owner = this };
            if (dlg.ShowDialog() != true) return;
            _editor.InsertBookmark(dlg.Value);
            Refresh();
        }

        private void GoTo_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedName is { } name && _editor.GoToBookmark(name))
                Close();
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedName is { } name)
            {
                _editor.DeleteBookmark(name);
                Refresh();
            }
        }
    }
}
