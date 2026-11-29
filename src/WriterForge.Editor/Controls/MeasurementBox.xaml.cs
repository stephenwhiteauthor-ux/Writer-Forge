using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Controls
{
    /// <summary>
    /// Text entry for a measurement with Word-style spinner arrows.
    /// In measurement mode the text may carry a unit suffix (pt, mm, cm, in)
    /// and is stored/displayed in points; in plain mode it is a bare number
    /// (e.g. the "Multiple" line-spacing factor).
    /// </summary>
    public partial class MeasurementBox : UserControl
    {
        private const double DipPerPoint = 96.0 / 72.0;

        /// <summary>Raised when the inner text changes (TextChangedEventArgs : RoutedEventArgs).</summary>
        public event TextChangedEventHandler? TextChanged;

        /// <summary>True = parse/step as a measurement (pt display, unit suffixes allowed).</summary>
        public bool MeasurementMode { get; set; } = true;

        /// <summary>
        /// Spinner step: points per click in measurement mode, plain units per
        /// click otherwise.
        /// </summary>
        public double Step { get; set; } = 1.0;

        public string Text
        {
            get => InnerBox.Text;
            set => InnerBox.Text = value;
        }

        public MeasurementBox()
        {
            InitializeComponent();
            InnerBox.TextChanged += (_, e) => TextChanged?.Invoke(this, e);
            UpBtn.Click += (_, _) => StepValue(1);
            DownBtn.Click += (_, _) => StepValue(-1);
        }

        private void StepValue(int dir)
        {
            double value;
            if (MeasurementMode)
            {
                if (!MeasurementText.TryParseDips(InnerBox.Text, out var dips)) return;
                value = dips + dir * Step * DipPerPoint;
                InnerBox.Text = (value / DipPerPoint).ToString("0.##", CultureInfo.InvariantCulture);
            }
            else
            {
                if (!double.TryParse(InnerBox.Text.Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out var v)) return;
                InnerBox.Text = (v + dir * Step).ToString("0.##", CultureInfo.InvariantCulture);
            }
            InnerBox.Select(InnerBox.Text.Length, 0);
        }
    }

    /// <summary>
    /// Parses measurement text like "12", "12pt", "2.5 cm", "10mm", "1in"
    /// into DIPs. A missing unit means points.
    /// </summary>
    public static class MeasurementText
    {
        private static readonly Regex Pattern = new(
            @"^\s*([+-]?(?:\d+[\.,]?\d*|[\.,]\d+))\s*([a-zA-Z″""']*)\s*$",
            RegexOptions.Compiled);

        public static bool TryParseDips(string? text, out double dips)
        {
            dips = 0;
            var m = Pattern.Match(text ?? "");
            if (!m.Success) return false;
            var num = m.Groups[1].Value.Replace(',', '.');
            if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                return false;
            var unit = m.Groups[2].Value.ToLowerInvariant();
            var perInch = unit switch
            {
                "" or "pt" or "point" or "points" => 72.0,
                "mm" => 25.4,
                "cm" => 2.54,
                "in" or "inch" or "inches" or "\"" or "″" => 1.0,
                _ => -1.0,
            };
            if (perInch < 0) return false;
            dips = v / perInch * 96.0;
            return true;
        }
    }
}
