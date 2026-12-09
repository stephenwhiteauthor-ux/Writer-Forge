using System.Windows;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Simple editor for the character-name list used by the writing-analysis
    /// name-frequency count. Names are stored app-wide in AppSettings; this is
    /// deliberately a flat list, not a character database.
    /// </summary>
    public partial class CharacterNamesWindow : Window
    {
        public CharacterNamesWindow(IReadOnlyList<string> names)
        {
            InitializeComponent();
            NamesBox.Text = string.Join(Environment.NewLine, names);
        }

        /// <summary>The parsed name list after OK is pressed.</summary>
        public List<string> Names { get; private set; } = new();

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Names = NamesBox.Text
                .Split(new[] { '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(n => n.Trim())
                .Where(n => n.Length > 0 && seen.Add(n))
                .ToList();
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
