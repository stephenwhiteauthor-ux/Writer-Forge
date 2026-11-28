using System.Windows;
using System.Windows.Media;
using NativeMath.Editor.Model;

namespace NativeMath.Editor.Rendering
{
    /// <summary>
    /// Parses a Boolean expression into a gate netlist, auto-lays it out
    /// left-to-right, and draws vector logic gates (distinctive US shapes or
    /// IEC/BS 3939 rectangles) with connecting wires.
    /// </summary>
    internal static class LogicGateRenderer
    {
        // ---------------- expression AST ----------------

        private abstract class Node
        {
            public readonly List<Node> Inputs = new();
            public int Column;
        }

        private sealed class Input : Node { public required string Name; public bool Negated; }
        private sealed class Gate : Node { public required string Type; } // and/or/xor/xnor/nand/nor/not/buf

        private sealed class Parser
        {
            private readonly string _s;
            private int _i;
            public string? OutputLabel;

            public Parser(string s) { _s = s; }

            /// <True when the whole input was consumed (call after Parse).</summary>
            public bool AtEnd() { Ws(); return _i >= _s.Length; }
            /// <summary>Unparsed remainder (call after Parse).</summary>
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
                // optional "Q = expr" output label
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
                var n = OrExpr();
                Ws();
                return n;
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
                    else if (StartsPrimary()) { var r = NotExpr(); if (r is null) break; l = Bin("and", l, r); } // implicit AND
                    else break;
                }
                return l;
            }

            /// <summary>Eat the first matching operator word; returns canonical uppercase or null.</summary>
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
                return ok; // identifier or FUNC(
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
                    // function-style gate: AND(a,b,c)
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
                // trailing primes negate the input pin: A' or A′ (A'' = double negation)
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
            public double CX;      // gate center x (or input slot center)
            public double CY;      // center y
            public double BoxX;    // gate left edge (gates only)
            public double PinX;    // input pin x (inputs only)
            public double LabelX;  // input label left x (inputs only)
            public double InY0;    // first input pin y (gates)
            public double InDy;    // pin spacing (gates)
            public bool IsInput;
            public string? Label;
        }

        /// <summary>Lay out the circuit; returns placed nodes + bounds size.</summary>
        private static (List<Placed> nodes, Size size) Layout(Node root, MathRenderer r)
        {
            // canonicalize inputs: dedupe by name, rewrite parents to shared instances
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

            // leaf column positions (first-seen order)
            var leafNodes = canon.Values.ToList();
            var leafY = new Dictionary<Input, double>();
            for (var i = 0; i < leafNodes.Count; i++)
                leafY[leafNodes[i]] = PadY + i * (InputH + RowGap) + InputH / 2;

            var outY = new Dictionary<Node, double>();
            foreach (var kv in leafY) outY[kv.Key] = kv.Value;

            // gate columns left→right: prefer mean of children, enforce spacing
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

            // x geometry: input slot, then gate columns
            var labelW = leafNodes.Count > 0
                ? leafNodes.Max(i => r.Ft(i.Name, new TextAtom(i.Name, "upright"), MathStyle.Text, r.FontSize * 0.55).Width)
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

        /// <summary>Measure the laid-out circuit size.</summary>
        public static Size Measure(LogicDiagramAtom atom, MathRenderer r)
        {
            var root = Parse(atom.Expression);
            if (root is null)
                return r.Ft(atom.Expression, atom, MathStyle.Text, r.FontSize * 0.8).Width is var w
                    ? new Size(w + 8, r.FontSize)
                    : new Size(40, r.FontSize);
            var (_, size) = Layout(root, r);
            var eq = atom.Expression.IndexOf('=');
            if (eq > 0 && atom.Expression[..eq].Trim().Length > 0)
                size.Width += r.Ft(atom.Expression[..eq].Trim(), atom, MathStyle.Text, r.FontSize * 0.7).Width + 20;
            return size;
        }

        /// <summary>Draw the diagram into rect (top-left origin).</summary>
        public static Size Draw(DrawingContext dc, LogicDiagramAtom atom, Rect rect, MathRenderer r)
        {
            var root = Parse(atom.Expression);
            if (root is null)
            {
                var ft = r.Ft(atom.Expression, atom, MathStyle.Text, r.FontSize * 0.8, Brushes.DarkSlateGray);
                dc.DrawText(ft, new Point(rect.X + 4, rect.Y + 4));
                return new Size(ft.Width + 8, ft.Height + 8);
            }
            var (nodes, size) = Layout(root, r);
            var ox = rect.X;
            var oy = rect.Height > 10000 ? rect.Y : rect.Y + (rect.Height - size.Height) / 2;
            var iec = atom.DiagramStyle == "iec";
            var ink = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26));
            var pen = new Pen(ink, 1.1);

            // fan-out counts → junction dots where one signal feeds several pins
            var fanout = new Dictionary<Node, int>();
            foreach (var p in nodes.Where(p => !p.IsInput))
                foreach (var inp in ((Gate)p.Node).Inputs)
                    fanout[inp] = fanout.TryGetValue(inp, out var c) ? c + 1 : 1;

            // wires first (under gates) — orthogonal elbows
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
                    var ty = oy + p.InY0 + i * p.InDy;
                    var sy = oy + childPlaced.CY;
                    var jog = sx + Math.Min(18, Math.Max(6, (tx - sx) * 0.35));
                    dc.DrawLine(pen, new Point(ox + sx, sy), new Point(ox + jog, sy));
                    dc.DrawLine(pen, new Point(ox + jog, sy), new Point(ox + jog, ty));
                    dc.DrawLine(pen, new Point(ox + jog, ty), new Point(ox + tx, ty));
                    if (fanout.TryGetValue(child, out var uses) && uses > 1)
                        dc.DrawEllipse(ink, null, new Point(ox + sx, sy), 2, 2);
                }
            }

            // output label after the root gate's output tip
            var eq = atom.Expression.IndexOf('=');
            if (eq > 0)
            {
                var lbl = atom.Expression[..eq].Trim();
                if (lbl.Length > 0)
                {
                    var rootPlaced = nodes.First(q => ReferenceEquals(q.Node, root));
                    var lx = rootPlaced.IsInput ? rootPlaced.PinX + 10
                        : rootPlaced.BoxX + GateW + (root is Gate rg && Negated(rg) ? BubbleR * 2 + 10 : 12);
                    var ft = r.Ft(lbl, atom, MathStyle.Text, r.FontSize * 0.7, ink);
                    dc.DrawText(ft, new Point(ox + lx, oy + rootPlaced.CY - ft.Height / 2));
                }
            }

            // gates & inputs
            foreach (var p in nodes)
            {
                if (p.IsInput)
                {
                    var ft = r.Ft(p.Label!, atom, MathStyle.Text, r.FontSize * 0.55, ink);
                    dc.DrawText(ft, new Point(ox + p.LabelX, oy + p.CY - ft.Height / 2));
                    dc.DrawEllipse(ink, null, new Point(ox + p.PinX, oy + p.CY), 2, 2);
                }
                else DrawGate(dc, (Gate)p.Node, ox + p.BoxX, oy + p.CY - GateH / 2, pen, ink, iec, r);
            }
            // widen for the output label if present
            var eq2 = atom.Expression.IndexOf('=');
            if (eq2 > 0 && atom.Expression[..eq2].Trim().Length > 0)
            {
                var lw = r.Ft(atom.Expression[..eq2].Trim(), atom, MathStyle.Text, r.FontSize * 0.7).Width;
                size.Width += lw + 20;
            }
            return size;
        }

        private static bool Negated(Gate g) => g.Type is "nand" or "nor" or "xnor" or "not";
        private static double BubbleR => 4.5;

        private static Node? Parse(string expr)
        {
            try { return new Parser(expr).Parse(); }
            catch { return null; }
        }

        /// <summary>Returns null when the expression fully parses, else a user-facing error.</summary>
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

        // ---------------- gate drawing ----------------

        private static void DrawGate(DrawingContext dc, Gate g, double x, double y, Pen pen, Brush ink, bool iec, MathRenderer r)
        {
            var w = GateW;
            var h = GateH;
            var cx = x + w / 2;
            var cy = y + h / 2;
            var nIn = Math.Max(1, g.Inputs.Count);
            var pinYs = Enumerable.Range(0, nIn).Select(i => cy - (nIn - 1) * 9 + i * (nIn > 1 ? 18.0 / (nIn - 1) : 0)).ToArray();

            // input stubs; negated input pins get an inversion bubble at the gate edge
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
                var ft = r.Ft(label, new TextAtom(label, "upright"), MathStyle.Text, r.FontSize * 0.8, ink);
                dc.DrawText(ft, new Point(cx - ft.Width / 2, cy - ft.Height / 2));
                // IEC XOR/XNOR carry an extra curved line at the input edge
                if (g.Type is "xor" or "xnor")
                {
                    var arc = new StreamGeometry();
                    using (var ctx = arc.Open())
                    {
                        ctx.BeginFigure(new Point(x + 6, y + 4), true, false);
                        ctx.QuadraticBezierTo(new Point(x + 12, cy), new Point(x + 6, y + h - 4), true, false);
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
            // output stub + negation bubble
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
            var wb = w - r; // flat part width so arc radius = h/2
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(x, y + r), true, true);
                ctx.LineTo(new Point(x + wb, y + r), true, false);
                ctx.ArcTo(new Point(x + wb, y + h - r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new Point(x, y + h - r), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        private static void DrawOr(DrawingContext dc, double x, double y, double w, double h, Pen pen, bool xorExtra)
        {
            var cy = y + h / 2;
            var r = h / 2;
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                // outer: top-left → tip → bottom-left → inner curve back
                ctx.BeginFigure(new Point(x, cy - r * 0.85), true, true);
                ctx.QuadraticBezierTo(new Point(x + w * 0.55, cy - r * 1.05), new Point(x + w, cy), true, false);
                ctx.QuadraticBezierTo(new Point(x + w * 0.55, cy + r * 1.05), new Point(x, cy + r * 0.85), true, false);
                ctx.QuadraticBezierTo(new Point(x + w * 0.45, cy + r * 0.35), new Point(x + w * 0.45, cy - r * 0.35), true, false);
                ctx.QuadraticBezierTo(new Point(x + w * 0.45, cy - r * 0.35), new Point(x, cy - r * 0.85), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
            if (xorExtra)
            {
                var g2 = new StreamGeometry();
                using (var ctx = g2.Open())
                {
                    ctx.BeginFigure(new Point(x - 5, cy - r * 0.7), true, false);
                    ctx.QuadraticBezierTo(new Point(x + w * 0.4, cy - r * 0.95), new Point(x + w * 0.75, cy - r * 0.15), true, false);
                    ctx.QuadraticBezierTo(new Point(x + w * 0.4, cy + r * 0.1), new Point(x - 5, cy + r * 0.55), true, false);
                }
                g2.Freeze();
                dc.DrawGeometry(null, pen, g2);
            }
        }

        private static void DrawTriangle(DrawingContext dc, double x, double y, double w, double h, Pen pen)
        {
            var cy = y + h / 2;
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(x, y), true, true);
                ctx.LineTo(new Point(x, y + h), true, false);
                ctx.LineTo(new Point(x + w, cy), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }
    }
}
