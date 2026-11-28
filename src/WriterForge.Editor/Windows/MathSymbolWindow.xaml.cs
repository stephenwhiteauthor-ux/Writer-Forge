using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Tabbed math symbol drawer — 10 categories per the ribbon spec.
    /// Modeless: stays open so multiple symbols can be inserted in a row.
    /// </summary>
    public partial class MathSymbolWindow : Window
    {
        private readonly Action<string> _onInsert;

        public MathSymbolWindow(Action<string> onInsert)
        {
            _onInsert = onInsert;
            InitializeComponent();
            BuildTabs();
        }

        private void BuildTabs()
        {
            foreach (var (title, symbols) in Categories)
            {
                var tab = new TabItem { Header = title };
                var wrap = new WrapPanel { Margin = new Thickness(6) };
                foreach (var (glyph, name) in symbols)
                {
                    var b = new Button
                    {
                        Content = new TextBlock
                        {
                            Text = glyph,
                            FontSize = 18,
                            FontFamily = new FontFamily("Cambria Math, Segoe UI Symbol"),
                        },
                        ToolTip = name,
                        Width = 44, Height = 38, Margin = new Thickness(2),
                        Padding = new Thickness(0),
                    };
                    var g = glyph;
                    b.Click += (_, _) => _onInsert(g);
                    wrap.Children.Add(b);
                }
                tab.Content = new ScrollViewer { Content = wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                SymbolTabs.Items.Add(tab);
            }
        }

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
            ("Negated", new (string, string)[]
            {
                ("≮","not less"),("≯","not greater"),("≰","not leq"),("≱","not geq"),("≢","not equiv"),
                ("≇","not cong"),("≉","not approx"),("∉","not in"),("∌","not ni"),("⊄","not subset"),
                ("⊅","not superset"),("⊈","not subseteq"),("⊉","not superset eq"),("∤","not divides"),
                ("∦","not parallel"),("⊬","not proves"),("⊭","not models"),
            }),
        };
    }
}
