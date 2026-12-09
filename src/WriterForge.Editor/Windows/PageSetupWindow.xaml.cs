using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Page size, orientation, and margin settings for the document.</summary>
    public partial class PageSetupWindow : Window
    {
        private const double DipsPerInch = 96.0;
        private static readonly (string Tag, double W, double H)[] PresetSizes =
        {
            ("letter", 8.5, 11.0),
            ("a4", 8.27, 11.69),
            ("legal", 8.5, 14.0),
        };

        public PageSetupWindow(string? header = null, string? footer = null,
            string? verticalAlignment = null, double? gutterInches = null,
            Size? pageSize = null)
        {
            InitializeComponent();
            HeaderBox.Text = header ?? "";
            FooterBox.Text = footer ?? "";
            if (verticalAlignment is not null)
                ValignBox.SelectedIndex = ValignBox.Items.Cast<ComboBoxItem>()
                    .ToList().FindIndex(i => (string)i.Tag == verticalAlignment) is var vi && vi >= 0 ? vi : 0;
            if (gutterInches is > 0) GutterBox.Text = gutterInches.Value.ToString("0.##");

            // Preselect the preset matching the current page size (portrait
            // dims); anything else falls through to Custom…
            if (pageSize is { } ps && ps.Width > 0 && ps.Height > 0)
            {
                var wIn = ps.Width / DipsPerInch;
                var hIn = ps.Height / DipsPerInch;
                var landscape = wIn > hIn;
                var pw = landscape ? hIn : wIn;
                var ph = landscape ? wIn : hIn;
                var match = PresetSizes.FirstOrDefault(p =>
                    Math.Abs(p.W - pw) < 0.06 && Math.Abs(p.H - ph) < 0.06);
                if (match.Tag is not null)
                {
                    SizeBox.SelectedIndex = SizeBox.Items.Cast<ComboBoxItem>()
                        .ToList().FindIndex(i => (string)i.Tag == match.Tag);
                }
                else
                {
                    CustomWidthBox.Text = pw.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                    CustomHeightBox.Text = ph.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                    SizeBox.SelectedIndex = SizeBox.Items.Cast<ComboBoxItem>()
                        .ToList().FindIndex(i => (string)i.Tag == "custom");
                }
                LandscapeButton.IsChecked = landscape;
                PortraitButton.IsChecked = !landscape;
            }
        }

        private void SizeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CustomSizePanel is null) return; // still inside InitializeComponent
            var isCustom = (SizeBox.SelectedItem as ComboBoxItem)?.Tag as string == "custom";
            CustomSizePanel.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Page size in DIPs after OK.</summary>
        public Size PageSize { get; private set; }

        /// <summary>Page margins in DIPs after OK.</summary>
        public Thickness Margins { get; private set; }

        /// <summary>Running header text after OK (null when blank).</summary>
        public string? Header { get; private set; }

        /// <summary>Running footer text after OK (null when blank).</summary>
        public string? Footer { get; private set; }

        /// <summary>Vertical alignment: "top" | "center" | "bottom".</summary>
        public string Valign { get; private set; } = "top";

        /// <summary>Gutter width in DIPs after OK (0 = none).</summary>
        public double Gutter { get; private set; }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            double w, h;
            if ((SizeBox.SelectedItem as ComboBoxItem)?.Tag as string == "custom")
            {
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                if (!double.TryParse(CustomWidthBox.Text, System.Globalization.NumberStyles.Float,
                        ci, out w) ||
                    !double.TryParse(CustomHeightBox.Text, System.Globalization.NumberStyles.Float,
                        ci, out h) ||
                    w < 0.5 || h < 0.5 || w > 60 || h > 60)
                {
                    MessageBox.Show(this,
                        "Enter a custom page size between 0.5 and 60 inches.",
                        "Page Setup", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }
            else
            {
                (w, h) = ((SizeBox.SelectedItem as ComboBoxItem)?.Tag as string) switch
                {
                    "a4" => (8.27, 11.69),
                    "legal" => (8.5, 14.0),
                    _ => (8.5, 11.0),
                };
            }
            if (LandscapeButton.IsChecked == true) (w, h) = (h, w);
            PageSize = new Size(w * DipsPerInch, h * DipsPerInch);

            var marginInches = double.TryParse((MarginBox.SelectedItem as ComboBoxItem)?.Tag as string, out var m)
                ? m
                : 1.0;
            var dip = marginInches * DipsPerInch;
            Margins = new Thickness(dip);

            Header = string.IsNullOrWhiteSpace(HeaderBox.Text) ? null : HeaderBox.Text.Trim();
            Footer = string.IsNullOrWhiteSpace(FooterBox.Text) ? null : FooterBox.Text.Trim();

            Valign = (ValignBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "top";
            Gutter = double.TryParse(GutterBox.Text, out var g) && g > 0 ? g * DipsPerInch : 0;

            DialogResult = true;
            Close();
        }
    }
}
