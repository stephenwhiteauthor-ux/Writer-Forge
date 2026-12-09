using System.Windows;
using System.Windows.Media;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>Read-only document statistics dialog, including chapter/scene word counts.</summary>
    public partial class DocumentStatsWindow : Window
    {
        private sealed record StructureRow(
            string Label,
            string WordsText,
            FontWeight Weight,
            Brush Tint,
            Thickness RowMargin);

        public DocumentStatsWindow(DocumentStatistics stats, DocumentStructure? structure = null)
        {
            InitializeComponent();
            StatsText.Text =
                $"Words:            {stats.Words:N0}\n" +
                $"Characters:       {stats.Characters:N0}\n" +
                $"Characters (no spaces): {stats.CharactersNoSpaces:N0}\n" +
                $"Paragraphs:       {stats.Paragraphs:N0}\n" +
                $"Sentences:        {stats.Sentences:N0}\n" +
                $"Pages (est.):     {stats.Pages:N0}\n" +
                $"Reading time:     {DocumentStatsService.FormatTime(stats.ReadingMinutes)}\n" +
                $"Speaking time:    {DocumentStatsService.FormatTime(stats.SpeakingMinutes)}";

            if (structure is null) return;
            BuildStructureRows(structure);
        }

        private void BuildStructureRows(DocumentStructure structure)
        {
            if (!structure.HasHeadings)
            {
                NoHeadingsText.Text =
                    $"This document has no headings — all {structure.TotalWords:N0} words " +
                    "are counted as a single unsectioned block.";
                NoHeadingsText.Visibility = Visibility.Visible;
                return;
            }

            var rows = new List<StructureRow>();
            foreach (var chapter in structure.Chapters)
            {
                var sceneNote = chapter.Scenes.Count > 0
                    ? $"  ·  {chapter.Scenes.Count} scene{(chapter.Scenes.Count == 1 ? "" : "s")}"
                    : "";
                rows.Add(new StructureRow(
                    chapter.Title + sceneNote,
                    $"{chapter.Words:N0} words",
                    FontWeights.SemiBold,
                    chapter.IsFrontMatter ? Brushes.Gray : Brushes.Black,
                    new Thickness(0, 1, 0, 1)));

                foreach (var scene in chapter.Scenes)
                {
                    rows.Add(new StructureRow(
                        "— " + scene.Title,
                        $"{scene.Words:N0}",
                        FontWeights.Normal,
                        Brushes.Gray,
                        new Thickness(18, 1, 0, 1)));
                }
            }
            StructureList.ItemsSource = rows;
        }
    }
}
