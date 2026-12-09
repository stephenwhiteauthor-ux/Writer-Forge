using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Design-tab engine: built-in themes, style sets, font pairs, color
    /// palettes and paragraph-spacing presets. Generates the six built-in
    /// paragraph <see cref="Style"/> objects from the document's
    /// <see cref="DocumentMetadata"/> so theme changes restyle live.
    /// </summary>
    public static class ThemeService
    {
        // ---------- Preset catalogs ----------

        public sealed record ThemeSpec(string Name, string HeadingFont, string BodyFont);

        public static readonly ThemeSpec[] Themes =
        {
            new("Office", "Georgia", "Georgia"),
            new("Facet", "Cambria", "Calibri"),
            new("Gallery", "Trebuchet MS", "Verdana"),
            new("Integral", "Cambria", "Corbel"),
            new("Ion", "Arial", "Arial"),
            new("Organic", "Georgia", "Calibri"),
            new("Retrospect", "Times New Roman", "Georgia"),
            new("Slice", "Verdana", "Verdana"),
            new("Wisp", "Corbel", "Corbel"),
        };

        public sealed record FontPairSpec(string Name, string Heading, string Body);

        public static readonly FontPairSpec[] FontPairs =
        {
            new("Aptos", "Aptos", "Aptos"),
            new("Calibri Light - Calibri", "Calibri Light", "Calibri"),
            new("Cambria - Calibri", "Cambria", "Calibri"),
            new("Georgia - Georgia", "Georgia", "Georgia"),
            new("Corbel", "Corbel", "Corbel"),
            new("Candara", "Candara", "Candara"),
            new("Franklin Gothic", "Franklin Gothic Medium", "Franklin Gothic Medium"),
            new("Garamond", "Garamond", "Garamond"),
            new("Times New Roman - Arial", "Times New Roman", "Arial"),
            new("Verdana - Georgia", "Verdana", "Georgia"),
        };

        public sealed record PaletteSpec(string Name, string Accent);

        /// <summary>Accent-1 colors of common Office palettes (hex).</summary>
        public static readonly PaletteSpec[] Palettes =
        {
            new("Office", "#4472C4"),
            new("Grayscale", "#7F7F7F"),
            new("Blue Warm", "#2E75B6"),
            new("Blue", "#1F4E79"),
            new("Blue II", "#305496"),
            new("Blue Green", "#0E6655"),
            new("Green", "#375623"),
            new("Green Yellow", "#9BBB59"),
            new("Yellow", "#BF8F00"),
            new("Orange", "#C55A11"),
            new("Red Orange", "#C00000"),
            new("Red", "#9E1B32"),
            new("Red Violet", "#741B47"),
            new("Violet", "#5B2C6F"),
            new("Violet Blue", "#7030A0"),
            new("Median", "#4F81BD"),
            new("Paper", "#9E480E"),
            new("Marquee", "#00B050"),
            new("Slipstream", "#00B0F0"),
        };

        /// <summary>Style-set name → per-style-key property overrides.</summary>
        public static readonly string[] StyleSets =
        {
            "Basic (Simple)", "Basic (Elegant)", "Casual", "Centered",
            "Lines (Distinctive)", "Minimalist", "Shaded", "Traditional",
        };

        public sealed record SpacingSpec(string Name, double LineFactor, double SpaceAfterPt);

        public static readonly SpacingSpec[] SpacingPresets =
        {
            new("Default", 0, -1),          // 0 factor = restore style defaults
            new("No Paragraph Space", 1.00, 0),
            new("Compact", 1.00, 4),
            new("Tight", 1.15, 6),
            new("Open", 1.15, 10),
            new("Relaxed", 1.50, 12),
            new("Double", 2.00, 12),
        };

        public static readonly string[] WatermarkPresets =
            { "CONFIDENTIAL", "DO NOT COPY", "DRAFT", "SAMPLE", "ASAP", "URGENT", "COPY", "PERSONAL" };

        // ---------- Style generation ----------

        private sealed class StyleDelta
        {
            public string? FontFamily;
            public double? FontSize;
            public FontWeight? FontWeight;
            public FontStyle? FontStyle;
            public TextAlignment? Alignment;
            public Thickness? Margin;
            public double? RuleBelow;   // heading rule thickness in px-equivalent pt
            public Brush? Foreground;
        }

        /// <summary>Base (Office) values per style key, then style-set deltas.</summary>
        private static readonly Dictionary<string, StyleDelta> BaseStyles = new()
        {
            ["StyleNormal"] = new() { FontFamily = "Georgia", FontSize = 14 },
            ["StyleNoSpacing"] = new() { FontFamily = "Georgia", FontSize = 14,
                                        Margin = new Thickness(0) },
            ["StyleTitle"] = new() { FontFamily = "Georgia", FontSize = 28,
                                     FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 14) },
            ["StyleSubtitle"] = new() { FontFamily = "Georgia", FontSize = 16,
                                        Margin = new Thickness(0, 0, 0, 20) },
            ["StyleHeading1"] = new() { FontFamily = "Georgia", FontSize = 26, FontWeight = FontWeights.Bold,
                                        Margin = new Thickness(0, 18, 0, 8) },
            ["StyleHeading2"] = new() { FontFamily = "Georgia", FontSize = 21, FontWeight = FontWeights.Bold,
                                        Margin = new Thickness(0, 14, 0, 6) },
            ["StyleHeading3"] = new() { FontFamily = "Georgia", FontSize = 17, FontWeight = FontWeights.Bold,
                                        Margin = new Thickness(0, 12, 0, 4) },
            ["StyleHeading4"] = new() { FontFamily = "Georgia", FontSize = 14, FontWeight = FontWeights.Bold,
                                        Margin = new Thickness(0, 10, 0, 4) },
            ["StyleHeading5"] = new() { FontFamily = "Georgia", FontSize = 13, FontWeight = FontWeights.Bold,
                                        Margin = new Thickness(0, 8, 0, 4) },
            ["StyleHeading6"] = new() { FontFamily = "Georgia", FontSize = 12, FontWeight = FontWeights.Bold,
                                        Margin = new Thickness(0, 8, 0, 3) },
            ["StyleHeading7"] = new() { FontFamily = "Georgia", FontSize = 11, FontWeight = FontWeights.Bold,
                                        Margin = new Thickness(0, 8, 0, 3) },
            ["StyleHeading8"] = new() { FontFamily = "Georgia", FontSize = 11,
                                        Margin = new Thickness(0, 8, 0, 3) },
            ["StyleHeading9"] = new() { FontFamily = "Georgia", FontSize = 11,
                                        Margin = new Thickness(0, 8, 0, 3) },
            ["StyleQuote"] = new() { FontStyle = FontStyles.Italic, Margin = new Thickness(48, 6, 48, 6) },
            ["StyleIntenseQuote"] = new() { FontStyle = FontStyles.Italic, FontSize = 15,
                                            Margin = new Thickness(48, 6, 48, 6) },
            ["StyleCaption"] = new() { FontSize = 11, FontStyle = FontStyles.Italic,
                                        Alignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 12) },
        };

        private static StyleDelta Delta(StyleDelta d) => new()
        {
            FontFamily = d.FontFamily, FontSize = d.FontSize, FontWeight = d.FontWeight,
            FontStyle = d.FontStyle, Alignment = d.Alignment, Margin = d.Margin,
            RuleBelow = d.RuleBelow, Foreground = d.Foreground,
        };

        /// <summary>Style-set overrides keyed by style key; null entry = no override.</summary>
        private static Dictionary<string, StyleDelta?> StyleSetDeltas(string set) => set switch
        {
            "Basic (Elegant)" => new()
            {
                ["StyleHeading1"] = new() { FontFamily = "Cambria", FontSize = 24, FontWeight = FontWeights.Bold },
                ["StyleHeading2"] = new() { FontFamily = "Cambria", FontSize = 20, FontWeight = FontWeights.Bold },
                ["StyleHeading3"] = new() { FontFamily = "Cambria", FontSize = 16, FontWeight = FontWeights.Bold },
                ["StyleQuote"] = new() { Margin = new Thickness(36, 8, 36, 8) },
            },
            "Casual" => new()
            {
                ["StyleHeading1"] = new() { FontFamily = "Trebuchet MS", FontSize = 28, FontWeight = FontWeights.Bold },
                ["StyleHeading2"] = new() { FontFamily = "Trebuchet MS", FontSize = 22, FontWeight = FontWeights.Bold },
                ["StyleHeading3"] = new() { FontFamily = "Trebuchet MS", FontSize = 18, FontWeight = FontWeights.Bold },
                ["StyleNormal"] = new() { FontFamily = "Verdana" },
            },
            "Centered" => new()
            {
                ["StyleHeading1"] = new() { Alignment = TextAlignment.Center, Margin = new Thickness(0, 20, 0, 10) },
                ["StyleHeading2"] = new() { Alignment = TextAlignment.Center, Margin = new Thickness(0, 16, 0, 8) },
                ["StyleHeading3"] = new() { Alignment = TextAlignment.Center, Margin = new Thickness(0, 14, 0, 6) },
                ["StyleQuote"] = new() { Alignment = TextAlignment.Center, Margin = new Thickness(24, 8, 24, 8) },
            },
            "Lines (Distinctive)" => new()
            {
                ["StyleHeading1"] = new() { RuleBelow = 1.5, Margin = new Thickness(0, 16, 0, 6) },
                ["StyleHeading2"] = new() { RuleBelow = 1.0, Margin = new Thickness(0, 14, 0, 5) },
                ["StyleHeading3"] = new() { RuleBelow = 0.75, Margin = new Thickness(0, 12, 0, 4) },
            },
            "Minimalist" => new()
            {
                ["StyleHeading1"] = new() { FontSize = 22, FontWeight = FontWeights.Normal },
                ["StyleHeading2"] = new() { FontSize = 18, FontWeight = FontWeights.Normal },
                ["StyleHeading3"] = new() { FontSize = 15, FontWeight = FontWeights.Normal },
            },
            "Shaded" => new()
            {
                ["StyleHeading1"] = new() { FontSize = 24, RuleBelow = 2.5 },
                ["StyleHeading2"] = new() { FontSize = 20, RuleBelow = 1.5 },
                ["StyleHeading3"] = new() { FontSize = 16, RuleBelow = 1.0 },
            },
            "Traditional" => new()
            {
                ["StyleHeading1"] = new() { FontFamily = "Times New Roman", FontSize = 25 },
                ["StyleHeading2"] = new() { FontFamily = "Times New Roman", FontSize = 20 },
                ["StyleHeading3"] = new() { FontFamily = "Times New Roman", FontSize = 16 },
                ["StyleNormal"] = new() { FontFamily = "Times New Roman" },
                ["StyleQuote"] = new() { FontFamily = "Times New Roman" },
            },
            _ => new(), // Basic (Simple) = base
        };

        /// <summary>
        /// Build the six built-in paragraph styles for the document's current
        /// theme/style-set/fonts/accent configuration.
        /// </summary>
        public static Dictionary<string, Style> BuildStyles(DocumentMetadata meta)
        {
            var headingFont = meta.HeadingFont ?? "Georgia";
            var bodyFont = meta.BodyFont ?? meta.HeadingFont ?? "Georgia";
            var accent = ParseColor(meta.AccentColor) ?? (Brush)Brushes.Black;
            var deltas = StyleSetDeltas(meta.StyleSet ?? "Basic (Simple)");

            var result = new Dictionary<string, Style>();
            foreach (var (key, baseDelta) in BaseStyles)
            {
                var d = Delta(baseDelta);
                StyleDelta? over = deltas.TryGetValue(key, out var o) ? o : null;
                var isHeading = key.StartsWith("StyleHeading", StringComparison.Ordinal)
                    || key is "StyleTitle" or "StyleSubtitle";
                var isBody = key is "StyleNormal" or "StyleNoSpacing" or "StyleQuote"
                    or "StyleIntenseQuote" or "StyleCaption";

                // Font precedence: style-set override > theme heading/body font > base.
                d.FontFamily = over?.FontFamily
                    ?? (isHeading ? headingFont
                        : isBody ? bodyFont
                        : d.FontFamily);
                d.FontSize = over?.FontSize ?? d.FontSize;
                d.FontWeight = over?.FontWeight ?? d.FontWeight;
                d.FontStyle = over?.FontStyle ?? d.FontStyle;
                d.Alignment = over?.Alignment ?? d.Alignment;
                d.Margin = over?.Margin ?? d.Margin;
                d.RuleBelow = over?.RuleBelow ?? d.RuleBelow;
                d.Foreground = over?.Foreground ?? d.Foreground;
                // Intense Quote picks up the theme accent colour.
                if (key == "StyleIntenseQuote")
                    d.Foreground ??= accent;

                var style = new Style(typeof(Paragraph));
                if (d.FontFamily is not null) style.Setters.Add(new Setter(TextElement.FontFamilyProperty, FontManager.FontFamilyFor(d.FontFamily)));
                if (d.FontSize is { } size) style.Setters.Add(new Setter(TextElement.FontSizeProperty, size));
                if (d.FontWeight is { } w) style.Setters.Add(new Setter(TextElement.FontWeightProperty, w));
                if (d.FontStyle is { } fs) style.Setters.Add(new Setter(TextElement.FontStyleProperty, fs));
                if (d.Alignment is { } al) style.Setters.Add(new Setter(Paragraph.TextAlignmentProperty, al));
                if (d.Margin is { } m) style.Setters.Add(new Setter(Block.MarginProperty, m));
                if (d.RuleBelow is { } rb)
                {
                    style.Setters.Add(new Setter(Paragraph.BorderBrushProperty, accent));
                    style.Setters.Add(new Setter(Paragraph.BorderThicknessProperty, new Thickness(0, 0, 0, rb)));
                }
                if (d.Foreground is { } fg)
                    style.Setters.Add(new Setter(TextElement.ForegroundProperty, fg));
                result[key] = style;
            }
            return result;
        }

        /// <summary>Body font for the document surface (RichTextBox default).</summary>
        public static string BodyFontFor(DocumentMetadata meta) =>
            meta.BodyFont ?? meta.HeadingFont ?? "Georgia";

        // ---------- Template style records (<-> WPF Style) ----------

        /// <summary>
        /// Build a paragraph <see cref="Style"/> from a template style record.
        /// Null numeric fields become NaN margin/indent components ("auto").
        /// </summary>
        public static Style BuildStyleFromRecord(TemplateStyleRecord r, Brush? ruleBrush = null)
        {
            var style = new Style(typeof(Paragraph));

            if (r.FontFamily is not null)
                style.Setters.Add(new Setter(TextElement.FontFamilyProperty, FontManager.FontFamilyFor(r.FontFamily)));
            if (r.FontSize is { } size)
                style.Setters.Add(new Setter(TextElement.FontSizeProperty, size));
            style.Setters.Add(new Setter(TextElement.FontWeightProperty,
                r.Bold == true ? FontWeights.Bold : FontWeights.Normal));
            style.Setters.Add(new Setter(TextElement.FontStyleProperty,
                r.Italic == true ? FontStyles.Italic : FontStyles.Normal));
            if (r.Color is not null && ParseColor(r.Color) is { } fg)
                style.Setters.Add(new Setter(TextElement.ForegroundProperty, fg));
            if (Enum.TryParse<TextAlignment>(r.Alignment, out var align))
                style.Setters.Add(new Setter(Paragraph.TextAlignmentProperty, align));

            if (r.MarginLeft is not null || r.MarginTop is not null ||
                r.MarginRight is not null || r.MarginBottom is not null)
            {
                style.Setters.Add(new Setter(Block.MarginProperty, new Thickness(
                    r.MarginLeft ?? double.NaN, r.MarginTop ?? double.NaN,
                    r.MarginRight ?? double.NaN, r.MarginBottom ?? double.NaN)));
            }
            if (r.TextIndent is { } ti)
                style.Setters.Add(new Setter(Paragraph.TextIndentProperty, ti));
            if (r.LineHeight is { } lh)
            {
                style.Setters.Add(new Setter(Paragraph.LineHeightProperty, lh));
                var rule = r.LineHeightRule switch
                {
                    "atLeast" => 1,
                    "exact" => 2,
                    _ => 0,
                };
                style.Setters.Add(new Setter(EditorTags.LineHeightRuleProperty, rule));
            }
            if (r.RuleBelow is { } rb)
            {
                style.Setters.Add(new Setter(Paragraph.BorderBrushProperty, ruleBrush ?? Brushes.Gray));
                style.Setters.Add(new Setter(Paragraph.BorderThicknessProperty, new Thickness(0, 0, 0, rb)));
            }

            // Character effects: a single decorations collection covers both
            // underline and strikethrough (the effective record has already
            // resolved inheritance, so explicit "off" values arrive as
            // Underline="None" / Strikethrough=false).
            if (BuildTextDecorations(r) is { } decs)
                style.Setters.Add(new Setter(Inline.TextDecorationsProperty, decs));
            if (r.Baseline is { Length: > 0 } bl &&
                Enum.TryParse<BaselineAlignment>(bl, out var ba))
                style.Setters.Add(new Setter(Inline.BaselineAlignmentProperty, ba));
            if (r.TabStops is { Count: > 0 } stops)
                style.Setters.Add(new Setter(EditorTags.TabStopsProperty,
                    stops.Select(t => t.Clone()).ToList()));
            if (!string.IsNullOrWhiteSpace(r.Language))
            {
                try
                {
                    style.Setters.Add(new Setter(FrameworkElement.LanguageProperty,
                        System.Windows.Markup.XmlLanguage.GetLanguage(r.Language)));
                }
                catch (Exception) { /* invalid language tag — ignore */ }
            }

            // Keep flags only need a setter when they differ from the default.
            if (!r.WidowOrphan)
                style.Setters.Add(new Setter(EditorTags.WidowOrphanProperty, false));
            if (r.KeepWithNext)
                style.Setters.Add(new Setter(EditorTags.KeepWithNextProperty, true));
            if (r.KeepLinesTogether)
                style.Setters.Add(new Setter(EditorTags.KeepLinesTogetherProperty, true));
            if (r.PageBreakBefore)
                style.Setters.Add(new Setter(EditorTags.PageBreakBeforeProperty, true));
            if (r.SuppressLineNumbers)
                style.Setters.Add(new Setter(EditorTags.SuppressLineNumbersProperty, true));
            if (r.NoHyphenate)
                style.Setters.Add(new Setter(EditorTags.NoHyphenateProperty, true));
            if (r.MirrorIndents)
                style.Setters.Add(new Setter(EditorTags.MirrorIndentsProperty, true));
            if (r.ContextualSpacing)
                style.Setters.Add(new Setter(EditorTags.ContextualSpacingProperty, true));

            return style;
        }

        /// <summary>Snapshot a WPF paragraph style into a persistable record.</summary>
        public static TemplateStyleRecord CaptureStyle(string key, string name, Style style)
        {
            var r = new TemplateStyleRecord { Key = key, Name = name };
            foreach (SetterBase sb in style.Setters)
            {
                if (sb is not Setter s) continue;
                switch (s.Property)
                {
                    case var p when p == TextElement.FontFamilyProperty:
                        r.FontFamily = (s.Value as FontFamily)?.Source; break;
                    case var p when p == TextElement.FontSizeProperty:
                        r.FontSize = s.Value as double?; break;
                    case var p when p == TextElement.FontWeightProperty:
                        r.Bold = s.Value is FontWeight w && w.ToOpenTypeWeight() >= 600; break;
                    case var p when p == TextElement.FontStyleProperty:
                        r.Italic = s.Value is FontStyle fs && fs == FontStyles.Italic; break;
                    case var p when p == TextElement.ForegroundProperty:
                        r.Color = ToHex(s.Value as Brush); break;
                    case var p when p == Paragraph.TextAlignmentProperty:
                        r.Alignment = s.Value?.ToString(); break;
                    case var p when p == Block.MarginProperty:
                        if (s.Value is Thickness m)
                        {
                            r.MarginLeft = Valid(m.Left); r.MarginTop = Valid(m.Top);
                            r.MarginRight = Valid(m.Right); r.MarginBottom = Valid(m.Bottom);
                        }
                        break;
                    case var p when p == Paragraph.TextIndentProperty:
                        r.TextIndent = Valid(s.Value as double?); break;
                    case var p when p == Paragraph.LineHeightProperty:
                        r.LineHeight = s.Value as double?; break;
                    case var p when p == EditorTags.LineHeightRuleProperty:
                        r.LineHeightRule = s.Value switch { 1 => "atLeast", 2 => "exact", _ => "multiple" }; break;
                    case var p when p == Paragraph.BorderThicknessProperty:
                        if (s.Value is Thickness bt) r.RuleBelow = Valid(bt.Bottom); break;
                    case var p when p == EditorTags.WidowOrphanProperty:
                        r.WidowOrphan = s.Value is true; break;
                    case var p when p == EditorTags.KeepWithNextProperty:
                        r.KeepWithNext = s.Value is true; break;
                    case var p when p == EditorTags.KeepLinesTogetherProperty:
                        r.KeepLinesTogether = s.Value is true; break;
                    case var p when p == EditorTags.PageBreakBeforeProperty:
                        r.PageBreakBefore = s.Value is true; break;
                    case var p when p == EditorTags.SuppressLineNumbersProperty:
                        r.SuppressLineNumbers = s.Value is true; break;
                    case var p when p == EditorTags.NoHyphenateProperty:
                        r.NoHyphenate = s.Value is true; break;
                    case var p when p == EditorTags.MirrorIndentsProperty:
                        r.MirrorIndents = s.Value is true; break;
                    case var p when p == Inline.TextDecorationsProperty:
                        if (s.Value is TextDecorationCollection tdc)
                        {
                            r.Underline = UnderlineKeyOf(tdc) ?? "None";
                            r.Strikethrough =
                                tdc.Any(d => d.Location == TextDecorationLocation.Strikethrough);
                        }
                        break;
                    case var p when p == Inline.BaselineAlignmentProperty:
                        r.Baseline = s.Value is BaselineAlignment ba ? ba.ToString() : null;
                        break;
                    case var p when p == EditorTags.TabStopsProperty:
                        if (s.Value is List<TabStop> tl)
                            r.TabStops = tl.Select(t => t.Clone()).ToList();
                        break;
                    case var p when p == FrameworkElement.LanguageProperty:
                        if (s.Value is System.Windows.Markup.XmlLanguage xl)
                            r.Language = xl.IetfLanguageTag;
                        break;
                    case var p when p == EditorTags.ContextualSpacingProperty:
                        r.ContextualSpacing = s.Value is true; break;
                }
            }
            return r;
        }

        /// <summary>
        /// Build the text-decoration collection for a style record, or null when
        /// neither underline nor strikethrough is specified (pure inherit).
        /// An empty collection is meaningful: it explicitly clears inherited
        /// decorations (Underline="None" + Strikethrough=false).
        /// </summary>
        public static TextDecorationCollection? BuildTextDecorations(TemplateStyleRecord r)
        {
            if (r.Underline is not { Length: > 0 } && r.Strikethrough is null)
                return null;
            var decs = new TextDecorationCollection();
            if (r.Underline is { Length: > 0 } u && u != "None")
                decs.Add(UnderlineDecoration(u, ParseColor(r.Color)));
            if (r.Strikethrough == true)
                decs.Add(TextDecorations.Strikethrough[0]);
            return decs;
        }

        /// <summary>Underline decoration for a style key (Single/Thick/Dotted/…).</summary>
        public static TextDecoration UnderlineDecoration(string key, Brush? fg = null)
        {
            if (key == "Single")
                return new TextDecoration { Location = TextDecorationLocation.Underline };
            var (thickness, dash) = key switch
            {
                "Thick" => (2.2, DashStyles.Solid),
                "Dotted" => (1.0, DashStyles.Dot),
                "Dashed" => (1.0, DashStyles.Dash),
                "DashDot" => (1.0, DashStyles.DashDot),
                "DashDotDot" => (1.0, DashStyles.DashDotDot),
                _ => (1.0, DashStyles.Solid),
            };
            return new TextDecoration
            {
                Location = TextDecorationLocation.Underline,
                Pen = new Pen(fg ?? Brushes.Black, thickness) { DashStyle = dash },
            };
        }

        /// <summary>
        /// Best-match underline key for a decoration collection; null = none.
        /// Dash patterns are approximated (Dot/Dash/DashDot all report "Dashed")
        /// — capture is only used for template defaults, not round-tripping.
        /// </summary>
        public static string? UnderlineKeyOf(TextDecorationCollection decs)
        {
            foreach (var d in decs)
            {
                if (d.Location != TextDecorationLocation.Underline) continue;
                if (d.Pen is not { } pen) return "Single";
                if (pen.Thickness >= 2) return "Thick";
                return pen.DashStyle.Dashes.Count > 0 ? "Dashed" : "Single";
            }
            return null;
        }

        private static double? Valid(double? v) =>
            v is { } x && !double.IsNaN(x) ? x : null;

        public static Brush? ParseColor(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return null;
            try
            {
                var h = hex.TrimStart('#');
                if (h.Length == 6)
                    return new SolidColorBrush(Color.FromRgb(
                        Convert.ToByte(h[..2], 16), Convert.ToByte(h[2..4], 16), Convert.ToByte(h[4..6], 16)));
            }
            catch { }
            return null;
        }

        public static string? ToHex(Brush? brush) => brush is SolidColorBrush sc
            ? $"#{sc.Color.R:X2}{sc.Color.G:X2}{sc.Color.B:X2}"
            : null;

        /// <summary>Apply a paragraph-spacing preset directly to every paragraph.</summary>
        public static void ApplySpacing(FlowDocument doc, DocumentMetadata meta)
        {
            var spec = SpacingPresets.FirstOrDefault(s => s.Name == meta.ParagraphSpacing);
            foreach (var para in BlockTree.AllParagraphs(doc))
            {
                var m = para.Margin;
                if (spec is null || spec.LineFactor <= 0)
                {
                    // "Default": clear overrides we may have set.
                    para.ClearValue(Paragraph.LineHeightProperty);
                    para.ClearValue(Paragraph.LineStackingStrategyProperty);
                    continue;
                }
                para.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                para.LineHeight = Math.Max(1, para.FontSize * spec.LineFactor);
                para.Margin = new Thickness(m.Left, m.Top, m.Right, spec.SpaceAfterPt);
            }
        }
    }
}
