using System.Windows;
using System.Windows.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Resolves paragraph margins/spacing across the three layers Word uses:
    /// direct formatting (local value) → paragraph style → built-in default.
    /// A NaN margin component means "auto" = inherit from the style.
    /// </summary>
    internal static class ParagraphMetrics
    {
        /// <summary>The Margin Thickness set by the paragraph's Style, if any.</summary>
        public static Thickness? StyleMargin(Paragraph p)
        {
            if (p.Style?.Setters is null) return null;
            foreach (SetterBase sb in p.Style.Setters)
                if (sb is Setter s && s.Property == Paragraph.MarginProperty
                    && s.Value is Thickness t)
                    return t;
            return null;
        }

        /// <summary>
        /// Fully-resolved margin: local value wins; NaN falls back to the style's
        /// margin component, then to the font-based auto spacing.
        /// </summary>
        public static Thickness EffectiveMargin(Paragraph p)
        {
            var m = p.Margin;
            var sm = StyleMargin(p);
            var auto = p.FontSize * (p.FontFamily?.LineSpacing ?? 1.2);
            return new Thickness(
                Pick(m.Left, sm?.Left, 0),
                Pick(m.Top, sm?.Top, auto),
                Pick(m.Right, sm?.Right, 0),
                Pick(m.Bottom, sm?.Bottom, auto));
        }

        /// <summary>Space before for pagination: local → style → 0 (no font fallback).</summary>
        public static double SpacingBefore(Paragraph p) =>
            !double.IsNaN(p.Margin.Top) ? p.Margin.Top : Valid(StyleMargin(p)?.Top) ?? 0;

        /// <summary>Space after for pagination: local → style → 0.</summary>
        public static double SpacingAfter(Paragraph p) =>
            !double.IsNaN(p.Margin.Bottom) ? p.Margin.Bottom : Valid(StyleMargin(p)?.Bottom) ?? 0;

        private static double? Valid(double? v) =>
            v is { } x && !double.IsNaN(x) ? x : null;

        private static double Pick(double local, double? style, double fallback) =>
            !double.IsNaN(local) ? local : Valid(style) ?? fallback;
    }
}
