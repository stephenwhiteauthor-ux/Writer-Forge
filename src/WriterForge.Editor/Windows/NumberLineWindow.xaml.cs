using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Build a number line: range, endpoints, marks, interval shading.</summary>
    public partial class NumberLineWindow : Window
    {
        public string ResultLatex { get; private set; } = "";

        public NumberLineWindow()
        {
            InitializeComponent();
            UpdatePreview();
        }

        private void Field_Changed(object sender, RoutedEventArgs e) => UpdatePreview();
        private void Field_Changed(object sender, TextChangedEventArgs e) => UpdatePreview();
        private void Field_Changed(object sender, SelectionChangedEventArgs e) => UpdatePreview();

        private void UpdatePreview()
        {
            var ci = CultureInfo.InvariantCulture;
            if (!double.TryParse(MinBox.Text, NumberStyles.Float, ci, out var min)) min = -5;
            if (!double.TryParse(MaxBox.Text, NumberStyles.Float, ci, out var max)) max = 5;
            if (max <= min) max = min + 1;

            string F(double v) => v.ToString("0.###", ci);
            var sb = new System.Text.StringBuilder($@"\numberline{{{F(min)}}}{{{F(max)}}}");
            var style = (StyleBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "arrow";
            if (style == "int") sb.Append("[int]");
            var marks = MarksBox.Text.Trim();
            if (marks.Length > 0)
            {
                var parts = marks.Split(';', StringSplitOptions.RemoveEmptyEntries);
                var ok = parts.All(p => p.Split(':', 3).Length >= 2
                    && double.TryParse(p.Split(':', 3)[0], NumberStyles.Float, ci, out _));
                if (ok)
                {
                    sb.Append('{');
                    foreach (var p in parts) sb.Append(p.Trim()).Append(';');
                    sb.Append('}');
                }
            }
            var shade = ShadeBox.Text.Trim();
            if (shade.Length >= 2 && (shade[0] is '(' or '[') && (shade[^1] is ')' or ']'))
                sb.Append('{').Append(shade).Append('}');
            Preview.Latex = sb.ToString();
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            ResultLatex = Preview.Latex;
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
