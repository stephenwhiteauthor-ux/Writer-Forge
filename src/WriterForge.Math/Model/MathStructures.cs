using System.Windows;
using System.Windows.Media;
using WFMath.Rendering;

namespace WFMath.Model
{
    public enum FractionStyle { Stacked, Skewed, Linear }
    public enum ScriptLayout { Super, Sub, SuperSub }

    /// <summary>num/den — stacked (default), skewed (⁄), or linear (a/b).</summary>
    public class MathFraction : MathNode
    {
        public MathNode Num { get; set; } = new MathRow();
        public MathNode Den { get; set; } = new MathRow();
        public FractionStyle Style { get; set; } = FractionStyle.Stacked;

        public override IEnumerable<MathNode> Children() { yield return Num; yield return Den; }

        public override Size Measure(MathRenderContext ctx)
        {
            if (Style == FractionStyle.Linear)
            {
                var ns = Num.Measure(ctx);
                var ds = Den.Measure(ctx);
                var slash = ctx.Text("/", MathTextKind.Upright);
                Baseline = System.Math.Max(Num.Baseline, Den.Baseline);
                return new Size(ns.Width + slash.Width + ds.Width + ctx.FontSize * 0.15,
                    System.Math.Max(ns.Height, ds.Height));
            }
            if (Style == FractionStyle.Skewed)
            {
                var sctx = ctx.Scripted();
                var ns = Num.Measure(sctx);
                var ds = Den.Measure(sctx);
                var slash = ctx.Text("⁄", MathTextKind.Upright, ctx.FontSize * 0.9);
                Baseline = System.Math.Max(Num.Baseline, Den.Baseline);
                return new Size(ns.Width + slash.Width * 0.7 + ds.Width,
                    System.Math.Max(ns.Height, ds.Height));
            }
            var n = Num.Measure(ctx);
            var d = Den.Measure(ctx);
            var gap = ctx.FontSize * 0.14;
            var barH = System.Math.Max(0.9, ctx.FontSize * 0.055);
            var pad = ctx.FontSize * 0.18;
            Baseline = n.Height + gap + barH / 2;
            return new Size(System.Math.Max(n.Width, d.Width) + pad * 2, n.Height + d.Height + gap * 2 + barH);
        }

        public override void Render(DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            if (Style == FractionStyle.Linear)
            {
                var ns = Num.Measure(ctx); var ds = Den.Measure(ctx);
                var slash = ctx.Text("/", MathTextKind.Upright);
                var h = System.Math.Max(ns.Height, ds.Height);
                var ny = y + (h - ns.Height) / 2;
                var dy = y + (h - ds.Height) / 2;
                Num.Render(dc, ctx, x, ny);
                dc.DrawText(slash, new Point(x + ns.Width + ctx.FontSize * 0.02, y + Baseline - slash.Baseline));
                Den.Render(dc, ctx, x + ns.Width + slash.Width + ctx.FontSize * 0.075, dy);
                return;
            }
            if (Style == FractionStyle.Skewed)
            {
                var sctx = ctx.Scripted();
                var ns = Num.Measure(sctx); var ds = Den.Measure(sctx);
                var slash = ctx.Text("⁄", MathTextKind.Upright, ctx.FontSize * 0.9);
                var h = System.Math.Max(ns.Height, ds.Height);
                Num.Render(dc, sctx, x, y + (h - ns.Height) / 2);
                dc.DrawText(slash, new Point(x + ns.Width + slash.Width * 0.1, y + Baseline - slash.Baseline));
                Den.Render(dc, sctx, x + ns.Width + slash.Width * 0.7, y + (h - ds.Height) / 2);
                return;
            }
            var nsz = Num.Measure(ctx); var dsz = Den.Measure(ctx);
            var gap = ctx.FontSize * 0.14;
            var barH = System.Math.Max(0.9, ctx.FontSize * 0.055);
            var pad = ctx.FontSize * 0.18;
            var w = System.Math.Max(nsz.Width, dsz.Width) + pad * 2;
            Num.Render(dc, ctx, x + (w - nsz.Width) / 2, y);
            var barY = y + nsz.Height + gap;
            dc.DrawRectangle(ctx.Ink, null, new Rect(x + pad * 0.4, barY, w - pad * 0.8, barH));
            Den.Render(dc, ctx, x + (w - dsz.Width) / 2, barY + barH + gap);
        }
    }

    /// <summary>Base with superscript and/or subscript.</summary>
    public class MathScript : MathNode
    {
        public MathNode Base { get; set; } = new MathRow();
        public MathNode? Sup { get; set; }
        public MathNode? Sub { get; set; }
        public ScriptLayout Layout { get; set; } = ScriptLayout.SuperSub;

        public override IEnumerable<MathNode> Children()
        {
            yield return Base;
            if (Sup is not null) yield return Sup;
            if (Sub is not null) yield return Sub;
        }

        public override Size Measure(MathRenderContext ctx)
        {
            var sctx = ctx.Scripted();
            var bs = Base.Measure(ctx);
            var ss = Sup?.Measure(sctx);
            var sb = Sub?.Measure(sctx);

            var baseBaseline = Base.Baseline;
            var supBaseY = baseBaseline - ctx.FontSize * 0.34;
            var subBaseY = baseBaseline + ctx.FontSize * 0.16;

            var nodeTop = 0.0;
            var nodeBottom = bs.Height;
            var right = bs.Width;
            if (Sup is { } s && ss is { } ssz)
            {
                nodeTop = System.Math.Min(nodeTop, supBaseY - s.Baseline);
                nodeBottom = System.Math.Max(nodeBottom, supBaseY - s.Baseline + ssz.Height);
                right = System.Math.Max(right, bs.Width - ctx.FontSize * 0.08 + ssz.Width);
            }
            if (Sub is { } d && sb is { } sbs)
            {
                nodeBottom = System.Math.Max(nodeBottom, subBaseY - d.Baseline + sbs.Height);
                right = System.Math.Max(right, bs.Width - ctx.FontSize * 0.08 + sbs.Width);
            }
            Baseline = baseBaseline - nodeTop;
            return new Size(right, nodeBottom - nodeTop);
        }

        public override void Render(DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            var sctx = ctx.Scripted();
            var bs = Base.Measure(ctx);
            var baseBaseline = Base.Baseline;
            var baseTop = y + Baseline - baseBaseline;
            Base.Render(dc, ctx, x, baseTop);
            var sx = x + bs.Width - ctx.FontSize * 0.08;
            if (Sup is { } s)
            {
                var supBaseY = baseTop + baseBaseline - ctx.FontSize * 0.34;
                s.Render(dc, sctx, sx, supBaseY - s.Baseline);
            }
            if (Sub is { } d)
            {
                var subBaseY = baseTop + baseBaseline + ctx.FontSize * 0.16;
                d.Render(dc, sctx, sx, subBaseY - d.Baseline);
            }
        }
    }

    /// <summary>√radicand with optional degree index.</summary>
    public class MathRadical : MathNode
    {
        public MathNode Radicand { get; set; } = new MathRow();
        public MathNode? Degree { get; set; }

        public override IEnumerable<MathNode> Children()
        {
            yield return Radicand;
            if (Degree is not null) yield return Degree;
        }

        /// <summary>X offset of the radicand — the radical sign is drawn
        /// geometrically (check + upstroke meeting the vinculum), not as a
        /// font glyph. A degree index (∛) needs extra room on the left.</summary>
        internal static double RadicandOffset(MathRenderContext ctx, bool hasDegree) =>
            ctx.FontSize * (hasDegree ? 0.60 : 0.44);

        /// <summary>X origin of the radical stroke within the node.</summary>
        private static double SignOrigin(MathRenderContext ctx, bool hasDegree) =>
            ctx.FontSize * (hasDegree ? 0.28 : 0.02);

        public override Size Measure(MathRenderContext ctx)
        {
            var rs = Radicand.Measure(ctx);
            var u = ctx.FontSize;
            // room above the vinculum only when a degree index is present
            var top = u * (Degree is not null ? 0.75 : 0.08);
            var vincGap = u * 0.04;
            Baseline = top + vincGap + Radicand.Baseline;
            return new Size(RadicandOffset(ctx, Degree is not null) + rs.Width + u * 0.14,
                Baseline + (rs.Height - Radicand.Baseline) + u * 0.14);
        }

        public override void Render(DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            var u = ctx.FontSize;
            var hasDeg = Degree is not null;
            var sx = x + SignOrigin(ctx, hasDeg);
            var rs = Radicand.Measure(ctx);
            var rx = x + RadicandOffset(ctx, hasDeg);
            var radTop = y + Baseline - Radicand.Baseline;
            var vincY = radTop - u * 0.04;

            // radical sign: short down-stroke to a low point, then an up-stroke
            // that rises to meet the LEFT END of the vinculum — no peak above it
            var penW = System.Math.Max(0.9, u * 0.05);
            var pen = new Pen(ctx.Ink, penW)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round,
            };
            pen.Freeze();
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                gc.BeginFigure(new Point(sx + u * 0.02, vincY + u * 0.24), false, false);
                gc.LineTo(new Point(sx + u * 0.10, vincY + u * 0.38), true, true);
                gc.LineTo(new Point(sx + u * 0.24, vincY - u * 0.01), true, true);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);

            // vinculum over the radicand, starting at the top of the up-stroke
            var barPen = new Pen(ctx.Ink, penW * 1.15) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
            barPen.Freeze();
            dc.DrawLine(barPen,
                new Point(sx + u * 0.20, vincY),
                new Point(rx + rs.Width + u * 0.06, vincY));

            Radicand.Render(dc, ctx, rx, radTop);

            // degree index (∛) — small, top-left of the sign
            if (Degree is { } deg)
            {
                var dctx = ctx.Scripted();
                deg.Render(dc, dctx, x + u * 0.02, y + u * 0.02);
            }
        }
    }

    /// <summary>(body) [body] {body} |body| with optional left/right glyphs.</summary>
    public class MathDelimiter : MathNode
    {
        public string Left { get; set; } = "(";
        public string Right { get; set; } = ")";
        public bool LeftVisible { get; set; } = true;
        public bool RightVisible { get; set; } = true;
        public MathNode Body { get; set; } = new MathRow();

        public override IEnumerable<MathNode> Children() { yield return Body; }

        public override Size Measure(MathRenderContext ctx)
        {
            var bs = Body.Measure(ctx);
            var glyphSize = System.Math.Max(ctx.FontSize, bs.Height * 0.95);
            var gctx = ctx.AtSize(glyphSize);
            var lw = LeftVisible ? gctx.Text(Left, MathTextKind.Upright).Width : 0;
            var rw = RightVisible ? gctx.Text(Right, MathTextKind.Upright).Width : 0;
            var pad = ctx.FontSize * 0.06;
            Baseline = Body.Baseline;
            return new Size(lw + rw + bs.Width + pad * 2, bs.Height);
        }

        public override void Render(DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            var bs = Body.Measure(ctx);
            var glyphSize = System.Math.Max(ctx.FontSize, bs.Height * 0.95);
            var gctx = ctx.AtSize(glyphSize);
            var pad = ctx.FontSize * 0.06;
            var lw = LeftVisible ? gctx.Text(Left, MathTextKind.Upright).Width : 0;
            var bodyX = x + pad + lw;
            var bodyTop = y + Baseline - Body.Baseline;
            Body.Render(dc, ctx, bodyX, bodyTop);
            var mid = bodyTop + bs.Height / 2;
            if (LeftVisible)
            {
                var ft = gctx.Text(Left, MathTextKind.Upright);
                dc.DrawText(ft, new Point(x + pad, mid - ft.Height / 2 + ft.Baseline * 0.5));
            }
            if (RightVisible)
            {
                var ft = gctx.Text(Right, MathTextKind.Upright);
                dc.DrawText(ft, new Point(bodyX + bs.Width, mid - ft.Height / 2 + ft.Baseline * 0.5));
            }
        }
    }

    /// <summary>Accent over a base: hat ^, arrow →, tilde ~, bar ¯, dot ˙.</summary>
    public class MathAccent : MathNode
    {
        public string Accent { get; set; } = "^";
        public MathNode Base { get; set; } = new MathRow();

        public override IEnumerable<MathNode> Children() { yield return Base; }

        public override Size Measure(MathRenderContext ctx)
        {
            var bs = Base.Measure(ctx);
            var gap = ctx.FontSize * 0.04;
            var acc = ctx.Text(Accent, MathTextKind.Upright, ctx.FontSize * 0.95);
            var accH = acc.Height + ctx.FontSize * 0.1;
            var w = System.Math.Max(bs.Width, acc.Width);
            Baseline = Base.Baseline + gap + accH + ctx.FontSize * 0.04;
            return new Size(w, Baseline + (bs.Height - Base.Baseline));
        }

        public override void Render(DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            var bs = Base.Measure(ctx);
            var w = System.Math.Max(bs.Width, ctx.FontSize * 0.9);
            Base.Render(dc, ctx, x + (w - bs.Width) / 2, y + Baseline - Base.Baseline);
            var acc = ctx.Text(Accent, MathTextKind.Upright, ctx.FontSize * 0.95);
            var ax = x + (w - acc.Width) / 2;
            var ay = y + Base.Baseline - acc.Height - ctx.FontSize * 0.1;
            dc.DrawText(acc, new Point(ax, ay));
        }
    }

    /// <summary>Base with limits above and/or below (∑, ∫).</summary>
    public class MathUnderOver : MathNode
    {
        public MathNode Base { get; set; } = new MathRow();
        public MathNode? Over { get; set; }
        public MathNode? Under { get; set; }

        public override IEnumerable<MathNode> Children()
        {
            yield return Base;
            if (Over is not null) yield return Over;
            if (Under is not null) yield return Under;
        }

        public override Size Measure(MathRenderContext ctx)
        {
            var sctx = ctx.Scripted();
            var bs = Base.Measure(ctx);
            var os = Over?.Measure(sctx);
            var us = Under?.Measure(sctx);
            var gap = ctx.FontSize * 0.08;
            var overH = os?.Height ?? 0;
            var underH = us?.Height ?? 0;
            var w = System.Math.Max(bs.Width, System.Math.Max(os?.Width ?? 0, us?.Width ?? 0));
            Baseline = overH + gap + Base.Baseline;
            return new Size(w, overH + gap + bs.Height + gap + underH);
        }

        public override void Render(DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            var sctx = ctx.Scripted();
            var bs = Base.Measure(ctx);
            var os = Over?.Measure(sctx);
            var us = Under?.Measure(sctx);
            var w = System.Math.Max(bs.Width, System.Math.Max(os?.Width ?? 0, us?.Width ?? 0));
            var gap = ctx.FontSize * 0.08;
            var bx = x + (w - bs.Width) / 2;
            var by = y + (os?.Height ?? 0) + gap;
            Base.Render(dc, ctx, bx, by);
            if (Over is { } o && os is { } osz)
                o.Render(dc, sctx, x + (w - osz.Width) / 2, y);
            if (Under is { } u && us is { } usz)
                u.Render(dc, sctx, x + (w - usz.Width) / 2, by + bs.Height + gap);
        }
    }

    /// <summary>Rectangle around content: single, double, rounded, or shaded.</summary>
    public class MathBoxed : MathNode
    {
        public enum BoxKind { Single, Double, Rounded, Shaded }
        public BoxKind Kind { get; set; } = BoxKind.Single;
        public MathNode Body { get; set; } = new MathRow();

        public override IEnumerable<MathNode> Children() { yield return Body; }

        public override Size Measure(MathRenderContext ctx)
        {
            var bs = Body.Measure(ctx);
            var pad = ctx.FontSize * 0.12;
            var t = System.Math.Max(0.9, ctx.FontSize * 0.05);
            var extra = Kind == BoxKind.Double ? t * 2.2 : t;
            Baseline = Body.Baseline + pad + t;
            return new Size(bs.Width + pad * 2 + extra, bs.Height + pad * 2 + extra * 2);
        }

        public override void Render(DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            var bs = Body.Measure(ctx);
            var pad = ctx.FontSize * 0.12;
            var t = System.Math.Max(0.9, ctx.FontSize * 0.05);
            Body.Render(dc, ctx, x + pad + t, y + Baseline - Body.Baseline);
            var rect = new Rect(x + t / 2, y + t / 2, bs.Width + pad * 2 + t, bs.Height + pad * 2 + t);
            var ink = ctx.Ink;
            switch (Kind)
            {
                case BoxKind.Double:
                    dc.DrawRectangle(null, new Pen(ink, t), rect);
                    dc.DrawRectangle(null, new Pen(ink, t), rect);
                    break;
                case BoxKind.Rounded:
                    dc.DrawRoundedRectangle(null, new Pen(ink, t), rect, ctx.FontSize * 0.2, ctx.FontSize * 0.2);
                    break;
                case BoxKind.Shaded:
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x30, 255, 225, 0)), new Pen(ink, t), rect);
                    break;
                default:
                    dc.DrawRectangle(null, new Pen(ink, t), rect);
                    break;
            }
        }
    }
}
