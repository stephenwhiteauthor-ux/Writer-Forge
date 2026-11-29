using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Controls
{
    /// <summary>
    /// Word-style preview pane for the Paragraph dialog: three sample
    /// paragraphs (previous/current/following) that mirror the selected
    /// paragraph's effective formatting. Simplified renderer — it reuses the
    /// real paragraph's resolved properties rather than the document engine.
    /// </summary>
    public partial class ParagraphPreviewControl : UserControl
    {
        private static readonly Brush SampleBrush = new SolidColorBrush(Color.FromRgb(0x59, 0x59, 0x59));
        private static readonly Brush CurrentBrush = Brushes.Black;

        public ParagraphPreviewControl()
        {
            InitializeComponent();
        }

        /// <summary>Mirror <paramref name="source"/>'s effective formatting onto the sample text.</summary>
        public void UpdateFrom(Paragraph? source)
        {
            if (source is null) return;

            var margin = ParagraphMetrics.EffectiveMargin(source);
            var family = source.FontFamily ?? new FontFamily("Segoe UI");
            var size = source.FontSize > 0 ? source.FontSize : 12.0;
            var lineHeight = source.LineHeight;
            if (double.IsNaN(lineHeight) || lineHeight <= 0)
                lineHeight = size * (family.LineSpacing > 0 ? family.LineSpacing : 1.2);
            var indent = source.TextIndent;
            if (double.IsNaN(indent)) indent = 0;
            var rule = EditorTags.GetLineHeightRule(source);

            Apply(PrevPara, margin, family, size, lineHeight, rule, indent, source.TextAlignment, SampleBrush);
            Apply(CurrentPara, margin, family, size, lineHeight, rule, indent, source.TextAlignment, CurrentBrush);
            Apply(NextPara, margin, family, size, lineHeight, rule, indent, source.TextAlignment, SampleBrush);
        }

        private static void Apply(Paragraph para, Thickness margin, FontFamily family,
            double size, double lineHeight, int rule, double indent,
            TextAlignment align, Brush foreground)
        {
            para.Margin = margin;
            para.FontFamily = family;
            para.FontSize = size;
            para.LineHeight = lineHeight;
            para.SetValue(EditorTags.LineHeightRuleProperty, rule);
            para.TextIndent = indent;
            para.TextAlignment = align;
            para.Foreground = foreground;
        }
    }
}
