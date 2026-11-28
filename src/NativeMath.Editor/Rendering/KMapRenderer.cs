using System.Windows;
using System.Windows.Media;
using NativeMath.Editor.Model;

namespace NativeMath.Editor.Rendering
{
    /// <summary>
    /// Draws a KMapAtom: grid with Gray-code axis headers, variable names in
    /// the corner, 0/1/– cells, and an optional output label.
    /// </summary>
    internal static class KMapRenderer
    {
        private static int Log2(int n) { var k = 0; while ((1 << k) < n) k++; return k; }
        private static int Gray(int i) => i ^ (i >> 1);

        /// <summary>Variable names for row vars then col vars: A,B,C,D…</summary>
        private static (string RowVars, string ColVars) VarNames(KMapAtom a)
        {
            var rv = Log2(a.Rows); var cv = Log2(a.Cols);
            string Names(int start, int count)
            {
                var s = "";
                for (var i = 0; i < count; i++) s += (char)('A' + start + i);
                return s;
            }
            return (Names(0, rv), Names(rv, cv));
        }

        /// <summary>Gray-code label for axis index i with k variables.</summary>
        private static string AxisLabel(int i, int k)
        {
            var g = Gray(i);
            var s = "";
            for (var b = k - 1; b >= 0; b--) s += ((g >> b) & 1) == 1 ? '1' : '0';
            return s;
        }

        public static Size Measure(KMapAtom a, MathRenderer r)
        {
            var cell = r.FontSize * 1.15;
            var (rv, cv) = VarNames(a);
            var hdr = Math.Max(r.Ft(rv, a, MathStyle.Script, r.FontSize * 0.55).Width,
                              r.Ft(cv, a, MathStyle.Script, r.FontSize * 0.55).Width);
            var corner = Math.Max(hdr + 6, cell * 0.8);
            var w = corner + a.Cols * cell;
            var h = cell * 0.9 + a.Rows * cell;
            if (!string.IsNullOrWhiteSpace(a.Label))
            {
                w += r.Ft(a.Label, a, MathStyle.Text, r.FontSize * 0.9).Width + 14;
                h = Math.Max(h, cell * 0.9 + a.Rows * cell);
            }
            return new Size(w + 8, h + 8);
        }

        public static void Draw(DrawingContext dc, KMapAtom a, Rect rect, MathRenderer r)
        {
            var (rv, cv) = VarNames(a);
            var cell = r.FontSize * 1.15;
            var ox = rect.X + 4;
            var oy = rect.Y + 4;
            var cornerW = Math.Max(cell * 0.8,
                Math.Max(r.Ft(rv, a, MathStyle.Script, r.FontSize * 0.55).Width,
                         r.Ft(cv, a, MathStyle.Script, r.FontSize * 0.55).Width) + 6);
            var cornerH = cell * 0.9;
            var ink = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26));
            var pen = new Pen(ink, 0.9);
            var small = r.FontSize * 0.55;

            // corner box: row vars on top, col vars below
            dc.DrawRectangle(Brushes.White, pen, new Rect(ox, oy, cornerW, cornerH));
            if (rv.Length > 0)
            {
                var ft = r.Ft(rv, a, MathStyle.Script, small, ink);
                dc.DrawText(ft, new Point(ox + cornerW / 2 - ft.Width / 2, oy + 2));
            }
            if (cv.Length > 0)
            {
                var ft = r.Ft(cv, a, MathStyle.Script, small, ink);
                dc.DrawText(ft, new Point(ox + cornerW / 2 - ft.Width / 2, oy + cornerH / 2));
            }

            var gridX = ox + cornerW;
            var gridY = oy + cornerH;

            // column headers (gray codes)
            for (var c = 0; c < a.Cols; c++)
            {
                var label = AxisLabel(c, Log2(a.Cols));
                var ft = r.Ft(label, a, MathStyle.Script, small, ink);
                dc.DrawText(ft, new Point(gridX + c * cell + cell / 2 - ft.Width / 2, gridY - ft.Height - 1));
            }
            // row headers
            for (var rr = 0; rr < a.Rows; rr++)
            {
                var label = AxisLabel(rr, Log2(a.Rows));
                var ft = r.Ft(label, a, MathStyle.Script, small, ink);
                dc.DrawText(ft, new Point(gridX - ft.Width - 4, gridY + rr * cell + cell / 2 - ft.Height / 2));
            }

            // cells
            for (var rr = 0; rr < a.Rows; rr++)
                for (var c = 0; c < a.Cols; c++)
                {
                    var x = gridX + c * cell;
                    var y = gridY + rr * cell;
                    dc.DrawRectangle(Brushes.White, pen, new Rect(x, y, cell, cell));
                    var v = a.GetCell(rr, c);
                    var txt = v switch { 1 => "1", 0 => "0", _ => "–" };
                    var ft = r.Ft(txt, a, MathStyle.Text, r.FontSize * 0.85, ink);
                    dc.DrawText(ft, new Point(x + cell / 2 - ft.Width / 2, y + cell / 2 - ft.Height / 2));
                }

            // output label to the right
            if (!string.IsNullOrWhiteSpace(a.Label))
            {
                var eq = r.Ft("=", a, MathStyle.Text, r.FontSize * 0.85, ink);
                var lx = gridX + a.Cols * cell + 8;
                dc.DrawText(eq, new Point(lx, gridY + a.Rows * cell / 2 - eq.Height / 2));
                var lf = r.Ft(a.Label, a, MathStyle.Text, r.FontSize, ink);
                dc.DrawText(lf, new Point(lx + eq.Width + 4, gridY + a.Rows * cell / 2 - lf.Height / 2));
            }
        }
    }
}
