using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Custom colour picker: preset swatches plus R/G/B/hex entry with a live
    /// preview. Returns the chosen colour as "#RRGGBB" via <see cref="ResultHex"/>.
    /// </summary>
    public partial class ColourPickerWindow : Window
    {
        private bool _syncing;

        public string? ResultHex { get; private set; }

        public ColourPickerWindow(string? initialHex = null)
        {
            InitializeComponent();
            foreach (var (name, hex) in EditorControl.FontColorPalette.Concat(EditorControl.HighlightPalette))
            {
                var h = hex;
                var swatch = new Border
                {
                    Width = 22,
                    Height = 22,
                    Margin = new Thickness(1),
                    Background = BrushOf(h),
                    BorderBrush = Brushes.Gray,
                    BorderThickness = new Thickness(0.5),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = name,
                };
                swatch.MouseLeftButtonDown += (_, _) =>
                {
                    SetFields(h);
                    DialogResult = true;
                };
                SwatchPanel.Children.Add(swatch);
            }
            SetFields(initialHex ?? "#000000");
        }

        private void SetFields(string hex)
        {
            _syncing = true;
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(hex);
                HexBox.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
                RedBox.Text = c.R.ToString(CultureInfo.InvariantCulture);
                GreenBox.Text = c.G.ToString(CultureInfo.InvariantCulture);
                BlueBox.Text = c.B.ToString(CultureInfo.InvariantCulture);
                PreviewSwatch.Background = BrushOf(HexBox.Text);
            }
            catch { /* invalid hex — leave fields as-is */ }
            finally { _syncing = false; }
        }

        private void Fields_Changed(object sender, TextChangedEventArgs e)
        {
            if (_syncing) return;
            // Whichever box was edited wins; derive the others from it.
            string? hex = null;
            if (sender == HexBox)
                hex = NormalizeHex(HexBox.Text);
            else if (TryChannel(RedBox.Text, out var r) &&
                     TryChannel(GreenBox.Text, out var g) &&
                     TryChannel(BlueBox.Text, out var b))
                hex = $"#{r:X2}{g:X2}{b:X2}";

            if (hex is null) { PreviewSwatch.Background = Brushes.Transparent; return; }
            try { PreviewSwatch.Background = BrushOf(hex); } catch { }
            _syncing = true;
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(hex);
                if (sender != HexBox) HexBox.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
                if (sender != RedBox) RedBox.Text = c.R.ToString(CultureInfo.InvariantCulture);
                if (sender != GreenBox) GreenBox.Text = c.G.ToString(CultureInfo.InvariantCulture);
                if (sender != BlueBox) BlueBox.Text = c.B.ToString(CultureInfo.InvariantCulture);
            }
            finally { _syncing = false; }
        }

        private static string? NormalizeHex(string text)
        {
            var t = text.Trim();
            if (t.StartsWith('#')) t = t[1..];
            return t.Length == 6 ? $"#{t}" : null;
        }

        private static bool TryChannel(string text, out byte value)
        {
            value = 0;
            return byte.TryParse(text.Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value);
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            var hex = NormalizeHex(HexBox.Text);
            if (hex is null)
            {
                MessageBox.Show(this, "Enter a valid hex colour (e.g. #FF8800).",
                    "Colours", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try { _ = BrushOf(hex); }
            catch
            {
                MessageBox.Show(this, "Enter a valid hex colour (e.g. #FF8800).",
                    "Colours", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            ResultHex = hex.ToUpperInvariant();
            DialogResult = true;
        }

        private static SolidColorBrush BrushOf(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }
}
