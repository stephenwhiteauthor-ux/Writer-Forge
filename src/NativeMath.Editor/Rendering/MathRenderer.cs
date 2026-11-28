using System.Windows;
using System.Windows.Media;
using NativeMath.Editor.Model;

namespace NativeMath.Editor.Rendering
{
    /// <summary>
    /// Measures and draws a MathAtom tree using WPF DrawingContext +
    /// FormattedText. Layout follows TeX conventions (script scaling,
    /// fraction bars, radical vinculum, delimiter scaling, array grids).
    /// </summary>
    public sealed class MathRenderer
    {
        public double FontSize { get; set; } = 16;         // base size, device px
        public string FontFamily { get; set; } = "Cambria Math";
        public MathStyle RootStyle { get; set; } = MathStyle.Text;
        /// <summary>Default ink brush for glyphs and rules (equation tint).</summary>
        public Brush Ink { get; set; } = Brushes.Black;
        /// <summary>Display scale for FormattedText; hosts update this from their visual tree.</summary>
        public DpiScale Dpi { get; set; } = new DpiScale(1, 1);

        /// <summary>When set, Draw records each atom's bounding box (in draw
        /// coordinates) so hosts can paint caret/selection indicators.</summary>
        public IDictionary<MathAtom, Rect>? AtomBounds { get; set; }

        internal Typeface GetTypeface(MathAtom a, MathStyle style)
        {
            var kind = a is TextAtom t ? t.FontKind : "";
            var upright = kind is "upright" or "bb" or "cal" or "frak" or "sans" or "mono";
            var italic = !upright && kind is "italic" or "";
            var weight = kind == "bold" || a.Variant == MathVariant.Bold ? FontWeights.Bold : FontWeights.Normal;
            var fontStyle = italic && style <= MathStyle.Text ? FontStyles.Italic : FontStyles.Normal;
            var family = kind switch
            {
                "mono" => "Consolas",
                "sans" => "Segoe UI",
                "bb" => "Georgia",
                "cal" => "Brush Script MT",
                "frak" => "Segoe UI",
                _ => FontFamily,
            };
            return new Typeface(new FontFamily(family), fontStyle, weight, FontStretches.Normal);
        }

        internal FormattedText Ft(string text, MathAtom a, MathStyle style, double size, Brush? brush = null)
        {
            var typeface = GetTypeface(a, style);
            return new FormattedText(
                text, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, typeface, size, brush ?? Ink,
                Dpi.PixelsPerDip);
        }

        // ---------- measure ----------

        public Size Measure(MathAtom atom) => Measure(atom, RootStyle);

        private Size Measure(MathAtom atom, MathStyle style)
        {
            switch (atom)
            {
                case MathListAtom list:
                    return MeasureSequence(list.Branch(MathListAtom.Body), style);
                case TextAtom t:
                    var ft = Ft(t.Text, t, style, SizeFor(style));
                    return new Size(ft.Width, ft.Height);
                case PlaceholderAtom:
                    return new Size(Math.Max(18, FontSize * 0.9), FontSize * 0.9);
                case FractionAtom f:
                    return MeasureFraction(f, style);
                case RadicalAtom r:
                    return MeasureRadical(r, style);
                case ScriptsAtom s:
                    return MeasureScripts(s, style);
                case DelimiterAtom d:
                    return MeasureDelimiter(d, style);
                case AccentAtom ac:
                    return MeasureAccent(ac, style);
                case ArrayAtom arr:
                    return MeasureArray(arr, style);
                case BoxedAtom b:
                    var bb = MeasureSequence(b.Branch(BoxedAtom.BodyB), style);
                    var pad = FontSize * 0.18;
                    return new Size(bb.Width + pad * 2 + 2, bb.Height + pad * 2 + 2);
                case LogicDiagramAtom ld:
                    return LogicGateRenderer.Measure(ld, this);
                case KMapAtom km:
                    return KMapRenderer.Measure(km, this);
                case NumberLineAtom nl:
                    return NumberLineRenderer.Measure(nl, this);
                default:
                    return MeasureSequence(atom.Branches.Values.SelectMany(b => b), style);
            }
        }

        private double SizeFor(MathStyle s) => s switch
        {
            MathStyle.Display => FontSize,
            MathStyle.Text => FontSize * 0.85,
            MathStyle.Script => FontSize * 0.6,
            _ => FontSize * 0.45,
        };

        /// <summary>Width of a text prefix in an atom's style — for caret positioning.</summary>
        public double MeasureText(string text, MathAtom atom, MathStyle style)
            => Ft(text, atom, style, SizeFor(style)).Width;

        private Size MeasureSequence(IEnumerable<MathAtom> atoms, MathStyle style)
        {
            double w = 0, ascent = 0, descent = 0;
            foreach (var a in atoms)
            {
                var s = Measure(a, style);
                w += s.Width;
                ascent = Math.Max(ascent, s.Height * 0.8);
                descent = Math.Max(descent, s.Height * 0.2);
            }
            return new Size(w, ascent + descent);
        }

        private Size MeasureFraction(FractionAtom f, MathStyle style)
        {
            if (f.Style is FractionStyle.Skewed or FractionStyle.Linear)
            {
                var n = MeasureSequence(f.Branch(FractionAtom.Num), NextScript(style));
                var d = MeasureSequence(f.Branch(FractionAtom.Den), NextScript(style));
                var slash = Ft("/", f, style, SizeFor(style));
                return new Size(n.Width + slash.Width + d.Width + 4, Math.Max(n.Height, d.Height));
            }
            var num = MeasureSequence(f.Branch(FractionAtom.Num), NextScript(style));
            var den = MeasureSequence(f.Branch(FractionAtom.Den), NextScript(style));
            var bar = Math.Max(0.8, FontSize * 0.04);
            var gap = FontSize * 0.12;
            return new Size(Math.Max(num.Width, den.Width) + FontSize * 0.2, num.Height + den.Height + bar + gap * 2);
        }

        private static MathStyle NextScript(MathStyle s) => s switch
        {
            MathStyle.Display => MathStyle.Text,
            MathStyle.Text => MathStyle.Script,
            _ => MathStyle.ScriptScript,
        };

        private Size MeasureRadical(RadicalAtom r, MathStyle style)
        {
            var body = MeasureSequence(r.Branch(RadicalAtom.BodyB), style);
            var check = Ft("√", r, style, SizeFor(style) * 1.4);
            var degH = r.HasDegree ? FontSize * 0.45 : 0;
            var w = check.Width * 0.75 + body.Width + FontSize * 0.1;
            // top pad covers the vinculum and degree index
            return new Size(w, Math.Max(body.Height, check.Height) + degH + FontSize * 0.15);
        }

        private Size MeasureScripts(ScriptsAtom s, MathStyle style)
        {
            var b = MeasureSequence(s.Branch(ScriptsAtom.BaseB), style);
            double extra = 0;
            if (s.Branch(ScriptsAtom.SubB).Count > 0 || s.Branch(ScriptsAtom.SupB).Count > 0)
            {
                var sub = MeasureSequence(s.Branch(ScriptsAtom.SubB), NextScript(style));
                var sup = MeasureSequence(s.Branch(ScriptsAtom.SupB), NextScript(style));
                extra = Math.Max(sub.Width, sup.Width) + FontSize * 0.08;
            }
            return new Size(b.Width + extra, b.Height + FontSize * 0.25);
        }

        private Size MeasureDelimiter(DelimiterAtom d, MathStyle style)
        {
            var body = MeasureSequence(d.Branch(DelimiterAtom.BodyB), style);
            var glyphH = Math.Max(body.Height, FontSize);
            var lw = d.InvisibleLeft ? 0 : glyphH * 0.35;
            var rw = d.InvisibleRight ? 0 : glyphH * 0.35;
            return new Size(body.Width + lw + rw, glyphH);
        }

        private Size MeasureAccent(AccentAtom a, MathStyle style)
        {
            var body = MeasureSequence(a.Branch(AccentAtom.BodyB), style);
            var h = body.Height + FontSize * 0.35;
            // xrightarrow/xleftarrow carry a label above the arrow
            if (a.Kind is "xrightarrow" or "xleftarrow" && a.Branch(AccentAtom.LabelB).Count > 0)
            {
                var lab = MeasureSequence(a.Branch(AccentAtom.LabelB), NextScript(style));
                h += lab.Height + FontSize * 0.1;
            }
            if (a.Kind == "cancelto" && a.Branch(AccentAtom.LabelB).Count > 0)
                h += FontSize * 0.3;
            return new Size(Math.Max(body.Width, FontSize * 1.6), h);
        }

        private static bool VisibleFence(string f) => f.Length > 0 && f != ".";

        private Size MeasureArray(ArrayAtom a, MathStyle style)
        {
            var cellSizes = new Size[a.Rows, a.Cols];
            for (var r = 0; r < a.Rows; r++)
                for (var c = 0; c < a.Cols; c++)
                    cellSizes[r, c] = MeasureSequence(a.Cell(r, c), NextScript(style));

            var colW = new double[a.Cols];
            var rowH = new double[a.Rows];
            for (var r = 0; r < a.Rows; r++)
                for (var c = 0; c < a.Cols; c++)
                {
                    colW[c] = Math.Max(colW[c], cellSizes[r, c].Width);
                    rowH[r] = Math.Max(rowH[r], cellSizes[r, c].Height);
                }
            var w = colW.Sum() + (a.Cols - 1) * FontSize * 0.8 * a.ColSpacing + FontSize * 0.4;
            var h = rowH.Sum() + (a.Rows - 1) * FontSize * 0.5 * a.RowSpacing + FontSize * 0.3;
            if (VisibleFence(a.LeftFence) || VisibleFence(a.RightFence)) w += FontSize * 0.7;
            return new Size(w, h);
        }

        // ---------- draw ----------

        /// <summary>Draw the atom tree into rect. Returns actual drawn size.</summary>
        public Size Draw(DrawingContext dc, MathAtom atom, Rect rect)
        {
            var size = Measure(atom);
            // center vertically in rect
            var y = rect.Y + (rect.Height - size.Height) / 2;
            DrawAtom(dc, atom, rect.X, y, RootStyle);
            return size;
        }

        private void DrawAtom(DrawingContext dc, MathAtom atom, double x, double y, MathStyle style)
        {
            // y = top of the measured box; baseline approximated at 80% height
            if (AtomBounds is not null)
            {
                var sz = Measure(atom, style);
                AtomBounds[atom] = new Rect(x, y, sz.Width, sz.Height);
            }
            switch (atom)
            {
                case MathListAtom list:
                    DrawSequence(dc, list.Branch(MathListAtom.Body), x, y, style);
                    break;
                case TextAtom t:
                    DrawText(dc, t, x, y + size_cache(t, style) * 0.8, style);
                    break;
                case PlaceholderAtom:
                    DrawPlaceholder(dc, x, y, style);
                    break;
                case FractionAtom f:
                    DrawFraction(dc, f, x, y, style);
                    break;
                case RadicalAtom r:
                    DrawRadical(dc, r, x, y, style);
                    break;
                case ScriptsAtom s:
                    DrawScripts(dc, s, x, y, style);
                    break;
                case DelimiterAtom d:
                    DrawDelimiter(dc, d, x, y, style);
                    break;
                case AccentAtom ac:
                    DrawAccent(dc, ac, x, y, style);
                    break;
                case ArrayAtom arr:
                    DrawArray(dc, arr, x, y, style);
                    break;
                case BoxedAtom b:
                    DrawBoxed(dc, b, x, y, style);
                    break;
                case LogicDiagramAtom ld:
                    var lsz = Measure(ld, style);
                    LogicGateRenderer.Draw(dc, ld, new Rect(x, y, lsz.Width, lsz.Height), this);
                    break;
                case KMapAtom km:
                    var ksz = Measure(km, style);
                    KMapRenderer.Draw(dc, km, new Rect(x, y, ksz.Width, ksz.Height), this);
                    break;
                case NumberLineAtom nl:
                    var nlsz = Measure(nl, style);
                    NumberLineRenderer.Draw(dc, nl, new Rect(x, y, nlsz.Width, nlsz.Height), this);
                    break;
                default:
                    DrawSequence(dc, atom.Branches.Values.SelectMany(b => b), x, y, style);
                    break;
            }
        }

        private double size_cache(TextAtom t, MathStyle s) => Measure(t, s).Height;

        private void DrawSequence(DrawingContext dc, IEnumerable<MathAtom> atoms, double x, double y, MathStyle style)
        {
            var pen = x;
            var maxH = 0.0;
            var items = atoms.ToList();
            foreach (var a in items) maxH = Math.Max(maxH, Measure(a, style).Height);
            // align baselines: each atom's own baseline ~80% of its height
            foreach (var a in items)
            {
                var s = Measure(a, style);
                var atomTop = y + (maxH - s.Height) / 2;
                DrawAtom(dc, a, pen, atomTop, style);
                pen += s.Width;
            }
        }

        private void DrawText(DrawingContext dc, TextAtom t, double x, double baseline, MathStyle style)
        {
            var ft = Ft(t.Text, t, style, SizeFor(style), BrushFor(t));
            dc.DrawText(ft, new Point(x, baseline - ft.Baseline));
        }

        private Brush? BrushFor(TextAtom t)
        {
            if (t.Color is { } hex)
            {
                try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
                catch { }
            }
            return null;
        }

        private void DrawPlaceholder(DrawingContext dc, double x, double y, MathStyle style)
        {
            var w = Math.Max(18, FontSize * 0.9);
            var h = FontSize * 0.75;
            var pen = new Pen(Brushes.Gray, 0.7) { DashStyle = DashStyles.Dash };
            dc.DrawRectangle(null, pen, new Rect(x, y + (FontSize - h) / 2, w, h));
        }

        private void DrawFraction(DrawingContext dc, FractionAtom f, double x, double y, MathStyle style)
        {
            if (f.Style is FractionStyle.Skewed or FractionStyle.Linear)
            {
                var n = MeasureSequence(f.Branch(FractionAtom.Num), NextScript(style));
                var d = MeasureSequence(f.Branch(FractionAtom.Den), NextScript(style));
                var slash = Ft("/", f, style, SizeFor(style));
                var totalH = Math.Max(n.Height, d.Height);
                var baseline = y + totalH * 0.75;
                DrawSequence(dc, f.Branch(FractionAtom.Num), x, baseline - n.Height * 0.8, NextScript(style));
                dc.DrawText(slash, new Point(x + n.Width + 2, baseline - slash.Height));
                DrawSequence(dc, f.Branch(FractionAtom.Den), x + n.Width + slash.Width + 4, baseline - d.Height * 0.8, NextScript(style));
                return;
            }

            var numS = MeasureSequence(f.Branch(FractionAtom.Num), NextScript(style));
            var denS = MeasureSequence(f.Branch(FractionAtom.Den), NextScript(style));
            var total = Measure(f, style);
            var bar = Math.Max(0.8, FontSize * 0.04);
            var gap = FontSize * 0.12;
            var contentW = Math.Max(numS.Width, denS.Height == 0 ? 0 : denS.Width);
            contentW = Math.Max(numS.Width, denS.Width);
            var barX = x + (total.Width - contentW) / 2;
            var barY = y + numS.Height + gap;
            // numerator centered above bar
            DrawSequence(dc, f.Branch(FractionAtom.Num), barX + (contentW - numS.Width) / 2, y, NextScript(style));
            // bar
            dc.DrawLine(new Pen(Ink, bar), new Point(barX, barY + bar / 2), new Point(barX + contentW, barY + bar / 2));
            // denominator below bar
            DrawSequence(dc, f.Branch(FractionAtom.Den), barX + (contentW - denS.Width) / 2, barY + bar + gap, NextScript(style));
        }

        private void DrawRadical(DrawingContext dc, RadicalAtom r, double x, double y, MathStyle style)
        {
            var body = MeasureSequence(r.Branch(RadicalAtom.BodyB), style);
            var top = y + FontSize * 0.18; // room for vinculum + degree above body
            var checkW = Ft("√", r, style, SizeFor(style) * 1.5).Width * 0.7;
            var bodyX = x + checkW;
            DrawText(dc, new TextAtom("√", "upright"), x, top + body.Height * 0.9, style);
            // vinculum over body
            var vincY = top - 4;
            dc.DrawLine(new Pen(Ink, Math.Max(0.8, FontSize * 0.05)),
                new Point(bodyX - 2, vincY), new Point(bodyX + body.Width + 4, vincY));
            // degree index, small, at the top-left of the radical
            if (r.HasDegree)
                DrawSequence(dc, r.Branch(RadicalAtom.DegreeB), x, y, NextScript(style));
            DrawSequence(dc, r.Branch(RadicalAtom.BodyB), bodyX, top, style);
        }

        private void DrawScripts(DrawingContext dc, ScriptsAtom s, double x, double y, MathStyle style)
        {
            var baseAtoms = s.Branch(ScriptsAtom.BaseB);
            var baseSize = MeasureSequence(baseAtoms, style);
            var sub = MeasureSequence(s.Branch(ScriptsAtom.SubB), NextScript(style));
            var sup = MeasureSequence(s.Branch(ScriptsAtom.SupB), NextScript(style));
            var scriptStyle = NextScript(style);
            var raise = FontSize * 0.32;
            var lower = FontSize * 0.18;

            // pre-scripts sit to the left of base
            var preW = 0.0;
            if (s.Branch(ScriptsAtom.PreSubB).Count > 0 || s.Branch(ScriptsAtom.PreSupB).Count > 0)
            {
                var preSub = MeasureSequence(s.Branch(ScriptsAtom.PreSubB), scriptStyle);
                var preSup = MeasureSequence(s.Branch(ScriptsAtom.PreSupB), scriptStyle);
                var pw = Math.Max(preSub.Width, preSup.Width) + FontSize * 0.08;
                var py = y - preSup.Height - raise * 0.5;
                DrawSequence(dc, s.Branch(ScriptsAtom.PreSubB), x, py + (preSup.Height - preSub.Height), scriptStyle);
                DrawSequence(dc, s.Branch(ScriptsAtom.PreSupB), x, py, scriptStyle);
                preW = pw;
            }

            var bx = x + preW;
            DrawSequence(dc, baseAtoms, bx, y, style);

            var sx = bx + baseSize.Width + FontSize * 0.05;
            if (sup.Width > 0)
                DrawSequence(dc, s.Branch(ScriptsAtom.SupB), sx, y - sup.Height * 0.4 - raise * 0.4, scriptStyle);
            if (sub.Width > 0)
                DrawSequence(dc, s.Branch(ScriptsAtom.SubB), sx, y + baseSize.Height * 0.75 + lower * 0.3, scriptStyle);
            if (s.Branch(ScriptsAtom.UnderB).Count > 0)
                DrawSequence(dc, s.Branch(ScriptsAtom.UnderB), bx, y + baseSize.Height + FontSize * 0.15, scriptStyle);
            if (s.Branch(ScriptsAtom.OverB).Count > 0)
                DrawSequence(dc, s.Branch(ScriptsAtom.OverB), bx, y - FontSize * 0.35, scriptStyle);
        }

        private void DrawDelimiter(DrawingContext dc, DelimiterAtom d, double x, double y, MathStyle style)
        {
            var total = Measure(d, style);
            var body = MeasureSequence(d.Branch(DelimiterAtom.BodyB), style);
            var glyphH = Math.Max(body.Height, FontSize);

            if (!d.InvisibleLeft)
                DrawScaledGlyph(dc, d.Left, x, y, glyphH, style);
            var bodyX = x + (d.InvisibleLeft ? 0 : glyphH * 0.35);
            DrawSequence(dc, d.Branch(DelimiterAtom.BodyB), bodyX, y + (glyphH - body.Height) / 2, style);
            if (!d.InvisibleRight)
                DrawScaledGlyph(dc, d.Right, bodyX + body.Width + glyphH * 0.05, y, glyphH, style);
        }

        private void DrawScaledGlyph(DrawingContext dc, string glyph, double x, double y, double targetH, MathStyle style)
        {
            // approximate scaling: choose font size so glyph height ≈ targetH
            var probe = Ft(glyph, new TextAtom(glyph, "upright"), style, FontSize);
            var scale = targetH / Math.Max(1, probe.Height);
            var size = FontSize * Math.Clamp(scale, 0.6, 4.0);
            var ft = Ft(glyph, new TextAtom(glyph, "upright"), style, size);
            dc.DrawText(ft, new Point(x, y + targetH - ft.Height));
        }

        private void DrawAccent(DrawingContext dc, AccentAtom a, double x, double y, MathStyle style)
        {
            var body = MeasureSequence(a.Branch(AccentAtom.BodyB), style);
            DrawSequence(dc, a.Branch(AccentAtom.BodyB), x, y + FontSize * 0.3, style);

            var accentY = y;
            switch (a.Kind)
            {
                case "hat": case "widehat":
                    DrawAccentChar(dc, "^", x + body.Width / 2, accentY, body.Width, style); break;
                case "vec": case "overrightarrow":
                    DrawArrow(dc, x, accentY + 6, Math.Max(body.Width, FontSize), 1, false, style); break;
                case "overleftarrow":
                    DrawArrow(dc, x, accentY + 6, Math.Max(body.Width, FontSize), -1, false, style); break;
                case "overleftrightarrow":
                    DrawArrow(dc, x, accentY + 6, Math.Max(body.Width, FontSize), 0, false, style); break;
                case "widetilde":
                    DrawAccentChar(dc, "~", x + body.Width / 2, accentY, body.Width, style); break;
                case "overarc":
                    DrawAccentChar(dc, "⌒", x + body.Width / 2, accentY, body.Width, style); break;
                case "tilde": DrawAccentChar(dc, "~", x + body.Width / 2, accentY, body.Width, style); break;
                case "dot": DrawAccentChar(dc, "˙", x + body.Width / 2, accentY, body.Width, style); break;
                case "ddot": DrawAccentChar(dc, "¨", x + body.Width / 2, accentY, body.Width, style); break;
                case "bar":
                case "overline":
                    dc.DrawLine(new Pen(Ink, 1), new Point(x, accentY + 4), new Point(x + body.Width, accentY + 4));
                    break;
                case "underbar":
                case "underline":
                    dc.DrawLine(new Pen(Ink, 1), new Point(x, y + FontSize * 0.3 + body.Height + 2),
                        new Point(x + body.Width, y + FontSize * 0.3 + body.Height + 2));
                    break;
                case "braceOver":
                case "braceUnder":
                    DrawBrace(dc, x, accentY, body.Width, a.Kind == "braceOver");
                    break;
                case "cancel":
                case "bcancel":
                case "xcancel":
                    var y1 = a.Kind == "cancel" ? y : y + FontSize * 0.3 + body.Height;
                    var y2 = a.Kind == "cancel" ? y + FontSize * 0.3 + body.Height : y;
                    dc.DrawLine(new Pen(Ink, 0.8), new Point(x, y1), new Point(x + body.Width, y2));
                    break;
                case "cancelto":
                    dc.DrawLine(new Pen(Ink, 0.8),
                        new Point(x, y + FontSize * 0.3 + body.Height * 0.7),
                        new Point(x + body.Width, y + FontSize * 0.15));
                    break;
                case "xrightarrow":
                case "xleftarrow":
                    var dir = a.Kind == "xrightarrow" ? 1 : -1;
                    var aw = Math.Max(body.Width, FontSize * 1.6);
                    DrawArrow(dc, x + (aw - body.Width) / 2, y + FontSize * 0.32, aw, dir, true, style);
                    break;
            }
            // labels above/below arrows & braces & cancel-to
            if (a.Branch(AccentAtom.LabelB).Count > 0
                && a.Kind is "braceOver" or "braceUnder" or "xrightarrow" or "xleftarrow" or "cancelto")
            {
                var label = MeasureSequence(a.Branch(AccentAtom.LabelB), NextScript(style));
                var lx = x + (Measure(a, style).Width - label.Width) / 2;
                var ly = a.Kind switch
                {
                    "braceOver" => accentY - label.Height - 2,
                    "braceUnder" => y + FontSize * 0.3 + body.Height + 8,
                    "cancelto" => y + FontSize * 0.3 + body.Height + 2,
                    _ => y - label.Height - 2,   // above the arrow
                };
                DrawSequence(dc, a.Branch(AccentAtom.LabelB), lx, ly, NextScript(style));
            }
        }

        /// <summary>Draw a horizontal arrow: dir +1 head-right, -1 head-left, 0 both.</summary>
        private void DrawArrow(DrawingContext dc, double x, double y, double w, int dir, bool stem, MathStyle style)
        {
            var pen = new Pen(Ink, 0.9);
            var hasLeft = dir <= 0;
            var hasRight = dir >= 0;
            var lx = hasLeft ? x + (stem ? 0 : 4) : x;
            var rx = hasRight ? x + w - (stem ? 0 : 4) : x + w;
            dc.DrawLine(pen, new Point(lx, y), new Point(rx, y));
            var hs = Math.Min(5, w * 0.25);
            if (hasRight)
            {
                dc.DrawLine(pen, new Point(rx - hs, y - hs * 0.7), new Point(rx, y));
                dc.DrawLine(pen, new Point(rx - hs, y + hs * 0.7), new Point(rx, y));
            }
            if (hasLeft)
            {
                dc.DrawLine(pen, new Point(lx + hs, y - hs * 0.7), new Point(lx, y));
                dc.DrawLine(pen, new Point(lx + hs, y + hs * 0.7), new Point(lx, y));
            }
        }

        private void DrawBoxed(DrawingContext dc, BoxedAtom b, double x, double y, MathStyle style)
        {
            var body = MeasureSequence(b.Branch(BoxedAtom.BodyB), style);
            var pad = FontSize * 0.18;
            var rect = new Rect(x, y, body.Width + pad * 2 + 2, body.Height + pad * 2 + 2);
            var ink = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33));
            switch (b.Kind)
            {
                case "double":
                    dc.DrawRectangle(null, new Pen(ink, 1), rect);
                    dc.DrawRectangle(null, new Pen(ink, 1),
                        new Rect(rect.X + 2.5, rect.Y + 2.5, rect.Width - 5, rect.Height - 5));
                    break;
                case "rounded":
                    dc.DrawRoundedRectangle(null, new Pen(ink, 1), rect, 6, 6);
                    break;
                case "shade":
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xFF, 0xF6, 0xC7)), null, rect);
                    dc.DrawRectangle(null, new Pen(ink, 0.8), rect);
                    break;
                default:
                    dc.DrawRectangle(null, new Pen(ink, 1), rect);
                    break;
            }
            DrawSequence(dc, b.Branch(BoxedAtom.BodyB),
                x + pad + 1, y + pad + 1 + (rect.Height - pad * 2 - 2 - body.Height) / 2, style);
        }

        private void DrawAccentChar(DrawingContext dc, string ch, double cx, double y, double width, MathStyle style)
        {
            var ft = Ft(ch, new TextAtom(ch, "upright"), style, FontSize * 0.7);
            dc.DrawText(ft, new Point(cx - ft.Width / 2, y));
        }

        private void DrawBrace(DrawingContext dc, double x, double y, double w, bool over)
        {
            var midY = over ? y + 6 : y + FontSize * 0.3 + 0; // simplified
            var pen = new Pen(Ink, 1);
            var yy = over ? y + 2 : y + FontSize * 0.3 - 2;
            dc.DrawLine(pen, new Point(x, yy), new Point(x + 4, yy + 4));
            dc.DrawLine(pen, new Point(x + w - 4, yy + 4), new Point(x + w, yy));
            dc.DrawLine(pen, new Point(x + 4, yy + 4), new Point(x + w - 4, yy + 4));
        }

        private void DrawArray(DrawingContext dc, ArrayAtom a, double x, double y, MathStyle style)
        {
            var scriptStyle = NextScript(style);
            var cellSizes = new Size[a.Rows, a.Cols];
            for (var r = 0; r < a.Rows; r++)
                for (var c = 0; c < a.Cols; c++)
                    cellSizes[r, c] = MeasureSequence(a.Cell(r, c), scriptStyle);

            var colW = new double[a.Cols];
            var rowH = new double[a.Rows];
            for (var r = 0; r < a.Rows; r++)
                for (var c = 0; c < a.Cols; c++)
                {
                    colW[c] = Math.Max(colW[c], cellSizes[r, c].Width);
                    rowH[r] = Math.Max(rowH[r], cellSizes[r, c].Height);
                }

            var cellGapX = FontSize * 0.8 * a.ColSpacing;
            var cellGapY = FontSize * 0.5 * a.RowSpacing;
            var fenceW = ((VisibleFence(a.LeftFence) ? 1 : 0) + (VisibleFence(a.RightFence) ? 1 : 0)) * FontSize * 0.35;

            // column x positions
            var colX = new double[a.Cols + 1];
            colX[0] = x + (VisibleFence(a.LeftFence) ? fenceW * 0.5 : 0);
            for (var c = 0; c < a.Cols; c++) colX[c + 1] = colX[c] + colW[c] + cellGapX;
            var gridW = colX[a.Cols] - colX[0];

            // fences
            var totalH = rowH.Sum() + (a.Rows - 1) * cellGapY;
            if (VisibleFence(a.LeftFence))
                DrawScaledGlyph(dc, a.LeftFence, x, y, totalH + FontSize * 0.3, style);
            if (VisibleFence(a.RightFence))
                DrawScaledGlyph(dc, a.RightFence, colX[a.Cols] + cellGapX * 0.5, y, totalH + FontSize * 0.3, style);

            // dividers
            var pen = new Pen(Ink, 0.8);
            for (var c = 1; c < a.Cols; c++)
                if (a.VerticalDividers.Contains(c))
                {
                    var dx = colX[c] - cellGapX / 2;
                    dc.DrawLine(pen, new Point(dx, y), new Point(dx, y + totalH));
                }
            var rowY = y;
            for (var r = 0; r < a.Rows; r++)
            {
                if (r > 0 && a.HorizontalDividers.Contains(r))
                    dc.DrawLine(pen, new Point(colX[0], rowY - cellGapY / 2),
                        new Point(colX[a.Cols] + cellGapX * 0.5, rowY - cellGapY / 2));
                for (var c = 0; c < a.Cols; c++)
                {
                    var align = c < a.Alignments.Count ? a.Alignments[c] : ColumnAlign.Center;
                    var cellW = cellSizes[r, c].Width;
                    var dx = align switch
                    {
                        ColumnAlign.Left => colX[c],
                        ColumnAlign.Right => colX[c + 1] - cellGapX - cellW,
                        _ => colX[c] + (colW[c] - cellW) / 2,
                    };
                    var dy = rowY + (rowH[r] - cellSizes[r, c].Height) / 2;
                    DrawSequence(dc, a.Cell(r, c), dx, dy, scriptStyle);
                }
                rowY += rowH[r] + cellGapY;
            }
        }
    }
}
