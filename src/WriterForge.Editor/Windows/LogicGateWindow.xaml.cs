using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Type a Boolean expression, preview the gate schematic, insert it.</summary>
    public partial class LogicGateWindow : Window
    {
        public string? ResultExpression { get; private set; }
        public string ResultStyle { get; private set; } = "distinctive";

        public LogicGateWindow()
        {
            InitializeComponent();
            ExprBox.Focus();
            ExprBox.SelectAll();
            UpdatePreview();
        }

        private void Expr_Changed(object sender, TextChangedEventArgs e) => UpdatePreview();
        private void Style_Changed(object sender, RoutedEventArgs e) => UpdatePreview();

        private void UpdatePreview()
        {
            var expr = ExprBox.Text.Trim();
            if (expr.Length == 0) { Preview.Latex = @"\placeholder{}"; SetHint(null); return; }
            var style = IecCheck.IsChecked == true ? "iec" : "distinctive";
            Preview.Latex = $@"\logicdiagram[{style}]{{{expr}}}";
            SetHint(NativeMath.Editor.Controls.MathEditorControl.ValidateLogicExpression(expr));
        }

        private void SetHint(string? error)
        {
            if (error is null)
            {
                HintText.Text = "Gates: AND OR XOR XNOR NAND NOR NOT BUF — function style AND(a,b) or infix 'A AND B'. Prefix 'Q =' labels the output. A' negates an input pin; TRUE/FALSE = 1/0.";
                HintText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x88, 0x88, 0x88));
            }
            else
            {
                HintText.Text = error;
                HintText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC0, 0x20, 0x20));
            }
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            var expr = ExprBox.Text.Trim();
            if (expr.Length == 0) return;
            ResultExpression = expr;
            ResultStyle = IecCheck.IsChecked == true ? "iec" : "distinctive";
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
