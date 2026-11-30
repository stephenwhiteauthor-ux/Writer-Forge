using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Word's Selection Pane: lists document objects (images, code blocks,
    /// trees) with select, visibility and z-order controls.
    /// </summary>
    public partial class SelectionPaneWindow : Window
    {
        private readonly EditorControl _editor;

        public SelectionPaneWindow(EditorControl editor)
        {
            InitializeComponent();
            _editor = editor;
            Refresh();
        }

        private void Refresh()
        {
            var objects = _editor.GetDocumentObjects();
            ObjectList.Items.Clear();
            foreach (var o in objects)
                ObjectList.Items.Add($"{o.Name}{(o.Visible ? "" : "  (hidden)")}");
            EmptyText.Visibility = objects.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private int SelectedIndex => ObjectList.SelectedIndex;

        private void ObjectList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
            Select_Click(sender, e);

        private void Select_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedIndex >= 0)
                _editor.SelectDocumentObject(SelectedIndex);
        }

        private void BringForward_Click(object sender, RoutedEventArgs e) => Move(1);
        private void SendBackward_Click(object sender, RoutedEventArgs e) => Move(-1);
        private void BringToFront_Click(object sender, RoutedEventArgs e) => MoveEdge(front: true);
        private void SendToBack_Click(object sender, RoutedEventArgs e) => MoveEdge(front: false);

        private void Move(int delta)
        {
            if (SelectedIndex >= 0 && _editor.MoveDocumentObject(SelectedIndex, delta))
                Refresh();
        }

        private void MoveEdge(bool front)
        {
            if (SelectedIndex >= 0 && _editor.MoveDocumentObject(SelectedIndex, 0, toFront: front, toBack: !front))
                Refresh();
        }

        private void Hide_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedIndex < 0) return;
            var objs = _editor.GetDocumentObjects();
            if (SelectedIndex >= objs.Count) return;
            _editor.SetDocumentObjectVisible(SelectedIndex, !objs[SelectedIndex].Visible);
            Refresh();
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedIndex < 0) return;
            if (MessageBox.Show(this, "Delete this object?", "Selection",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                _editor.DeleteDocumentObject(SelectedIndex);
                Refresh();
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
