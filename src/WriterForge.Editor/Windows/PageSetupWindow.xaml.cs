using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Page size, orientation, and margin settings for the document.</summary>
    public partial class PageSetupWindow : Window
    {
        private const double DipsPerInch = 96.0;

        public PageSetupWindow(string? header = null, string? footer = null,
            string? verticalAlignment = null, double? gutterInches = null)
        {
            InitializeComponent();
            HeaderBox.Text = header ?? "";
            FooterBox.Text = footer ?? "";
            if (verticalAlignment is not null)
                ValignBox.SelectedIndex = ValignBox.Items.Cast<ComboBoxItem>()
                    .ToList().FindIndex(i => (string)i.Tag == verticalAlignment) is var vi && vi >= 0 ? vi : 0;
            if (gutterInches is > 0) GutterBox.Text = gutterInches.Value.ToString("0.##");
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
            var (w, h) = ((SizeBox.SelectedItem as ComboBoxItem)?.Tag as string) switch
            {
                "a4" => (8.27, 11.69),
                "legal" => (8.5, 14.0),
                _ => (8.5, 11.0),
            };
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
