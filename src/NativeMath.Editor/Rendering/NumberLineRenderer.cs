using System.Windows;
using System.Windows.Media;
using NativeMath.Editor.Model;

namespace NativeMath.Editor.Rendering
{
    /// <summary>
    /// Draws a NumberLineAtom: axis with arrowheads or endpoint dots, ticks,
    /// marked points (filled/open circles + labels), and optional shading.
    /// </summary>
    internal static class NumberLineRenderer
    {
        /// <summary>Nice tick step: 1/2/5 × 10^k giving ≤ ~10 labeled ticks.</summary>
        private static double NiceStep(double range)
        {
            var raw = range / 8.0;
            var mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            var n = raw / mag;
            var step = n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10;
            return step * mag;
        }

        public static Size Measure(NumberLineAtom a, MathRenderer r)
        {
            var range = Math.Max(1e-9, a.Max - a.Min);
            var w = Math.Min(range * r.FontSize * 0.9, r.FontSize * 40) + r.FontSize * 4;
            var h = r.FontSize * 3.4;
            foreach (var m in a.Marks)
                if (m.Label.Length > 0)
                    w = Math.Max(w, r.Ft(m.Label, a, MathStyle.Script, r.FontSize * 0.6).Width + r.FontSize);
            return new Size(w + 8, h + 8);
        }

        public static void Draw(DrawingContext dc, NumberLineAtom a, Rect rect, MathRenderer r)
        {
            var size = Measure(a, r);
            var ink = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26));
            var pen = new Pen(ink, 1.1);
            var smallPen = new Pen(ink, 0.8);

            var x0 = rect.X + 6;
            var x1 = rect.X + size.Width - 6;
            var cy = rect.Y + size.Height * 0.42;
            var range = Math.Max(1e-9, a.Max - a.Min);
            double X(double v) => x0 + (v - a.Min) / range * (x1 - x0);

            // shading under the axis first
            if (a.HasShade)
            {
                var sx0 = X(Math.Max(a.ShadeLo, a.Min));
                var sx1 = X(Math.Min(a.ShadeHi, a.Max));
                dc.DrawLine(new Pen(ink, 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                    new Point(sx0, cy), new Point(sx1, cy));
                // endpoint hooks
                if (!a.ShadeLoClosed) dc.DrawEllipse(null, pen, new Point(sx0, cy), 3.4, 3.4);
                else dc.DrawEllipse(ink, pen, new Point(sx0, cy), 3.4, 3.4);
                if (!a.ShadeHiClosed) dc.DrawEllipse(null, pen, new Point(sx1, cy), 3.4, 3.4);
                else dc.DrawEllipse(ink, pen, new Point(sx1, cy), 3.4, 3.4);
            }

            // axis
            dc.DrawLine(pen, new Point(x0, cy), new Point(x1, cy));
            var isInt = a.EndpointStyle == "int";
            if (isInt)
            {
                dc.DrawEllipse(ink, pen, new Point(x0, cy), 3.6, 3.6);
                dc.DrawEllipse(ink, pen, new Point(x1, cy), 3.6, 3.6);
            }
            else
            {
                // arrowheads
                var ah = r.FontSize * 0.28;
                dc.DrawLine(pen, new Point(x1, cy), new Point(x1 - ah, cy - ah * 0.6));
                dc.DrawLine(pen, new Point(x1, cy), new Point(x1 - ah, cy + ah * 0.6));
                dc.DrawLine(pen, new Point(x0, cy), new Point(x0 + ah, cy - ah * 0.6));
                dc.DrawLine(pen, new Point(x0, cy), new Point(x0 + ah, cy + ah * 0.6));
            }

            // ticks
            var step = NiceStep(range);
            var first = Math.Ceiling(a.Min / step) * step;
            for (var v = first; v <= a.Max + 1e-9; v += step)
            {
                var x = X(v);
                var isIntTick = isInt ? Math.Abs(v - Math.Round(v)) < 1e-6 : true;
                var major = !isInt || isIntTick;
                var ty = cy + (major ? 6 : 3.5);
                dc.DrawLine(smallPen, new Point(x, cy - (major ? 6 : 3.5)), new Point(x, ty));
                if (major)
                {
                    var label = v == Math.Truncate(v) && Math.Abs(v) < 1e15
                        ? ((long)Math.Round(v)).ToString()
                        : v.ToString("0.##");
                    var ft = r.Ft(label, a, MathStyle.Script, r.FontSize * 0.6, ink);
                    dc.DrawText(ft, new Point(x - ft.Width / 2, ty + 1));
                }
            }

            // min/max labels under ends
            var fmin = r.Ft(a.Min.ToString("0.##"), a, MathStyle.Script, r.FontSize * 0.6, ink);
            dc.DrawText(fmin, new Point(x0 - fmin.Width / 2, cy + r.FontSize * 1.1));
            var fmax = r.Ft(a.Max.ToString("0.##"), a, MathStyle.Script, r.FontSize * 0.6, ink);
            dc.DrawText(fmax, new Point(x1 - fmax.Width / 2, cy + r.FontSize * 1.1));

            // marks
            foreach (var m in a.Marks)
            {
                var x = X(Math.Clamp(m.Value, a.Min, a.Max));
                dc.DrawLine(pen, new Point(x, cy - 9), new Point(x, cy + 9));
                if (m.Closed) dc.DrawEllipse(ink, pen, new Point(x, cy), 4, 4);
                else dc.DrawEllipse(null, pen, new Point(x, cy), 4, 4);
                if (m.Label.Length > 0)
                {
                    var ft = r.Ft(m.Label, a, MathStyle.Script, r.FontSize * 0.65, ink);
                    dc.DrawText(ft, new Point(x - ft.Width / 2, cy + r.FontSize * 1.35));
                }
            }
        }
    }
}
