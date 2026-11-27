using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Linear-format math → formatted FlowDocument inlines. Syntax:
    ///   x^2 + y_1        superscript / subscript
    ///   (a+b)/(c+d)      fraction ( / always means fraction )
    ///   sqrt(x)          radical
    ///   sum_{i=1}^n      sum / prod / int with _ and ^ limits
    ///   { ... }          grouping (invisible)
    ///   alpha pi omega   greek names; oo = ∞; pm = ±; * = ⋅
    /// Unicode symbols (∑ ∫ √ π ≤ ≥ ≠ ≈ ∞ ° × ÷) may be typed directly.
    /// </summary>
    public static class EquationService
    {
        // ---------- AST ----------
        public abstract record EqNode;
        public sealed record EqText(string Text, bool Italic = true) : EqNode;
        public sealed record EqSeq(List<EqNode> Items) : EqNode;
        public sealed record EqScript(EqNode Base, EqNode? Sup, EqNode? Sub) : EqNode;
        public sealed record EqFrac(EqNode Num, EqNode Den) : EqNode;
        public sealed record EqSqrt(EqNode Radicand) : EqNode;
        public sealed record EqOp(string Glyph, EqNode? Sup = null, EqNode? Sub = null) : EqNode;
        public sealed record EqParen(EqNode Inner, char Open = '(', char Close = ')') : EqNode;

        // ---------- Tokenizer ----------
        private enum Tok { Num, Ident, LParen, RParen, LBrace, RBrace, LBracket, RBracket,
                           Plus, Minus, Star, Slash, Caret, Under, Eq, Lt, Gt, Comma, End, Other }

        private readonly record struct Token(Tok Kind, string Text);

        private static List<Token> Tokenize(string input)
        {
            var tokens = new List<Token>();
            var i = 0;
            while (i < input.Length)
            {
                var c = input[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (char.IsDigit(c) || (c == '.' && i + 1 < input.Length && char.IsDigit(input[i + 1])))
                {
                    var s = i;
                    while (i < input.Length && (char.IsDigit(input[i]) || input[i] == '.')) i++;
                    tokens.Add(new Token(Tok.Num, input[s..i]));
                    continue;
                }
                if (char.IsLetter(c) || (char.IsSurrogate(c) && i + 1 < input.Length && char.IsLowSurrogate(input[i + 1])))
                {
                    var s = i;
                    i++;
                    if (char.IsSurrogate(c)) i++; // consume low surrogate too
                    while (i < input.Length && char.IsLetter(input[i])) i++;
                    tokens.Add(new Token(Tok.Ident, input[s..i]));
                    continue;
                }
                Tok kind = c switch
                {
                    '(' => Tok.LParen, ')' => Tok.RParen,
                    '{' => Tok.LBrace, '}' => Tok.RBrace,
                    '[' => Tok.LBracket, ']' => Tok.RBracket,
                    '+' => Tok.Plus, '-' => Tok.Minus, '*' => Tok.Star,
                    '/' => Tok.Slash, '^' => Tok.Caret, '_' => Tok.Under,
                    '=' => Tok.Eq, '<' => Tok.Lt, '>' => Tok.Gt, ',' => Tok.Comma,
                    _ => Tok.Other,
                };
                tokens.Add(new Token(kind, c.ToString()));
                i++;
            }
            tokens.Add(new Token(Tok.End, ""));
            return tokens;
        }

        // ---------- Parser ----------
        private static readonly Dictionary<string, string> Greek = new(StringComparer.OrdinalIgnoreCase)
        {
            ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ",
            ["epsilon"] = "ε", ["zeta"] = "ζ", ["eta"] = "η", ["theta"] = "θ",
            ["iota"] = "ι", ["kappa"] = "κ", ["lambda"] = "λ", ["mu"] = "μ",
            ["nu"] = "ν", ["xi"] = "ξ", ["omicron"] = "ο", ["pi"] = "π",
            ["rho"] = "ρ", ["sigma"] = "σ", ["tau"] = "τ", ["upsilon"] = "υ",
            ["phi"] = "φ", ["chi"] = "χ", ["psi"] = "ψ", ["omega"] = "ω",
            ["Alpha"] = "Α", ["Beta"] = "Β", ["Gamma"] = "Γ", ["Delta"] = "Δ",
            ["Theta"] = "Θ", ["Lambda"] = "Λ", ["Pi"] = "Π", ["Sigma"] = "Σ",
            ["Phi"] = "Φ", ["Psi"] = "Ψ", ["Omega"] = "Ω",
        };

        private static readonly HashSet<string> Functions = new(StringComparer.OrdinalIgnoreCase)
            { "sin", "cos", "tan", "cot", "sec", "csc", "log", "ln", "exp", "lim", "min", "max", "deg", "det", "gcd" };

        private static readonly Dictionary<string, string> Operators = new(StringComparer.OrdinalIgnoreCase)
        {
            ["sum"] = "∑", ["prod"] = "∏", ["int"] = "∫",
            ["oo"] = "∞", ["inf"] = "∞", ["pm"] = "±", ["mp"] = "∓",
            ["diff"] = "d", ["dx"] = "dx", ["dy"] = "dy",
        };

        private sealed class Parser
        {
            private readonly List<Token> _t;
            private int _pos;
            public Parser(List<Token> t) => _t = t;
            private Token Peek => _t[_pos];
            private Token Next() => _t[_pos++];
            private bool Eat(Tok k) { if (Peek.Kind == k) { _pos++; return true; } return false; }

            public EqNode? Parse()
            {
                var node = ParseExpr();
                return Peek.Kind == Tok.End ? node : null; // trailing garbage → fail
            }

            private EqNode ParseExpr()
            {
                var items = new List<EqNode> { ParseProd() };
                while (Peek.Kind is Tok.Plus or Tok.Minus or Tok.Eq or Tok.Lt or Tok.Gt or Tok.Comma)
                {
                    var op = Next().Text;
                    items.Add(new EqText(op));
                    items.Add(ParseProd());
                }
                return items.Count == 1 ? items[0] : new EqSeq(items);
            }

            private bool StartsAtom() => Peek.Kind is Tok.Num or Tok.Ident or Tok.LParen or Tok.LBracket
                or Tok.LBrace or Tok.Minus or Tok.Plus or Tok.Other;

            private EqNode ParseProd()
            {
                EqNode node = ParseUnary();
                var pending = new List<EqNode>();
                void Flush()
                {
                    if (pending.Count == 0) return;
                    var items = new List<EqNode> { node };
                    items.AddRange(pending);
                    node = new EqSeq(items);
                    pending.Clear();
                }
                while (true)
                {
                    if (Peek.Kind == Tok.Slash)
                    {
                        Flush();
                        Next();
                        node = new EqFrac(node, ParseUnary());
                    }
                    else if (Peek.Kind == Tok.Star)
                    {
                        Flush();
                        Next();
                        node = new EqSeq(new List<EqNode> { node, new EqText("⋅"), ParseUnary() });
                    }
                    else if (StartsAtom()) pending.Add(ParseUnary());
                    else break;
                }
                Flush();
                return node;
            }

            private EqNode ParseUnary()
            {
                if (Peek.Kind is Tok.Minus or Tok.Plus)
                {
                    var sign = Next().Text;
                    return new EqSeq(new List<EqNode> { new EqText(sign), ParseUnary() });
                }
                return ParseScript();
            }

            private EqNode ParseScript()
            {
                var b = ParseAtom();
                EqNode? sup = null, sub = null;
                while (Peek.Kind is Tok.Caret or Tok.Under)
                {
                    var isSup = Next().Kind == Tok.Caret;
                    var operand = ParseOperand();
                    if (isSup) sup = sup is null ? operand : new EqSeq(new List<EqNode> { sup, operand });
                    else sub = sub is null ? operand : new EqSeq(new List<EqNode> { sub, operand });
                }
                return sup is null && sub is null ? b : new EqScript(b, sup, sub);
            }

            private EqNode ParseOperand()
            {
                if (Peek.Kind == Tok.LBrace) { Next(); var n = ParseExpr(); Eat(Tok.RBrace); return n; }
                if (Peek.Kind == Tok.LParen) return ParseParen();
                return ParseAtom();
            }

            private EqNode ParseAtom()
            {
                var tok = Next();
                switch (tok.Kind)
                {
                    case Tok.Num:
                        return new EqText(tok.Text, false);
                    case Tok.Ident:
                        return IdentNode(tok.Text);
                    case Tok.LParen: return ParseParenAfterOpen('(', ')');
                    case Tok.LBracket: return ParseParenAfterOpen('[', ']');
                    case Tok.LBrace: { var n = ParseExpr(); Eat(Tok.RBrace); return n; }
                    case Tok.Other: return new EqText(tok.Text);
                    default: return new EqText(tok.Text);
                }
            }

            private EqNode ParseParen()
            {
                // '(' already peeked? No — caller consumed. Here consume it.
                Eat(Tok.LParen);
                return ParseParenAfterOpen('(', ')');
            }

            private EqNode ParseParenAfterOpen(char open, char close)
            {
                var inner = ParseExpr();
                if (Peek.Kind == (open == '(' ? Tok.RParen : Tok.RBracket)) Next();
                return new EqParen(inner, open, close);
            }

            private EqNode IdentNode(string name)
            {
                if (Greek.TryGetValue(name, out var g)) return new EqText(g);
                if (Operators.TryGetValue(name, out var sym))
                {
                    if (sym is "∑" or "∏" or "∫") return new EqOp(sym);
                    return new EqText(sym);
                }
                if (Functions.Contains(name))
                {
                    // Function name + optional argument list.
                    var items = new List<EqNode> { new EqText(name, false) };
                    if (Peek.Kind == Tok.LParen)
                    {
                        Next();
                        items.Add(ParseParenAfterOpen('(', ')'));
                    }
                    return items.Count == 1 ? items[0] : new EqSeq(items);
                }
                // Multi-letter identifier → italic variable letters.
                return new EqText(name, true);
            }
        }

        /// <summary>Parse linear math. Returns null on syntax failure.</summary>
        public static EqNode? Parse(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            try { return new Parser(Tokenize(input)).Parse(); }
            catch { return null; }
        }

        /// <summary>
        /// Attached property carrying a plain-text rendering of an equation
        /// InlineUIContainer, used by DOCX/PDF export as a fallback.
        /// </summary>
        public static readonly DependencyProperty LinearTextProperty =
            DependencyProperty.RegisterAttached("LinearText", typeof(string), typeof(EquationService),
                new FrameworkPropertyMetadata(null));

        public static string? GetLinearText(DependencyObject d) => (string?)d.GetValue(LinearTextProperty);
        public static void SetLinearText(DependencyObject d, string? v) => d.SetValue(LinearTextProperty, v);

        /// <summary>Attached properties storing the source AST + font size so visuals can be rebuilt on copy.</summary>
        public static readonly DependencyProperty EquationNodeProperty =
            DependencyProperty.RegisterAttached("EquationNode", typeof(EqNode), typeof(EquationService),
                new FrameworkPropertyMetadata(null));
        public static readonly DependencyProperty EquationFontSizeProperty =
            DependencyProperty.RegisterAttached("EquationFontSize", typeof(double), typeof(EquationService),
                new FrameworkPropertyMetadata(13.0));

        public static EqNode? GetEquationNode(DependencyObject d) => (EqNode?)d.GetValue(EquationNodeProperty);
        public static double GetEquationFontSize(DependencyObject d) => (double)d.GetValue(EquationFontSizeProperty);

        /// <summary>Rebuild the WPF visual for a fraction/radical node (null for other node kinds).</summary>
        public static FrameworkElement? BuildVisual(EqNode node, double fontSize) => node switch
        {
            EqFrac f => FractionVisual(f, fontSize),
            EqSqrt r => SqrtVisual(r, fontSize),
            _ => null,
        };

        /// <summary>Reconstruct readable linear text from an AST (for export fallback).</summary>
        public static string Linearize(EqNode node) => node switch
        {
            EqText t => t.Text,
            EqSeq s => string.Concat(s.Items.Select(Linearize)),
            EqParen p => $"{p.Open}{Linearize(p.Inner)}{p.Close}",
            EqScript sc =>
                Linearize(sc.Base)
                + (sc.Sup is not null ? $"^{Linearize(sc.Sup)}" : "")
                + (sc.Sub is not null ? $"_{Linearize(sc.Sub)}" : ""),
            EqOp op => op.Glyph
                + (op.Sup is not null ? $"^{Linearize(op.Sup)}" : "")
                + (op.Sub is not null ? $"_{Linearize(op.Sub)}" : ""),
            EqFrac f => $"({Linearize(f.Num)})/({Linearize(f.Den)})",
            EqSqrt r => $"sqrt({Linearize(r.Radicand)})",
            _ => "",
        };

        // ---------- Renderer ----------
        private const string MathFont = "Cambria Math";

        /// <summary>Render an equation node to FlowDocument inlines.</summary>
        public static List<Inline> Render(EqNode node, double fontSize = 13)
        {
            var list = new List<Inline>();
            RenderInto(node, list, fontSize);
            return list;
        }

        private static void RenderInto(EqNode node, List<Inline> into, double fontSize)
        {
            switch (node)
            {
                case EqText t:
                    into.Add(new Run(t.Text)
                    {
                        FontFamily = new FontFamily(MathFont),
                        FontStyle = t.Italic ? FontStyles.Italic : FontStyles.Normal,
                        FontSize = fontSize,
                    });
                    break;
                case EqSeq s:
                    foreach (var item in s.Items) RenderInto(item, into, fontSize);
                    break;
                case EqParen p:
                    into.Add(TextRun(p.Open.ToString(), fontSize, false));
                    RenderInto(p.Inner, into, fontSize);
                    into.Add(TextRun(p.Close.ToString(), fontSize, false));
                    break;
                case EqScript sc:
                    RenderInto(sc.Base, into, fontSize);
                    if (sc.Sup is not null) into.AddRange(ScriptInlines(sc.Sup, fontSize, true));
                    if (sc.Sub is not null) into.AddRange(ScriptInlines(sc.Sub, fontSize, false));
                    break;
                case EqOp op:
                    into.Add(new Run(op.Glyph)
                    {
                        FontFamily = new FontFamily(MathFont),
                        FontSize = fontSize * 1.3,
                    });
                    if (op.Sup is not null) into.AddRange(ScriptInlines(op.Sup, fontSize, true));
                    if (op.Sub is not null) into.AddRange(ScriptInlines(op.Sub, fontSize, false));
                    break;
                case EqFrac f:
                    into.Add(VisualContainer(FractionVisual(f, fontSize), f, fontSize));
                    break;
                case EqSqrt r:
                    into.Add(VisualContainer(SqrtVisual(r, fontSize), r, fontSize));
                    break;
            }
        }

        private static Run TextRun(string text, double fontSize, bool italic) => new(text)
        {
            FontFamily = new FontFamily(MathFont),
            FontStyle = italic ? FontStyles.Italic : FontStyles.Normal,
            FontSize = fontSize,
        };

        private static List<Inline> ScriptInlines(EqNode node, double fontSize, bool sup)
        {
            var rendered = Render(node, fontSize * 0.65);
            foreach (var inline in rendered)
            {
                if (inline is Run r)
                {
                    r.BaselineAlignment = sup ? BaselineAlignment.Superscript : BaselineAlignment.Subscript;
                }
            }
            return rendered;
        }

        private static InlineUIContainer VisualContainer(FrameworkElement visual, EqNode node, double fontSize)
        {
            var c = new InlineUIContainer(visual);
            SetLinearText(c, Linearize(node));
            c.SetValue(EquationNodeProperty, node);
            c.SetValue(EquationFontSizeProperty, fontSize);
            return c;
        }

        private static FrameworkElement FractionVisual(EqFrac f, double fontSize)
        {
            var num = new TextBlock { TextAlignment = TextAlignment.Center };
            foreach (var i in Render(f.Num, fontSize)) num.Inlines.Add(Clone(i));
            var den = new TextBlock { TextAlignment = TextAlignment.Center };
            foreach (var i in Render(f.Den, fontSize)) den.Inlines.Add(Clone(i));

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(num, 0); Grid.SetRow(den, 2);
            var bar = new Border
            {
                Height = Math.Max(1, fontSize / 14),
                Background = Brushes.Black,
                Margin = new Thickness(0, 1, 0, 1),
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            Grid.SetRow(bar, 1);
            grid.Children.Add(num); grid.Children.Add(bar); grid.Children.Add(den);
            return grid;
        }

        private static FrameworkElement SqrtVisual(EqSqrt r, double fontSize)
        {
            var radicand = new TextBlock();
            foreach (var i in Render(r.Radicand, fontSize)) radicand.Inlines.Add(Clone(i));

            var inner = new Grid();
            inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var vinculum = new Border
            {
                Height = Math.Max(1, fontSize / 14),
                Background = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            Grid.SetRow(radicand, 1);
            inner.Children.Add(vinculum);
            inner.Children.Add(radicand);

            var outer = new Grid();
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var glyph = new TextBlock
            {
                Text = "√",
                FontFamily = new FontFamily(MathFont),
                FontSize = fontSize * 1.4,
                VerticalAlignment = VerticalAlignment.Stretch,
            };
            Grid.SetColumn(inner, 1);
            outer.Children.Add(glyph);
            outer.Children.Add(inner);
            return outer;
        }

        /// <summary>Clone an inline for re-use inside a visual container.</summary>
        private static Inline Clone(Inline source) => source switch
        {
            Run r => new Run(r.Text)
            {
                FontFamily = r.FontFamily, FontSize = r.FontSize, FontStyle = r.FontStyle,
                FontWeight = r.FontWeight, Foreground = r.Foreground, Background = r.Background,
                BaselineAlignment = r.BaselineAlignment,
            },
            LineBreak => new LineBreak(),
            _ => new Run(""),
        };
    }
}
