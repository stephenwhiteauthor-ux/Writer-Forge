using System.Windows;
using System.Windows.Media;
using WFMath.Rendering;

namespace WFMath.Model
{
    /// <summary>
    /// A logic-gate schematic rendered from a Boolean expression — the new
    /// engine's port of the classic expression → netlist → auto-layout →
    /// vector-gates pipeline. Atomic node (no editable children); the
    /// expression string is the persisted payload.
    /// Expression syntax: AND OR XOR XNOR NAND NOR NOT BUF, infix or
    /// function-style AND(a,b); "Q = expr" labels the output; A' negates a pin.
    /// </summary>
    public class MathCircuit : MathNode
    {
        public string Expression { get; set; } = "";
        /// <summary>"distinctive" (ANSI shapes) or "iec" (rectangles).</summary>
        public string Style { get; set; } = "distinctive";
        /// <summary>Simulation inputs, e.g. "A=0,B=1" — names absent here are
        /// unknown (shown as unset). Persisted with the document.</summary>
        public string InputValues { get; set; } = "";

        public override IEnumerable<MathNode> Children() => Enumerable.Empty<MathNode>();

        // ---------------- expression AST ----------------

        private abstract class Node
        {
            public readonly List<Node> Inputs = new();
            public int Column;
        }

        private sealed class Input : Node { public required string Name; public bool Negated; }
        private sealed class Gate : Node { public required string Type; }

        private sealed class Parser
        {
            private readonly string _s;
            private int _i;
            public string? OutputLabel;

            public Parser(string s) { _s = s; }
            public bool AtEnd() { Ws(); return _i >= _s.Length; }
            public string Rest() => _s[_i..];

            private char Peek => _i < _s.Length ? _s[_i] : '\0';
            private void Ws() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }
            private bool Eat(char c) { Ws(); if (Peek == c) { _i++; return true; } return false; }
            private bool EatWord(string w)
            {
                Ws();
                if (_i + w.Length <= _s.Length &&
                    string.Compare(_s, _i, w, 0, w.Length, StringComparison.OrdinalIgnoreCase) == 0 &&
                    (_i + w.Length >= _s.Length || !char.IsLetterOrDigit(_s[_i + w.Length])))
                { _i += w.Length; return true; }
                return false;
            }
            private string Ident()
            {
                Ws();
                var st = _i;
                while (_i < _s.Length && (char.IsLetterOrDigit(_s[_i]) || _s[_i] is '_' or '\'' or '′')) _i++;
                return _s[st.._i];
            }

            public Node? Parse()
            {
                Ws();
                var save = _i;
                var id = Ident();
                Ws();
                if (id.Length > 0 && Peek == '=')
                {
                    _i++;
                    OutputLabel = id;
                    Ws();
                }
                else _i = save;
                return OrExpr();
            }

            private Node? OrExpr()
            {
                var l = XorExpr();
                if (l is null) return null;
                while (true)
                {
                    var op = EatOp("OR", "NOR");
                    if (op is null) break;
                    var r = XorExpr();
                    if (r is null) break;
                    l = Bin(op == "OR" ? "or" : "nor", l, r);
                }
                return l;
            }

            private Node? XorExpr()
            {
                var l = AndExpr();
                if (l is null) return null;
                while (true)
                {
                    var op = EatOp("XOR", "XNOR");
                    if (op is null) break;
                    var r = AndExpr();
                    if (r is null) break;
                    l = Bin(op == "XOR" ? "xor" : "xnor", l, r);
                }
                return l;
            }

            private Node? AndExpr()
            {
                var l = NotExpr();
                if (l is null) return null;
                while (true)
                {
                    Ws();
                    var op = EatOp("AND", "NAND");
                    if (op is not null)
                    {
                        var r = NotExpr();
                        if (r is null) break;
                        l = Bin(op == "AND" ? "and" : "nand", l, r);
                    }
                    else if (StartsPrimary()) { var r = NotExpr(); if (r is null) break; l = Bin("and", l, r); }
                    else break;
                }
                return l;
            }

            private string? EatOp(params string[] words)
            {
                foreach (var w in words)
                    if (EatWord(w)) return w;
                return null;
            }

            private bool StartsPrimary()
            {
                Ws();
                if (Peek is '(' or '!') return true;
                var save = _i;
                var id = Ident();
                var ok = id.Length > 0 && id.ToUpperInvariant() is not ("AND" or "OR" or "XOR" or "XNOR" or "NAND" or "NOR" or "NOT" or "BUF" or "BUFFER");
                _i = save;
                return ok;
            }

            private Node? NotExpr()
            {
                Ws();
                if (EatWord("NOT") || Eat('!'))
                {
                    var inner = NotExpr();
                    if (inner is null) return null;
                    return Un("not", inner);
                }
                return Primary();
            }

            private Node? Primary()
            {
                Ws();
                if (Eat('('))
                {
                    var e = OrExpr();
                    Eat(')');
                    return e;
                }
                var id = Ident();
                if (id.Length == 0) return null;
                Ws();
                if (Peek == '(')
                {
                    _i++;
                    var args = new List<Node>();
                    while (true)
                    {
                        var a = OrExpr();
                        if (a is not null) args.Add(a);
                        Ws();
                        if (Eat(',')) continue;
                        Eat(')');
                        break;
                    }
                    var up = id.ToUpperInvariant();
                    var type = up switch
                    {
                        "AND" => "and", "OR" => "or", "XOR" => "xor", "XNOR" => "xnor",
                        "NAND" => "nand", "NOR" => "nor", "NOT" => "not",
                        "BUF" or "BUFFER" => "buf", _ => "and",
                    };
                    var g = new Gate { Type = type };
                    foreach (var a in args) g.Inputs.Add(a);
                    return g;
                }
                var neg = false;
                while (id.Length > 0 && id[^1] is '\'' or '′') { neg = !neg; id = id[..^1]; }
                if (id.Length == 0) return null;
                var uname = id.ToUpperInvariant();
                if (uname is "TRUE") id = "1";
                else if (uname is "FALSE") id = "0";
                return new Input { Name = id, Negated = neg };
            }

            private static Node Bin(string t, Node l, Node r)
            {
                var g = new Gate { Type = t };
                g.Inputs.Add(l); g.Inputs.Add(r);
                return g;
            }
            private static Node Un(string t, Node inner)
            {
                var g = new Gate { Type = t };
                g.Inputs.Add(inner);
                return g;
            }
        }

        // ---------------- layout ----------------

        private const double GateW = 46, GateH = 34, InputH = 18, ColGap = 56, RowGap = 14, PadX = 8, PadY = 8;

        private sealed class Placed
        {
            public Node Node = null!;
            public double CX, CY, BoxX, PinX, LabelX, InY0, InDy;
            public bool IsInput;
            public string? Label;
        }

        /// <summary>Diagram geometry is authored in px at a 14px base font;
        /// everything scales with the node's FontSize.</summary>
        private static double K(MathRenderContext ctx) => ctx.FontSize / 14.0;

        private static FormattedText Ft(MathRenderContext ctx, string s, double size, Brush? brush = null) =>
            ctx.Text(s, MathTextKind.Upright, size * K(ctx), brush);

        private static Node? ParseExpr(string expr)
        {
            try { return new Parser(expr).Parse(); }
            catch { return null; }
        }

        /// <summary>Null when the expression fully parses, else a user-facing error.</summary>
        public static string? Check(string expr)
        {
            Parser p;
            Node? n;
            try { p = new Parser(expr); n = p.Parse(); }
            catch { return "Could not parse expression"; }
            if (n is null) return "Empty expression";
            if (!p.AtEnd())
            {
                var rest = p.Rest().Trim();
                return $"Unexpected text: '{(rest.Length > 24 ? rest[..24] + "…" : rest)}'";
            }
            return null;
        }

        // ---------------- simulation ----------------

        /// <summary>Distinct input names used by the expression, in order of
        /// first appearance (constants 0/1 excluded).</summary>
        public static IReadOnlyList<string> InputNames(string expr)
        {
            var root = ParseExpr(expr);
            if (root is null) return Array.Empty<string>();
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Walk(Node n)
            {
                if (n is Input i && i.Name is not ("0" or "1") && seen.Add(i.Name))
                    names.Add(i.Name);
                foreach (var c in n.Inputs) Walk(c);
            }
            Walk(root);
            return names;
        }

        /// <summary>Parse <see cref="InputValues"/> ("A=0,B=1") into a lookup.</summary>
        public Dictionary<string, bool> ParseInputValues()
        {
            var d = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in InputValues.Split(',', StringSplitOptions.TrimEntries))
            {
                var kv = part.Split('=', StringSplitOptions.TrimEntries);
                if (kv.Length == 2 && kv[0].Length > 0 && kv[1] is "0" or "1")
                    d[kv[0]] = kv[1] == "1";
            }
            return d;
        }

        /// <summary>Evaluate the circuit with the current input values.
        /// Returns null when the result depends on an unset input.</summary>
        public bool? Evaluate() => Evaluate(ParseInputValues());

        public bool? Evaluate(IReadOnlyDictionary<string, bool> vals)
        {
            var root = ParseExpr(Expression);
            if (root is null) return null;
            return EvalNode(root, vals, new Dictionary<Node, bool?>());
        }

        /// <summary>Per-node values for badge rendering. Keys are the canonical
        /// AST nodes produced by <see cref="Layout"/>.</summary>
        private Dictionary<Node, bool?> EvalAll(Node root, IReadOnlyDictionary<string, bool> vals)
        {
            var memo = new Dictionary<Node, bool?>();
            EvalNode(root, vals, memo);
            return memo;
        }

        private static bool? EvalNode(Node n, IReadOnlyDictionary<string, bool> vals, Dictionary<Node, bool?> memo)
        {
            if (memo.TryGetValue(n, out var cached)) return cached;
            bool? r = n switch
            {
                Input i => i.Name switch
                {
                    "1" => true,
                    "0" => false,
                    _ => vals.TryGetValue(i.Name, out var b) ? (i.Negated ? !b : b) : (bool?)null,
                },
                Gate g => EvalGate(g, vals, memo),
                _ => null,
            };
            memo[n] = r;
            return r;
        }

        private static bool? EvalGate(Gate g, IReadOnlyDictionary<string, bool> vals, Dictionary<Node, bool?> memo)
        {
            var ins = g.Inputs.Select(i => EvalNode(i, vals, memo)).ToList();
            bool? And()
            {
                if (ins.Any(v => v == false)) return false;
                return ins.All(v => v == true) ? true : (bool?)null;
            }
            bool? Or()
            {
                if (ins.Any(v => v == true)) return true;
                return ins.All(v => v == false) ? false : (bool?)null;
            }
            bool? Xor()
            {
                if (ins.Any(v => v is null)) return null;
                return ins.Count(v => v == true) % 2 == 1;
            }
            bool? Res(bool? v) => v is null ? null : !v;
            return g.Type switch
            {
                "and" => And(),
                "or" => Or(),
                "xor" => Xor(),
                "nand" => Res(And()),
                "nor" => Res(Or()),
                "xnor" => Res(Xor()),
                "not" => ins.Count > 0 && EvalNode(g.Inputs[0], vals, memo) is { } v ? !v : null,
                "buf" => ins.Count > 0 ? ins[0] : null,
                _ => null,
            };
        }

        private static (List<Placed> nodes, Size size) Layout(Node root, MathRenderContext ctx)
        {
            var canon = new Dictionary<string, Input>(StringComparer.OrdinalIgnoreCase);
            Node Canon(Node n)
            {
                if (n is Input i)
                {
                    if (!canon.TryGetValue(i.Name, out var c)) canon[i.Name] = c = i;
                    return c;
                }
                if (n is Gate g)
                    for (var k = 0; k < g.Inputs.Count; k++) g.Inputs[k] = Canon(g.Inputs[k]);
                return n;
            }
            root = Canon(root);

            int Col(Node n) => n switch
            {
                Input => 0,
                Gate g => g.Inputs.Count == 0 ? 1 : 1 + g.Inputs.Max(Col),
                _ => 0,
            };
            var maxCol = Col(root);

            var byCol = new Dictionary<int, List<Node>>();
            void Gather(Node n)
            {
                n.Column = Col(n);
                if (!byCol.TryGetValue(n.Column, out var l)) byCol[n.Column] = l = new List<Node>();
                if (!l.Contains(n)) l.Add(n);
                if (n is Gate) foreach (var i in n.Inputs) Gather(i);
            }
            Gather(root);

            var leafNodes = canon.Values.ToList();
            var leafY = new Dictionary<Input, double>();
            for (var i = 0; i < leafNodes.Count; i++)
                leafY[leafNodes[i]] = PadY + i * (InputH + RowGap) + InputH / 2;

            var outY = new Dictionary<Node, double>();
            foreach (var kv in leafY) outY[kv.Key] = kv.Value;

            for (var c = 1; c <= maxCol; c++)
            {
                if (!byCol.TryGetValue(c, out var nodes)) continue;
                var pref = nodes.Select(n =>
                {
                    var ins = ((Gate)n).Inputs;
                    return ins.Count == 0 ? PadY + GateH / 2 : ins.Average(i => outY[i]);
                }).ToList();
                var order = nodes.Select((n, idx) => (n, idx)).OrderBy(t => pref[t.idx]).ToList();
                var prev = double.MinValue;
                foreach (var (n, idx) in order)
                {
                    var want = Math.Max(pref[idx], prev + GateH + RowGap);
                    outY[n] = want;
                    prev = want;
                }
            }

            // label widths in layout px: measure at base font then unscale
            var labelW = leafNodes.Count > 0
                ? leafNodes.Max(i => ctx.Text(i.Name, MathTextKind.Upright, 14 * 0.55 * K(ctx)).Width / K(ctx))
                : 0;
            var slotW = labelW + 14;
            double ColX(int c) => c == 0 ? PadX
                : PadX + slotW + ColGap + (c - 1) * (GateW + ColGap);

            var placed = new List<Placed>();
            double maxY = 0, maxX = PadX + (maxCol == 0 ? slotW : 0);
            foreach (var col in byCol.Keys.OrderBy(k => k))
            {
                foreach (var n in byCol[col])
                {
                    var cy = outY[n];
                    maxY = Math.Max(maxY, cy + (n is Gate ? GateH / 2 : InputH / 2));
                    if (n is Gate g)
                    {
                        var x = ColX(col);
                        var k = Math.Max(1, g.Inputs.Count);
                        placed.Add(new Placed
                        {
                            Node = n, CX = x + GateW / 2, CY = cy, BoxX = x,
                            InY0 = cy - (k - 1) * 9, InDy = k > 1 ? 18.0 / (k - 1) : 0,
                        });
                        maxX = Math.Max(maxX, x + GateW + (Negated(g) ? BubbleR * 2 + 8 : 0));
                    }
                    else
                    {
                        var i = (Input)n;
                        placed.Add(new Placed
                        {
                            Node = n, CX = PadX + slotW / 2, CY = cy, IsInput = true,
                            Label = i.Name, LabelX = PadX + 2, PinX = PadX + slotW - 7,
                        });
                    }
                }
            }
            return (placed, new Size(maxX + PadX, maxY + PadY));
        }

        private Size PxSize(MathRenderContext ctx)
        {
            var root = ParseExpr(Expression);
            if (root is null)
            {
                var w = ctx.Text(Expression, MathTextKind.Upright, ctx.FontSize * 0.8).Width / K(ctx);
                return new Size(w + 8, 14 * 1.2);
            }
            var (_, size) = Layout(root, ctx);
            var eq = Expression.IndexOf('=');
            if (eq > 0 && Expression[..eq].Trim().Length > 0)
                size.Width += ctx.Text(Expression[..eq].Trim(), MathTextKind.Upright, ctx.FontSize * 0.7).Width / K(ctx) + 20;
            return size;
        }

        public override Size Measure(MathRenderContext ctx)
        {
            var px = PxSize(ctx);
            var k = K(ctx);
            var w = px.Width * k;
            var h = px.Height * k;
            Baseline = h * 0.55;
            return new Size(w + ctx.FontSize * 0.15, h + ctx.FontSize * 0.2);
        }

        public override void Render(DrawingContext dc, MathRenderContext ctx, double x, double y)
        {
            var k = K(ctx);
            var px = PxSize(ctx);
            // centre the diagram vertically on the baseline
            var dy = y + Baseline - px.Height * k * 0.55;
            dc.PushTransform(new TranslateTransform(x, dy));
            dc.PushTransform(new ScaleTransform(k, k));
            DrawDiagram(dc, ctx, px);
            dc.Pop();
            dc.Pop();
        }

        private void DrawDiagram(DrawingContext dc, MathRenderContext ctx, Size pxSize)
        {
            var root = ParseExpr(Expression);
            if (root is null)
            {
                var ft = Ft(ctx, Expression, 14 * 0.8, new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)));
                dc.DrawText(ft, new Point(4, 4));
                return;
            }
            var (nodes, _) = Layout(root, ctx);
            var ink = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26));
            var pen = new Pen(ink, 1.1);
            pen.Freeze();
            var iec = Style == "iec";

            // simulation values — root is canonicalised by Layout, so memo
            // keys match the node objects in `nodes`
            var values = EvalAll(root, ParseInputValues());
            var pen1 = new Pen(new SolidColorBrush(Color.FromRgb(0x1E, 0x7A, 0x46)), 1.4); pen1.Freeze();
            var pen0 = new Pen(new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26)), 1.1); pen0.Freeze();
            var penU = new Pen(new SolidColorBrush(Color.FromRgb(0xBB, 0xBB, 0xBB)), 1.0) { DashStyle = DashStyles.Dash }; penU.Freeze();
            Pen WirePen(Node n) => values.TryGetValue(n, out var v) ? v == true ? pen1 : v == false ? pen0 : penU : pen0;

            var fanout = new Dictionary<Node, int>();
            foreach (var p in nodes.Where(p => !p.IsInput))
                foreach (var inp in ((Gate)p.Node).Inputs)
                    fanout[inp] = fanout.TryGetValue(inp, out var c) ? c + 1 : 1;

            foreach (var p in nodes.Where(p => !p.IsInput))
            {
                var g = (Gate)p.Node;
                for (var i = 0; i < g.Inputs.Count; i++)
                {
                    var child = g.Inputs[i];
                    var childPlaced = nodes.FirstOrDefault(q => ReferenceEquals(q.Node, child));
                    if (childPlaced is null) continue;
                    var sx = childPlaced.IsInput ? childPlaced.PinX
                        : childPlaced.BoxX + GateW + (childPlaced.Node is Gate cg && Negated(cg) ? BubbleR * 2 + 4 : 6);
                    var negPin = child is Input { Negated: true };
                    var tx = p.BoxX - (negPin ? BubbleR + 4.5 : 0);
                    var ty = p.InY0 + i * p.InDy;
                    var sy = childPlaced.CY;
                    var jog = sx + Math.Min(18, Math.Max(6, (tx - sx) * 0.35));
                    var wpen = WirePen(child);
                    dc.DrawLine(wpen, new Point(sx, sy), new Point(jog, sy));
                    dc.DrawLine(wpen, new Point(jog, sy), new Point(jog, ty));
                    dc.DrawLine(wpen, new Point(jog, ty), new Point(tx, ty));
                    if (fanout.TryGetValue(child, out var uses) && uses > 1)
                        dc.DrawEllipse(ink, null, new Point(sx, sy), 2, 2);
                }
            }

            var eq = Expression.IndexOf('=');
            if (eq > 0)
            {
                var lbl = Expression[..eq].Trim();
                if (lbl.Length > 0)
                {
                    var rootPlaced = nodes.First(q => ReferenceEquals(q.Node, root));
                    var lx = rootPlaced.IsInput ? rootPlaced.PinX + 10
                        : rootPlaced.BoxX + GateW + (root is Gate rg && Negated(rg) ? BubbleR * 2 + 10 : 12);
                    var ft = Ft(ctx, lbl, 14 * 0.7, ink);
                    dc.DrawText(ft, new Point(lx, rootPlaced.CY - ft.Height / 2));
                    if (values.TryGetValue(root, out var rv))
                        DrawBadge(dc, ctx, lx + ft.Width + 11, rootPlaced.CY, rv);
                }
            }

            foreach (var p in nodes)
            {
                if (p.IsInput)
                {
                    var ft = Ft(ctx, p.Label!, 14 * 0.55, ink);
                    dc.DrawText(ft, new Point(p.LabelX, p.CY - ft.Height / 2));
                    dc.DrawEllipse(ink, null, new Point(p.PinX, p.CY), 2, 2);
                    if (values.TryGetValue(p.Node, out var iv))
                        DrawBadge(dc, ctx, p.PinX + 10, p.CY, iv);
                }
                else
                {
                    DrawGate(dc, (Gate)p.Node, p.BoxX, p.CY - GateH / 2, pen, ink, iec, ctx);
                    var g = (Gate)p.Node;
                    if (values.TryGetValue(g, out var gv))
                    {
                        var tipX = p.BoxX + GateW + (Negated(g) ? BubbleR * 2 + 4 : 6);
                        DrawBadge(dc, ctx, tipX + 10, p.CY, gv);
                    }
                }
            }
        }

        /// <summary>Small 0/1/? value badge drawn on the schematic (px units).</summary>
        private static void DrawBadge(DrawingContext dc, MathRenderContext ctx, double cx, double cy, bool? v)
        {
            var r = 5.0;
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88)), 0.8);
            pen.Freeze();
            if (v == true)
            {
                var fill = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x46));
                fill.Freeze();
                dc.DrawEllipse(fill, null, new Point(cx, cy), r, r);
                var ft = Ft(ctx, "1", 8, Brushes.White);
                dc.DrawText(ft, new Point(cx - ft.Width / 2, cy - ft.Height / 2));
            }
            else
            {
                dc.DrawEllipse(Brushes.White, pen, new Point(cx, cy), r, r);
                var ft = Ft(ctx, v == false ? "0" : "?", 8,
                    new SolidColorBrush(v == false
                        ? Color.FromRgb(0x26, 0x26, 0x26)
                        : Color.FromRgb(0x99, 0x99, 0x99)));
                dc.DrawText(ft, new Point(cx - ft.Width / 2, cy - ft.Height / 2));
            }
        }

        private static bool Negated(Gate g) => g.Type is "nand" or "nor" or "xnor" or "not";
        private const double BubbleR = 4.5;

        // ---------------- gate drawing ----------------

        private static void DrawGate(DrawingContext dc, Gate g, double x, double y, Pen pen, Brush ink, bool iec, MathRenderContext ctx)
        {
            var w = GateW;
            var h = GateH;
            var cx = x + w / 2;
            var cy = y + h / 2;
            var nIn = Math.Max(1, g.Inputs.Count);
            var pinYs = Enumerable.Range(0, nIn).Select(i => cy - (nIn - 1) * 9 + i * (nIn > 1 ? 18.0 / (nIn - 1) : 0)).ToArray();

            for (var i = 0; i < pinYs.Length; i++)
            {
                var py = pinYs[i];
                if (i < g.Inputs.Count && g.Inputs[i] is Input { Negated: true })
                {
                    dc.DrawEllipse(ink, null, new Point(x - BubbleR - 1, py), BubbleR - 1, BubbleR - 1);
                    dc.DrawLine(pen, new Point(x - 1.5, py), new Point(x, py));
                }
                else dc.DrawLine(pen, new Point(x - 6, py), new Point(x, py));
            }

            if (iec && g.Type is "and" or "or" or "xor" or "nand" or "nor" or "xnor")
            {
                dc.DrawRectangle(null, pen, new Rect(x, y, w, h));
                var label = g.Type switch
                {
                    "and" or "nand" => "&",
                    "or" or "nor" => "≥1",
                    _ => "=1",
                };
                var ft = Ft(ctx, label, 14 * 0.8, ink);
                dc.DrawText(ft, new Point(cx - ft.Width / 2, cy - ft.Height / 2));
                if (g.Type is "xor" or "xnor")
                {
                    var arc = new StreamGeometry();
                    using (var gctx = arc.Open())
                    {
                        gctx.BeginFigure(new Point(x + 6, y + 4), true, false);
                        gctx.QuadraticBezierTo(new Point(x + 12, cy), new Point(x + 6, y + h - 4), true, false);
                    }
                    arc.Freeze();
                    dc.DrawGeometry(null, pen, arc);
                }
                if (Negated(g)) dc.DrawEllipse(ink, null, new Point(x + w + 4, cy), BubbleR - 1, BubbleR - 1);
                dc.DrawLine(pen, new Point(x + w, cy), new Point(x + w + (Negated(g) ? BubbleR * 2 + 2 : 6), cy));
                return;
            }

            switch (g.Type)
            {
                case "and" or "nand":
                    DrawAnd(dc, x, y, w, h, pen);
                    break;
                case "or" or "nor":
                    DrawOr(dc, x, y, w, h, pen, false);
                    break;
                case "xor" or "xnor":
                    DrawOr(dc, x - 5, y, w + 5, h, pen, true);
                    break;
                case "not":
                    DrawTriangle(dc, x, y, w - 8, h, pen);
                    dc.DrawEllipse(ink, null, new Point(x + w - 4, cy), BubbleR - 1, BubbleR - 1);
                    dc.DrawLine(pen, new Point(x + w - 8, cy), new Point(x + w + 2, cy));
                    return;
                case "buf":
                    DrawTriangle(dc, x, y, w - 6, h, pen);
                    dc.DrawLine(pen, new Point(x + w - 6, cy), new Point(x + w, cy));
                    return;
            }
            var outX = x + w;
            if (g.Type is "nand" or "nor" or "xnor")
            {
                dc.DrawLine(pen, new Point(outX, cy), new Point(outX + BubbleR, cy));
                dc.DrawEllipse(ink, null, new Point(outX + BubbleR + 1.5, cy), BubbleR - 1, BubbleR - 1);
            }
            else dc.DrawLine(pen, new Point(outX, cy), new Point(outX + 6, cy));
        }

        private static void DrawAnd(DrawingContext dc, double x, double y, double w, double h, Pen pen)
        {
            var r = h / 2;
            var wb = w - r;
            var geo = new StreamGeometry();
            using (var gctx = geo.Open())
            {
                gctx.BeginFigure(new Point(x, y + r), true, true);
                gctx.LineTo(new Point(x + wb, y + r), true, false);
                gctx.ArcTo(new Point(x + wb, y + h - r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                gctx.LineTo(new Point(x, y + h - r), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        private static void DrawOr(DrawingContext dc, double x, double y, double w, double h, Pen pen, bool xorExtra)
        {
            var cy = y + h / 2;
            var r = h / 2;
            var geo = new StreamGeometry();
            using (var gctx = geo.Open())
            {
                gctx.BeginFigure(new Point(x, cy - r * 0.85), true, true);
                gctx.QuadraticBezierTo(new Point(x + w * 0.55, cy - r * 1.05), new Point(x + w, cy), true, false);
                gctx.QuadraticBezierTo(new Point(x + w * 0.55, cy + r * 1.05), new Point(x, cy + r * 0.85), true, false);
                gctx.QuadraticBezierTo(new Point(x + w * 0.45, cy + r * 0.35), new Point(x + w * 0.45, cy - r * 0.35), true, false);
                gctx.QuadraticBezierTo(new Point(x + w * 0.45, cy - r * 0.35), new Point(x, cy - r * 0.85), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
            if (xorExtra)
            {
                var g2 = new StreamGeometry();
                using (var gctx = g2.Open())
                {
                    gctx.BeginFigure(new Point(x - 5, cy - r * 0.7), true, false);
                    gctx.QuadraticBezierTo(new Point(x + w * 0.4, cy - r * 0.95), new Point(x + w * 0.75, cy - r * 0.15), true, false);
                    gctx.QuadraticBezierTo(new Point(x + w * 0.4, cy + r * 0.1), new Point(x - 5, cy + r * 0.55), true, false);
                }
                g2.Freeze();
                dc.DrawGeometry(null, pen, g2);
            }
        }

        private static void DrawTriangle(DrawingContext dc, double x, double y, double w, double h, Pen pen)
        {
            var cy = y + h / 2;
            var geo = new StreamGeometry();
            using (var gctx = geo.Open())
            {
                gctx.BeginFigure(new Point(x, y), true, true);
                gctx.LineTo(new Point(x, y + h), true, false);
                gctx.LineTo(new Point(x + w, cy), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }
    }
}
