using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Custom WordArt options: text, size, solid fill, shadow, italic.</summary>
    public partial class WordArtWindow : Window
    {
        public WordArtWindow()
        {
            InitializeComponent();
            Loaded += (_, _) => TextBox.Focus();
        }

        public string ArtText => TextBox.Text.Trim();
        public double Size => double.TryParse((SizeBox.SelectedItem as ComboBoxItem)?.Tag as string, out var s) ? s : 36;
        public string Color => (ColorBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "#1F3B63";
        public bool Shadow => ShadowBox.IsChecked == true;
        public bool Italic => ItalicBox.IsChecked == true;

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (ArtText.Length == 0) return;
            DialogResult = true;
            Close();
        }
    }
}
