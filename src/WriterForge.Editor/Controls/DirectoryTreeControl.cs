using System.Text;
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
        private readonly Canvas _connectors = new();
        private readonly ScrollViewer _scroll;
        private TreeNode _root = new() { Name = "root", IsFolder = true };
        private RowView? _selected;
        private string _style = "box";

        /// <summary>"box" = ├── └── │ glyphs; "vector" = drawn elbow connectors.</summary>
        public string ConnectorStyle
        {
            get => _style;
            set { _style = value is "vector" ? "vector" : "box"; Rebuild(); }
        }

        /// <summary>Block must not split across pages (honored by pagination).</summary>
        public bool KeepTogether { get; set; } = true;

        /// <summary>
        /// Real folder this tree mirrors. When set, the tree re-scans the
        /// folder on document load and can be refreshed manually; node edits
        /// are then overwritten by the live structure.
        /// </summary>
        public string SourcePath { get; set; } = "";

        /// <summary>Scan depth used when re-importing SourcePath.</summary>
        public int SourceDepth { get; set; } = 4;

        public DirectoryTreeControl()
        {
            var rowsHost = new Grid();
            rowsHost.Children.Add(_connectors);
            rowsHost.Children.Add(_rows);
            _scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = rowsHost,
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

        /// <summary>Plain-text rendering (├── └── │) of the whole tree.</summary>
        public string PlainText
        {
            get
            {
                var sb = new StringBuilder();
                foreach (var r in DirectoryTree.Flatten(_root,
                             _root.Name != "root" || _root.Children.Count == 0))
                {
                    var name = r.Node.IsFolder ? r.Node.Name + "/" : r.Node.Name;
                    sb.Append(r.Prefix).Append(name);
                    if (r.Node.Comment.Length > 0) sb.Append("   # ").Append(r.Node.Comment);
                    sb.Append('\n');
                }
                return sb.ToString();
            }
        }

        /// <summary>Estimated display height for pagination.</summary>
        public double EstimatedHeight
        {
            get
            {
                var rows = DirectoryTree.Flatten(_root).Count;
                var chrome = (_caption.Length > 0 ? 20 : 0) + 16;
                return Math.Clamp(rows * 20.0 + chrome, 40, 440);
            }
        }

        /// <summary>Plain-text rows for height estimates.</summary>
        private int VisibleRowCount => DirectoryTree.Flatten(_root).Count;

        /// <summary>Raised when the user clicks into the tree.</summary>
        public event EventHandler? Focused;
        protected override void OnGotFocus(RoutedEventArgs e) { base.OnGotFocus(e); Focused?.Invoke(this, EventArgs.Empty); }

        public void Rebuild()
        {
            _rows.Children.Clear();
            _connectors.Children.Clear();
            _selected = null;
            var vector = _style == "vector";
            // if root has a single folder child and no name of its own, show children at top level
            var showRoot = !(_root.Name == "root" && _root.Children.Count > 0 && _root.Children.All(c => c.IsFolder));
            var rows = DirectoryTree.Flatten(_root, showRoot);
            var maxName = rows.Count > 0 ? rows.Max(r => VisibleName(r.Node).Length) : 0;
            foreach (var row in rows) _rows.Children.Add(new RowView(this, row, maxName, vector));
            if (vector) DrawVectorConnectors(rows);
        }

        /// <summary>Focus the aligned comment column on the selected node.</summary>
        public void EditSelectedComment() => _selected?.BeginCommentEdit();

        // ---------------- vector connectors ----------------

        private const double VectorRowHeight = 22.0;
        private static readonly double CharW = MeasureCharWidth();

        private static double MeasureCharWidth()
        {
            try
            {
                var ft = new FormattedText("00000000", System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface("Consolas"), 11, Brushes.Black, 1.0);
                return ft.Width / 8.0;
            }
            catch { return 6.6; }
        }

        /// <summary>X of the vertical stroke for connector level l (l = 0-based indent level).</summary>
        private static double LevelX(int level) => 16.0 + (level * 4 + 0.5) * CharW;

        private void DrawVectorConnectors(IReadOnlyList<DirectoryTree.Row> rows)
        {
            if (rows.Count == 0) return;
            var rowH = VectorRowHeight;
            var maxLevel = rows.Max(r => r.Prefix.Length / 4 - 1);
            _connectors.Width = LevelX(Math.Max(0, maxLevel)) + 40;
            _connectors.Height = rows.Count * rowH;

            var stroke = new SolidColorBrush(Color.FromRgb(0x77, 0x99, 0xBB));
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var level = Math.Max(0, row.Prefix.Length / 4 - 1);
                var top = i * rowH;
                var mid = top + rowH / 2;
                var bottom = top + rowH;

                // ancestor verticals continuing through this row
                var guides = row.Guides;
                if (guides is not null)
                    for (var j = 0; j < guides.Length && j < level; j++)
                        if (guides[j])
                            AddV(top, bottom, LevelX(j));

                if (level >= 0 && row.Prefix.Length >= 4)
                {
                    var x = LevelX(level);
                    var nameX = 16.0 + (level * 4 + 4) * CharW;
                    // vertical stub: top → mid always; continues to bottom if not last
                    AddV(top, row.IsLast ? mid : bottom, x);
                    // horizontal tick into the name
                    var h = new System.Windows.Shapes.Line
                    {
                        X1 = x, Y1 = mid, X2 = nameX - 2, Y2 = mid,
                        Stroke = stroke, StrokeThickness = 1,
                    };
                    _connectors.Children.Add(h);
                }
            }

            void AddV(double y1, double y2, double x)
            {
                if (y2 - y1 < 0.5) return;
                _connectors.Children.Add(new System.Windows.Shapes.Line
                {
                    X1 = x, Y1 = y1, X2 = x, Y2 = y2,
                    Stroke = stroke, StrokeThickness = 1,
                });
            }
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

            public RowView(DirectoryTreeControl owner, DirectoryTree.Row row, int namePad, bool vector = false)
            {
                _owner = owner;
                Row = row;
                _namePad = namePad;
                if (vector) Height = VectorRowHeight;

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
                    // vector mode keeps the same advance width as spaces so names stay aligned
                    Text = vector ? new string(' ', row.Prefix.Length) : row.Prefix,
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

            public void BeginCommentEdit()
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
