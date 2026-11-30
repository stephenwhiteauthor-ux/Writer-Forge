using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Word's Go To dialog: jump to a page, section, line, bookmark, heading,
    /// table, graphic, footnote, endnote or comment by index/name.
    /// </summary>
    public partial class GoToWindow : Window
    {
        private readonly EditorControl _editor;

        public GoToWindow(EditorControl editor)
        {
            InitializeComponent();
            _editor = editor;
            foreach (var name in editor.GetBookmarks())
                BookmarkBox.Items.Add(name);
            if (BookmarkBox.Items.Count > 0) BookmarkBox.SelectedIndex = 0;
            UpdateInputVisibility();
        }

        private void TargetBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            UpdateInputVisibility();

        private void UpdateInputVisibility()
        {
            var isBookmark = (TargetBox.SelectedItem as ComboBoxItem)?.Tag as string == "bookmark";
            NumberBox.Visibility = isBookmark ? Visibility.Collapsed : Visibility.Visible;
            BookmarkBox.Visibility = isBookmark ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Go_Click(object sender, RoutedEventArgs e)
        {
            var target = (TargetBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            var arg = target == "bookmark"
                ? BookmarkBox.SelectedItem as string ?? ""
                : NumberBox.Text.Trim();
            if (arg.Length == 0)
            {
                StatusText.Text = "Enter a value first.";
                return;
            }
            if (_editor.GoToTarget(target, arg))
            {
                StatusText.Text = "";
                DialogResult = true;
            }
            else
            {
                StatusText.Text = "No matching location found.";
            }
        }
    }
}
