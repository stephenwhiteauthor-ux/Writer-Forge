using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WriterForge.Editor.Controls
{
    /// <summary>
    /// Tabbed math symbol + structure palette. Modeless-friendly: callbacks
    /// insert into the live equation editor; the host refocuses it afterwards
    /// so digits and letters keep typing into the formula.
    /// </summary>
    public partial class MathPaletteControl : UserControl
    {
        private Action<string> _onInsert = _ => { };
        private Action<string, string>? _onStructure;

        public MathPaletteControl()
        {
            InitializeComponent();
        }

        /// <summary>Wire the insert callbacks, then build the tabs.</summary>
        public void Configure(Action<string> onInsert, Action<string, string>? onStructure = null)
        {
            _onInsert = onInsert;
            _onStructure = onStructure;
            BuildTabs();
        }

        private void BuildTabs()
        {
            AddKeysTab();
            foreach (var (title, symbols) in Categories)
            {
                var tab = new TabItem { Header = title };
                var wrap = new WrapPanel { Margin = new Thickness(6) };
                foreach (var (glyph, name) in symbols)
                {
                    var b = SymbolButton(glyph, name, 18, 44, 38);
                    var g = glyph;
                    b.Click += (_, _) => _onInsert(g);
                    wrap.Children.Add(b);
                }
                tab.Content = new ScrollViewer { Content = wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                SymbolTabs.Items.Add(tab);
            }

            if (_onStructure is not null)
            {
                var structures = new TabItem { Header = "Structures" };
                var root = new StackPanel { Margin = new Thickness(6) };
                foreach (var (section, items) in StructureCategories)
                {
                    root.Children.Add(new TextBlock
                    {
                        Text = section, FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(2, 10, 2, 4), Foreground = Brushes.DimGray,
                    });
                    var wrap = new WrapPanel();
                    foreach (var (label, tip, kind, payload) in items)
                    {
                        var b = StructureButton(label, tip);
                        var k = kind; var p = payload;
                        b.Click += (_, _) => _onStructure(k, p);
                        wrap.Children.Add(b);
                    }
                    root.Children.Add(wrap);
                }
                structures.Content = new ScrollViewer
                {
                    Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                };
                SymbolTabs.Items.Add(structures);
            }
        }

        /// <summary>Digits, operators and letters for mouse-only equation entry.</summary>
        private void AddKeysTab()
        {
            var tab = new TabItem { Header = "Keys" };
            var root = new StackPanel { Margin = new Thickness(6) };
            var rows = new (string Header, string[] Keys)[]
            {
                ("Numbers", new[] { "0","1","2","3","4","5","6","7","8","9" }),
                ("Operators", new[] { "+","−","×","÷","=","±","·",",",".","!","?","′","%" }),
                ("Brackets", new[] { "(",")","[","]","{","}","|","⟨","⟩","⌊","⌋","⌈","⌉" }),
                ("Letters a–m", SplitRange('a', 'm')),
                ("Letters n–z", SplitRange('n', 'z')),
            };
            foreach (var (header, keys) in rows)
            {
                root.Children.Add(new TextBlock
                {
                    Text = header, FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(2, 8, 2, 4), Foreground = Brushes.DimGray,
                });
                var wrap = new WrapPanel();
                foreach (var k in keys)
                {
                    var b = SymbolButton(k, k, 15, 34, 32);
                    var key = k;
                    b.Click += (_, _) => _onInsert(key);
                    wrap.Children.Add(b);
                }
                root.Children.Add(wrap);
            }
            tab.Content = new ScrollViewer
            {
                Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
            SymbolTabs.Items.Insert(0, tab);
        }

        private static string[] SplitRange(char lo, char hi)
        {
            var n = hi - lo + 1;
            var arr = new string[n];
            for (var i = 0; i < n; i++) arr[i] = ((char)(lo + i)).ToString();
            return arr;
        }

        private static Button SymbolButton(string glyph, string tip, double fontSize, double w, double h) =>
            new()
            {
                Content = new TextBlock
                {
                    Text = glyph,
                    FontSize = fontSize,
                    FontFamily = new FontFamily("Cambria Math, Segoe UI Symbol"),
                },
                ToolTip = tip,
                Width = w, Height = h, Margin = new Thickness(2),
                Padding = new Thickness(0),
            };

        private Button StructureButton(string label, string tip) =>
            new()
            {
                Content = new TextBlock { Text = label, FontSize = 12 },
                ToolTip = tip,
                Width = 118, Height = 30, Margin = new Thickness(2),
                Padding = new Thickness(4, 0, 4, 0),
            };

        private static readonly (string Title, (string Glyph, string Name)[] Syms)[] Categories =
        {
            ("Arithmetic", new (string, string)[]
            {
                ("+","plus"),("−","minus"),("±","plus-minus"),("∓","minus-plus"),
                ("×","times"),("÷","divide"),("·","cdot"),("∗","ast"),("⋆","star"),
                ("∘","compose"),("∙","bullet"),("√","sqrt"),("∛","cbrt"),("∜","fourth root"),
                ("∞","infinity"),("%","percent"),("‰","per mille"),("′","prime"),("″","double prime"),("‴","triple prime"),
            }),
            ("Relations", new (string, string)[]
            {
                ("=","equals"),("≠","not equal"),("≈","approx"),("≉","not approx"),("≡","equiv"),
                ("≢","not equiv"),("≅","congruent"),("≇","not congruent"),("∼","similar"),("≁","not similar"),
                ("≃","asymp"),("≜","delta equal"),("≝","definition"),("≐","approaches"),("∝","propto"),
                ("<","less"),(">","greater"),("≤","leq"),("≥","geq"),("≦","less over eq"),("≧","greater over eq"),
                ("≪","much less"),("≫","much greater"),("≺","prec"),("≻","succ"),("⪯","preceq"),("⪰","succeq"),
            }),
            ("Greek Lower", new (string, string)[]
            {
                ("α","alpha"),("β","beta"),("γ","gamma"),("δ","delta"),("ε","epsilon"),("ϵ","varepsilon"),
                ("ζ","zeta"),("η","eta"),("θ","theta"),("ϑ","vartheta"),("ι","iota"),("κ","kappa"),("ϰ","varkappa"),
                ("λ","lambda"),("μ","mu"),("ν","nu"),("ξ","xi"),("ο","omicron"),("π","pi"),("ϖ","varpi"),
                ("ρ","rho"),("ϱ","varrho"),("σ","sigma"),("ς","varsigma"),("τ","tau"),("υ","upsilon"),
                ("φ","phi"),("ϕ","varphi"),("χ","chi"),("ψ","psi"),("ω","omega"),
            }),
            ("Greek Upper", new (string, string)[]
            {
                ("Α","Alpha"),("Β","Beta"),("Γ","Gamma"),("Δ","Delta"),("Ε","Epsilon"),("Ζ","Zeta"),
                ("Η","Eta"),("Θ","Theta"),("Ι","Iota"),("Κ","Kappa"),("Λ","Lambda"),("Μ","Mu"),("Ν","Nu"),
                ("Ξ","Xi"),("Ο","Omicron"),("Π","Pi"),("Ρ","Rho"),("Σ","Sigma"),("Τ","Tau"),("Υ","Upsilon"),
                ("Φ","Phi"),("Χ","Chi"),("Ψ","Psi"),("Ω","Omega"),("Ϝ","digamma"),("Ϙ","koppa"),
            }),
            ("Number Sets", new (string, string)[]
            {
                ("ℕ","naturals"),("ℤ","integers"),("ℚ","rationals"),("ℝ","reals"),("ℂ","complex"),
                ("ℍ","quaternions"),("𝕆","octonions"),("ℙ","primes"),("𝔼","expected"),("𝔽","finite field"),
                ("ℏ","reduced planck"),("ℎ","planck"),("ℓ","script l"),("℘","Weierstrass"),("ℵ","aleph"),
                ("ℶ","beth"),("ℷ","gimel"),("ℜ","real part"),("ℑ","imag part"),("℧","turned ein"),
                ("Å","angstrom"),("℃","celsius"),("℉","fahrenheit"),
            }),
            ("Arrows", new (string, string)[]
            {
                ("→","right"),("←","left"),("↔","leftright"),("↑","up"),("↓","down"),("↕","updown"),
                ("↦","mapsto"),("↤","mapsfrom"),("↠","twoheadrightarrow"),("↣","rightarrowtail"),
                ("↪","hookrightarrow"),("↩","hookleftarrow"),("⇀","rightharpoonup"),("⇁","leftharpoonup"),
                ("⇌","rightleftharpoons"),("⇋","leftrightharpoons"),("⇒","Rightarrow"),("⇐","Leftarrow"),
                ("⇔","Leftrightarrow"),("⇑","Uparrow"),("⇓","Downarrow"),("⇕","Updownarrow"),
                ("⟹","long right"),("⟸","long left"),("⟺","long iff"),("⟼","rightsquigarrow"),
            }),
            ("Binary Ops", new (string, string)[]
            {
                ("⊕","oplus"),("⊖","ominus"),("⊗","otimes"),("⊘","oslash"),("⊙","odot"),("⊚","circled times"),
                ("⊛","circled ast"),("⊞","boxplus"),("⊟","boxminus"),("⊠","boxtimes"),("⊡","boxdot"),
                ("⊔","sqcup"),("⊓","sqcap"),("⊎","uplus"),("∧","wedge"),("∨","vee"),("⊻","xor"),
                ("⊼","nand"),("⊽","nor"),("⋉","ltimes"),("⋊","rtimes"),("⋈","bowtie"),
            }),
            ("Geometry", new (string, string)[]
            {
                ("∠","angle"),("∡","measured angle"),("∢","spherical angle"),("∟","right angle"),
                ("△","triangle"),("▽","nabla triangle"),("□","square"),("◇","diamond"),("○","circle"),
                ("◯","large circle"),("⊥","perp"),("∥","parallel"),("∦","not parallel"),("≅","congruent"),
                ("∼","similar"),("°","degree"),("′","prime"),("″","dprime"),("⌒","arc"),("∎","qed"),
            }),
            ("Logic", new (string, string)[]
            {
                ("¬","not"),("∧","and"),("∨","or"),("⊕","xor"),("↑","nand"),("↓","nor"),
                ("⇒","implies"),("⇔","iff"),("∀","forall"),("∃","exists"),("∄","not exists"),
                ("∃!","exists unique"),("⊢","proves"),("⊬","not proves"),("⊨","models"),("⊭","not models"),
                ("⊤","top"),("⊥","bot"),("∴","therefore"),("∵","because"),("■","qed black"),("□","qed white"),
            }),
            ("Engineering", new (string, string)[]
            {
                ("Ω","ohm"),("µ","micro"),("℧","mho/siemens"),("⎓","DC"),("⎋","AC"),
                ("⏚","earth ground"),("⏛","electric arrow"),("⎎","phone"),
                ("℡","telephone"),("№","numero"),("℅","care of"),
                ("℠","service mark"),("™","trade mark"),("©","copyright"),("®","registered"),
            }),
            ("Negated", new (string, string)[]
            {
                ("≮","not less"),("≯","not greater"),("≰","not leq"),("≱","not geq"),("≢","not equiv"),
                ("≇","not cong"),("≉","not approx"),("∉","not in"),("∌","not ni"),("⊄","not subset"),
                ("⊅","not superset"),("⊈","not subseteq"),("⊉","not superset eq"),("∤","not divides"),
                ("∦","not parallel"),("⊬","not proves"),("⊭","not models"),
            }),
        };

        /// <summary>kind "cmd" = MathCommand name; kind "tpl" = LaTeX template
        /// with \placeholder{} slots the user clicks and types into.</summary>
        private static readonly (string Section, (string Label, string Tip, string Kind, string Payload)[] Items)[] StructureCategories =
        {
            ("Fractions", new (string, string, string, string)[]
            {
                ("a/b stacked", "Stacked fraction", "cmd", "FractionStacked"),
                ("a∕b skewed", "Skewed fraction", "cmd", "FractionSkewed"),
                ("a/b linear", "Linear fraction", "cmd", "FractionLinear"),
                ("C(n,k)", "Binomial coefficient", "cmd", "Binomial"),
                ("Legendre (a/p)", "Legendre symbol", "tpl", @"\left(\frac{\placeholder{a}}{\placeholder{p}}\right)"),
                ("Continued fraction", "Continued fraction", "tpl", @"a_0 + \cfrac{1}{a_1 + \cfrac{1}{a_2}}"),
            }),
            ("Scripts", new (string, string, string, string)[]
            {
                ("xʸ", "Superscript", "cmd", "Superscript"),
                ("x_y", "Subscript", "cmd", "Subscript"),
                ("x_y^z", "Sub + superscript", "cmd", "SubSuperscript"),
                ("∑ limits", "Under/over scripts", "cmd", "UnderOverScript"),
                ("Pre-scripts", "Pre-sub/superscript", "tpl", @"{}{}_\placeholder{a}^\placeholder{b}X"),
                ("Tensor T", "Tensor indices", "tpl", @"T_{\placeholder{\rho\sigma}}^{\placeholder{\mu\nu}}"),
            }),
            ("Radicals", new (string, string, string, string)[]
            {
                ("√x", "Square root", "cmd", "Radical"),
                ("√[n]x", "nth root", "cmd", "RadicalDegree"),
                ("∛x", "Cube root", "tpl", @"\sqrt[3]{\placeholder{x}}"),
                ("Nested √", "Nested radical", "tpl", @"\sqrt{\placeholder{x}+\sqrt{\placeholder{y}}}"),
            }),
            ("Delimiters", new (string, string, string, string)[]
            {
                ("( )", "Parentheses", "cmd", "DelimiterParen"),
                ("[ ]", "Square brackets", "cmd", "DelimiterBracket"),
                ("{ }", "Braces", "cmd", "DelimiterBrace"),
                ("|x|", "Absolute value", "cmd", "DelimiterAbs"),
                ("‖x‖", "Norm", "cmd", "DelimiterNorm"),
                ("⌊x⌋", "Floor", "cmd", "DelimiterFloor"),
                ("⌈x⌉", "Ceiling", "cmd", "DelimiterCeil"),
                ("⟨x⟩", "Angle brackets", "cmd", "DelimiterAngle"),
                ("⟨ψ|φ⟩", "Bra-ket", "tpl", @"\braket{\placeholder{\psi}|\placeholder{\phi}}"),
                ("[a,b)", "Half-open interval", "tpl", @"\left[\placeholder{a},\placeholder{b}\right)"),
                ("|ₐᵇ", "Evaluation bar", "tpl", @"\left.\placeholder{F(x)}\right|_{\placeholder{a}}^{\placeholder{b}}"),
            }),
            ("Accents", new (string, string, string, string)[]
            {
                ("x̂", "Hat", "cmd", "AccentHat"),
                ("v⃗", "Vector arrow", "cmd", "AccentVec"),
                ("x̄", "Overbar", "cmd", "AccentBar"),
                ("x̃", "Tilde", "cmd", "AccentTilde"),
                ("ẋ", "Dot", "cmd", "AccentDot"),
                ("overline", "Overline", "cmd", "AccentOverline"),
                ("underbrace", "Underbrace", "cmd", "BraceUnder"),
                ("overbrace", "Overbrace", "cmd", "BraceOver"),
                ("x̸", "Cancel", "cmd", "Cancel"),
                ("back-cancel", "Back-cancel", "cmd", "BCancel"),
                ("wide hat", "Wide hat", "tpl", @"\widehat{\placeholder{ABC}}"),
                ("wide arrow", "Wide arrow", "tpl", @"\overrightarrow{\placeholder{AB}}"),
                ("wide tilde", "Wide tilde", "tpl", @"\widetilde{\placeholder{ABC}}"),
                ("ẍ", "Double dot", "tpl", @"\ddot{\placeholder{x}}"),
                ("brackets", "Over/under bracket", "tpl", @"\overbracket{\placeholder{AB}} + \underbracket{\placeholder{CD}}"),
                ("xcancel", "Cross cancel", "tpl", @"\xcancel{\placeholder{x}}"),
                ("cancelto", "Cancel to", "tpl", @"\cancelto{\placeholder{0}}{\placeholder{x}}"),
                ("∉", "Not element of", "tpl", @"\not\in"),
            }),
            ("Arrays & Matrices", new (string, string, string, string)[]
            {
                ("2 cases", "2-case brace", "cmd", "Cases2"),
                ("3 cases", "3-case brace", "cmd", "Cases3"),
                ("4 cases", "4-case brace", "cmd", "Cases4"),
                ("Piecewise", "Piecewise function", "cmd", "Piecewise"),
                ("( ) matrix", "Parenthesised matrix", "cmd", "MatrixParen"),
                ("[ ] matrix", "Bracketed matrix", "cmd", "MatrixBracket"),
                ("| | det", "Determinant", "cmd", "MatrixDet"),
                ("‖ ‖ norm", "Matrix norm", "cmd", "MatrixNorm"),
                ("Iₙ", "Identity matrix", "cmd", "MatrixIdentity"),
                ("row ↑", "Insert row above", "cmd", "ArrayInsertRowAbove"),
                ("row ↓", "Insert row below", "cmd", "ArrayInsertRowBelow"),
                ("col ←", "Insert column left", "cmd", "ArrayInsertColLeft"),
                ("col →", "Insert column right", "cmd", "ArrayInsertColRight"),
                ("del row", "Delete row", "cmd", "ArrayDeleteRow"),
                ("del col", "Delete column", "cmd", "ArrayDeleteCol"),
                ("v-div", "Toggle vertical divider", "cmd", "ArrayToggleVDivider"),
                ("h-div", "Toggle horizontal divider", "cmd", "ArrayToggleHDivider"),
                ("align L", "Array align left", "cmd", "ArrayAlignLeft"),
                ("align C", "Array align centre", "cmd", "ArrayAlignCenter"),
                ("align R", "Array align right", "cmd", "ArrayAlignRight"),
            }),
            ("Logic Gates", new (string, string, string, string)[]
            {
                ("AND", "AND gate", "cmd", "GateAnd"),
                ("OR", "OR gate", "cmd", "GateOr"),
                ("XOR", "XOR gate", "cmd", "GateXor"),
                ("NAND", "NAND gate", "cmd", "GateNand"),
                ("NOR", "NOR gate", "cmd", "GateNor"),
                ("XNOR", "XNOR gate", "cmd", "GateXnor"),
                ("NOT", "NOT gate", "cmd", "GateNot"),
                ("BUF", "Buffer gate", "cmd", "GateBuffer"),
                ("Diagram…", "Build a gate schematic from a Boolean expression", "dialog", "logicdiagram"),
            }),
            ("Boxed", new (string, string, string, string)[]
            {
                ("Boxed", "Single box", "cmd", "Boxed"),
                ("Boxed ×2", "Double box", "cmd", "BoxedDouble"),
                ("Boxed rounded", "Rounded box", "cmd", "BoxedRounded"),
                ("Boxed shaded", "Shaded box", "cmd", "BoxedShade"),
            }),
        };
    }
}
