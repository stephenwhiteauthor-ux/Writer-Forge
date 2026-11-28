using System.Text;
using NativeMath.Editor.Model;

namespace NativeMath.Editor.Parsing
{
    /// <summary>
    /// Recursive-descent parser for AsciiMath input (the syntax used by
    /// asciimath.org / MathJax AsciiMath): x^2, x_i, a/b, sum_(i=1)^n,
    /// sqrt(x), root(n)(x), sin(x), alpha, -&gt;, |x|, [a,b;c,d] matrices,
    /// bb(R) font commands, hat/bar/vec accents, {a,b} brace groups.
    /// </summary>
    public static class AsciiMathParser
    {
        public static MathListAtom Parse(string input)
        {
            var p = new Parser(input ?? "");
            var root = new MathListAtom();
            root.AddRange(MathListAtom.Body, p.ParseList());
            if (root.Branch(MathListAtom.Body).Count == 0)
                root.Add(MathListAtom.Body, new PlaceholderAtom());
            return root;
        }

        private sealed class Parser
        {
            private readonly string _s;
            private int _i;
            public Parser(string s) => _s = s;

            private char Peek() => _i < _s.Length ? _s[_i] : '\0';
            private char PeekAt(int n) => _i + n < _s.Length ? _s[_i + n] : '\0';
            private char Next() => _i < _s.Length ? _s[_i++] : '\0';
            private void SkipWs() { while (char.IsWhiteSpace(Peek())) _i++; }
            private bool Eat(char c) { SkipWs(); if (Peek() == c) { _i++; return true; } return false; }
            private bool EatStr(string t)
            {
                SkipWs();
                if (_i + t.Length <= _s.Length && string.CompareOrdinal(_s, _i, t, 0, t.Length) == 0)
                { _i += t.Length; return true; }
                return false;
            }

            /// <summary>Parse atoms until EOF or one of the stop chars (not consumed).</summary>
            public List<MathAtom> ParseList(params char[] stops)
            {
                var list = new List<MathAtom>();
                while (true)
                {
                    SkipWs();
                    var c = Peek();
                    if (c == '\0' || (stops.Length > 0 && stops.Contains(c))) break;
                    var atom = ParseExpr();
                    if (atom is not null) list.Add(atom);
                    else { Next(); } // skip stray char
                }
                return list;
            }

            /// <summary>expr := scripted ('/' scripted)*  — fractions bind loosest.</summary>
            private MathAtom? ParseExpr()
            {
                var left = ParseScripted();
                if (left is null) return null;
                SkipWs();
                if (Peek() == '/')
                {
                    Next();
                    // right-associative: a/b/c → a/(b/c), matching AsciiMath
                    var right = ParseExpr() ?? new PlaceholderAtom();
                    var f = new FractionAtom { Style = FractionStyle.Stacked };
                    f.Add(FractionAtom.Num, left);
                    f.Add(FractionAtom.Den, right);
                    return f;
                }
                return left;
            }

            /// <summary>scripted := primary (('_'|'^') scriptarg)*</summary>
            private MathAtom? ParseScripted()
            {
                var atom = ParsePrimary();
                if (atom is null) return null;
                while (true)
                {
                    SkipWs();
                    var c = Peek();
                    if (c != '_' && c != '^') break;
                    Next();
                    var arg = ParseScriptArg();
                    if (atom is not ScriptsAtom s)
                    {
                        s = new ScriptsAtom { Layout = ScriptLayout.SuperSub };
                        s.Add(ScriptsAtom.BaseB, atom);
                        atom.Parent = s;
                        atom = s;
                    }
                    var branch = c == '_' ? ScriptsAtom.SubB : ScriptsAtom.SupB;
                    s.Add(branch, arg);
                    s.Layout = ScriptLayout.SuperSub;
                }
                return atom;
            }

            private MathAtom ParseScriptArg()
            {
                SkipWs();
                var c = Peek();
                // groups after _ or ^ are pure grouping — delimiters not shown
                if (c == '(' || c == '[' || c == '{')
                {
                    var close = c == '(' ? ')' : c == '[' ? ']' : '}';
                    Next();
                    var inner = ParseList(close);
                    Eat(close);
                    var wrap = new MathListAtom();
                    wrap.AddRange(MathListAtom.Body, inner.Count > 0 ? inner : new List<MathAtom> { new PlaceholderAtom() });
                    return wrap;
                }
                return ParsePrimary() ?? new PlaceholderAtom();
            }

            /// <summary>primary := number | ident | symbol | group | funcall | accent | abs.</summary>
            private MathAtom? ParsePrimary()
            {
                SkipWs();
                var c = Peek();
                if (c == '\0') return null;

                // groups
                if (c == '(') return ParseGroup('(', ')');
                if (c == '[') return ParseBracketGroup('[', ']');
                if (c == '{') return ParseBracketGroup('{', '}');
                if (c == '|')
                    return ParseAbs();

                // numbers
                if (char.IsDigit(c) || (c == '.' && char.IsDigit(PeekAt(1))))
                    return ParseNumber();

                // multi-char symbols first
                var sym = MatchSymbol();
                if (sym is not null) return new TextAtom(sym, "italic");

                // words: ident, function call, sqrt/root, font cmd, accent, named op
                if (char.IsLetter(c) || c == '\\')
                    return ParseWord();

                // stray punctuation → literal text atom
                Next();
                return new TextAtom(c.ToString(), "italic");
            }

            private MathAtom ParseNumber()
            {
                var sb = new StringBuilder();
                while (char.IsDigit(Peek())) sb.Append(Next());
                if (Peek() == '.' && char.IsDigit(PeekAt(1)))
                {
                    sb.Append(Next());
                    while (char.IsDigit(Peek())) sb.Append(Next());
                }
                return new TextAtom(sb.ToString(), "upright");
            }

            private MathAtom? ParseWord()
            {
                var word = ReadWord();
                if (word.Length == 0) return null;
                SkipWs();

                // function-style: name '(' ... ')'  (sqrt/root handled first)
                if (Peek() == '(')
                {
                    if (word == "sqrt")
                    {
                        Next();
                        var body = ParseList(')');
                        Eat(')');
                        var rad = new RadicalAtom();
                        rad.AddRange(RadicalAtom.BodyB, body);
                        return rad;
                    }
                    if (word == "root")
                    {
                        // root(n)(x)
                        Next();
                        var deg = ParseList(')');
                        Eat(')');
                        var rad = new RadicalAtom();
                        rad.AddRange(RadicalAtom.DegreeB, deg);
                        SkipWs();
                        if (Eat('('))
                        {
                            var body = ParseList(')');
                            Eat(')');
                            rad.AddRange(RadicalAtom.BodyB, body);
                        }
                        else rad.Add(RadicalAtom.BodyB, ParsePrimary() ?? new PlaceholderAtom());
                        return rad;
                    }
                    if (IsFontCmd(word))
                    {
                        Next();
                        var inner = ParseList(')');
                        Eat(')');
                        ApplyFont(inner, word);
                        var wrap = new MathListAtom();
                        wrap.AddRange(MathListAtom.Body, inner);
                        return wrap;
                    }
                    // named function or unknown identifier followed by parens
                    var fn = FunctionName(word);
                    Next();
                    var args = ParseList(')');
                    Eat(')');
                    var d = new DelimiterAtom { Left = "(", Right = ")" };
                    d.AddRange(DelimiterAtom.BodyB, args);
                    var wrap2 = new MathListAtom();
                    wrap2.Add(MathListAtom.Body, fn);
                    wrap2.Add(MathListAtom.Body, d);
                    return wrap2;
                }

                // bare accents: hat x, bar x, vec x, dot x, ddot x, tilde x,
                // overline x, underline x, cancel x, widehat x, widetilde x
                if (AccentKinds.TryGetValue(word, out var ak))
                {
                    // {..} after an accent is grouping only — braces not shown
                    MathAtom target;
                    SkipWs();
                    if (Peek() == '{')
                    {
                        Next();
                        var inner = ParseList('}');
                        Eat('}');
                        var wrap = new MathListAtom();
                        wrap.AddRange(MathListAtom.Body, inner.Count > 0 ? inner : new List<MathAtom> { new PlaceholderAtom() });
                        target = wrap;
                    }
                    else target = ParsePrimary() ?? new PlaceholderAtom();
                    var acc = new AccentAtom { Kind = ak };
                    acc.Add(AccentAtom.BodyB, target);
                    return acc;
                }

                // named operators / large ops / symbols / greek
                if (NamedSymbols.TryGetValue(word, out var sym2))
                    return new TextAtom(sym2, SymbolFont(word));

                // plain identifier — multi-letter words stay upright only for
                // known functions; everything else is italic variables
                return new TextAtom(word, "italic");
            }

            private static bool IsFontCmd(string w) => FontKinds.ContainsKey(w);
            private static void ApplyFont(List<MathAtom> atoms, string cmd)
            {
                var fk = FontKinds[cmd];
                foreach (var a in atoms)
                    foreach (var d in a.SelfAndDescendants())
                        if (d is TextAtom t) t.FontKind = fk;
            }

            private static readonly Dictionary<string, string> FontKinds = new()
            {
                ["bb"] = "bb", ["cc"] = "cal", ["cal"] = "cal", ["fr"] = "frak",
                ["frak"] = "frak", ["tt"] = "mono", ["bf"] = "bold", ["bold"] = "bold",
                ["it"] = "italic", ["rm"] = "upright", ["sf"] = "italic",
            };

            private static readonly Dictionary<string, string> AccentKinds = new()
            {
                ["hat"] = "hat", ["bar"] = "bar", ["overline"] = "overline",
                ["underline"] = "underbar", ["vec"] = "vec", ["dot"] = "dot",
                ["ddot"] = "ddot", ["tilde"] = "tilde", ["widehat"] = "widehat",
                ["widetilde"] = "widetilde", ["cancel"] = "cancel",
                ["bcancel"] = "bcancel", ["xcancel"] = "xcancel",
            };

            private static TextAtom FunctionName(string w) => w switch
            {
                "sin" or "cos" or "tan" or "sec" or "csc" or "cot"
                or "sinh" or "cosh" or "tanh" or "coth" or "arcsin" or "arccos" or "arctan"
                or "log" or "ln" or "lg" or "exp" or "det" or "dim" or "gcd" or "lcm"
                or "lim" or "limsup" or "liminf" or "max" or "min" or "sup" or "inf"
                or "arg" or "deg" or "ker" or "hom" or "mod" or "Pr" or "Im" or "Re"
                    => new TextAtom(w, "upright"),
                _ => new TextAtom(w, "italic"),
            };

            private static string SymbolFont(string w) =>
                w is "sum" or "prod" or "int" or "iint" or "iiint" or "oint"
                or "bigcap" or "bigcup" or "bigoplus" or "bigotimes" or "coprod"
                or "infty" or "partial" or "nabla" or "del" or "grad" or "ell" or "hbar"
                or "Re" or "Im" or "aleph" or "wp" or "emptyset" or "angle" or "measuredangle"
                    ? "upright" : "italic";

            /// <summary>word → symbol text (greek, named ops, large ops, relations).</summary>
            private static readonly Dictionary<string, string> NamedSymbols = new()
            {
                ["alpha"]="α",["beta"]="β",["gamma"]="γ",["delta"]="δ",["epsilon"]="ε",
                ["varepsilon"]="ε",["zeta"]="ζ",["eta"]="η",["theta"]="θ",["vartheta"]="ϑ",
                ["iota"]="ι",["kappa"]="κ",["lambda"]="λ",["mu"]="μ",["nu"]="ν",["xi"]="ξ",
                ["pi"]="π",["rho"]="ρ",["varrho"]="ϱ",["sigma"]="σ",["varsigma"]="ς",
                ["tau"]="τ",["upsilon"]="υ",["phi"]="φ",["varphi"]="φ",["chi"]="χ",
                ["psi"]="ψ",["omega"]="ω",
                ["Gamma"]="Γ",["Delta"]="Δ",["Theta"]="Θ",["Lambda"]="Λ",["Xi"]="Ξ",
                ["Pi"]="Π",["Sigma"]="Σ",["Upsilon"]="Υ",["Phi"]="Φ",["Psi"]="Ψ",["Omega"]="Ω",
                ["sum"]="∑",["prod"]="∏",["int"]="∫",["iint"]="∬",["iiint"]="∭",["oint"]="∮",
                ["bigcap"]="⋂",["bigcup"]="⋃",["bigoplus"]="⨁",["bigotimes"]="⨂",
                ["coprod"]="∐",["lim"]="lim",["limsup"]="lim sup",["liminf"]="lim inf",
                ["sup"]="sup",["inf"]="inf",["max"]="max",["min"]="min",["arg"]="arg",
                ["det"]="det",["dim"]="dim",["gcd"]="gcd",["lcm"]="lcm",["deg"]="deg",
                ["ker"]="ker",["hom"]="hom",["mod"]="mod",["Pr"]="Pr",["Im"]="Im",["Re"]="Re",
                ["infty"]="∞",["oo"]="∞",["partial"]="∂",["nabla"]="∇",["del"]="∇",
                ["grad"]="∇",["ell"]="ℓ",["hbar"]="ℏ",["aleph"]="ℵ",["wp"]="℘",
                ["emptyset"]="∅",["angle"]="∠",["measuredangle"]="∡",["prime"]="′",
                ["forall"]="∀",["exists"]="∃",["nexists"]="∄",["neg"]="¬",
                ["land"]="∧",["lor"]="∨",["therefore"]="∴",["because"]="∵",
                ["subset"]="⊂",["sub"]="⊂",["sube"]="⊆",["supset"]="⊃",["supseteq"]="⊇",
                ["supsete"]="⊇",["sups"]="⊃",["and"]="∧",["or"]="∨",["not"]="¬",
                ["implies"]="⇒",["impliedby"]="⇐",["iff"]="⇔",["union"]="∪",
                ["intersect"]="∩",
                ["cup"]="∪",["cap"]="∩",["setminus"]="∖",["in"]="∈",["notin"]="∉",
                ["ni"]="∋",["vdash"]="⊢",["dashv"]="⊣",["models"]="⊨",
                ["prec"]="≺",["succ"]="≻",["preceq"]="≼",["succeq"]="≽",
                ["ll"]="≪",["gg"]="≫",["triangleq"]="≜",["oplus"]="⊕",["otimes"]="⊗",
                ["odot"]="⊙",["circ"]="∘",["bullet"]="•",["star"]="⋆",["dagger"]="†",
                ["ddagger"]="‡",["checkmark"]="✓",["degree"]="°",["perp"]="⊥",
                ["parallel"]="∥",["mid"]="∣",["propto"]="∝",["approx"]="≈",
                ["equiv"]="≡",["sim"]="∼",["simeq"]="≃",["cong"]="≅",
                ["triangle"]="△",["square"]="□",["Diamond"]="◇",["S"]="§",["P"]="¶",
            };

            /// <summary>Longest-match multi-char symbol at the cursor.</summary>
            private static readonly string[] SymbolSeqs =
            {
                "<->", "->", "<-", "=>", "=<", "<=", ">=", "!=", "==", "+-", "-+",
                "**", "||", "...", "<<", ">>", "~~", "->>", "|->", "<=>", "<==",
            };
            private static readonly Dictionary<string, string> SymbolMap = new()
            {
                ["<->"]="↔",["->"]="→",["<-"]="←",["=>"]="⇒",["=<"]="⇐",
                ["<="]="≤",[">="]="≥",["!="]="≠",["=="]="=",["+-"]="±",["-+"]="∓",
                ["**"]="∗",["||"]="‖",["..."]="…",["<<"]="≪",[">>"]="≫",
                ["~~"]="≈",["->>"]="↠",["|->"]="↦",["<=>"]="⇔",["<=="]="⇐",
            };

            private string? MatchSymbol()
            {
                foreach (var seq in SymbolSeqs)
                {
                    if (_i + seq.Length <= _s.Length
                        && string.CompareOrdinal(_s, _i, seq, 0, seq.Length) == 0)
                    {
                        // must start at a symbol-ish char boundary
                        _i += seq.Length;
                        return SymbolMap.TryGetValue(seq, out var rep) ? rep : seq;
                    }
                }
                return null;
            }

            private string ReadWord()
            {
                var sb = new StringBuilder();
                while (char.IsLetter(Peek()) || Peek() == '\\')
                {
                    if (Peek() == '\\') { sb.Append(Next()); continue; }
                    sb.Append(Next());
                }
                return sb.ToString();
            }

            /// <summary>( ... ) → DelimiterAtom group (or ArrayAtom if ';' splits rows).</summary>
            private MathAtom ParseGroup(char open, char close)
            {
                Next(); // consume open
                var inner = ParseList(close);
                Eat(close);
                return WrapGroup(open, close, inner);
            }

            /// <summary>|x| or ||x|| → DelimiterAtom with | or ‖ fences.</summary>
            private MathAtom ParseAbs()
            {
                Next(); // consume first |
                var norm = Peek() == '|';
                if (norm) Next();
                var inner = ParseList('|');
                if (Peek() == '|')
                {
                    Next();
                    if (norm && Peek() == '|') Next(); // second bar of ||..||
                }
                var d = new DelimiterAtom { Left = norm ? "‖" : "|", Right = norm ? "‖" : "|" };
                d.AddRange(DelimiterAtom.BodyB, inner.Count > 0 ? inner : new List<MathAtom> { new PlaceholderAtom() });
                return d;
            }

            /// <summary>[ ... ] or { ... } → delimiter; top-level ';' rows and ',' cols → ArrayAtom.</summary>
            private MathAtom ParseBracketGroup(char open, char close)
            {
                Next(); // consume open
                // rows[r] = list of cells; cell = list of atoms
                var rows = new List<List<List<MathAtom>>> { new() { new() } };
                var depth = 0;
                while (true)
                {
                    SkipWs();
                    var c = Peek();
                    if (c == '\0') break;
                    if (depth == 0 && c == close) { Next(); break; }
                    if (depth == 0 && c == ';') { Next(); rows.Add(new List<List<MathAtom>> { new() }); continue; }
                    if (depth == 0 && c == ',') { Next(); rows[^1].Add(new List<MathAtom>()); continue; }
                    if (c == '(' || c == '[' || c == '{') depth++;
                    else if (c == ')' || c == ']' || c == '}') depth--;
                    var atom = ParseExpr();
                    if (atom is not null) rows[^1][^1].Add(atom);
                    else if (c != '\0') Next();
                }

                var isMatrix = rows.Count > 1 || rows[0].Count > 1;
                if (!isMatrix)
                {
                    var flat = new List<MathAtom>();
                    foreach (var cell in rows[0]) flat.AddRange(cell);
                    return WrapGroup(open, close, flat);
                }
                var arr = new ArrayAtom { Kind = "array" };
                var maxCols = rows.Max(r => r.Count);
                for (var r = 0; r < rows.Count; r++)
                    for (var c = 0; c < maxCols; c++)
                    {
                        var cellAtoms = c < rows[r].Count ? rows[r][c] : new List<MathAtom>();
                        var cell = arr.Cell(r, c);
                        if (cellAtoms.Count == 0) cell.Add(new PlaceholderAtom());
                        else cell.AddRange(cellAtoms);
                    }
                return arr;
            }

            private MathAtom WrapGroup(char open, char close, List<MathAtom> inner)
            {
                if (inner.Count == 0) inner.Add(new PlaceholderAtom());
                var l = open == '(' ? "(" : open == '[' ? "[" : "{";
                var r = close == ')' ? ")" : close == ']' ? "]" : "}";
                var d = new DelimiterAtom { Left = l, Right = r };
                d.AddRange(DelimiterAtom.BodyB, inner);
                return d;
            }
        }
    }
}
