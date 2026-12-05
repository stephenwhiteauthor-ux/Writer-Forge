using System.Windows;
using System.Windows.Controls;
using WFMath.Model;

namespace WriterForge.Editor.Windows
{
    /// <summary>Type a Boolean expression, set input values, preview the live
    /// WFMath gate schematic with 0/1 badges, insert it as a MathCircuit node
    /// into the active equation.</summary>
    public partial class LogicDiagramWindow : Window
    {
        public string? ResultExpression { get; private set; }
        public string ResultStyle { get; private set; } = "distinctive";
        public string ResultInputValues { get; private set; } = "";

        /// <summary>name → -1 unset, 0, 1. Preserves user choices across edits.</summary>
        private readonly Dictionary<string, int> _inputs = new(StringComparer.OrdinalIgnoreCase);

        public LogicDiagramWindow()
        {
            InitializeComponent();
            ExprBox.Focus();
            ExprBox.SelectAll();
            RebuildInputs();
            UpdatePreview();
        }

        private void Expr_Changed(object sender, TextChangedEventArgs e)
        {
            RebuildInputs();
            UpdatePreview();
        }
        private void Style_Changed(object sender, RoutedEventArgs e) => UpdatePreview();

        private string CurrentExpr() => ExprBox?.Text.Trim() ?? "";

        private void RebuildInputs()
        {
            if (InputToggles is null) return;
            var names = MathCircuit.InputNames(CurrentExpr());
            // drop toggles for inputs no longer in the expression
            var keep = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            foreach (var k in _inputs.Keys.Where(k => !keep.Contains(k)).ToList())
                _inputs.Remove(k);
            InputToggles.ItemsSource = names.Select(n => new InputToggle { Name = n, State = _inputs.GetValueOrDefault(n, -1) }).ToList();
        }

        private sealed class InputToggle
        {
            public required string Name { get; init; }
            public int State { get; set; } = -1;
            public string StateText => State switch { 1 => "1", 0 => "0", _ => "–" };
        }

        private void InputToggle_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: InputToggle t }) return;
            t.State = t.State switch { -1 => 0, 0 => 1, _ => -1 };
            _inputs[t.Name] = t.State;
            RebuildInputs();
            UpdatePreview();
        }

        private string InputValuesString() =>
            string.Join(',', _inputs.Where(kv => kv.Value is 0 or 1)
                .Select(kv => $"{kv.Key}={(kv.Value == 1 ? "1" : "0")}"));

        private void UpdatePreview()
        {
            // TextChanged can fire while InitializeComponent is still wiring
            // fields (ExprBox precedes Preview in the XAML) — bail until both exist
            if (Preview is null || ExprBox is null) return;
            var expr = CurrentExpr();
            var inputs = InputValuesString();
            Preview.Root = expr.Length == 0
                ? null
                : new MathCircuit
                {
                    Expression = expr,
                    Style = IecCheck.IsChecked == true ? "iec" : "distinctive",
                    InputValues = inputs,
                };
            SetHint(expr.Length == 0 ? null : MathCircuit.Check(expr));
            UpdateOutput(expr, inputs);
        }

        private void UpdateOutput(string expr, string inputs)
        {
            if (OutputText is null) return;
            if (expr.Length == 0 || MathCircuit.Check(expr) is not null)
            {
                OutputText.Text = "";
                return;
            }
            var vals = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in inputs.Split(',', StringSplitOptions.TrimEntries))
            {
                var kv = part.Split('=', StringSplitOptions.TrimEntries);
                if (kv.Length == 2 && kv[1] is "0" or "1") vals[kv[0]] = kv[1] == "1";
            }
            var c = new MathCircuit { Expression = expr, InputValues = inputs };
            var result = c.Evaluate(vals);
            var eq = expr.IndexOf('=');
            var label = eq > 0 ? expr[..eq].Trim() : "Out";
            OutputText.Text = $"{label} = {(result == true ? "1" : result == false ? "0" : "?")}";
            OutputText.Foreground = new System.Windows.Media.SolidColorBrush(
                result is null ? System.Windows.Media.Color.FromRgb(0x99, 0x99, 0x99)
                : System.Windows.Media.Color.FromRgb(0x1E, 0x6B, 0x3A));
        }

        private void SetHint(string? error)
        {
            if (error is null)
            {
                HintText.Text = "Gates: AND OR XOR XNOR NAND NOR NOT BUF — function style AND(a,b) or infix 'A AND B'. Prefix 'Q =' labels the output. A' negates an input pin; TRUE/FALSE = 1/0. Click an input to cycle –/0/1; badges show live values.";
                HintText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x88, 0x88, 0x88));
            }
            else
            {
                HintText.Text = error;
                HintText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC0, 0x20, 0x20));
            }
        }

        private void Update_Click(object sender, RoutedEventArgs e)
        {
            UpdatePreview();
            Preview?.InvalidateVisual();
            Preview?.InvalidateMeasure();
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            var expr = CurrentExpr();
            if (expr.Length == 0) return;
            if (MathCircuit.Check(expr) is not null) return;
            ResultExpression = expr;
            ResultStyle = IecCheck.IsChecked == true ? "iec" : "distinctive";
            ResultInputValues = InputValuesString();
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
