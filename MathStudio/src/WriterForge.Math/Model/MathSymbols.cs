using System.Windows;
using System.Windows.Media;
using WFMath.Rendering;

namespace WFMath.Model
{
    public enum LogicGateKind { And, Or, Xor, Nand, Nor, Xnor, Not, Buffer }

    /// <summary>
    /// A logic gate drawn as vector geometry — ANSI/IEC shapes: AND is a
    /// D-shape, OR a curved back with pointed output, XOR adds the second
    /// input curve, NOT/Buffer are triangles, and the N-variants add the
    /// inversion bubble. Atomic node: no editable children.
    /// </summary>
    public class MathLogicGate : MathNode
    {
        public LogicGateKind Kind { get; set; } = LogicGateKind.And;

        public override IEnumerable<MathNode> Children() => Enumerable.Empty<MathNode>();

        private bool HasBubble => Kind is LogicGateKind.Nand or LogicGateKind.Nor
            or LogicGateKind.Xnor or LogicGateKind.Not;
        private bool IsOrFamily => Kind is LogicGateKind.Or or LogicGateKind.Xor
            or LogicGateKind.Nor or LogicGateKind.Xnor;
        private bool IsTriangle => Kind is LogicGateKind.Not or LogicGateKind.Buffer;

        public override Size Measure(MathRenderContext ctx)
        {
            var u = ctx.FontSize;
            Baseline = u * 0.55;
            return new Size(u * 1.45, u * 0.98);
        }

        public override void Render(DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            var u = ctx.FontSize;
            var yc = y + Baseline;
            var yt = yc - u * 0.36;
            var yb = yc + u * 0.36;
            var lead = u * 0.22;
            var bw = IsTriangle ? u * 0.58 : u * 0.85;
            var bx = x + lead;
            var tipX = bx + bw;
            var rb = u * 0.075;                       // inversion bubble radius
            var outEnd = HasBubble ? tipX + rb * 2 + u * 0.03 : tipX;

            var pen = new Pen(ctx.Ink, System.Math.Max(0.9, u * 0.05))
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round,
            };
            pen.Freeze();

            // input leads — two for gate bodies, one for the triangle
            var inputs = IsTriangle ? 1 : 2;
            for (var i = 0; i < inputs; i++)
            {
                var iy = yc + (inputs == 2 ? (i == 0 ? -u * 0.15 : u * 0.15) : 0);
                dc.DrawLine(pen, new Point(x, iy), new Point(bx - u * 0.02, iy));
            }

            Geometry body;
            if (IsTriangle)
            {
                var g = new StreamGeometry();
                using (var gc = g.Open())
                {
                    gc.BeginFigure(new Point(bx, yt), true, true);
                    gc.LineTo(new Point(tipX, yc), true, false);
                    gc.LineTo(new Point(bx, yb), true, false);
                }
                body = g;
            }
            else if (Kind == LogicGateKind.And || Kind == LogicGateKind.Nand)
            {
                // D-shape: flat left, semicircular right (arc bulging right)
                var g = new PathGeometry();
                var fig = new PathFigure { StartPoint = new Point(bx, yt), IsClosed = true, IsFilled = false };
                fig.Segments.Add(new LineSegment(new Point(bx + bw * 0.55, yt), true));
                fig.Segments.Add(new ArcSegment(
                    new Point(bx + bw * 0.55, yb),
                    new Size(u * 0.36, u * 0.36), 0, false, SweepDirection.Clockwise, true));
                fig.Segments.Add(new LineSegment(new Point(bx, yb), true));
                g.Figures.Add(fig);
                body = g;
            }
            else
            {
                // OR family: curved top/bottom meeting at the tip, curved back
                var g = new StreamGeometry();
                using (var gc = g.Open())
                {
                    gc.BeginFigure(new Point(bx, yt + u * 0.10), true, true);
                    gc.BezierTo(new Point(bx + bw * 0.48, yt + u * 0.03),
                        new Point(tipX - u * 0.16, yc - u * 0.29), new Point(tipX, yc), true, true);
                    gc.BezierTo(new Point(tipX - u * 0.16, yc + u * 0.29),
                        new Point(bx + bw * 0.48, yb - u * 0.03), new Point(bx, yb - u * 0.10),
                        true, true);
                    gc.BezierTo(new Point(bx - u * 0.10, yb - u * 0.26),
                        new Point(bx - u * 0.10, yt + u * 0.26), new Point(bx, yt + u * 0.10),
                        true, true);
                }
                body = g;
            }
            body.Freeze();
            dc.DrawGeometry(null, pen, body);

            // XOR's extra input curve
            if (Kind == LogicGateKind.Xor || Kind == LogicGateKind.Xnor)
            {
                var g = new StreamGeometry();
                using (var gc = g.Open())
                {
                    gc.BeginFigure(new Point(bx - u * 0.09, yt + u * 0.13), false, false);
                    gc.BezierTo(new Point(bx - u * 0.20, yc - u * 0.30),
                        new Point(bx - u * 0.20, yc + u * 0.30),
                        new Point(bx - u * 0.09, yb - u * 0.13), true, true);
                }
                g.Freeze();
                dc.DrawGeometry(null, pen, g);
            }

            // inversion bubble + output lead
            var outStart = tipX;
            if (HasBubble)
            {
                var bubble = new EllipseGeometry(new Point(tipX + rb + u * 0.02, yc), rb, rb);
                bubble.Freeze();
                dc.DrawGeometry(null, pen, bubble);
                outStart = tipX + rb * 2 + u * 0.05;
            }
            dc.DrawLine(pen, new Point(outStart, yc), new Point(x + u * 1.45 - u * 0.02, yc));
        }
    }
}
