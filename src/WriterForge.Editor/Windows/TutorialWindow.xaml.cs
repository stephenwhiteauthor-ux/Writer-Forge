using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>Step-by-step tutorial for a single help topic.</summary>
    public partial class TutorialWindow : Window
    {
        public TutorialWindow(HelpContent.Topic topic)
        {
            InitializeComponent();
            Title = topic.Title;
            TitleText.Text = topic.Title;
            ChapterText.Text = topic.Chapter;
            for (var i = 0; i < topic.Steps.Length; i++)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                row.Children.Add(new Border
                {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(12),
                    Background = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(0x2B, 0x57, 0x9A)),
                    Child = new TextBlock
                    {
                        Text = (i + 1).ToString(),
                        Foreground = System.Windows.Media.Brushes.White,
                        FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                });
                row.Children.Add(new TextBlock
                {
                    Text = topic.Steps[i],
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(10, 2, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                });
                StepsList.Items.Add(row);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
