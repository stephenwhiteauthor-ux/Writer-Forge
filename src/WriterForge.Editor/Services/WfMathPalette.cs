using WFMath.Model;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Builds WFMath layout-tree nodes for the math palette. The palette emits
    /// (kind, payload) pairs — "cmd" names and legacy "tpl" LaTeX templates —
    /// and this factory translates them into the new engine's node types.
    /// Returns null for entries with no equivalent yet (contextual matrix
    /// ops, exotic templates); the palette button simply no-ops.
    /// </summary>
    public static class WfMathPalette
    {
        public static MathNode? Build(string kind, string payload) =>
            kind == "cmd" ? Command(payload) : Template(payload);

        // ---------------- helpers ----------------

        private static MathRow R(params MathNode[] items)
        {
            var r = new MathRow();
            r.AddRange(items);
            return r;
        }

        private static MathText T(string s, MathTextKind k = MathTextKind.Italic) => new(s, k);
        private static MathText U(string s) => new(s, MathTextKind.Upright);

        /// <summary>Editable slot row with a hint glyph.</summary>
        private static MathRow ER(string hint = "x") => R(new MathPlaceholder { Hint = hint });

        private static MathFraction Frac(MathNode n, MathNode d, FractionStyle s = FractionStyle.Stacked) =>
            new() { Num = n, Den = d, Style = s };

        private static MathScript Script(MathNode b, MathNode? sup, MathNode? sub,
            ScriptLayout l = ScriptLayout.SuperSub) =>
            new() { Base = b, Sup = sup, Sub = sub, Layout = l };

        private static MathDelimiter Delim(string l, string r, MathNode body) =>
            new() { Left = l, Right = r, Body = body };

        private static MathAccent Acc(string a, MathNode b) => new() { Accent = a, Base = b };

        private static MathMatrix Matrix(int rows, int cols, string lf, string rf)
        {
            var m = MathMatrix.Create(rows, cols);
            m.LeftFence = lf; m.RightFence = rf; m.HasFences = lf.Length + rf.Length > 0;
            return m;
        }

        // ---------------- "cmd" structures ----------------

        private static MathNode? Command(string cmd) => cmd switch
        {
            "FractionStacked" => Frac(ER("a"), ER("b")),
            "FractionSkewed" => Frac(ER("a"), ER("b"), FractionStyle.Skewed),
            "FractionLinear" => Frac(ER("a"), ER("b"), FractionStyle.Linear),
            "Binomial" => Delim("(", ")", Frac(ER("n"), ER("k"))),

            "Superscript" => Script(T("x"), ER("n"), null, ScriptLayout.Super),
            "Subscript" => Script(T("x"), null, ER("i"), ScriptLayout.Sub),
            "SubSuperscript" => Script(T("x"), ER("n"), ER("i")),
            "UnderOverScript" => new MathUnderOver
            {
                Base = U("∑"), Over = ER("n"), Under = ER("i=1"),
            },

            "Radical" => new MathRadical { Radicand = ER("x") },
            "RadicalDegree" => new MathRadical { Radicand = ER("x"), Degree = ER("n") },

            "DelimiterParen" => Delim("(", ")", ER()),
            "DelimiterBracket" => Delim("[", "]", ER()),
            "DelimiterBrace" => Delim("{", "}", ER()),
            "DelimiterAbs" => Delim("|", "|", ER()),
            "DelimiterNorm" => Delim("‖", "‖", ER()),
            "DelimiterFloor" => Delim("⌊", "⌋", ER()),
            "DelimiterCeil" => Delim("⌈", "⌉", ER()),
            "DelimiterAngle" => Delim("⟨", "⟩", ER()),

            "AccentHat" => Acc("^", ER("x")),
            "AccentVec" => Acc("→", ER("v")),
            "AccentBar" => Acc("¯", ER("x")),
            "AccentTilde" => Acc("~", ER("x")),
            "AccentDot" => Acc("˙", ER("x")),
            "AccentOverline" => Acc("¯", ER("x")),
            "BraceUnder" => new MathUnderOver { Base = ER("AB"), Under = U("⏟") },
            "BraceOver" => new MathUnderOver { Base = ER("AB"), Over = U("⏞") },
            // cancel needs a stroke through the base — closest the accent
            // model gets is an overlaid slash glyph (approximation for now)
            "Cancel" => Acc("╱", ER("x")),
            "BCancel" => Acc("╲", ER("x")),

            "Cases2" => Cases(2),
            "Cases3" => Cases(3),
            "Cases4" => Cases(4),
            "Piecewise" => Cases(3),
            "MatrixParen" => Fill(Matrix(2, 2, "(", ")")),
            "MatrixBracket" => Fill(Matrix(2, 2, "[", "]")),
            "MatrixDet" => Fill(Matrix(2, 2, "|", "|")),
            "MatrixNorm" => Fill(Matrix(2, 2, "‖", "‖")),
            "MatrixIdentity" => Identity(),

            "GateAnd" => new MathLogicGate { Kind = LogicGateKind.And },
            "GateOr" => new MathLogicGate { Kind = LogicGateKind.Or },
            "GateXor" => new MathLogicGate { Kind = LogicGateKind.Xor },
            "GateNand" => new MathLogicGate { Kind = LogicGateKind.Nand },
            "GateNor" => new MathLogicGate { Kind = LogicGateKind.Nor },
            "GateXnor" => new MathLogicGate { Kind = LogicGateKind.Xnor },
            "GateNot" => new MathLogicGate { Kind = LogicGateKind.Not },
            "GateBuffer" => new MathLogicGate { Kind = LogicGateKind.Buffer },

            "Boxed" => new MathBoxed { Kind = MathBoxed.BoxKind.Single, Body = ER() },
            "BoxedDouble" => new MathBoxed { Kind = MathBoxed.BoxKind.Double, Body = ER() },
            "BoxedRounded" => new MathBoxed { Kind = MathBoxed.BoxKind.Rounded, Body = ER() },
            "BoxedShade" => new MathBoxed { Kind = MathBoxed.BoxKind.Shaded, Body = ER() },

            // contextual ops need a matrix under the caret — not supported yet
            _ => null,
        };

        private static MathMatrix Cases(int n)
        {
            var m = Matrix(n, 1, "{", "");
            for (var r = 0; r < n; r++) m.Cell(r, 0).Add(new MathPlaceholder { Hint = "expr" });
            return m;
        }

        private static MathMatrix Fill(MathMatrix m)
        {
            for (var r = 0; r < m.Rows; r++)
                for (var c = 0; c < m.Cols; c++)
                    m.Cell(r, c).Add(new MathPlaceholder { Hint = "x" });
            return m;
        }

        private static MathMatrix Identity()
        {
            var m = Matrix(2, 2, "(", ")");
            for (var r = 0; r < 2; r++)
                for (var c = 0; c < 2; c++)
                    m.Cell(r, c).Add(U(r == c ? "1" : "0"));
            return m;
        }

        // ---------------- "tpl" legacy templates ----------------
        // The palette still emits LaTeX template strings; each known payload
        // gets a hand-built WFMath equivalent. Unknown payloads return null.

        private static MathNode? Template(string payload) => payload switch
        {
            @"\left(\frac{\placeholder{a}}{\placeholder{p}}\right)" =>
                Delim("(", ")", Frac(ER("a"), ER("p"))),

            @"a_0 + \cfrac{1}{a_1 + \cfrac{1}{a_2}}" =>
                R(Script(T("a"), null, U("0"), ScriptLayout.Sub), U(" + "),
                    Frac(U("1"), R(Script(T("a"), null, U("1"), ScriptLayout.Sub), U(" + "),
                        Frac(U("1"), ER("a₂"))))),

            @"{}{}_\placeholder{a}^\placeholder{b}X" =>
                Script(ER("X"), ER("b"), ER("a")),

            @"T_{\placeholder{\rho\sigma}}^{\placeholder{\mu\nu}}" =>
                Script(T("T"), ER("μν"), ER("ρσ")),

            @"\sqrt[3]{\placeholder{x}}" =>
                new MathRadical { Radicand = ER("x"), Degree = U("3") },

            @"\sqrt{\placeholder{x}+\sqrt{\placeholder{y}}}" =>
                new MathRadical
                {
                    Radicand = R(ER("x"), U(" + "), new MathRadical { Radicand = ER("y") }),
                },

            @"\braket{\placeholder{\psi}|\placeholder{\phi}}" =>
                Delim("⟨", "⟩", R(ER("ψ"), U("|"), ER("φ"))),

            @"\left[\placeholder{a},\placeholder{b}\right)" =>
                Delim("[", ")", R(ER("a"), U(","), ER("b"))),

            @"\left.\placeholder{F(x)}\right|_{\placeholder{a}}^{\placeholder{b}}" =>
                Script(
                    new MathDelimiter { Left = "", Right = "|", LeftVisible = false, Body = ER("F(x)"), },
                    ER("b"), ER("a")),

            @"\widehat{\placeholder{ABC}}" => Acc("^", ER("ABC")),
            @"\overrightarrow{\placeholder{AB}}" => Acc("→", ER("AB")),
            @"\widetilde{\placeholder{ABC}}" => Acc("~", ER("ABC")),
            @"\ddot{\placeholder{x}}" => Acc("¨", ER("x")),

            @"\overbracket{\placeholder{AB}} + \underbracket{\placeholder{CD}}" =>
                R(new MathUnderOver { Base = ER("AB"), Over = U("⎡"), Under = U("⎣") },
                    U(" + "),
                    new MathUnderOver { Base = ER("CD"), Over = U("⎤"), Under = U("⎦") }),

            @"\xcancel{\placeholder{x}}" => Acc("╳", ER("x")),
            @"\not\in" => R(U("∉")),

            _ => null,
        };
    }
}
