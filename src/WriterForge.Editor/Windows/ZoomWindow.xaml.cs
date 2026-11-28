using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Zoom dialog: fit modes or an explicit percentage (10–500).</summary>
    public partial class ZoomWindow : Window
    {
        /// <summary>Fit mode key, or null when a percentage was chosen.</summary>
        public string? FitMode { get; private set; }
        public double Percent { get; private set; } = 100;

        public ZoomWindow(double currentZoom)
        {
            InitializeComponent();
            PercentBox.Text = ((int)Math.Round(currentZoom * 100)).ToString();
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (PercentRadio.IsChecked == true)
            {
                if (double.TryParse(PercentBox.Text, out var p))
                    Percent = Math.Clamp(p, 10, 500) / 100.0;
                FitMode = null;
            }
            else
            {
                FitMode = ManyPagesRadio.IsChecked == true ? "twoPages"
                    : PageWidthRadio.IsChecked == true ? "pageWidth"
                    : TextWidthRadio.IsChecked == true ? "textWidth"
                    : "wholePage";
            }
            DialogResult = true;
            Close();
        }
    }
}
