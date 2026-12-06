using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Show Training task pane: topic cards, full alphabetical index, and a
    /// search facility. Topics open step-by-step tutorial windows.
    /// </summary>
    public partial class TrainingPane : UserControl
    {
        public TrainingPane()
        {
            InitializeComponent();
            BuildCards();
            IndexList.ItemsSource = HelpContent.AlphabeticalIndex;
        }

        private void BuildCards()
        {
            // one card per chapter, styled like Word's training hub
            var chapters = HelpContent.Chapters;
            var palette = new[]
            {
                ("#FF2B579A", "✎"), ("#FF548235", "📐"), ("#FFBF9000", "🖼"),
                ("#FFC43E1C", "📚"), ("#FF0F6CBD", "💾"), ("#FF8764B8", "👥"),
            };
            for (var i = 0; i < chapters.Count; i++)
            {
                var ch = chapters[i];
                var (bg, glyph) = palette[i % palette.Length];
                var card = new Border
                {
                    Width = 120,
                    Height = 84,
                    Margin = new Thickness(0, 0, 8, 8),
                    CornerRadius = new CornerRadius(6),
                    Background = new System.Windows.Media.SolidColorBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(bg)),
                    Cursor = Cursors.Hand,
                };
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10) };
                sp.Children.Add(new TextBlock { Text = glyph, FontSize = 22, Foreground = System.Windows.Media.Brushes.White });
                sp.Children.Add(new TextBlock
                {
                    Text = ch,
                    Foreground = System.Windows.Media.Brushes.White,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                });
                card.Child = sp;
                var chapter = ch;
                card.MouseLeftButtonUp += (_, _) => OpenChapter(chapter);
                CardPanel.Children.Add(card);
            }
        }

        private void OpenChapter(string chapter)
        {
            var first = HelpContent.Topics.FirstOrDefault(t =>
                t.Chapter.Equals(chapter, StringComparison.OrdinalIgnoreCase));
            if (first is not null) OpenTopic(first);
        }

        private void ShortcutSheet_Click(object sender, RoutedEventArgs e)
        {
            var win = new ShortcutSheetWindow { Owner = Window.GetWindow(this) };
            win.ShowDialog();
        }

        private void OpenTopic(HelpContent.Topic topic)
        {
            Window win = topic.Title.Equals("Keyboard shortcuts", StringComparison.OrdinalIgnoreCase)
                ? new ShortcutSheetWindow()
                : new TutorialWindow(topic);
            win.Owner = Window.GetWindow(this);
            win.ShowDialog();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplySearch();

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && IndexList.SelectedItem is HelpContent.Topic t)
            {
                OpenTopic(t);
                e.Handled = true;
            }
        }

        private void ApplySearch()
        {
            var q = SearchBox.Text;
            IndexList.ItemsSource = string.IsNullOrWhiteSpace(q)
                ? HelpContent.AlphabeticalIndex
                : HelpContent.Search(q).ToList();
        }

        private void IndexList_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (IndexList.SelectedItem is HelpContent.Topic t) OpenTopic(t);
        }

        private void IndexList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && IndexList.SelectedItem is HelpContent.Topic t)
            {
                OpenTopic(t);
                e.Handled = true;
            }
        }
    }
}
