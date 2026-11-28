using System.Globalization;
using System.Text;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Exports a code listing as a standalone SVG: monospace text lines on a
    /// themed background, with line-highlight rectangles and callout badges.
    /// </summary>
    internal static class CodeBlockSvg
    {
        private const double FontSize = 13;
        private const double LineHeight = 18;
        private const double Pad = 8;
        private const double CharW = FontSize * 0.6;

        public static string Export(CodeBlockControl code)
        {
            var lines = code.Text.Replace("\r\n", "\n").Split('\n');
            var maxLen = lines.Length == 0 ? 1 : lines.Max(l => l.Length);
            var w = Pad * 2 + Math.Max(80, maxLen * CharW + 40);
            var h = Pad * 2 + lines.Length * LineHeight + 6;
            var (bg, fg) = ThemeColors(code.Theme);

            var sb = new StringBuilder();
            sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{F(w)}\" height=\"{F(h)}\" viewBox=\"0 0 {F(w)} {F(h)}\">\n");
            sb.Append($"  <rect width=\"{F(w)}\" height=\"{F(h)}\" fill=\"{bg}\"/>\n");
            sb.Append($"  <rect x=\"0.5\" y=\"0.5\" width=\"{F(w - 1)}\" height=\"{F(h - 1)}\" fill=\"none\" stroke=\"#BBBBBB\" stroke-width=\"1\"/>\n");

            var hl = code.LineHighlights;
            var co = code.Callouts;
            for (var i = 0; i < lines.Length; i++)
            {
                var y = Pad + i * LineHeight;
                if (hl.TryGetValue(i, out var hk) && hk != 0)
                {
                    var c = hk switch
                    {
                        1 => "#FFFF99",
                        2 => "#99FF99",
                        _ => "#FF9999",
                    };
                    sb.Append($"  <rect x=\"{F(Pad)}\" y=\"{F(y)}\" width=\"{F(w - Pad * 2)}\" height=\"{F(LineHeight)}\" fill=\"{c}\" opacity=\"0.45\"/>\n");
                }
                var text = Escape(lines[i]);
                sb.Append($"  <text x=\"{F(Pad + 4)}\" y=\"{F(y + LineHeight - 5)}\" font-family=\"Consolas, monospace\" font-size=\"{F(FontSize)}\" fill=\"{fg}\">{text}</text>\n");
                if (co.TryGetValue(i, out var num))
                {
                    var bx = w - Pad - 8;
                    var by = y + LineHeight / 2;
                    sb.Append($"  <circle cx=\"{F(bx)}\" cy=\"{F(by)}\" r=\"7\" fill=\"#1A3C8F\"/>\n");
                    sb.Append($"  <text x=\"{F(bx)}\" y=\"{F(by + 3.5)}\" font-family=\"Segoe UI, sans-serif\" font-size=\"9\" fill=\"#FFFFFF\" text-anchor=\"middle\">{num}</text>\n");
                }
            }
            sb.Append("</svg>\n");
            return sb.ToString();
        }

        private static (string Bg, string Fg) ThemeColors(string theme) => theme switch
        {
            "dark" => ("#1E1E1E", "#D4D4D4"),
            "solarized" => ("#FDF6E3", "#657B83"),
            "editorial" => ("#FBF8F1", "#333333"),
            "grayscale" => ("#FFFFFF", "#111111"),
            _ => ("#FFFFFF", "#1A1A1A"),
        };

        private static string Escape(string s)
            => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        private static string F(double d)
            => d.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
