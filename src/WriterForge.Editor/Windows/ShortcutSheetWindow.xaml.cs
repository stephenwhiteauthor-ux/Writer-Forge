using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>Full keyboard-shortcut reference, grouped by area.</summary>
    public partial class ShortcutSheetWindow : Window
    {
        public ShortcutSheetWindow()
        {
            InitializeComponent();
            foreach (var group in HelpContent.ShortcutGroups)
            {
                var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
                panel.Children.Add(new TextBlock
                {
                    Text = group.Title,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 13,
                    Margin = new Thickness(0, 0, 0, 4),
                });
                foreach (var (keys, action) in group.Shortcuts)
                {
                    var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.Children.Add(new TextBlock
                    {
                        Text = keys,
                        FontFamily = new FontFamily("Consolas"),
                        Foreground = new SolidColorBrush(Color.FromRgb(0x2B, 0x57, 0x9A)),
                    });
                    row.Children.Add(new TextBlock
                    {
                        Text = action,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(8, 0, 0, 0),
                    });
                    Grid.SetColumn(row.Children[1], 1);
                    panel.Children.Add(row);
                }
                GroupsList.Items.Add(panel);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
