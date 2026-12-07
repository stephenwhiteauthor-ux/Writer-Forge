using System.Windows;

namespace WriterForge.Editor.Windows
{
    /// <summary>Alt-text editor for an embedded object (image, etc.).</summary>
    public partial class AltTextWindow : Window
    {
        public string AltText { get; private set; } = "";
        public bool Decorative { get; private set; }

        public AltTextWindow(string? altText, bool decorative)
        {
            InitializeComponent();
            AltBox.Text = altText ?? "";
            DecorativeBox.IsChecked = decorative;
            AltBox.Focus();
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            AltText = AltBox.Text.Trim();
            Decorative = DecorativeBox.IsChecked == true;
            DialogResult = true;
        }
    }
}
