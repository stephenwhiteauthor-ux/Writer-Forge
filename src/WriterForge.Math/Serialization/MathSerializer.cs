using System.Globalization;
using System.Text;
using WFMath.Model;

namespace WFMath.Serialization
{
    /// <summary>
    /// WriterForge math format — a compact S-expression tree serialization.
    /// This is the engine's own format: no LaTeX, no atoms, no external spec.
    /// Example: row(text("x",i) script(sup=text("2",u)) frac(n=row(text("a",i)) d=row(text("b",i))))
    /// </summary>
    public static class MathSerializer
    {
        public static string Write(MathNode? node)
        {
            if (node is null) return "null";
            var sb = new StringBuilder();
            WriteNode(sb, node);
            return sb.ToString();
        }

        private static void WriteNode(StringBuilder sb, MathNode n)
        {
            switch (n)
            {
                case MathRow r:
                    sb.Append("row(");
                    foreach (var i in r.Items) WriteNode(sb, i);
                    sb.Append(')');
                    break;
                case MathText t:
                    sb.Append("text(").Append(Quote(t.Text)).Append(',').Append(t.Kind switch
                    {
                        MathTextKind.Italic => 'i',
                        MathTextKind.Bold => 'b',
                        _ => 'u',
                    }).Append(')');
                    break;
                case MathPlaceholder p:
                    sb.Append("ph(");
                    if (p.Hint is { } h) sb.Append(Quote(h));
                    sb.Append(')');
                    break;
                case MathFraction f:
                    sb.Append("frac(").Append(f.Style switch
                    {
                        FractionStyle.Skewed => 's',
                        FractionStyle.Linear => 'l',
                        _ => 'k',
                    }).Append(',');
                    WriteNode(sb, f.Num); sb.Append(','); WriteNode(sb, f.Den); sb.Append(')');
                    break;
                case MathScript s:
                    sb.Append("script(").Append(s.Layout switch
                    {
                        ScriptLayout.Super => 'S',
                        ScriptLayout.Sub => 'b',
                        _ => 'B',
                    }).Append(',');
                    WriteNode(sb, s.Base); sb.Append(',');
                    if (s.Sup is { } sup) WriteNode(sb, sup); else sb.Append('-');
                    sb.Append(',');
                    if (s.Sub is { } sub) WriteNode(sb, sub); else sb.Append('-');
                    sb.Append(')');
                    break;
                case MathRadical rd:
                    sb.Append("rad(");
                    if (rd.Degree is { } dg) WriteNode(sb, dg); else sb.Append('-');
                    sb.Append(','); WriteNode(sb, rd.Radicand); sb.Append(')');
                    break;
                case MathDelimiter d:
                    sb.Append("delim(").Append(Quote(d.Left)).Append(',').Append(Quote(d.Right))
                        .Append(',').Append(d.LeftVisible ? '1' : '0').Append(d.RightVisible ? '1' : '0').Append(',');
                    WriteNode(sb, d.Body); sb.Append(')');
                    break;
                case MathAccent a:
                    sb.Append("accent(").Append(Quote(a.Accent)).Append(',');
                    WriteNode(sb, a.Base); sb.Append(')');
                    break;
                case MathUnderOver uo:
                    sb.Append("underover(");
                    WriteNode(sb, uo.Base); sb.Append(',');
                    if (uo.Over is { } ov) WriteNode(sb, ov); else sb.Append('-');
                    sb.Append(',');
                    if (uo.Under is { } un) WriteNode(sb, un); else sb.Append('-');
                    sb.Append(')');
                    break;
                case MathBoxed b:
                    sb.Append("boxed(").Append((int)b.Kind).Append(',');
                    WriteNode(sb, b.Body); sb.Append(')');
                    break;
                case MathLogicGate g:
                    sb.Append("gate(").Append((int)g.Kind).Append(')');
                    break;
                case MathCircuit c:
                    sb.Append("circuit(").Append(Quote(c.Expression)).Append(',')
                        .Append(Quote(c.Style)).Append(',').Append(Quote(c.InputValues)).Append(')');
                    break;
                case MathMatrix m:
                    sb.Append("matrix(").Append(m.Rows).Append(',').Append(m.Cols)
                        .Append(',').Append(m.HasFences ? '1' : '0')
                        .Append(Quote(m.LeftFence)).Append(Quote(m.RightFence))
                        .Append(',').Append(m.HDividerAfter).Append(',').Append(m.VDividerAfter).Append('(');
                    for (var r = 0; r < m.Rows; r++)
                        for (var c = 0; c < m.Cols; c++)
                            WriteNode(sb, m.Cell(r, c));
                    sb.Append("))");
                    break;
                default:
                    sb.Append("row()");
                    break;
            }
        }

            private static string Quote(string s)
            {
                var sb = new StringBuilder("\"");
                foreach (var ch in s)
                {
                    switch (ch)
                    {
                        case '\\': sb.Append("\\\\"); break;
                        case '"': sb.Append("\\\""); break;
                        case '\n': sb.Append("\\n"); break;
                        default: sb.Append(ch); break;
                    }
                }
                return sb.Append('"').ToString();
            }

        // ---------------- parser ----------------

        public static MathNode Parse(string s)
        {
            var p = new Parser(s);
            var node = p.ParseNode();
            p.SkipWs();
            return node ?? new MathRow();
        }

        private sealed class Parser
        {
            private readonly string _s;
            private int _i;
            public Parser(string s) { _s = s; }

            public void SkipWs() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }
            private bool Eof => _i >= _s.Length;
            private char Peek() => Eof ? '\0' : _s[_i];
            private bool Eat(char c) { SkipWs(); if (Peek() == c) { _i++; return true; } return false; }
            private void Expect(char c) { if (!Eat(c)) throw new FormatException($"expected '{c}' at {_i}"); }

            private string Ident()
            {
                SkipWs();
                var start = _i;
                while (!Eof && (char.IsLetterOrDigit(Peek()) || Peek() == '_')) _i++;
                if (_i == start) throw new FormatException($"expected identifier at {_i}");
                return _s[start.._i];
            }

            private string Quoted()
            {
                SkipWs();
                Expect('"');
                var sb = new StringBuilder();
                while (!Eof && Peek() != '"')
                {
                    var ch = _s[_i++];
                    if (ch == '\\' && !Eof)
                    {
                        var e = _s[_i++];
                        sb.Append(e switch { 'n' => '\n', 't' => '\t', _ => e });
                    }
                    else sb.Append(ch);
                }
                Expect('"');
                return sb.ToString();
            }

            private int Int()
            {
                SkipWs();
                var start = _i;
                if (Peek() == '-') _i++;
                while (!Eof && char.IsDigit(Peek())) _i++;
                return int.Parse(_s[start.._i], CultureInfo.InvariantCulture);
            }

            public MathNode? ParseNode()
            {
                SkipWs();
                var id = Ident();
                return id switch
                {
                    "row" => ParseRow(),
                    "text" => ParseText(),
                    "ph" => ParsePlaceholder(),
                    "frac" => ParseFraction(),
                    "script" => ParseScript(),
                    "rad" => ParseRadical(),
                    "delim" => ParseDelimiter(),
                    "accent" => ParseAccent(),
                    "underover" => ParseUnderOver(),
                    "boxed" => ParseBoxed(),
                    "gate" => ParseGate(),
                    "circuit" => ParseCircuit(),
                    "matrix" => ParseMatrix(),
                    "null" => null,
                    _ => new MathRow(),
                };
            }

            private MathRow ParseRow()
            {
                var r = new MathRow();
                Expect('(');
                while (!Eat(')'))
                {
                    var n = ParseNode();
                    if (n is not null) r.Add(n);
                }
                return r;
            }

            private MathText ParseText()
            {
                Expect('(');
                var s = Quoted();
                Expect(',');
                var k = Peek(); _i++;
                Expect(')');
                return new MathText(s, k switch
                {
                    'i' => MathTextKind.Italic,
                    'b' => MathTextKind.Bold,
                    _ => MathTextKind.Upright,
                });
            }

            private MathPlaceholder ParsePlaceholder()
            {
                Expect('(');
                string? hint = null;
                SkipWs();
                if (Peek() == '"') hint = Quoted();
                Expect(')');
                return new MathPlaceholder { Hint = hint };
            }

            private MathNode? OptNode()
            {
                SkipWs();
                if (Eat('-')) return null;
                return ParseNode();
            }

            private MathFraction ParseFraction()
            {
                Expect('(');
                var styleCh = Peek(); _i++;
                Expect(',');
                var num = ParseNode() ?? new MathRow();
                Expect(',');
                var den = ParseNode() ?? new MathRow();
                Expect(')');
                return new MathFraction
                {
                    Style = styleCh switch
                    {
                        's' => FractionStyle.Skewed,
                        'l' => FractionStyle.Linear,
                        _ => FractionStyle.Stacked,
                    },
                    Num = num, Den = den,
                };
            }

            private MathScript ParseScript()
            {
                Expect('(');
                var layCh = Peek(); _i++;
                Expect(',');
                var b = ParseNode() ?? new MathRow();
                Expect(',');
                var sup = OptNode();
                Expect(',');
                var sub = OptNode();
                Expect(')');
                return new MathScript
                {
                    Layout = layCh switch
                    {
                        'S' => ScriptLayout.Super,
                        'b' => ScriptLayout.Sub,
                        _ => ScriptLayout.SuperSub,
                    },
                    Base = b, Sup = sup, Sub = sub,
                };
            }

            private MathRadical ParseRadical()
            {
                Expect('(');
                var deg = OptNode();
                Expect(',');
                var body = ParseNode() ?? new MathRow();
                Expect(')');
                return new MathRadical { Degree = deg, Radicand = body };
            }

            private MathDelimiter ParseDelimiter()
            {
                Expect('(');
                var l = Quoted();
                Expect(',');
                var r = Quoted();
                Expect(',');
                var lv = Peek() == '1'; _i++;
                var rv = Peek() == '1'; _i++;
                Expect(',');
                var body = ParseNode() ?? new MathRow();
                Expect(')');
                return new MathDelimiter { Left = l, Right = r, LeftVisible = lv, RightVisible = rv, Body = body };
            }

            private MathAccent ParseAccent()
            {
                Expect('(');
                var a = Quoted();
                Expect(',');
                var b = ParseNode() ?? new MathRow();
                Expect(')');
                return new MathAccent { Accent = a, Base = b };
            }

            private MathUnderOver ParseUnderOver()
            {
                Expect('(');
                var b = ParseNode() ?? new MathRow();
                Expect(',');
                var o = OptNode();
                Expect(',');
                var u = OptNode();
                Expect(')');
                return new MathUnderOver { Base = b, Over = o, Under = u };
            }

            private MathBoxed ParseBoxed()
            {
                Expect('(');
                var kind = (MathBoxed.BoxKind)Int();
                Expect(',');
                var body = ParseNode() ?? new MathRow();
                Expect(')');
                return new MathBoxed { Kind = kind, Body = body };
            }

            private MathLogicGate ParseGate()
            {
                Expect('(');
                var kind = (LogicGateKind)Int();
                Expect(')');
                return new MathLogicGate { Kind = kind };
            }

            private MathCircuit ParseCircuit()
            {
                Expect('(');
                var expr = Quoted();
                Expect(',');
                var style = Quoted();
                string inputs = "";
                SkipWs();
                if (Eat(',')) inputs = Quoted();
                Expect(')');
                return new MathCircuit { Expression = expr, Style = style, InputValues = inputs };
            }

            private MathMatrix ParseMatrix()
            {
                Expect('(');
                var rows = Int();
                Expect(',');
                var cols = Int();
                Expect(',');
                var fences = Peek() == '1'; _i++;
                var lf = Quoted();
                var rf = Quoted();
                Expect(',');
                var hd = Int();
                Expect(',');
                var vd = Int();
                Expect('(');
                var m = MathMatrix.Create(rows, cols);
                m.HasFences = fences;
                m.LeftFence = lf; m.RightFence = rf;
                m.HDividerAfter = hd; m.VDividerAfter = vd;
                for (var r = 0; r < rows; r++)
                    for (var c = 0; c < cols; c++)
                    {
                        var cellNode = ParseNode() ?? new MathRow();
                        var cell = m.Cell(r, c);
                        if (cellNode is MathRow cr) foreach (var it in cr.Items) cell.Add(it);
                        else cell.Add(cellNode);
                    }
                Expect(')');
                Expect(')');
                return m;
            }
        }
    }
}
