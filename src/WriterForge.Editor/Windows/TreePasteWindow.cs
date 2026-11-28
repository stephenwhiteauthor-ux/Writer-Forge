using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>Paste ASCII/box-drawing tree output; preview parses it live.</summary>
    public sealed class TreePasteWindow : Window
    {
        public string? ResultText { get; private set; }

        private readonly TextBox _box;
        private readonly TextBlock _status;

        public TreePasteWindow()
        {
            Title = "Parse tree Text";
            Width = 560;
            Height = 460;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF7, 0xF7, 0xF7));

            var grid = new Grid { Margin = new Thickness(12) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _box = new TextBox
            {
                AcceptsReturn = true,
                AcceptsTab = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 12,
                Padding = new Thickness(6),
                Text = Clipboard.GetText() ?? "",
            };
            _box.TextChanged += (_, _) => UpdateStatus();

            _status = new TextBlock { Margin = new Thickness(2, 6, 0, 0), FontSize = 11 };

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0),
            };
            var cancel = new Button { Content = "Cancel", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
            cancel.Click += (_, _) => { DialogResult = false; Close(); };
            var ok = new Button { Content = "Insert Tree", Width = 110, IsDefault = true };
            ok.Click += (_, _) =>
            {
                if (_box.Text.Trim().Length > 0) { ResultText = _box.Text; DialogResult = true; Close(); }
            };
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);

            Grid.SetRow(_box, 1);
            Grid.SetRow(_status, 2);
            Grid.SetRow(buttons, 3);
            grid.Children.Add(_box);
            grid.Children.Add(_status);
            grid.Children.Add(buttons);
            Content = grid;
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            var text = _box.Text;
            if (string.IsNullOrWhiteSpace(text)) { _status.Text = "Paste tree output (e.g. `tree /f` or `ls -R` style)."; return; }
            try
            {
                var root = DirectoryTree.ParseTreeText(text);
                var count = root.SelfAndDescendants().Count();
                _status.Text = $"Parsed {count} node(s) under '{root.Name}'.";
                _status.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2E, 0x7D, 0x32));
            }
            catch (Exception ex)
            {
                _status.Text = "Parse failed: " + ex.Message;
                _status.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC0, 0x20, 0x20));
            }
        }
    }
}
