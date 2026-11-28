using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Controls
{
    /// <summary>
    /// Interactive directory/architecture tree: box-drawing connectors,
    /// aligned comment column, collapse toggles, double-click rename/comment.
    /// </summary>
    public sealed class DirectoryTreeControl : UserControl
    {
        private readonly StackPanel _rows = new() { Orientation = Orientation.Vertical };
        private readonly ScrollViewer _scroll;
        private TreeNode _root = new() { Name = "root", IsFolder = true };
        private RowView? _selected;

        public DirectoryTreeControl()
        {
            _scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _rows,
            };
            var border = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xBB, 0xBB, 0xBB)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Background = Brushes.White,
                Padding = new Thickness(6, 4, 6, 4),
                Child = _scroll,
            };
            var caption = new TextBlock
            {
                FontStyle = FontStyles.Italic,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0x59, 0x59, 0x59)),
                Margin = new Thickness(2, 0, 2, 3),
                Visibility = Visibility.Collapsed,
                TextWrapping = TextWrapping.Wrap,
            };
            _captionTb = caption;
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(border, 1);
            grid.Children.Add(caption);
            grid.Children.Add(border);
            Content = grid;
            MinHeight = 60;
            MaxHeight = 440;
            HorizontalAlignment = HorizontalAlignment.Stretch;
            MouseLeftButtonDown += (_, _) => Focus();
            Rebuild();
        }

        private readonly TextBlock _captionTb;

        /// <summary>Caption text above the tree (e.g. "Directory 1."). Empty = none.</summary>
        public string Caption
        {
            get => _caption;
            set
            {
                _caption = value ?? "";
                _captionTb.Text = _caption;
                _captionTb.Visibility = _caption.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        private string _caption = "";

        /// <summary>Tree root (a hidden virtual root is fine — its children render).</summary>
        public TreeNode Root
        {
            get => _root;
            set { _root = value; Rebuild(); }
        }

        public TreeNode? SelectedNode => _selected?.Row.Node;

        /// <summary>Raised when the user clicks into the tree.</summary>
        public event EventHandler? Focused;
        protected override void OnGotFocus(RoutedEventArgs e) { base.OnGotFocus(e); Focused?.Invoke(this, EventArgs.Empty); }

        public void Rebuild()
        {
            _rows.Children.Clear();
            _selected = null;
            // if root has a single folder child and no name of its own, show children at top level
            var showRoot = !(_root.Name == "root" && _root.Children.Count > 0 && _root.Children.All(c => c.IsFolder));
            var rows = DirectoryTree.Flatten(_root, showRoot);
            var maxName = rows.Count > 0 ? rows.Max(r => VisibleName(r.Node).Length) : 0;
            foreach (var row in rows) _rows.Children.Add(new RowView(this, row, maxName));
        }

        private static string VisibleName(TreeNode n) => n.IsFolder ? n.Name + "/" : n.Name;

        private void Select(RowView v)
        {
            if (_selected is not null) _selected.SetSelected(false);
            _selected = v;
            v.SetSelected(true);
        }

        // ---------------- row view ----------------

        private sealed class RowView : Border
        {
            private readonly DirectoryTreeControl _owner;
            public DirectoryTree.Row Row { get; }
            private readonly TextBlock _nameTb;
            private readonly TextBlock _commentTb;
            private readonly TextBlock _toggleTb;
            private TextBox? _nameEdit;
            private TextBox? _commentEdit;
            private readonly int _namePad;

            public RowView(DirectoryTreeControl owner, DirectoryTree.Row row, int namePad)
            {
                _owner = owner;
                Row = row;
                _namePad = namePad;

                var panel = new StackPanel { Orientation = Orientation.Horizontal };

                _toggleTb = new TextBlock
                {
                    Text = row.Node.IsFolder ? (row.Node.IsCollapsed ? "+" : "−") : " ",
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11,
                    Width = 14,
                    TextAlignment = TextAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x66, 0x66, 0x66)),
                    Cursor = row.Node.IsFolder ? Cursors.Hand : Cursors.Arrow,
                };
                if (row.Node.IsFolder)
                    _toggleTb.MouseLeftButtonDown += (_, e) => { Toggle(); e.Handled = true; };

                var prefixTb = new TextBlock
                {
                    Text = row.Prefix,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x77, 0x99)),
                };

                _nameTb = new TextBlock
                {
                    // pad to the widest visible name so the comment column aligns (monospace font)
                    Text = VisibleName(row.Node).PadRight(namePad),
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11,
                    Foreground = row.Node.IsFolder
                        ? new SolidColorBrush(Color.FromRgb(0x1A, 0x3C, 0x8F))
                        : new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22)),
                    FontWeight = row.Node.IsFolder ? FontWeights.SemiBold : FontWeights.Normal,
                };
                _nameTb.MouseLeftButtonDown += (_, e) => { _owner.Select(this); e.Handled = true; };
                _nameTb.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) BeginNameEdit(); };

                _commentTb = new TextBlock
                {
                    Text = row.Node.Comment.Length > 0 ? "  # " + row.Node.Comment : "",
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x77, 0x77, 0x77)),
                    Margin = new Thickness(8, 0, 0, 0),
                };
                _commentTb.MouseLeftButtonDown += (_, e) => { _owner.Select(this); e.Handled = true; };
                _commentTb.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2 && row.Node.Comment.Length >= 0) BeginCommentEdit(); };

                panel.Children.Add(_toggleTb);
                panel.Children.Add(prefixTb);
                panel.Children.Add(_nameTb);
                panel.Children.Add(_commentTb);
                Child = panel;

                Padding = new Thickness(2, 1, 2, 1);
                CornerRadius = new CornerRadius(2);
                Cursor = Cursors.Hand;
                MouseLeftButtonDown += (_, e) => { _owner.Select(this); e.Handled = true; };

                ApplyHighlight();
            }

            private void ApplyHighlight()
            {
                Background = Row.Node.Highlight switch
                {
                    1 => new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xE0, 0x00)),
                    2 => new SolidColorBrush(Color.FromArgb(0x55, 0x00, 0xC8, 0x00)),
                    3 => new SolidColorBrush(Color.FromArgb(0x55, 0xE0, 0x20, 0x20)),
                    _ => Brushes.Transparent,
                };
            }

            public void SetSelected(bool on)
            {
                if (on) Background = new SolidColorBrush(Color.FromRgb(0xD9, 0xE8, 0xF5));
                else ApplyHighlight();
            }

            private void Toggle()
            {
                Row.Node.IsCollapsed = !Row.Node.IsCollapsed;
                _toggleTb.Text = Row.Node.IsCollapsed ? "+" : "−";
                _owner.Rebuild();
            }

            private void BeginNameEdit()
            {
                var panel = (StackPanel)Child;
                var idx = panel.Children.IndexOf(_nameTb);
                _nameEdit = new TextBox
                {
                    Text = Row.Node.Name,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11,
                    MinWidth = 60,
                    Padding = new Thickness(0),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                };
                _nameEdit.KeyDown += (_, e) =>
                {
                    if (e.Key == Key.Enter) CommitNameEdit();
                    else if (e.Key == Key.Escape) CancelNameEdit();
                };
                _nameEdit.LostFocus += (_, _) => CommitNameEdit();
                panel.Children.RemoveAt(idx);
                panel.Children.Insert(idx, _nameEdit);
                _nameEdit.Focus();
                _nameEdit.SelectAll();
            }

            private void CommitNameEdit()
            {
                if (_nameEdit is null) return;
                var v = _nameEdit.Text.Trim();
                if (v.Length > 0) Row.Node.Name = v;
                CancelNameEdit();
                _owner.Rebuild();
            }

            private void CancelNameEdit()
            {
                if (_nameEdit is null) return;
                var panel = (StackPanel)Child;
                var idx = panel.Children.IndexOf(_nameEdit);
                panel.Children.RemoveAt(idx);
                panel.Children.Insert(idx, _nameTb);
                _nameEdit = null;
            }

            private void BeginCommentEdit()
            {
                var panel = (StackPanel)Child;
                var idx = panel.Children.IndexOf(_commentTb);
                _commentEdit = new TextBox
                {
                    Text = Row.Node.Comment,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10.5,
                    MinWidth = 80,
                    Padding = new Thickness(0),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                };
                _commentEdit.KeyDown += (_, e) =>
                {
                    if (e.Key == Key.Enter) CommitCommentEdit();
                    else if (e.Key == Key.Escape) CancelCommentEdit();
                };
                _commentEdit.LostFocus += (_, _) => CommitCommentEdit();
                panel.Children.RemoveAt(idx);
                panel.Children.Insert(idx, _commentEdit);
                _commentEdit.Focus();
                _commentEdit.SelectAll();
            }

            private void CommitCommentEdit()
            {
                if (_commentEdit is null) return;
                Row.Node.Comment = _commentEdit.Text.Trim();
                CancelCommentEdit();
                _owner.Rebuild();
            }

            private void CancelCommentEdit()
            {
                if (_commentEdit is null) return;
                var panel = (StackPanel)Child;
                var idx = panel.Children.IndexOf(_commentEdit);
                panel.Children.RemoveAt(idx);
                panel.Children.Insert(idx, _commentTb);
                _commentEdit = null;
                // refresh comment text
                _commentTb.Text = Row.Node.Comment.Length > 0 ? "  # " + Row.Node.Comment : "";
            }
        }
    }
}
