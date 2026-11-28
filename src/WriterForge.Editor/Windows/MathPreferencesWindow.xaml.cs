using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Equation defaults: input syntax, autocorrect, font.</summary>
    public partial class MathPreferencesWindow : Window
    {
        public string ResultSyntax { get; private set; } = "unicode";
        public bool ResultAutoConvert { get; private set; } = true;
        public string ResultFontFamily { get; private set; } = "Cambria Math";
        public double ResultFontSize { get; private set; } = 18;

        public MathPreferencesWindow(Services.AppSettings s)
        {
            InitializeComponent();
            foreach (ComboBoxItem item in SyntaxBox.Items)
                if ((string)item.Tag == s.DefaultMathSyntax) { SyntaxBox.SelectedItem = item; break; }
            AutoConvertCheck.IsChecked = s.MathAutoConvert;
            FontBox.Text = s.MathFontFamily;
            SizeBox.Text = s.MathFontSize.ToString("0.#");
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            ResultSyntax = (SyntaxBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "unicode";
            ResultAutoConvert = AutoConvertCheck.IsChecked == true;
            ResultFontFamily = string.IsNullOrWhiteSpace(FontBox.Text) ? "Cambria Math" : FontBox.Text.Trim();
            ResultFontSize = double.TryParse(SizeBox.Text, out var sz) && sz > 0 ? sz : 18;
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
