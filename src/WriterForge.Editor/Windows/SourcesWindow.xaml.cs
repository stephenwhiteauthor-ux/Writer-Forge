using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Windows
{
    /// <summary>Manage the document's bibliography sources (metadata list, edited in place).</summary>
    public partial class SourcesWindow : Window
    {
        private readonly List<SourceRecord> _sources;

        public SourcesWindow(List<SourceRecord> sources)
        {
            InitializeComponent();
            _sources = sources;
            RefreshList();
        }

        private void RefreshList()
        {
            SourceList.Items.Clear();
            foreach (var s in _sources)
                SourceList.Items.Add($"{s.Author} ({s.Year ?? "n.d."}) — {s.Title}");
        }

        private void SourceList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SourceList.SelectedIndex < 0 || SourceList.SelectedIndex >= _sources.Count) return;
            var s = _sources[SourceList.SelectedIndex];
            TagBox.Text = s.Tag;
            AuthorBox.Text = s.Author;
            YearBox.Text = s.Year ?? "";
            TitleBox.Text = s.Title;
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            _sources.Add(new SourceRecord
            {
                Tag = $"Source{_sources.Count + 1}",
                Author = AuthorBox.Text.Trim(),
                Year = string.IsNullOrWhiteSpace(YearBox.Text) ? null : YearBox.Text.Trim(),
                Title = TitleBox.Text.Trim(),
            });
            RefreshList();
            SourceList.SelectedIndex = _sources.Count - 1;
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            var i = SourceList.SelectedIndex;
            if (i < 0 || i >= _sources.Count) return;
            _sources.RemoveAt(i);
            RefreshList();
        }
    }
}
