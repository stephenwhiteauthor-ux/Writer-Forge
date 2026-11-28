using System.Text;

namespace NativeMath.Editor.Model
{
    /// <summary>Vertical placement style of an atom subtree.</summary>
    public enum MathStyle { Display, Text, Script, ScriptScript }

    /// <summary>Font variant for a run of atoms (upright text, bold vector, blackboard…).</summary>
    public enum MathVariant { Normal, Upright, Bold, Blackboard, Caligraphic, Fraktur, Sans, Mono }

    /// <summary>How a fraction is rendered.</summary>
    public enum FractionStyle { Stacked, Skewed, Linear, Small }

    /// <summary>How a scripts atom lays out its sub/superscripts.</summary>
    public enum ScriptLayout { Super, Sub, SuperSub, PreSuperSub, UnderOver }

    /// <summary>Horizontal alignment inside an array column.</summary>
    public enum ColumnAlign { Left, Center, Right }

    /// <summary>
    /// Base node of the math atom tree — the document model. Every formula is a
    /// tree of these; named child branches hold ordered atom lists.
    /// </summary>
    public abstract class MathAtom
    {
        private readonly Dictionary<string, List<MathAtom>> _branches = new(StringComparer.Ordinal);

        public Guid Id { get; } = Guid.NewGuid();
        public MathAtom? Parent { get; internal set; }
        public MathStyle Style { get; set; } = MathStyle.Text;
        public MathVariant Variant { get; set; } = MathVariant.Normal;
        public string? Color { get; set; }
        public string? BackgroundColor { get; set; }

        /// <summary>Named ordered child branches ("body", "num", "den", "base", "sup"…).</summary>
        public IReadOnlyDictionary<string, List<MathAtom>> Branches => _branches;

        public List<MathAtom> Branch(string name)
        {
            if (!_branches.TryGetValue(name, out var list))
                _branches[name] = list = new List<MathAtom>();
            return list;
        }

        public bool HasBranch(string name) => _branches.ContainsKey(name);

        public MathAtom Add(string branch, MathAtom child)
        {
            child.Parent = this;
            Branch(branch).Add(child);
            return this;
        }

        public MathAtom AddRange(string branch, IEnumerable<MathAtom> children)
        {
            foreach (var c in children) Add(branch, c);
            return this;
        }

        /// <summary>First atom of a branch, or null.</summary>
        public MathAtom? First(string branch) => _branches.TryGetValue(branch, out var l) && l.Count > 0 ? l[0] : null;

        /// <summary>Remove this atom from its parent's branch.</summary>
        public bool RemoveFromParent()
        {
            if (Parent is null) return false;
            foreach (var list in Parent._branches.Values)
                if (list.Remove(this)) return true;
            return false;
        }

        // ---------- structure helpers ----------

        /// <summary>All atoms in this subtree, depth-first (includes self).</summary>
        public IEnumerable<MathAtom> SelfAndDescendants()
        {
            yield return this;
            foreach (var list in _branches.Values)
                foreach (var c in list)
                    foreach (var d in c.SelfAndDescendants())
                        yield return d;
            if (this is ArrayAtom arr)
                foreach (var row in arr.Cells)
                    foreach (var cell in row)
                        foreach (var c in cell)
                            foreach (var d in c.SelfAndDescendants())
                                yield return d;
        }

        /// <summary>Flat list of atoms in reading order.</summary>
        public IEnumerable<MathAtom> Descendants()
        {
            foreach (var list in _branches.Values)
                foreach (var c in list)
                {
                    yield return c;
                    foreach (var d in c.Descendants()) yield return d;
                }
            if (this is ArrayAtom arr)
                foreach (var row in arr.Cells)
                    foreach (var cell in row)
                        foreach (var c in cell)
                        {
                            yield return c;
                            foreach (var d in c.Descendants()) yield return d;
                        }
        }

        /// <summary>Replace branch contents with a parsed sequence.</summary>
        public MathAtom Set(string branch, IEnumerable<MathAtom> children)
        {
            if (_branches.TryGetValue(branch, out var list)) list.Clear();
            return AddRange(branch, children);
        }

        // ---------- LaTeX serialization ----------

        /// <summary>Serialize this subtree to LaTeX.</summary>
        public virtual string ToLatex()
        {
            var sb = new StringBuilder();
            foreach (var list in _branches.Values)
                foreach (var c in list)
                    sb.Append(c.ToLatex());
            return sb.ToString();
        }

        /// <summary>Serialize to a plain-text approximation (for clipboard fallback).</summary>
        public virtual string ToPlainText()
        {
            var sb = new StringBuilder();
            foreach (var list in _branches.Values)
                foreach (var c in list)
                    sb.Append(c.ToPlainText());
            return sb.ToString();
        }
    }

    /// <summary>A sequence container — the implicit root of every formula.</summary>
    public sealed class MathListAtom : MathAtom
    {
        public const string Body = "body";

        public MathListAtom() => Branch(Body);

        public override string ToLatex()
        {
            var sb = new StringBuilder();
            foreach (var a in Branch(Body)) sb.Append(a.ToLatex());
            return sb.ToString();
        }
    }

    /// <summary>A single glyph or word: variable, number, operator, function name.</summary>
    public sealed class TextAtom : MathAtom
    {
        public string Text { get; set; } = "";
        /// <summary>upright | italic | bold | bb | cal | frak | mono</summary>
        public string FontKind { get; set; } = "italic";

        public TextAtom() { }
        public TextAtom(string text, string fontKind = "italic") { Text = text; FontKind = fontKind; }

        public override string ToLatex()
        {
            if (FontKind == "upright") return $@"\mathrm{{{Text}}}";
            if (FontKind == "bb") return $@"\mathbb{{{Text}}}";
            if (FontKind == "cal") return $@"\mathcal{{{Text}}}";
            if (FontKind == "frak") return $@"\mathfrak{{{Text}}}";
            if (FontKind == "mono") return $@"\mathtt{{{Text}}}";
            if (FontKind == "bold") return $@"\mathbf{{{Text}}}";
            return Text;
        }

        public override string ToPlainText() => Text;
    }

    /// <summary>An empty editable slot — renders as a dotted box, Tab jumps between them.</summary>
    public sealed class PlaceholderAtom : MathAtom
    {
        public string Hint { get; set; } = "";
        public override string ToLatex() => @"\placeholder{" + Hint + "}";
        public override string ToPlainText() => "□";
    }

    /// <summary>num/den fraction (also binomial when HasBar=false).</summary>
    public sealed class FractionAtom : MathAtom
    {
        public const string Num = "num", Den = "den";
        public bool HasBar { get; set; } = true;
        public new FractionStyle Style { get; set; } = FractionStyle.Stacked;

        public override string ToLatex()
        {
            var inner = $@"{Group(Num)}{{{GroupLatex(Num)}}}{{{GroupLatex(Den)}}}";
            if (!HasBar) return $@"\binom{{{GroupLatex(Num)}}}{{{GroupLatex(Den)}}}";
            return Style switch
            {
                FractionStyle.Skewed => $@"{GroupLatex(Num)}/{GroupLatex(Den)}",
                FractionStyle.Linear => $@"{GroupLatex(Num)}/{GroupLatex(Den)}",
                _ => $@"\frac{{{GroupLatex(Num)}}}{{{GroupLatex(Den)}}}",
            };
        }

        private string Group(string b) => HasBranch(b) ? "" : "";
        private string GroupLatex(string b) => Branch(b).Count == 0 ? @"\placeholder{}" : Concat(b);
        private string Concat(string b)
        {
            var sb = new StringBuilder();
            foreach (var a in Branch(b)) sb.Append(a.ToLatex());
            return sb.ToString();
        }

        public override string ToPlainText() => $"({Plain(Num)})/({Plain(Den)})";
        private string Plain(string b) => Branch(b).Count == 0 ? "□" : PlainConcat(b);
        private string PlainConcat(string b)
        {
            var sb = new StringBuilder();
            foreach (var a in Branch(b)) sb.Append(a.ToPlainText());
            return sb.ToString();
        }
    }

    /// <summary>√ body, with optional degree (index).</summary>
    public sealed class RadicalAtom : MathAtom
    {
        public const string BodyB = "body", DegreeB = "degree";
        public bool HasDegree => Branch(DegreeB).Count > 0;

        public override string ToLatex()
        {
            var body = Concat(BodyB);
            return HasDegree
                ? $@"\sqrt[{Concat(DegreeB)}]{{{body}}}"
                : $@"\sqrt{{{body}}}";
        }

        private string Concat(string b)
        {
            var sb = new StringBuilder();
            foreach (var a in Branch(b)) sb.Append(a.ToLatex());
            return sb.Length == 0 ? @"\placeholder{}" : sb.ToString();
        }

        public override string ToPlainText() => "√(" + PlainConcat(BodyB) + ")";
        private string PlainConcat(string b)
        {
            var sb = new StringBuilder();
            foreach (var a in Branch(b)) sb.Append(a.ToPlainText());
            return sb.Length == 0 ? "□" : sb.ToString();
        }
    }

    /// <summary>base with sub/superscripts (and pre-/under/over variants).</summary>
    public sealed class ScriptsAtom : MathAtom
    {
        public const string BaseB = "base", SubB = "sub", SupB = "sup",
            PreSubB = "presub", PreSupB = "presup", UnderB = "under", OverB = "over";
        public ScriptLayout Layout { get; set; } = ScriptLayout.SuperSub;

        public override string ToLatex()
        {
            var sb = new StringBuilder(Concat(BaseB));
            if (Branch(PreSubB).Count > 0) sb.Append($@"{{{Concat(PreSubB)}}}");
            if (Branch(PreSupB).Count > 0) sb.Append($@"{{{Concat(PreSupB)}}}");
            if (Branch(SubB).Count > 0) sb.Append($@"_{{{Concat(SubB)}}}");
            if (Branch(SupB).Count > 0) sb.Append($@"^{{{Concat(SupB)}}}");
            if (Branch(UnderB).Count > 0) sb.Append($@"\underset{{{Concat(UnderB)}}}{{}}");
            if (Branch(OverB).Count > 0) sb.Append($@"\overset{{{Concat(OverB)}}}{{}}");
            return sb.ToString();
        }

        private string Concat(string b)
        {
            var sb = new StringBuilder();
            foreach (var a in Branch(b)) sb.Append(a.ToLatex());
            return sb.Length == 0 ? @"\placeholder{}" : sb.ToString();
        }

        public override string ToPlainText()
        {
            var sb = new StringBuilder(PlainConcat(BaseB));
            if (Branch(SubB).Count > 0) sb.Append('_').Append(PlainConcat(SubB));
            if (Branch(SupB).Count > 0) sb.Append('^').Append(PlainConcat(SupB));
            return sb.ToString();
        }
        private string PlainConcat(string b)
        {
            var sb = new StringBuilder();
            foreach (var a in Branch(b)) sb.Append(a.ToPlainText());
            return sb.Length == 0 ? "□" : sb.ToString();
        }
    }

    /// <summary>( ... ), [ ... ], | ... |, ⟨ ... ⟩ etc. with auto-scaling fences.</summary>
    public sealed class DelimiterAtom : MathAtom
    {
        public const string BodyB = "body";
        public string Left { get; set; } = "(";
        public string Right { get; set; } = ")";
        /// <summary>When true, inner content flows inline; false = block/array body.</summary>
        public bool InvisibleLeft => Left == ".";
        public bool InvisibleRight => Right == ".";

        public override string ToLatex()
        {
            var l = Left == "." ? @"\left." : $@"\left{LatexDelim(Left)}";
            var r = Right == "." ? @"\right." : $@"\right{LatexDelim(Right)}";
            return l + Concat(BodyB) + r;
        }

        private static string LatexDelim(string d) => d switch
        {
            "(" => "(", ")" => ")", "[" => "[", "]" => "]", "{" => @"\{", "}" => @"\}",
            "|" => @"|", "‖" => @"\|", "⟨" => @"\langle", "⟩" => @"\rangle",
            "⌊" => @"\lfloor", "⌋" => @"\rfloor", "⌈" => @"\lceil", "⌉" => @"\rceil",
            _ => d,
        };

        private string Concat(string b)
        {
            var sb = new StringBuilder();
            foreach (var a in Branch(b)) sb.Append(a.ToLatex());
            return sb.Length == 0 ? @"\placeholder{}" : sb.ToString();
        }

        public override string ToPlainText()
        {
            var sb = new StringBuilder();
            if (!InvisibleLeft) sb.Append(Left);
            foreach (var a in Branch(BodyB)) sb.Append(a.ToPlainText());
            if (!InvisibleRight) sb.Append(Right);
            return sb.ToString();
        }
    }

    /// <summary>Accent/overbar/cancel over a body (\hat, \vec, \overline, \cancel…).</summary>
    public sealed class AccentAtom : MathAtom
    {
        public const string BodyB = "body", LabelB = "label";
        /// <summary>hat | vec | tilde | dot | ddot | bar | overline | braceOver | braceUnder | cancel | bcancel | xcancel</summary>
        public string Kind { get; set; } = "hat";

        public override string ToLatex() => Kind switch
        {
            "hat" => $@"\hat{{{Concat(BodyB)}}}",
            "vec" => $@"\vec{{{Concat(BodyB)}}}",
            "tilde" => $@"\tilde{{{Concat(BodyB)}}}",
            "dot" => $@"\dot{{{Concat(BodyB)}}}",
            "ddot" => $@"\ddot{{{Concat(BodyB)}}}",
            "bar" => $@"\bar{{{Concat(BodyB)}}}",
            "overline" => $@"\overline{{{Concat(BodyB)}}}",
            "underbar" => $@"\underline{{{Concat(BodyB)}}}",
            "braceOver" => $@"\overbrace{{{Concat(BodyB)}}}^{{{Concat(LabelB)}}}",
            "braceUnder" => $@"\underbrace{{{Concat(BodyB)}}}_{{{Concat(LabelB)}}}",
            "cancel" => $@"\cancel{{{Concat(BodyB)}}}",
            "bcancel" => $@"\bcancel{{{Concat(BodyB)}}}",
            "xcancel" => $@"\xcancel{{{Concat(BodyB)}}}",
            "widehat" => $@"\widehat{{{Concat(BodyB)}}}",
            "widetilde" => $@"\widetilde{{{Concat(BodyB)}}}",
            "overrightarrow" => $@"\overrightarrow{{{Concat(BodyB)}}}",
            "overleftarrow" => $@"\overleftarrow{{{Concat(BodyB)}}}",
            "overleftrightarrow" => $@"\overleftrightarrow{{{Concat(BodyB)}}}",
            "xrightarrow" => $@"\xrightarrow{{{Concat(LabelB)}}}{Concat(BodyB)}",
            "xleftarrow" => $@"\xleftarrow{{{Concat(LabelB)}}}{Concat(BodyB)}",
            "cancelto" => $@"\cancelto{{{Concat(LabelB)}}}{{{Concat(BodyB)}}}",
            "overarc" => $@"\overarc{{{Concat(BodyB)}}}",
            _ => Concat(BodyB),
        };

        private string Concat(string b)
        {
            var sb = new StringBuilder();
            foreach (var a in Branch(b)) sb.Append(a.ToLatex());
            return sb.Length == 0 ? @"\placeholder{}" : sb.ToString();
        }

        public override string ToPlainText() => Kind switch
        {
            "hat" => "^" + Plain(BodyB),
            "vec" => "→" + Plain(BodyB),
            "tilde" => "~" + Plain(BodyB),
            "dot" => "˙" + Plain(BodyB),
            "ddot" => "¨" + Plain(BodyB),
            "bar" or "overline" => "―" + Plain(BodyB),
            "underbar" or "underline" => Plain(BodyB) + "_",
            "cancel" or "bcancel" or "xcancel" or "overrightarrow" => "╱" + Plain(BodyB),
            "widehat" => "^" + Plain(BodyB),
            "widetilde" => "~" + Plain(BodyB),
            "overleftarrow" => "←" + Plain(BodyB),
            "overleftrightarrow" => "↔" + Plain(BodyB),
            "overarc" => "⌒" + Plain(BodyB),
            "xrightarrow" => "—[" + Plain(LabelB) + "]→" + Plain(BodyB),
            "xleftarrow" => "←[" + Plain(LabelB) + "]—" + Plain(BodyB),
            "cancelto" => "╱→" + Plain(LabelB) + Plain(BodyB),
            "braceOver" => "⏞" + Plain(BodyB),
            "braceUnder" => "⏟" + Plain(BodyB),
            _ => Plain(BodyB),
        };
        private string Plain(string b)
        {
            var sb = new StringBuilder("(");
            foreach (var a in Branch(b)) sb.Append(a.ToPlainText());
            return sb.Append(')').ToString();
        }
    }

    /// <summary>2-D grid: matrices, vectors, piecewise, aligned equation arrays.</summary>
    public sealed class ArrayAtom : MathAtom
    {
        /// <summary>cells[row][col] — each cell is a list of atoms.</summary>
        public List<List<List<MathAtom>>> Cells { get; } = new();
        public string LeftFence { get; set; } = "";
        public string RightFence { get; set; } = "";
        public List<ColumnAlign> Alignments { get; } = new();
        /// <summary>Column indices (after which) a vertical divider is drawn.</summary>
        public HashSet<int> VerticalDividers { get; } = new();
        /// <summary>Row indices (after which) a horizontal divider is drawn.</summary>
        public HashSet<int> HorizontalDividers { get; } = new();
        public double RowSpacing { get; set; } = 1.0;
        public double ColSpacing { get; set; } = 1.0;
        /// <summary>array | cases | aligned | matrix variants</summary>
        public string Kind { get; set; } = "array";

        public int Rows => Cells.Count;
        public int Cols => Cells.Count == 0 ? 0 : Cells.Max(r => r.Count);

        public ArrayAtom EnsureCell(int row, int col)
        {
            while (Cells.Count <= row) Cells.Add(new List<List<MathAtom>>());
            while (Cells[row].Count <= col) Cells[row].Add(new List<MathAtom>());
            return this;
        }

        public List<MathAtom> Cell(int row, int col)
        {
            EnsureCell(row, col);
            return Cells[row][col];
        }

        public override string ToLatex()
        {
            var env = Kind switch
            {
                "cases" => "cases",
                "aligned" => "aligned",
                "matrix" => "matrix",
                "pmatrix" => "pmatrix",
                "bmatrix" => "bmatrix",
                "vmatrix" => "vmatrix",
                "Bmatrix" => "Bmatrix",
                "Vmatrix" => "Vmatrix",
                _ => "array",
            };
            var sb = new StringBuilder($@"\begin{{{env}}}");
            if (env == "array")
            {
                sb.Append('{');
                for (var c = 0; c < Cols; c++) sb.Append(Alignments.Count > c ? Alignments[c] switch
                {
                    ColumnAlign.Left => "l", ColumnAlign.Right => "r", _ => "c",
                } : 'c');
                sb.Append('}');
            }
            for (var r = 0; r < Rows; r++)
            {
                for (var c = 0; c < Cells[r].Count; c++)
                {
                    foreach (var a in Cells[r][c]) sb.Append(a.ToLatex());
                    if (c < Cells[r].Count - 1) sb.Append(" & ");
                }
                if (r < Rows - 1) sb.Append(@" \\");
                sb.Append('\n');
            }
            sb.Append($@"\end{{{env}}}");
            return sb.ToString();
        }

        public override string ToPlainText()
        {
            var sb = new StringBuilder();
            if (LeftFence.Length > 0) sb.Append(LeftFence);
            for (var r = 0; r < Rows; r++)
            {
                if (r > 0) sb.Append(" ; ");
                for (var c = 0; c < Cells[r].Count; c++)
                {
                    if (c > 0) sb.Append(" & ");
                    foreach (var a in Cells[r][c]) sb.Append(a.ToPlainText());
                }
            }
            if (RightFence.Length > 0) sb.Append(RightFence);
            return sb.ToString();
        }
    }

    /// <summary>
    /// Boolean logic gate diagram — stores a Boolean expression (function-style
    /// AND(a,b), OR, XOR, XNOR, NAND, NOR, NOT, BUF, or infix A AND B) plus an
    /// optional output label and IEC/US style flag. Layout & drawing are computed
    /// from the expression at render time.
    /// </summary>
    public sealed class LogicDiagramAtom : MathAtom
    {
        /// <summary>Raw Boolean expression, e.g. "Q = NOT(AND(A,B))" or "AND(A,B)".</summary>
        public string Expression { get; set; } = "";
        /// <summary>distinctive (US/IEEE curved) or iec (rectangular BS 3939).</summary>
        public string DiagramStyle { get; set; } = "distinctive";

        public override string ToLatex()
        {
            var style = DiagramStyle == "iec" ? "iec" : "distinctive";
            return $@"\logicdiagram[{style}]{{{Expression}}}";
        }

        public override string ToPlainText() => "[logic] " + Expression;
    }

    /// <summary>
    /// Karnaugh map — Rows × Cols grid (each a power of two) with Gray-code
    /// axis labels, 0/1/don't-care cells, and an optional output label.
    /// Serialized as \kmap{RxC}{bits}{label}.
    /// </summary>
    public sealed class KMapAtom : MathAtom
    {
        public int Rows { get; set; } = 2;
        public int Cols { get; set; } = 4;
        /// <summary>Row-major cell values: 1, 0, or -1 (don't care).</summary>
        public List<int> Cells { get; } = new();
        /// <summary>Output label drawn beside the map, e.g. "Y".</summary>
        public string Label { get; set; } = "";

        public int CellCount => Rows * Cols;

        public int GetCell(int r, int c)
        {
            var i = r * Cols + c;
            return i < Cells.Count ? Cells[i] : -1;
        }

        public void SetCell(int r, int c, int v)
        {
            var i = r * Cols + c;
            while (Cells.Count <= i) Cells.Add(-1);
            Cells[i] = v;
        }

        public override string ToLatex()
        {
            var bits = new StringBuilder();
            for (var i = 0; i < CellCount; i++)
                bits.Append(GetCell(i / Cols, i % Cols) switch { 1 => '1', 0 => '0', _ => '.' });
            var s = $@"\kmap{{{Rows}x{Cols}}}{{{bits}}}";
            if (!string.IsNullOrWhiteSpace(Label)) s += $@"{{{Label}}}";
            return s;
        }

        public override string ToPlainText()
        {
            var sb = new StringBuilder("[kmap]\n");
            for (var r = 0; r < Rows; r++)
            {
                for (var c = 0; c < Cols; c++)
                    sb.Append(GetCell(r, c) switch { 1 => '1', 0 => '0', _ => '-' });
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }

    /// <summary>A marked point on a number line: value, open/closed circle, label.</summary>
    public sealed class NumberLineMark
    {
        public double Value;
        public bool Closed = true;
        public string Label = "";
    }

    /// <summary>
    /// Number line — axis from Min to Max with arrowheads (real line) or filled
    /// endpoint dots (integer line), tick marks, marked points, and an optional
    /// shaded interval. Serialized as \numberline{min}{max}[style]{marks}{shade}.
    /// marks: "-2:c:x<-2;3:o:" (value:closed|open:label); shade: "(2,5)" or "[2,5]".
    /// </summary>
    public sealed class NumberLineAtom : MathAtom
    {
        public double Min { get; set; } = -5;
        public double Max { get; set; } = 5;
        /// <summary>"arrow" (real line) or "int" (integer endpoints, integer ticks only).</summary>
        public string EndpointStyle { get; set; } = "arrow";
        public List<NumberLineMark> Marks { get; } = new();
        public bool HasShade { get; set; }
        public double ShadeLo { get; set; }
        public double ShadeHi { get; set; }
        public bool ShadeLoClosed { get; set; }
        public bool ShadeHiClosed { get; set; }

        private static string Fmt(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        public override string ToLatex()
        {
            var sb = new StringBuilder($@"\numberline{{{Fmt(Min)}}}{{{Fmt(Max)}}}");
            if (EndpointStyle == "int") sb.Append("[int]");
            if (Marks.Count > 0)
            {
                sb.Append('{');
                foreach (var m in Marks)
                    sb.Append($"{Fmt(m.Value)}:{(m.Closed ? 'c' : 'o')}:{m.Label};");
                sb.Append('}');
            }
            if (HasShade)
            {
                sb.Append('{');
                sb.Append(ShadeLoClosed ? '[' : '(');
                sb.Append(Fmt(ShadeLo)).Append(',').Append(Fmt(ShadeHi));
                sb.Append(ShadeHiClosed ? ']' : ')');
                sb.Append('}');
            }
            return sb.ToString();
        }

        public override string ToPlainText()
        {
            var sb = new StringBuilder($"{Fmt(Min)} —— {Fmt(Max)}");
            foreach (var m in Marks) sb.Append($"  {Fmt(m.Value)}{(m.Closed ? "•" : "○")} {m.Label}");
            return sb.ToString();
        }
    }

    /// <summary>Frame around content — boxed answers, theorems, callouts.</summary>
    public sealed class BoxedAtom : MathAtom
    {
        public const string BodyB = "body";

        /// <summary>box | double | rounded | shade</summary>
        public string Kind { get; set; } = "box";

        public override string ToLatex()
        {
            var inner = new StringBuilder();
            foreach (var a in Branch(BodyB)) inner.Append(a.ToLatex());
            return Kind switch
            {
                "double" => $@"\boxed{{\boxed{{{inner}}}}}",
                "rounded" => $@"\boxed{{{inner}}}",
                "shade" => $@"\boxed{{{inner}}}",
                _ => $@"\boxed{{{inner}}}",
            };
        }

        public override string ToPlainText()
        {
            var sb = new StringBuilder("[");
            foreach (var a in Branch(BodyB)) sb.Append(a.ToPlainText());
            return sb.Append(']').ToString();
        }
    }
}
