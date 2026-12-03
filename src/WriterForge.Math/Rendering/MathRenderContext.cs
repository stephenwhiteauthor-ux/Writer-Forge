using System.Windows;
using System.Windows.Media;

namespace WriterForge.Math.Rendering
{
    /// <summary>
    /// Rendering context passed down the layout tree. Carries font metrics and
    /// ink; script-level children receive a scaled copy via <see cref="Scripted"/>.
    /// </summary>
    public sealed class MathRenderContext
    {
        public string FontFamily { get; init; } = "Cambria Math";
        public double FontSize { get; init; } = 16;
        public Brush Ink { get; init; } = Brushes.Black;
        public double Dpi { get; init; } = 1.0;
        /// <summary>Size multiplier applied at each script nesting level.</summary>
        public double ScriptScale { get; init; } = 0.68;

        /// <summary>Context for script-sized content (superscripts etc.).</summary>
        public MathRenderContext Scripted() => new()
        {
            FontFamily = FontFamily,
            FontSize = FontSize * ScriptScale,
            Ink = Ink,
            Dpi = Dpi,
            ScriptScale = ScriptScale,
        };

        /// <summary>Context for a specific absolute font size (delimiter sizing).</summary>
        public MathRenderContext AtSize(double size) => new()
        {
            FontFamily = FontFamily, FontSize = size, Ink = Ink, Dpi = Dpi, ScriptScale = ScriptScale,
        };

        /// <summary>FormattedText for a run of math characters.</summary>
        public FormattedText Text(string s, Model.MathTextKind kind, double? size = null, Brush? brush = null)
        {
            var weight = kind == Model.MathTextKind.Bold ? FontWeights.Bold : FontWeights.Normal;
            var style = kind == Model.MathTextKind.Italic ? FontStyles.Italic : FontStyles.Normal;
            return new FormattedText(s, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily(FontFamily), style, weight, FontStretches.Normal),
                size ?? FontSize, brush ?? Ink, Dpi);
        }
    }
}
