using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Speech.Synthesis;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Distraction-free reading view: column width, page color, text spacing,
    /// approximate syllable dots and read aloud. Read-only — the source
    /// document is never modified.
    /// </summary>
    public partial class ImmersiveReaderWindow : Window
    {
        private readonly FlowDocument _source;
        private readonly SpeechSynthesizer _speaker = new();
        private bool _building;
        private bool _ready;

        public ImmersiveReaderWindow(FlowDocument document)
        {
            InitializeComponent();
            _source = DocumentCopier.Copy(document);
            Rebuild();
            _ready = true;
            SizeChanged += (_, _) => ApplyWidth();
        }

        private void Option_Changed(object sender, RoutedEventArgs e)
        {
            if (!_ready || _building) return;
            if (sender == SyllablesBox || sender == SpacingBox) Rebuild();
            else if (sender == ColorBox) ApplyPageColor();
            else if (sender == WidthBox) ApplyWidth();
        }

        private void Rebuild()
        {
            _building = true;
            try
            {
                var doc = new FlowDocument { PagePadding = new Thickness(0) };
                var syllables = SyllablesBox.IsChecked == true;
                var spacing = (SpacingBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "normal";
                var margin = spacing switch
                {
                    "compact" => new Thickness(0, 0, 0, 2),
                    "relaxed" => new Thickness(0, 0, 0, 14),
                    _ => new Thickness(0, 0, 0, 7),
                };

                foreach (var block in _source.Blocks)
                {
                    IEnumerable<Paragraph> paras = block switch
                    {
                        Paragraph p => new[] { p },
                        Section s => s.Blocks.OfType<Paragraph>(),
                        _ => Enumerable.Empty<Paragraph>(),
                    };
                    foreach (var p in paras)
                    {
                        var copy = DocumentCopier.Copy(p);
                        copy.Margin = margin;
                        if (syllables) Syllabify(copy);
                        doc.Blocks.Add(copy);
                    }
                    if (block is Table table) doc.Blocks.Add(DocumentCopier.Copy(table));
                }
                Reader.Document = doc;
                ApplyPageColor();
                ApplyWidth();
            }
            finally { _building = false; }
        }

        private void ApplyWidth()
        {
            var frac = double.TryParse((WidthBox.SelectedItem as ComboBoxItem)?.Tag as string,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 0.68;
            PageBorder.MaxWidth = Math.Max(320, ActualWidth * frac - 40);
            PageBorder.HorizontalAlignment = HorizontalAlignment.Center;
        }

        private void ApplyPageColor()
        {
            var tag = (ColorBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "white";
            var (bg, fg) = tag switch
            {
                "sepia" => (new SolidColorBrush(Color.FromRgb(0xF4, 0xEC, 0xDA)),
                            new SolidColorBrush(Color.FromRgb(0x40, 0x38, 0x28))),
                "dark" => (new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x22)),
                           new SolidColorBrush(Color.FromRgb(0xE8, 0xE6, 0xE3))),
                _ => (Brushes.White, Brushes.Black),
            };
            Reader.Background = bg;
            Reader.SetValue(TextElement.ForegroundProperty, fg);
        }

        private void ReadAloud_Click(object sender, RoutedEventArgs e)
        {
            if (_speaker.State == SynthesizerState.Speaking)
            {
                _speaker.SpeakAsyncCancelAll();
                return;
            }
            var sb = new StringBuilder();
            foreach (var p in BlockTree.AllParagraphs(_source))
                sb.AppendLine(string.Concat(DocumentTextMap.EnumerateRuns(p.Inlines).Select(r => r.Text)));
            var text = sb.ToString();
            if (text.Trim().Length > 0) _speaker.SpeakAsync(text);
        }

        protected override void OnClosed(EventArgs e)
        {
            _speaker.SpeakAsyncCancelAll();
            _speaker.Dispose();
            base.OnClosed(e);
        }

        /// <summary>Insert "·" between approximate syllables in every run's words.</summary>
        private static void Syllabify(Paragraph para)
        {
            foreach (var run in DocumentTextMap.EnumerateRuns(para.Inlines).ToList())
            {
                var text = run.Text;
                if (text.Length < 5) continue;
                run.Text = AddSyllableDots(text);
            }
        }

        /// <summary>
        /// Crude English syllable approximation: a boundary goes before the last
        /// consonant of each consonant cluster sitting between two vowel groups.
        /// Not a real hyphenator — display aid only.
        /// </summary>
        internal static string AddSyllableDots(string text)
        {
            var sb = new StringBuilder(text.Length + 8);
            var i = 0;
            while (i < text.Length)
            {
                if (!char.IsLetter(text[i]))
                {
                    sb.Append(text[i]);
                    i++;
                    continue;
                }
                var start = i;
                while (i < text.Length && char.IsLetter(text[i])) i++;
                sb.Append(SyllabifyWord(text[start..i]));
            }
            return sb.ToString();
        }

        private static string SyllabifyWord(string word)
        {
            if (word.Length < 5) return word;
            var marks = new List<int>();
            var i = 1;
            while (i < word.Length - 1)
            {
                if (IsVowelLike(word[i - 1]) && !IsVowelLike(word[i]))
                {
                    // Consonant cluster starting at i; find its end.
                    var j = i;
                    while (j < word.Length && !IsVowelLike(word[j])) j++;
                    if (j < word.Length && IsVowelLike(word[j]))
                        marks.Add(j - 1); // boundary before the cluster's last consonant
                    i = j;
                }
                else i++;
            }
            if (marks.Count == 0) return word;
            if (marks.Count > 3)
                marks = marks.Where((_, idx) => idx % (int)Math.Ceiling(marks.Count / 3.0) == 0)
                    .Take(3).ToList();

            var sb = new StringBuilder(word.Length + marks.Count);
            var pos = 0;
            foreach (var m in marks.OrderBy(x => x))
            {
                sb.Append(word, pos, m - pos).Append('·');
                pos = m;
            }
            sb.Append(word, pos, word.Length - pos);
            return sb.ToString();
        }

        private static bool IsVowelLike(char c) =>
            char.IsLetter(c) && "aeiouyAEIOUY".Contains(char.ToLowerInvariant(c));
    }
}
