using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Category + full/short form for a Table of Authorities citation mark.</summary>
    public partial class MarkCitationWindow : Window
    {
        public string ResultCategory { get; private set; } = "";
        public string ResultLongForm { get; private set; } = "";
        public string ResultShortForm { get; private set; } = "";

        public MarkCitationWindow(string markedText)
        {
            InitializeComponent();
            MarkedText.Text = string.IsNullOrEmpty(markedText) ? "(word at caret)" : markedText;
            CategoryBox.SelectedIndex = 0;
            if (!string.IsNullOrEmpty(markedText))
            {
                LongBox.Text = markedText;
                ShortBox.Text = markedText.Length > 40 ? markedText[..40] + "…" : markedText;
            }
        }

        private void Mark_Click(object sender, RoutedEventArgs e)
        {
            ResultCategory = (CategoryBox.Text ?? "").Trim();
            ResultLongForm = LongBox.Text.Trim();
            ResultShortForm = string.IsNullOrWhiteSpace(ShortBox.Text) ? ResultLongForm : ShortBox.Text.Trim();
            if (ResultCategory.Length == 0 || ResultLongForm.Length == 0)
            {
                MessageBox.Show("Category and full citation are required.", "WriterForge",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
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
