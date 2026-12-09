using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Runs the writing-analysis pass and lists findings; can highlight them
    /// in the document. Also shows mention counts for the configured
    /// character names (AppSettings.CharacterNames).
    /// </summary>
    public partial class WritingAnalysisWindow : Window
    {
        private sealed record Row(string Display, NameFrequency? Name = null);

        private readonly EditorControl _editor;
        private readonly AppSettings _settings;
        private AnalysisReport? _report;

        public WritingAnalysisWindow(EditorControl editor, AppSettings settings)
        {
            InitializeComponent();
            _editor = editor;
            _settings = settings;
            Loaded += (_, _) => RunAnalysis();
        }

        private void RunAnalysis()
        {
            _report = _editor.AnalyzeDocument(_settings.CharacterNames);
            var counts = string.Join("    ",
                _report.Counts.OrderByDescending(kv => kv.Value)
                    .Select(kv => $"{kv.Key}: {kv.Value}"));
            SummaryText.Text = _report.Total == 0
                ? "No issues found."
                : $"{_report.Total} finding(s) — {counts}";
            FindingsList.ItemsSource = _report.Findings
                .Select(f => new Row($"{f.Category}: {f.Detail}"))
                .ToList();

            NameList.ItemsSource = _report.NameFrequencies
                .Select(n => new Row($"{n.Name} — {n.Count} mention(s)", n))
                .ToList();
            NameHint.Text = _settings.CharacterNames.Count == 0
                ? "No character names configured — use Edit names… to add some."
                : _report.NameFrequencies.Count == 0
                    ? "None of the configured names appear in the document."
                    : "Double-click a name to jump to its first mention.";
        }

        private void EditNames_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new CharacterNamesWindow(_settings.CharacterNames)
            {
                Owner = this,
            };
            if (dlg.ShowDialog() != true) return;
            _settings.CharacterNames = dlg.Names;
            _settings.Save();
            RunAnalysis();
        }

        private void NameList_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (NameList.SelectedItem is not Row { Name: { } name }) return;
            _editor.SelectTextSpan(name.FirstOffset, name.Name.Length);
        }

        private void Highlight_Click(object sender, RoutedEventArgs e)
        {
            if (_report is null) return;
            _editor.HighlightFindings(_report.Findings);
        }

        private void Clear_Click(object sender, RoutedEventArgs e) => _editor.ClearAnalysisHighlights();
    }
}
