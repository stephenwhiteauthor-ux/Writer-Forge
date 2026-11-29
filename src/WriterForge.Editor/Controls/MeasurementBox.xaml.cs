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
        /// <summary>Raised when the inner text changes (TextChangedEventArgs : RoutedEventArgs).</summary>
        public event TextChangedEventHandler? TextChanged;

        /// <summary>True = parse/step as a measurement (unit suffixes allowed).</summary>
        public bool MeasurementMode { get; set; } = true;

        /// <summary>Unit used for display and spinner steps: pt, cm, mm or in.</summary>
        public string DisplayUnit { get; set; } = "pt";

        /// <summary>
        /// Spinner step: display units per click in measurement mode, plain
        /// units per click otherwise.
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
                if (!MeasurementText.TryParseDips(InnerBox.Text, out var dips, DisplayUnit)) return;
                value = dips + dir * Step * MeasurementText.UnitDips(DisplayUnit);
                InnerBox.Text = MeasurementText.Format(value, DisplayUnit);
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

        /// <summary>How many of the given unit fit in one inch (pt=72, cm=2.54…).</summary>
        private static double PerInch(string? unit) => (unit ?? "").Trim().ToLowerInvariant() switch
        {
            "mm" => 25.4,
            "cm" => 2.54,
            "in" or "inch" or "inches" or "\"" or "″" => 1.0,
            _ => 72.0, // pt / points / empty
        };

        /// <summary>DIPs per display unit (for spinner steps).</summary>
        public static double UnitDips(string? unit) => 96.0 / PerInch(unit);

        /// <summary>Format DIPs as "value+unit" in the given unit (default pt).</summary>
        public static string Format(double dips, string? unit = "pt")
        {
            var u = (unit ?? "pt").Trim().ToLowerInvariant();
            var suffix = u switch
            {
                "mm" => "mm",
                "cm" => "cm",
                "in" or "inch" or "inches" => "in",
                _ => "pt",
            };
            return (dips / 96.0 * PerInch(u)).ToString("0.##", CultureInfo.InvariantCulture) + suffix;
        }

        public static bool TryParseDips(string? text, out double dips, string? defaultUnit = null)
        {
            dips = 0;
            var m = Pattern.Match(text ?? "");
            if (!m.Success) return false;
            var num = m.Groups[1].Value.Replace(',', '.');
            if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                return false;
            var unit = m.Groups[2].Value;
            // Reject unknown unit suffixes.
            if (unit.Length > 0 && PerInch(unit) == 72.0 &&
                unit.ToLowerInvariant() is not ("pt" or "point" or "points"))
                return false;
            var effective = unit.Length == 0 ? (defaultUnit ?? "") : unit;
            dips = v / PerInch(effective) * 96.0;
            return true;
        }
    }
}
