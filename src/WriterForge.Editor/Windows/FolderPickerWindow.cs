using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WriterForge.Editor.Windows
{
    /// <summary>Minimal folder browser: drives + expandable directory tree, OK/Cancel.</summary>
    public sealed class FolderPickerWindow : Window
    {
        public string? SelectedPath { get; private set; }

        private readonly TreeView _tree = new() { BorderThickness = new Thickness(0) };

        public FolderPickerWindow()
        {
            Title = "Select Folder";
            Width = 460;
            Height = 480;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = System.Windows.Media.Brushes.White;

            var grid = new Grid { Margin = new Thickness(10) };
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var border = new Border
            {
                BorderBrush = System.Windows.Media.Brushes.LightGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Child = _tree,
            };
            Grid.SetRow(border, 0);
            grid.Children.Add(border);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0),
            };
            var ok = new Button { Content = "Select Folder", Width = 110, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            ok.Click += (_, _) =>
            {
                if (SelectedPath is not null) { DialogResult = true; Close(); }
            };
            var cancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            Grid.SetRow(buttons, 1);
            grid.Children.Add(buttons);

            Content = grid;
            Loaded += (_, _) => PopulateRoots();
        }

        private void PopulateRoots()
        {
            _tree.Items.Clear();
            try
            {
                foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
                    _tree.Items.Add(MakeItem(drive.RootDirectory.FullName, drive.Name));
            }
            catch { }
            // common user folders on top
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (Directory.Exists(home))
                _tree.Items.Insert(0, MakeItem(home, "Home"));
        }

        private TreeViewItem MakeItem(string path, string? label = null)
        {
            var item = new TreeViewItem
            {
                Header = label ?? Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)) ?? path,
                Tag = path,
                IsExpanded = false,
            };
            // lazy-load children on expand
            item.AddHandler(TreeViewItem.ExpandedEvent,
                new RoutedEventHandler((_, _) => EnsureChildren(item)), true);
            item.Selected += (_, _) => SelectedPath = path;
            item.PreviewMouseDoubleClick += (_, e) =>
            {
                // double-click a folder selects AND expands it
                if (item.IsExpanded) item.IsExpanded = false; else item.IsExpanded = true;
                e.Handled = true;
            };
            // allow selecting directories without expanding
            return item;
        }

        private void EnsureChildren(TreeViewItem item)
        {
            if (item.Items.Count > 0) return;
            var path = item.Tag as string;
            if (path is null || !Directory.Exists(path)) return;
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(path)
                    .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
                {
                    var name = Path.GetFileName(dir);
                    if (name.StartsWith('.')) continue;
                    item.Items.Add(MakeItem(dir));
                }
            }
            catch { }
            // marker so we don't re-scan
            if (item.Items.Count == 0)
                item.Items.Add(new TreeViewItem { Header = "(empty)", IsEnabled = false, Tag = "__empty" });
        }
    }
}
