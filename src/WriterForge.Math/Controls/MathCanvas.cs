using System.Windows;
using System.Windows.Media;
using WriterForge.Math.Model;
using WriterForge.Math.Rendering;

namespace WriterForge.Math.Controls
{
    /// <summary>
    /// FrameworkElement that measures and renders a <see cref="MathNode"/> tree.
    /// Hit-test override ensures the whole canvas receives pointer input —
    /// required for the inline editor's click-to-position caret.
    /// </summary>
    public class MathCanvas : FrameworkElement
    {
        public static readonly DependencyProperty RootProperty =
            DependencyProperty.Register(nameof(Root), typeof(MathNode), typeof(MathCanvas),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public MathNode? Root { get => (MathNode?)GetValue(RootProperty); set => SetValue(RootProperty, value); }

        public static readonly DependencyProperty FontFamilyProperty =
            DependencyProperty.Register(nameof(FontFamily), typeof(string), typeof(MathCanvas),
                new FrameworkPropertyMetadata("Cambria Math", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public string FontFamily { get => (string)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }

        public static readonly DependencyProperty FontSizeProperty =
            DependencyProperty.Register(nameof(FontSize), typeof(double), typeof(MathCanvas),
                new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }

        public static readonly DependencyProperty TintProperty =
            DependencyProperty.Register(nameof(Tint), typeof(Brush), typeof(MathCanvas),
                new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Tint { get => (Brush)GetValue(TintProperty); set => SetValue(TintProperty, value); }

        protected const double Pad = 4;
        protected const double TopPad = 12; // room for accents/scripts that reach above the box

        protected MathRenderContext Ctx() => new()
        {
            FontFamily = FontFamily,
            FontSize = FontSize,
            Ink = Tint,
            Dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip,
        };

        public MathCanvas()
        {
            // OnRender is not clipped to the element slot — stop bleed into neighbours
            ClipToBounds = true;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (Root is null) return new Size(Pad * 2, FontSize + TopPad + Pad);
            var s = Root.Measure(Ctx());
            return new Size(s.Width + Pad * 2, s.Height + TopPad + Pad);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (Root is null) return;
            Root.Render(dc, Ctx(), Pad, TopPad);
        }

        protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)
        {
            var p = hitTestParameters.HitPoint;
            return p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight
                ? new PointHitTestResult(this, p)
                : null;
        }
    }
}
