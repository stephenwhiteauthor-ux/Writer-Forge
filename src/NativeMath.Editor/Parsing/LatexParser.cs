using System.Text;
using NativeMath.Editor.Model;

namespace NativeMath.Editor.Parsing
{
    /// <summary>A LaTeX parse problem: char offset into the source + message.</summary>
    public sealed record LatexDiagnostic(int Position, string Message);

    /// <summary>
    /// Parses LaTeX math source into a MathAtom tree. Supports the command set
    /// the Mathematics ribbon produces: \frac, \sqrt[{}, scripts ^ _ {},
    /// \begin{matrix|pmatrix|cases|aligned}, delimiters \left \right,
    /// accents, and a symbol table covering the ribbon's symbol grids.
    /// </summary>
    public static class LatexParser
    {
        private static readonly Dictionary<string, string> Symbols = new(StringComparer.Ordinal)
        {
            // relations
            [@"\pm"] = "±", [@"\mp"] = "∓", [@"\times"] = "×", [@"\div"] = "÷",
            [@"\cdot"] = "·", [@"\ast"] = "∗", [@"\star"] = "⋆", [@"\circ"] = "∘",
            [@"\bullet"] = "•", [@"\oplus"] = "⊕", [@"\otimes"] = "⊗",
            [@"\odot"] = "⊙", [@"\oslash"] = "⊘", [@"\dagger"] = "†", [@"\ddagger"] = "‡",
            [@"\le"] = "≤", [@"\leq"] = "≤", [@"\ge"] = "≥", [@"\geq"] = "≥",
            [@"\ne"] = "≠", [@"\neq"] = "≠", [@"\approx"] = "≈", [@"\equiv"] = "≡",
            [@"\sim"] = "∼", [@"\simeq"] = "≃", [@"\cong"] = "≅", [@"\propto"] = "∝",
            [@"\ll"] = "≪", [@"\gg"] = "≫", [@"\prec"] = "≺", [@"\succ"] = "≻",
            [@"\preceq"] = "⪯", [@"\succeq"] = "⪰", [@"\subset"] = "⊂", [@"\supset"] = "⊃",
            [@"\subseteq"] = "⊆", [@"\supseteq"] = "⊇", [@"\in"] = "∈", [@"\notin"] = "∉",
            [@"\ni"] = "∋", [@"\vdash"] = "⊢", [@"\dashv"] = "⊣", [@"\models"] = "⊨",
            [@"\perp"] = "⊥", [@"\parallel"] = "∥", [@"\mid"] = "∣", [@"\nmid"] = "∤",
            [@"\smile"] = "⌣", [@"\frown"] = "⌢", [@"\asymp"] = "≍",
            // logic
            [@"\land"] = "∧", [@"\lor"] = "∨", [@"\lnot"] = "¬", [@"\neg"] = "¬",
            [@"\oplus"] = "⊕", [@"\Rightarrow"] = "⇒", [@"\Leftarrow"] = "⇐",
            [@"\Leftrightarrow"] = "⇔", [@"\leftrightarrow"] = "↔",
            [@"\rightarrow"] = "→", [@"\leftarrow"] = "←", [@"\mapsto"] = "↦",
            [@"\implies"] = "⇒", [@"\iff"] = "⇔", [@"\therefore"] = "∴", [@"\because"] = "∵",
            [@"\top"] = "⊤", [@"\bot"] = "⊥", [@"\forall"] = "∀", [@"\exists"] = "∃",
            [@"\nexists"] = "∄", [@"\emptyset"] = "∅", [@"\varnothing"] = "∅",
            [@"\blacksquare"] = "■", [@"\Box"] = "□", [@"\triangle"] = "△",
            // sets / combinatorics
            [@"\cup"] = "∪", [@"\cap"] = "∩", [@"\setminus"] = "∖", [@"\times"] = "×",
            [@"\prod"] = "∏", [@"\coprod"] = "∐", [@"\sum"] = "∑", [@"\bigcup"] = "⋃",
            [@"\bigcap"] = "⋂", [@"\bigoplus"] = "⨁", [@"\bigotimes"] = "⨂",
            [@"\setminus"] = "∖", [@"\wr"] = "≀", [@"\triangleleft"] = "⊲",
            [@"\triangleright"] = "⊳", [@"\langle"] = "⟨", [@"\rangle"] = "⟩",
            // arrows
            [@"\uparrow"] = "↑", [@"\downarrow"] = "↓", [@"\updownarrow"] = "↕",
            [@"\Uparrow"] = "⇑", [@"\Downarrow"] = "⇓", [@"\nearrow"] = "↗",
            [@"\searrow"] = "↘", [@"\nwarrow"] = "↖", [@"\swarrow"] = "↙",
            [@"\hookrightarrow"] = "↪", [@"\twoheadrightarrow"] = "↠",
            [@"\rightsquigarrow"] = "⇝", [@"\leadsto"] = "⇝",
            // operators / calculus
            [@"\int"] = "∫", [@"\iint"] = "∬", [@"\iiint"] = "∭", [@"\oint"] = "∮",
            [@"\oiint"] = "∯", [@"\nabla"] = "∇", [@"\partial"] = "∂",
            [@"\infty"] = "∞", [@"\sum"] = "∑", [@"\prod"] = "∏",
            [@"\lim"] = "lim", [@"\sup"] = "sup", [@"\inf"] = "inf",
            [@"\max"] = "max", [@"\min"] = "min", [@"\gcd"] = "gcd", [@"\lcm"] = "lcm",
            [@"\det"] = "det", [@"\dim"] = "dim", [@"\ker"] = "ker", [@"\deg"] = "deg",
            [@"\arg"] = "arg", [@"\sin"] = "sin", [@"\cos"] = "cos", [@"\tan"] = "tan",
            [@"\sec"] = "sec", [@"\csc"] = "csc", [@"\cot"] = "cot",
            [@"\arcsin"] = "arcsin", [@"\arccos"] = "arccos", [@"\arctan"] = "arctan",
            [@"\sinh"] = "sinh", [@"\cosh"] = "cosh", [@"\tanh"] = "tanh",
            [@"\exp"] = "exp", [@"\log"] = "log", [@"\ln"] = "ln", [@"\lg"] = "lg",
            [@"\pmod"] = "mod", [@"\bmod"] = "mod", [@"\Pr"] = "Pr",
            // misc
            [@"\alpha"] = "α", [@"\beta"] = "β", [@"\gamma"] = "γ", [@"\delta"] = "δ",
            [@"\epsilon"] = "ε", [@"\varepsilon"] = "ε", [@"\zeta"] = "ζ",
            [@"\eta"] = "η", [@"\theta"] = "θ", [@"\vartheta"] = "ϑ",
            [@"\iota"] = "ι", [@"\kappa"] = "κ", [@"\lambda"] = "λ", [@"\mu"] = "μ",
            [@"\nu"] = "ν", [@"\xi"] = "ξ", [@"\pi"] = "π", [@"\varpi"] = "ϖ",
            [@"\rho"] = "ρ", [@"\varrho"] = "ϱ", [@"\sigma"] = "σ", [@"\varsigma"] = "ς",
            [@"\tau"] = "τ", [@"\upsilon"] = "υ", [@"\phi"] = "φ", [@"\varphi"] = "φ",
            [@"\chi"] = "χ", [@"\psi"] = "ψ", [@"\omega"] = "ω",
            [@"\Gamma"] = "Γ", [@"\Delta"] = "Δ", [@"\Theta"] = "Θ", [@"\Lambda"] = "Λ",
            [@"\Xi"] = "Ξ", [@"\Pi"] = "Π", [@"\Sigma"] = "Σ", [@"\Upsilon"] = "Υ",
            [@"\Phi"] = "Φ", [@"\Psi"] = "Ψ", [@"\Omega"] = "Ω",
            [@"\hbar"] = "ℏ", [@"\imath"] = "ı", [@"\jmath"] = "ȷ", [@"\ell"] = "ℓ",
            [@"\Re"] = "ℜ", [@"\Im"] = "ℑ", [@"\aleph"] = "ℵ", [@"\beth"] = "ℶ",
            [@"\gimel"] = "ℷ", [@"\daleth"] = "ℸ", [@"\wp"] = "℘", [@"\partial"] = "∂",
            [@"\prime"] = "′", [@"\hbar"] = "ℏ",
            // delimiters / misc
            [@"\lfloor"] = "⌊", [@"\rfloor"] = "⌋", [@"\lceil"] = "⌈", [@"\rceil"] = "⌉",
            [@"\lbrace"] = "{", [@"\rbrace"] = "}", [@"\langle"] = "⟨", [@"\rangle"] = "⟩",
            [@"\|"] = "‖", [@"\vert"] = "|", [@"\Vert"] = "‖",
            [@"\angle"] = "∠", [@"\measuredangle"] = "∡", [@"\triangle"] = "△",
            [@"\square"] = "□", [@"\Diamond"] = "◇", [@"\diamondsuit"] = "♦",
            [@"\clubsuit"] = "♣", [@"\heartsuit"] = "♥", [@"\spadesuit"] = "♠",
            [@"\degree"] = "°", [@"\circ"] = "∘", [@"\bullet"] = "•",
            [@"\ldots"] = "…", [@"\cdots"] = "⋯", [@"\vdots"] = "⋮", [@"\ddots"] = "⋱",
            [@"\colon"] = ":", [@"\to"] = "→", [@"\gets"] = "←",
            // big operators handled structurally; keep symbol for fallback
            [@"\neq"] = "≠",
        };

        static LatexParser()
        {
            // extended symbol coverage (indexer overwrites — safe for dupes)
            void S(string cmd, string glyph) => Symbols[cmd] = glyph;
            S(@"\sphericalangle", "∢"); S(@"\rtimes", "⋊"); S(@"\ltimes", "⋉");
            S(@"\rightleftharpoons", "⇌"); S(@"\leftrightharpoons", "⇋");
            S(@"\ncong", "≇"); S(@"\nequiv", "≢"); S(@"\napprox", "≉"); S(@"\nsim", "≁");
            S(@"\nsupset", "⊅"); S(@"\nsupseteq", "⊉"); S(@"\nsubset", "⊄"); S(@"\nsubseteq", "⊈");
            S(@"\nparallel", "∦"); S(@"\nmid", "∤"); S(@"\nvdash", "⊬"); S(@"\nvDash", "⊭");
            S(@"\nVdash", "⊮"); S(@"\nVDash", "⊯");
            S(@"\nless", "≮"); S(@"\ngtr", "≯"); S(@"\nleq", "≰"); S(@"\ngeq", "≱");
            S(@"\nprec", "⊀"); S(@"\nsucc", "⊁"); S(@"\npreceq", "⋠"); S(@"\nsucceq", "⋡");
            S(@"\subsetneq", "⊊"); S(@"\supsetneq", "⊋");
            S(@"\between", "≬"); S(@"\pitchfork", "⋔"); S(@"\divideontimes", "⋇");
            S(@"\boxdot", "⊡"); S(@"\boxplus", "⊞"); S(@"\boxminus", "⊟");
            S(@"\boxtimes", "⊠"); S(@"\circledast", "⊛"); S(@"\circledcirc", "⊚");
            S(@"\circleddash", "⊝"); S(@"\intercal", "⊺"); S(@"\obar", "⌽");
            S(@"\sqcap", "⊓"); S(@"\sqcup", "⊔"); S(@"\uplus", "⊎");
            S(@"\veebar", "⊻"); S(@"\barwedge", "⊼"); S(@"\doublecap", "⋒");
            S(@"\doublecup", "⋓"); S(@"\curlywedge", "⋏"); S(@"\curlyvee", "⋎");
            S(@"\And", "⩓"); S(@"\Or", "⩔");
            S(@"\exists", "∃"); S(@"\nexists", "∄"); S(@"\Finv", "Ⅎ"); S(@"\Game", "⅁");
            S(@"\eth", "ð"); S(@"\hbar", "ℏ"); S(@"\hslash", "ℏ");
            S(@"\Bbbk", "𝕜"); S(@"\BbbN", "ℕ"); S(@"\BbbR", "ℝ"); S(@"\BbbZ", "ℤ");
            S(@"\BbbQ", "ℚ"); S(@"\BbbC", "ℂ"); S(@"\BbbH", "ℍ"); S(@"\BbbP", "ℙ");
            S(@"\varnothing", "∅"); S(@"\complement", "∁");
            S(@"\restriction", "↾"); S(@"\upharpoonright", "↾");
            S(@"\downharpoonright", "⇁"); S(@"\rightharpoonup", "⇀");
            S(@"\rightharpoondown", "⇁"); S(@"\leftharpoonup", "↼");
            S(@"\leftharpoondown", "↽");
            S(@"\upuparrows", "⇈"); S(@"\downdownarrows", "⇊");
            S(@"\leftleftarrows", "⇇"); S(@"\rightleftarrows", "⇆");
            S(@"\Lsh", "↰"); S(@"\Rsh", "↱"); S(@"\looparrowright", "↬");
            S(@"\curvearrowright", "↷"); S(@"\circlearrowright", "↻");
            S(@"\multimap", "⊸"); S(@"\rightmoon", "☽");
            S(@"\longleftarrow", "⟵"); S(@"\longrightarrow", "⟶");
            S(@"\longleftrightarrow", "⟷"); S(@"\Longleftarrow", "⟸");
            S(@"\Longrightarrow", "⟹"); S(@"\Longleftrightarrow", "⟺");
            S(@"\longmapsto", "⟼"); S(@"\dashleftarrow", "⇠");
            S(@"\dashrightarrow", "⇢"); S(@"\circlearrowleft", "↺");
            S(@"\curvearrowleft", "↶"); S(@"\upuparrow", "↟");
            S(@"\downdownarrow", "↡");
            S(@"\nleftarrow", "↚"); S(@"\nrightarrow", "↛");
            S(@"\nLeftarrow", "⇍"); S(@"\nRightarrow", "⇏");
            S(@"\nleftrightarrow", "↮"); S(@"\nLeftrightarrow", "⇎");
            S(@"\twoheadleftarrow", "↞"); S(@"\leftarrowtail", "↢");
            S(@"\looparrowleft", "↫"); S(@"\leftrightsquigarrow", "↭");
            S(@"\rightsquigarrow", "⇝");
            S(@"\amalg", "⨿"); S(@"\ominus", "⊖");
            S(@"\bigcirc", "○"); S(@"\wr", "≀"); S(@"\diamond", "⋄");
            S(@"\lhd", "⊲"); S(@"\rhd", "⊳"); S(@"\unlhd", "⊴"); S(@"\unrhd", "⊵");
            S(@"\centerdot", "⋅"); S(@"\dotplus", "∔");
            S(@"\backslash", "\\"); S(@"\smallsetminus", "\\");
            S(@"\Cap", "⋒"); S(@"\Cup", "⋓");
            S(@"\vee", "∨"); S(@"\wedge", "∧");
            S(@"\Vdash", "⊩"); S(@"\Vvdash", "⊪");
            S(@"\vartriangle", "△"); S(@"\blacktriangle", "▲");
            S(@"\triangledown", "▽"); S(@"\blacktriangledown", "▼");
            S(@"\blacklozenge", "⧫"); S(@"\lozenge", "◊");
            S(@"\circledR", "®"); S(@"\maltese", "✠");
            S(@"\degree", "°"); S(@"\prime", "′"); S(@"\prime", "′");
            S(@"\dprime", "″"); S(@"\trprime", "‴");
            S(@"\backprime", "‵"); S(@"\angle", "∠"); S(@"\measuredangle", "∡");
            S(@"\sphericalangle", "∢"); S(@"\perp", "⊥"); S(@"\parallel", "∥");
            S(@"\nparallel", "∦"); S(@"\mid", "∣"); S(@"\nmid", "∤");
            S(@"\smile", "⌣"); S(@"\frown", "⌢"); S(@"\asymp", "≍");
            S(@"\bowtie", "⋈"); S(@"\Join", "⋈"); S(@"\propto", "∝");
            S(@"\models", "⊨"); S(@"\nvDash", "⊭"); S(@"\nVDash", "⊯");
            S(@"\therefore", "∴"); S(@"\because", "∵");
            S(@"\blacksquare", "■"); S(@"\Box", "□"); S(@"\Diamond", "◇");
            S(@"\circ", "∘"); S(@"\bullet", "•"); S(@"\cdot", "·");
            S(@"\ast", "∗"); S(@"\star", "⋆"); S(@"\oplus", "⊕");
            S(@"\otimes", "⊗"); S(@"\oslash", "⊘"); S(@"\odot", "⊙");
            S(@"\times", "×"); S(@"\div", "÷"); S(@"\pm", "±"); S(@"\mp", "∓");
            S(@"\dagger", "†"); S(@"\ddagger", "‡");
            S(@"\lfloor", "⌊"); S(@"\rfloor", "⌋"); S(@"\lceil", "⌈"); S(@"\rceil", "⌉");
            S(@"\langle", "⟨"); S(@"\rangle", "⟩"); S(@"\lvert", "|"); S(@"\rvert", "|");
            S(@"\Vert", "‖"); S(@"\vert", "|"); S(@"\lVert", "‖"); S(@"\rVert", "‖");
            S(@"\lbrace", "{"); S(@"\rbrace", "}"); S(@"\{", "{"); S(@"\}", "}");
            S(@"\uparrow", "↑"); S(@"\downarrow", "↓"); S(@"\updownarrow", "↕");
            S(@"\Uparrow", "⇑"); S(@"\Downarrow", "⇓");
            S(@"\nearrow", "↗"); S(@"\searrow", "↘"); S(@"\nwarrow", "↖"); S(@"\swarrow", "↙");
            S(@"\hookrightarrow", "↪"); S(@"\hookleftarrow", "↩");
            S(@"\twoheadrightarrow", "↠"); S(@"\twoheadleftarrow", "↞");
            S(@"\rightarrowtail", "↣"); S(@"\leftarrowtail", "↢");
            S(@"\mapsto", "↦"); S(@"\gets", "←"); S(@"\to", "→");
            S(@"\implies", "⇒"); S(@"\impliedby", "⇐"); S(@"\iff", "⇔");
            S(@"\Rightarrow", "⇒"); S(@"\Leftarrow", "⇐"); S(@"\Leftrightarrow", "⇔");
            S(@"\leftrightarrow", "↔"); S(@"\rightarrow", "→"); S(@"\leftarrow", "←");
            S(@"\leftharpoonup", "↼"); S(@"\rightharpoonup", "⇀");
            S(@"\leftharpoondown", "↽"); S(@"\rightharpoondown", "⇁");
            S(@"\rightleftharpoonup", "⇌"); S(@"\rightleftharpoondown", "⇋");
            S(@"\leftrightharpoonup", "⥎"); S(@"\leftrightharpoondown", "⥏");
        }

        private static readonly HashSet<string> Functions = new(StringComparer.Ordinal)
        {
            "sin","cos","tan","sec","csc","cot","arcsin","arccos","arctan",
            "sinh","cosh","tanh","coth","exp","log","ln","lg","lim","sup","inf",
            "max","min","gcd","lcm","det","dim","ker","deg","arg","Pr","mod",
        };

        /// <summary>Parse LaTeX source into a MathListAtom.</summary>
        public static MathListAtom Parse(string latex) => Parse(latex, null);

        /// <summary>Parse LaTeX source, collecting diagnostics (unknown commands,
        /// unclosed groups, stray braces) into <paramref name="diagnostics"/> when given.</summary>
        public static MathListAtom Parse(string latex, IList<LatexDiagnostic>? diagnostics)
        {
            var p = new Parser(latex, diagnostics);
            var root = new MathListAtom();
            root.AddRange(MathListAtom.Body, p.ParseSequence());
            return root;
        }

        private sealed class Parser
        {
            private readonly string _s;
            private readonly IList<LatexDiagnostic>? _diag;
            private int _i;
            public Parser(string s, IList<LatexDiagnostic>? diag) { _s = s; _diag = diag; }

            private void Diag(int pos, string msg) => _diag?.Add(new LatexDiagnostic(pos, msg));

            public bool Eof => _i >= _s.Length;
            public char Peek => Eof ? '\0' : _s[_i];
            public char Next() => Eof ? '\0' : _s[_i++];

            public void SkipSpace() { while (!Eof && char.IsWhiteSpace(Peek)) _i++; }

            public bool Consume(char c)
            {
                SkipSpace();
                if (!Eof && Peek == c) { _i++; return true; }
                return false;
            }

            public bool Consume(string s)
            {
                SkipSpace();
                if (_i + s.Length <= _s.Length && string.CompareOrdinal(_s, _i, s, 0, s.Length) == 0)
                { _i += s.Length; return true; }
                return false;
            }

            /// <summary>Read a {…} group, or a single token when unbraced
            /// (TeX semantics: \frac12 → num=1, den=2; x_1+y → subscript is just 1).</summary>
            public List<MathAtom> ReadGroup()
            {
                SkipSpace();
                var bracePos = _i;
                if (Consume('{'))
                {
                    var atoms = ParseSequence("}");
                    if (!Consume('}')) Diag(bracePos, "Unclosed '{' — missing '}'");
                    return atoms;
                }
                var single = ParseAtom();
                return single is null ? new List<MathAtom>() : new List<MathAtom> { single };
            }

            /// <summary>Read a {...} group and return its raw inner source (no parsing).</summary>
            private string ReadRawGroup()
            {
                SkipSpace();
                var bracePos = _i;
                if (!Consume('{')) return "";
                var depth = 1;
                var start = _i;
                while (!Eof && depth > 0)
                {
                    if (Peek == '{') depth++;
                    else if (Peek == '}') depth--;
                    if (depth == 0) break;
                    _i++;
                }
                var raw = _s[start.._i];
                if (!Consume('}')) Diag(bracePos, "Unclosed '{' — missing '}'");
                return raw;
            }

            /// <summary>Parse atoms until end, a stop string, or EOF.</summary>
            public List<MathAtom> ParseSequence(string? stopAt = null, bool stopAtSpace = false)
            {
                var atoms = new List<MathAtom>();
                while (!Eof)
                {
                    if (stopAt is not null)
                    {
                        // command stops must not match a longer command name
                        // (\right must not match \rightarrow)
                        if (stopAt == @"\right" ? MatchCommandBoundary(@"\right") : Consume(stopAt)) break;
                    }
                    if (stopAtSpace && char.IsWhiteSpace(Peek)) break;
                    var atom = ParseAtom();
                    if (atom is null) break;
                    atoms.Add(WrapScripts(atom));
                }
                return atoms;
            }

            /// <summary>True when the input at the cursor is exactly this command
            /// (not a prefix of a longer one like \rightarrow).</summary>
            private bool MatchCommandBoundary(string cmd)
            {
                SkipSpace();
                if (_i + cmd.Length > _s.Length) return false;
                if (string.CompareOrdinal(_s, _i, cmd, 0, cmd.Length) != 0) return false;
                var after = _i + cmd.Length;
                return after >= _s.Length || !char.IsLetter(_s[after]);
            }

            private bool ConsumeCommand(string cmd)
            {
                SkipSpace();
                if (!MatchCommandBoundary(cmd)) return false;
                _i += cmd.Length;
                return true;
            }

            private bool AtRowSep() =>
                _i + 1 < _s.Length && _s[_i] == '\\' && _s[_i + 1] == '\\';

            private bool AtEnvEnd() => MatchCommandBoundary(@"\end");

            /// <summary>Attach trailing ^{…} / _{…} to the preceding atom as a ScriptsAtom.</summary>
            private MathAtom WrapScripts(MathAtom inner)
            {
                ScriptsAtom? scripts = null;
                while (true)
                {
                    if (Consume('^'))
                    {
                        scripts ??= WrapInScripts(inner);
                        scripts.AddRange(ScriptsAtom.SupB, ReadGroup());
                    }
                    else if (Consume('_'))
                    {
                        scripts ??= WrapInScripts(inner);
                        scripts.AddRange(ScriptsAtom.SubB, ReadGroup());
                    }
                    else break;
                }
                return scripts ?? inner;
            }

            private static ScriptsAtom WrapInScripts(MathAtom inner)
            {
                var s = new ScriptsAtom { Layout = ScriptLayout.SuperSub };
                s.Add(ScriptsAtom.BaseB, inner);
                return s;
            }

            private MathAtom? ParseAtom()
            {
                SkipSpace();
                if (Eof) return null;

                char c = Peek;
                if (c == '\\') return ParseCommand();
                if (c == '{') { var g = ReadGroup(); return Wrap(g); }
                if (c == '}') { _i++; Diag(_i - 1, "Unexpected '}' with no matching '{'"); return new TextAtom("}", "upright"); }
                if (c == '^' || c == '_') return null; // handled by script attachment
                if (c == '&') { _i++; return null; }

                // unicode symbol or text run
                _i++;
                var sb = new StringBuilder();
                sb.Append(c);
                while (!Eof && !char.IsWhiteSpace(Peek) && Peek is not ('\\' or '{' or '}' or '^' or '_' or '&' or ']'))
                    sb.Append(Next());
                var text = sb.ToString();
                return ClassifyText(text);
            }

            private static MathAtom Wrap(List<MathAtom> atoms)
            {
                if (atoms.Count == 1) return atoms[0];
                var list = new MathListAtom();
                list.AddRange(MathListAtom.Body, atoms);
                return list;
            }

            private MathAtom ClassifyText(string text)
            {
                // digits → upright
                if (text.All(char.IsDigit) || text == ",")
                    return new TextAtom(text, "upright");
                if (text.Length == 1 && char.IsLetter(text[0]))
                    return new TextAtom(text); // italic variable
                if (text.All(ch => ch is >= '0' and <= '9' or '.' or ','))
                    return new TextAtom(text, "upright");
                return new TextAtom(text, "upright");
            }

            private MathAtom ParseCommand()
            {
                var cmdStart = _i;
                _i++; // backslash
                var name = new StringBuilder();
                while (!Eof && char.IsLetter(Peek)) name.Append(Next());
                if (name.Length == 0 && !Eof) name.Append(Next()); // single-char command like \|
                var cmd = "\\" + name;

                // symbol?
                if (Symbols.TryGetValue(cmd, out var sym))
                {
                    // non-letter symbols and named operators render upright;
                    // letter symbols (α, β…) stay italic like variables
                    var kind = sym.All(ch => !char.IsLetter(ch)) || IsOperator(sym) ? "upright" : "italic";
                    return new TextAtom(sym, kind);
                }

                switch (cmd)
                {
                    case @"\frac":
                    case @"\dfrac":
                    case @"\tfrac":
                    case @"\cfrac":
                        return MakeFraction(ReadGroup(), ReadGroup(), FractionStyle.Stacked);
                    case @"\binom":
                    case @"\dbinom":
                    case @"\tbinom":
                        var bf = MakeFraction(ReadGroup(), ReadGroup(), FractionStyle.Stacked);
                        bf.HasBar = false;
                        return bf;
                    case @"\sqrt":
                        var rad = new RadicalAtom();
                        if (Consume('['))
                        {
                            rad.AddRange(RadicalAtom.DegreeB, ParseSequence("]"));
                            Consume(']');
                        }
                        rad.AddRange(RadicalAtom.BodyB, ReadGroup());
                        return rad;
                    case @"\left":
                        var ldelim = ReadDelimiter();
                        var leftBody = ParseSequence(@"\right");
                        ConsumeCommand(@"\right");
                        var rdelim = ReadDelimiter();
                        var del = new DelimiterAtom { Left = ldelim, Right = rdelim };
                        del.AddRange(DelimiterAtom.BodyB, leftBody);
                        return del;
                    case @"\begin":
                        return ParseEnvironment();
                    case @"\hat": case @"\vec": case @"\tilde": case @"\dot":
                    case @"\ddot": case @"\bar": case @"\overline": case @"\underline":
                    case @"\overbrace": case @"\underbrace": case @"\cancel":
                    case @"\bcancel": case @"\xcancel":
                        var acc = new AccentAtom
                        {
                            Kind = cmd.TrimStart('\\') switch
                            {
                                "hat" => "hat", "vec" => "vec", "tilde" => "tilde",
                                "dot" => "dot", "ddot" => "ddot", "bar" => "bar",
                                "overline" => "overline", "underline" => "underbar",
                                "overbrace" => "braceOver", "underbrace" => "braceUnder",
                                "cancel" => "cancel", "bcancel" => "bcancel", "xcancel" => "xcancel",
                                _ => "hat",
                            },
                        };
                        acc.AddRange(AccentAtom.BodyB, ReadGroup());
                        if (acc.Kind is "braceOver" or "braceUnder")
                        {
                            // optional ^{label} / _{label}
                            if (Consume('^')) acc.AddRange(AccentAtom.LabelB, ReadGroup());
                            if (Consume('_')) acc.AddRange(AccentAtom.LabelB, ReadGroup());
                        }
                        return acc;
                    case @"\mathrm": case @"\mathbf": case @"\mathit": case @"\mathsf":
                    case @"\mathtt": case @"\mathcal": case @"\mathbb": case @"\mathfrak":
                        var kind = cmd.TrimStart('\\') switch
                        {
                            "mathrm" => "upright", "mathbf" => "bold", "mathit" => "italic",
                            "mathsf" => "sans", "mathtt" => "mono", "mathcal" => "cal",
                            "mathbb" => "bb", "mathfrak" => "frak", _ => "upright",
                        };
                        return WrapFont(ReadGroup(), kind);
                    case @"\text":
                        return WrapFont(ReadGroup(), "upright");
                    case @"\,": case @"\;": case @"\:": case @"\!": case @"\ " :
                        return new TextAtom(" ", "upright");
                    case @"\ldots": case @"\cdots": case @"\vdots": case @"\ddots":
                        return new TextAtom(cmd.TrimStart('\\') switch
                        {
                            "ldots" => "…", "cdots" => "⋯", "vdots" => "⋮", "ddots" => "⋱", _ => "…",
                        }, "upright");
                    case @"\Big": case @"\big": case @"\Bigg": case @"\bigg":
                    case @"\Bigl": case @"\bigr": case @"\Biggl": case @"\biggr":
                        return ParseCommand(); // sizing commands are visual-only; parse inner
                    case @"\displaystyle": case @"\textstyle": case @"\scriptstyle":
                        return ParseSequence("}").Count > 0 ? Wrap(ParseSequence("}")) : new TextAtom("");
                    case @"\placeholder":
                        ReadGroup(); // optional hint text
                        return new PlaceholderAtom();
                    case @"\quad": return new TextAtom("  ", "upright");
                    case @"\qquad": return new TextAtom("    ", "upright");
                    case @"\operatorname":
                    case @"\mathop":
                        return WrapFont(ReadGroup(), "upright");
                    case @"\boxed":
                        var box = new BoxedAtom();
                        box.AddRange(BoxedAtom.BodyB, ReadGroup());
                        return box;
                    case @"\not":
                        // \not x or \not{...} — diagonal cancellation slash
                        List<MathAtom> notBody;
                        if (Peek == '{') notBody = ReadGroup();
                        else { var na = ParseAtom(); notBody = na is null ? new List<MathAtom>() : new List<MathAtom> { na }; }
                        var notAcc = new AccentAtom { Kind = "cancel" };
                        notAcc.AddRange(AccentAtom.BodyB, notBody);
                        return notAcc;
                    case @"\widehat": case @"\widetilde":
                    case @"\overrightarrow": case @"\overleftarrow":
                    case @"\overleftrightarrow":
                        var wacc = new AccentAtom
                        {
                            Kind = cmd.TrimStart('\\') switch
                            {
                                "widehat" => "widehat", "widetilde" => "widetilde",
                                "overrightarrow" => "overrightarrow",
                                "overleftarrow" => "overleftarrow",
                                _ => "overleftrightarrow",
                            },
                        };
                        wacc.AddRange(AccentAtom.BodyB, ReadGroup());
                        return wacc;
                    case @"\xrightarrow": case @"\xleftarrow":
                        // label above/below an arrow; optional body group follows
                        var rel = new AccentAtom
                        {
                            Kind = cmd.TrimStart('\\') == "xrightarrow" ? "xrightarrow" : "xleftarrow",
                        };
                        rel.AddRange(AccentAtom.LabelB, ReadGroup());
                        if (Peek == '{') rel.AddRange(AccentAtom.BodyB, ReadGroup());
                        return rel;
                    case @"\cancelto":
                        var ct = new AccentAtom { Kind = "cancelto" };
                        ct.AddRange(AccentAtom.LabelB, ReadGroup());
                        ct.AddRange(AccentAtom.BodyB, ReadGroup());
                        return ct;
                    case @"\bra":
                        var bra = new DelimiterAtom { Left = "⟨", Right = "|" };
                        bra.AddRange(DelimiterAtom.BodyB, ReadGroup());
                        return bra;
                    case @"\ket":
                        var ket = new DelimiterAtom { Left = "|", Right = "⟩" };
                        ket.AddRange(DelimiterAtom.BodyB, ReadGroup());
                        return ket;
                    case @"\braket":
                        var braket = new DelimiterAtom { Left = "⟨", Right = "⟩" };
                        braket.AddRange(DelimiterAtom.BodyB, ReadGroup());
                        return braket;
                    case @"\genfrac":
                        // \genfrac{ldelim}{rdelim}{thickness}{mathstyle}{num}{den}
                        var gl = ReadGroup(); var gr = ReadGroup();
                        var gt = ReadGroup(); var gs = ReadGroup();
                        var gf = MakeFraction(ReadGroup(), ReadGroup(), FractionStyle.Stacked);
                        gf.HasBar = !(gt.Count > 0 && gt[0] is TextAtom tt && tt.Text == "0pt");
                        if (gl.Count > 0 || gr.Count > 0)
                        {
                            var gd = new DelimiterAtom();
                            gd.Left = gl.Count > 0 && gl[0] is TextAtom lt ? lt.Text : "(";
                            gd.Right = gr.Count > 0 && gr[0] is TextAtom rt ? rt.Text : ")";
                            gd.AddRange(DelimiterAtom.BodyB, new[] { gf });
                            return gd;
                        }
                        return gf;
                    case @"\overarc":
                        var arc = new AccentAtom { Kind = "overarc" };
                        arc.AddRange(AccentAtom.BodyB, ReadGroup());
                        return arc;
                    case @"\overset": case @"\stackrel":
                        // \overset{top}{base} → base with top as superscript-ish label
                        var os = new AccentAtom { Kind = "braceOver" };
                        os.AddRange(AccentAtom.LabelB, ReadGroup());
                        os.AddRange(AccentAtom.BodyB, ReadGroup());
                        return os;
                    case @"\underset":
                        var us = new AccentAtom { Kind = "braceUnder" };
                        us.AddRange(AccentAtom.LabelB, ReadGroup());
                        us.AddRange(AccentAtom.BodyB, ReadGroup());
                        return us;
                    case @"\logicdiagram":
                    case @"\logic":
                        var ld = new LogicDiagramAtom();
                        if (Consume('['))
                        {
                            var sb = new StringBuilder();
                            while (!Eof && Peek != ']') sb.Append(Next());
                            Consume(']');
                            ld.DiagramStyle = sb.ToString().Trim();
                        }
                        ld.Expression = ReadRawGroup();
                        return ld;
                    case @"\kmap":
                    {
                        var size = ReadRawGroup();          // "2x4"
                        var bits = ReadRawGroup();          // "0110.1011"
                        var label = "";
                        SkipSpace();
                        if (Peek == '{') label = ReadRawGroup();
                        var km = new KMapAtom();
                        var parts = size.Split('x', 'X');
                        if (parts.Length == 2
                            && int.TryParse(parts[0], out var rr) && int.TryParse(parts[1], out var cc))
                        { km.Rows = rr; km.Cols = cc; }
                        km.Label = label;
                        for (var i = 0; i < km.CellCount && i < bits.Length; i++)
                            km.SetCell(i / km.Cols, i % km.Cols,
                                bits[i] == '1' ? 1 : bits[i] == '0' ? 0 : -1);
                        return km;
                    }
                    case @"\numberline":
                    {
                        var nl = new NumberLineAtom();
                        if (double.TryParse(ReadRawGroup(), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out var nmin)) nl.Min = nmin;
                        if (double.TryParse(ReadRawGroup(), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out var nmax)) nl.Max = nmax;
                        if (Consume('['))
                        {
                            var st = new StringBuilder();
                            while (!Eof && Peek != ']') st.Append(Next());
                            Consume(']');
                            nl.EndpointStyle = st.ToString().Trim();
                        }
                        // optional groups: marks ("v:c:label;…") then shade ("(a,b)"/"[a,b]")
                        for (var gi = 0; gi < 2; gi++)
                        {
                            SkipSpace();
                            if (Peek != '{') break;
                            var raw = ReadRawGroup();
                            if (raw.Contains(':')) ParseNumberLineMarks(nl, raw);
                            else ParseNumberLineShade(nl, raw);
                        }
                        return nl;
                    }
                    case @"\substack":
                        // \substack{a \\ b \\ c} → single-column array, no fences
                        var subRaw = ReadRawGroup();
                        var subArr = new ArrayAtom { LeftFence = ".", RightFence = ".", Kind = "subarray" };
                        var lines = subRaw.Split(new[] { "\\\\" }, StringSplitOptions.None);
                        for (var li = 0; li < lines.Length; li++)
                            subArr.Cell(li, 0).AddRange(LatexParser.Parse(lines[li]).Branch(MathListAtom.Body));
                        return subArr;
                    case @"\pmod":
                        var pm = new TextAtom("mod", "upright");
                        var paren = new DelimiterAtom { Left = "(", Right = ")" };
                        paren.AddRange(DelimiterAtom.BodyB, ReadGroup());
                        var seq = new List<MathAtom>();
                        var wrap = new MathListAtom();
                        wrap.Add(MathListAtom.Body, pm);
                        wrap.Add(MathListAtom.Body, paren);
                        return wrap;
                    default:
                        // unknown command → report it, then treat letters as upright text
                        Diag(cmdStart, $"Unknown command '{cmd}'");
                        return new TextAtom(name.ToString(), "upright");
                }
            }

            private static bool IsOperator(string sym) =>
                sym is "∫" or "∑" or "∏" or "∬" or "∭" or "∮" or "lim" or "sup" or "inf" or
                "max" or "min" or "gcd" or "lcm" or "det" or "dim" or "ker" or "deg" or
                "mod" or "sin" or "cos" or "tan" or "sec" or "csc" or "cot" or
                "exp" or "log" or "ln" or "Pr" or "arg";

            private static MathAtom WrapFont(List<MathAtom> atoms, string kind)
            {
                foreach (var a in atoms)
                    if (a is TextAtom t) t.FontKind = kind;
                return atoms.Count == 1 ? atoms[0] : Wrap(atoms);
            }

            private static FractionAtom MakeFraction(List<MathAtom> num, List<MathAtom> den, FractionStyle style)
            {
                var f = new FractionAtom { Style = style };
                f.AddRange(FractionAtom.Num, num.Count == 0 ? new[] { new PlaceholderAtom() } : num);
                f.AddRange(FractionAtom.Den, den.Count == 0 ? new[] { new PlaceholderAtom() } : den);
                return f;
            }

            private string ReadDelimiter()
            {
                SkipSpace();
                if (Eof) return ".";
                if (Peek == '\\')
                {
                    // escaped delimiter: \{ \} \| \langle \lfloor …
                    _i++;
                    var name = new StringBuilder();
                    while (!Eof && char.IsLetter(Peek)) name.Append(Next());
                    if (name.Length == 0 && !Eof) name.Append(Next());
                    return ("\\" + name) switch
                    {
                        @"\{" or @"\lbrace" => "{",
                        @"\}" or @"\rbrace" => "}",
                        @"\|" or @"\Vert" => "‖",
                        @"\vert" => "|",
                        @"\langle" => "⟨", @"\rangle" => "⟩",
                        @"\lfloor" => "⌊", @"\rfloor" => "⌋",
                        @"\lceil" => "⌈", @"\rceil" => "⌉",
                        _ => ".",
                    };
                }
                var c = Next();
                return c switch
                {
                    '.' => ".",
                    '(' => "(", ')' => ")", '[' => "[", ']' => "]",
                    '{' => "{", '}' => "}", '|' => "|",
                    _ => c.ToString(),
                };
            }

            private MathAtom ParseEnvironment()
            {
                SkipSpace();
                var env = ReadGroupName();
                var array = new ArrayAtom();
                array.Kind = env switch
                {
                    "matrix" => "matrix", "pmatrix" => "pmatrix", "bmatrix" => "bmatrix",
                    "vmatrix" => "vmatrix", "Bmatrix" => "Bmatrix", "Vmatrix" => "Vmatrix",
                    "cases" => "cases", "aligned" => "aligned", _ => "array",
                };
                if (env == "pmatrix") { array.LeftFence = "("; array.RightFence = ")"; }
                if (env == "bmatrix") { array.LeftFence = "["; array.RightFence = "]"; }
                if (env == "Bmatrix") { array.LeftFence = "{"; array.RightFence = "}"; }
                if (env == "vmatrix") { array.LeftFence = "|"; array.RightFence = "|"; }
                if (env == "Vmatrix") { array.LeftFence = "‖"; array.RightFence = "‖"; }
                if (env == "cases") { array.LeftFence = "{"; array.RightFence = "."; }
                return ParseArrayBody(env, array);
            }

            private string ReadGroupName()
            {
                SkipSpace();
                if (!Consume('{')) return "";
                var sb = new StringBuilder();
                while (!Eof && Peek != '}') sb.Append(Next());
                Consume('}');
                return sb.ToString();
            }

            private MathAtom ParseArrayBody(string env, ArrayAtom array)
            {
                // Rows split on \\, cells on &. Separators are only PEEKED inside
                // the cell loop — consuming them there loses the column/row count.
                var row = 0; var col = 0;
                while (!Eof)
                {
                    SkipSpace();
                    if (AtEnvEnd()) { ConsumeCommand(@"\end"); ReadGroupName(); break; }
                    if (AtRowSep()) { _i += 2; row++; col = 0; continue; }
                    if (Consume('&')) { col++; continue; }

                    var cell = new List<MathAtom>();
                    while (!Eof)
                    {
                        SkipSpace();
                        if (Peek == '&' || AtRowSep() || AtEnvEnd()) break;
                        var atom = ParseAtom();
                        if (atom is null) { if (!Eof) _i++; continue; } // skip stray ^ _
                        cell.Add(WrapScripts(atom));
                    }
                    if (cell.Count > 0 || col > 0 || row > 0)
                    {
                        array.EnsureCell(row, col);
                        if (cell.Count == 1) array.Cells[row][col].Add(cell[0]);
                        else if (cell.Count > 1)
                        {
                            var l = new MathListAtom();
                            l.AddRange(MathListAtom.Body, cell);
                            array.Cells[row][col].Add(l);
                        }
                    }
                    // consume the separator we stopped at
                    if (Consume('&')) { col++; continue; }
                    if (AtRowSep()) { _i += 2; row++; col = 0; continue; }
                    if (AtEnvEnd()) { ConsumeCommand(@"\end"); ReadGroupName(); break; }
                    if (Eof) break;
                }
                return array;
            }

            /// <summary>Parse "-2:c:x&lt;-2;3:o:;" into NumberLineMark entries.</summary>
            private static void ParseNumberLineMarks(NumberLineAtom nl, string raw)
            {
                foreach (var part in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = part.Split(':', 3);
                    if (f.Length < 2) continue;
                    if (!double.TryParse(f[0], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var v)) continue;
                    nl.Marks.Add(new NumberLineMark
                    {
                        Value = v,
                        Closed = f[1].Trim() != "o",
                        Label = f.Length > 2 ? f[2] : "",
                    });
                }
            }

            /// <summary>Parse "(2,5)" or "[2,5]" into the shade interval.</summary>
            private static void ParseNumberLineShade(NumberLineAtom nl, string raw)
            {
                raw = raw.Trim();
                if (raw.Length < 2) return;
                nl.ShadeLoClosed = raw[0] == '[';
                nl.ShadeHiClosed = raw[^1] == ']';
                if (!nl.ShadeLoClosed && raw[0] != '(') return;
                if (!nl.ShadeHiClosed && raw[^1] != ')') return;
                var inner = raw[1..^1];
                var comma = inner.IndexOf(',');
                if (comma < 0) return;
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                if (double.TryParse(inner[..comma], out var lo) && double.TryParse(inner[(comma + 1)..], out var hi))
                {
                    nl.HasShade = true;
                    nl.ShadeLo = lo; nl.ShadeHi = hi;
                }
            }
        }
    }
}
