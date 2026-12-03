using System.Windows;
using System.Windows.Media;
using WriterForge.Math.Rendering;

namespace WriterForge.Math.Model
{
    public enum MathTextKind { Italic, Upright, Bold }

    /// <summary>
    /// Base of the math layout tree. Every node knows how to measure itself
    /// (in DIPs) and render into a DrawingContext. <see cref="Baseline"/> is the
    /// distance from the node's top edge down to its math baseline — parents
    /// use it to align children on a common baseline.
    /// </summary>
    public abstract class MathNode
    {
        public MathNode? Parent { get; internal set; }
        /// <summary>Top-edge → baseline distance, valid after <see cref="Measure"/>.</summary>
        public double Baseline { get; protected set; }

        public abstract Size Measure(MathRenderContext ctx);
        /// <summary>Draw this node with (x, y) = top-left corner of its measured box.</summary>
        public abstract void Render(System.Windows.Media.DrawingContext dc, MathRenderContext ctx, double x, double y);

        /// <summary>All descendant nodes (self excluded) in layout order.</summary>
        public IEnumerable<MathNode> Descendants()
        {
            foreach (var c in Children())
            {
                yield return c;
                foreach (var d in c.Descendants()) yield return d;
            }
        }

        /// <summary>Drop cached layout so the next Measure/Render recomputes.
        /// Containers that cache child placements must override.</summary>
        public virtual void InvalidateLayout()
        {
            foreach (var c in Children()) c.InvalidateLayout();
        }

        /// <summary>Direct child nodes — overridden by containers.</summary>
        public virtual IEnumerable<MathNode> Children() => Enumerable.Empty<MathNode>();
    }

    /// <summary>Horizontal sequence of nodes aligned on a shared baseline.</summary>
    public class MathRow : MathNode
    {
        public List<MathNode> Items { get; } = new();

        public void Add(MathNode n) { n.Parent = this; Items.Add(n); }
        public void AddRange(IEnumerable<MathNode> ns) { foreach (var n in ns) Add(n); }
        public override IEnumerable<MathNode> Children() => Items;

        /// <summary>One item's placed geometry after <see cref="Measure"/> (row-local coords).</summary>
        public readonly record struct ItemSlot(MathNode Node, double X, double Top, double Width, double Height);

        private List<ItemSlot>? _layout;
        /// <summary>Item placements from the last <see cref="Measure"/> — used by hit-testing.</summary>
        public IReadOnlyList<ItemSlot>? LastLayout => _layout;

        public override void InvalidateLayout()
        {
            _layout = null;
            base.InvalidateLayout();
        }

        public override Size Measure(MathRenderContext ctx)
        {
            var m = Items.Select(i => (Node: i, Size: i.Measure(ctx))).ToList();
            var baseline = m.Count == 0 ? ctx.FontSize * 0.8 : m.Max(i => i.Node.Baseline);
            var depth = m.Count == 0 ? ctx.FontSize * 0.2 : m.Max(i => i.Size.Height - i.Node.Baseline);
            Baseline = baseline;
            double x = 0;
            _layout = m.Select(i =>
            {
                var t = new ItemSlot(i.Node, x, baseline - i.Node.Baseline, i.Size.Width, i.Size.Height);
                x += i.Size.Width;
                return t;
            }).ToList();
            return new Size(x, baseline + depth);
        }

        public override void Render(System.Windows.Media.DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            if (_layout is null) Measure(ctx);
            foreach (var slot in _layout!)
                slot.Node.Render(dc, ctx, x + slot.X, y + slot.Top);
        }
    }

    /// <summary>A run of characters rendered in italic/upright/bold.</summary>
    public sealed class MathText : MathNode
    {
        public string Text { get; set; }
        public MathTextKind Kind { get; set; } = MathTextKind.Italic;

        public MathText(string text, MathTextKind kind = MathTextKind.Italic) { Text = text; Kind = kind; }

        private FormattedText Ft(MathRenderContext ctx) => ctx.Text(Text, Kind);

        public override Size Measure(MathRenderContext ctx)
        {
            var ft = Ft(ctx);
            // include side bearings so scripts don't collide with neighbours
            Baseline = ft.Baseline;
            return new Size(ft.Width + ctx.FontSize * 0.04, ft.Height);
        }

        public override void Render(System.Windows.Media.DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            var ft = Ft(ctx);
            dc.DrawText(ft, new System.Windows.Point(x, y + Baseline - ft.Baseline));
        }
    }

    /// <summary>An empty editable slot — renders as a dashed box.</summary>
    public class MathPlaceholder : MathNode
    {
        public string? Hint { get; set; }

        public override Size Measure(MathRenderContext ctx)
        {
            var w = ctx.FontSize * 1.1;
            Baseline = ctx.FontSize * 0.8;
            return new Size(w, ctx.FontSize * 1.05);
        }

        private static readonly Brush SlotPen = new SolidColorBrush(Color.FromArgb(0x99, 0x88, 0x88, 0x88));
        private static readonly Brush SlotHint = new SolidColorBrush(Color.FromArgb(0xBB, 0x88, 0x88, 0x88));

        public override void Render(System.Windows.Media.DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            var pen = new Pen(SlotPen, 0.7) { DashStyle = System.Windows.Media.DashStyles.Dash };
            pen.Freeze();
            var h = ctx.FontSize * 0.72;
            dc.DrawRectangle(null, pen, new Rect(x, y + Baseline - h * 0.85, ctx.FontSize * 1.05, h));
            if (Hint is { Length: > 0 } hint)
            {
                var ft = ctx.Text(hint, Model.MathTextKind.Upright, ctx.FontSize * 0.72, SlotHint);
                var gy = y + Baseline - ft.Height * 0.55;
                dc.DrawText(ft, new System.Windows.Point(x + ctx.FontSize * 0.08, gy));
            }
        }
    }
}
