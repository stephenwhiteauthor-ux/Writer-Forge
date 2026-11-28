using System.Windows;
using System.Windows.Controls;
using NativeMath.Editor.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Ctrl+Shift+M — type/paste a formula in any syntax with a live preview,
    /// then insert it into the document as an equation.
    /// </summary>
    public partial class MathPasteWindow : Window
    {
        /// <summary>Latex of the confirmed formula, or null on cancel.</summary>
        public string? ResultLatex { get; private set; }
        public bool DisplayMode { get; private set; }

        public MathPasteWindow()
        {
            InitializeComponent();
            Preview.Latex = @"\placeholder{}";
            InputBox.Focus();
        }

        private void Input_Changed(object sender, TextChangedEventArgs e)
        {
            var text = InputBox.Text;
            ErrorText.Text = "";
            try
            {
                var syntax = (SyntaxBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "latex";
                if (syntax == "mathml" && text.Contains("<math", StringComparison.OrdinalIgnoreCase))
                {
                    Preview.LoadMathML(text);
                }
                else if (syntax == "latex")
                {
                    Preview.Latex = string.IsNullOrWhiteSpace(text) ? @"\placeholder{}" : text;
                }
                else if (syntax == "ascii")
                {
                    Preview.LoadAsciiMath(text);
                }
                else
                {
                    // unicode linear input goes through the caret parser
                    Preview.LoadLinear(text);
                }
            }
            catch (Exception ex)
            {
                ErrorText.Text = "Parse error: " + ex.Message;
            }
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            var latex = Preview.ToLatex();
            if (string.IsNullOrWhiteSpace(latex) || latex == @"\placeholder{}")
            {
                ErrorText.Text = "Formula is empty.";
                return;
            }
            ResultLatex = latex;
            DisplayMode = DisplayCheck.IsChecked == true;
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
