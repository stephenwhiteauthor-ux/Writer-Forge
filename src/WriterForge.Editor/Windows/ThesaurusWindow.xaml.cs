using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Thesaurus dialog backed by the embedded Moby thesaurus. Shows
    /// synonyms for the looked-up word; activating one replaces the
    /// original selection in the document.
    /// </summary>
    public partial class ThesaurusWindow : Window
    {
        private readonly string _originalWord;
        private readonly Func<string, bool>? _replace;

        /// <summary>Creates the dialog; replace is invoked with the chosen synonym.</summary>
        public ThesaurusWindow(string initialWord, Func<string, bool>? replace = null)
        {
            InitializeComponent();
            _originalWord = initialWord;
            _replace = replace;
            WordBox.Text = initialWord;
            Loaded += (_, _) => LookUp(initialWord);
        }

        private void LookUp_Click(object sender, RoutedEventArgs e) => LookUp(WordBox.Text);

        private void WordBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { LookUp(WordBox.Text); e.Handled = true; }
        }

        private void LookUp(string word)
        {
            word = word.Trim();
            if (word.Length == 0) return;
            var syns = ThesaurusService.Synonyms(word);
            if (syns.Count == 0)
            {
                SynList.ItemsSource = null;
                StatusText.Text = ThesaurusService.IsAvailable
                    ? $"No entry for \"{word}\"."
                    : "Thesaurus database unavailable.";
                return;
            }
            // group: direct synonyms sorted, then "see also" style related via
            // the headword's own alternates already included by Moby.
            SynList.ItemsSource = syns.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
            StatusText.Text = $"{syns.Count} synonym{(syns.Count == 1 ? "" : "s")} for \"{word}\"";
        }

        private void Activate(object? sender, string? word)
        {
            if (string.IsNullOrEmpty(word)) return;
            var w = word.Trim();
            // preserve the original word's capitalization style
            if (char.IsUpper(_originalWord.FirstOrDefault()))
                w = char.ToUpper(w[0]) + w[1..];
            if (_replace?.Invoke(w) == true)
                DialogResult = true;
            else
                StatusText.Text = "Could not replace the selection.";
        }

        private void SynList_Activate(object sender, MouseButtonEventArgs e) =>
            Activate(null, SynList.SelectedItem as string);

        private void SynList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                Activate(null, SynList.SelectedItem as string);
                e.Handled = true;
            }
        }
    }
}
