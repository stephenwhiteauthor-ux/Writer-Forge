using System.Windows;

namespace WriterForge.Editor.Windows
{
    /// <summary>Custom text-watermark dialog.</summary>
    public partial class WatermarkWindow : Window
    {
        public string Text => TextBox.Text.Trim();
        public string? Font => FontBox.Text.Trim() is { Length: > 0 } f ? f : null;
        public double Size => double.TryParse(SizeBox.Text, out var s) && s > 0 ? s : 48;
        public string? Color => (ColorBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as string;
        public bool Diagonal => DiagRadio.IsChecked == true;
        public bool Semitransparent => SemiCheck.IsChecked == true;

        public WatermarkWindow()
        {
            InitializeComponent();
            Loaded += (_, _) => TextBox.Focus();
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Text)) { DialogResult = false; Close(); return; }
            DialogResult = true;
            Close();
        }
    }
}
