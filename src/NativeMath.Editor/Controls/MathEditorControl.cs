using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NativeMath.Editor.Model;
using NativeMath.Editor.Parsing;
using NativeMath.Editor.Rendering;

namespace NativeMath.Editor.Controls
{
    /// <summary>Input syntax mode.</summary>
    public enum MathSyntaxMode { UnicodeMath, AsciiMath, Latex, VisualOnly }

    /// <summary>Display vs inline sizing.</summary>
    public enum MathDisplayMode { Inline, Display }

    /// <summary>Commands the ribbon dispatches into the control.</summary>
    public enum MathCommand
    {
        // structures
        FractionStacked, FractionSkewed, FractionLinear,
        Superscript, Subscript, SubSuperscript, UnderOverScript,
        Radical, RadicalDegree, DelimiterParen, DelimiterBracket, DelimiterBrace,
        DelimiterAbs, DelimiterNorm, DelimiterFloor, DelimiterCeil,
        DelimiterAngle, DelimiterSingleLeft, DelimiterSingleRight,
        Function, AccentHat, AccentVec, AccentTilde, AccentDot, AccentBar,
        AccentOverline, BraceOver, BraceUnder, Cancel, BCancel,
        MatrixArray, MatrixParen, MatrixBracket, MatrixDet, MatrixNorm,
        MatrixIdentity, Piecewise, Cases2, Cases3, Cases4,
        ArrayInsertRowAbove, ArrayInsertRowBelow, ArrayInsertColLeft, ArrayInsertColRight,
        ArrayDeleteRow, ArrayDeleteCol, ArrayToggleVDivider, ArrayToggleHDivider,
        ArrayAlignLeft, ArrayAlignCenter, ArrayAlignRight,
        NumberToggle, FrameToggle, LinearToggle,
        // calculus / analysis templates
        Limit, LimitRight, Derivative, DerivativeN, Partial, Integral,
        IntegralDef, IntegralDouble, Sum, SumInfinite, Product,
        Gradient, Divergence, Curl, Laplacian,
        // logic / sets
        LogicAnd, LogicOr, LogicNot, LogicXor, LogicImplies, LogicIff,
        Forall, Exists, Therefore, Because, Qed,
        EmptySet, PowerSet, SetMinus, Binomial, Factorial, Congruent,
        // formatting
        DisplayToggle, InsertLineBreak,
        Boxed, BoxedDouble, BoxedRounded, BoxedShade,
        AlignAtEquals, FractionStyleStackedAll, FractionStyleSkewedAll, FractionStyleLinearAll,
        LogicDiagramIecToggle,
    }

    /// <summary>
    /// Interactive math editor control — the public API surface the word
    /// processor (and any host) uses. Renders a MathAtom tree, accepts linear
    /// input, and exposes ExecuteCommand for ribbon buttons.
    /// </summary>
    public class MathEditorControl : Control
    {
        private readonly MathCanvas _canvas;
        private MathListAtom _root = new();
        private PlaceholderAtom? _slot;
        private TextAtom? _textTarget;
        private MathSyntaxMode _syntax => SyntaxMode;

        static MathEditorControl()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(MathEditorControl),
                new FrameworkPropertyMetadata(null));
        }

        public MathEditorControl()
        {
            _canvas = new MathCanvas(this);
            AddVisualChild(_canvas);
            AddLogicalChild(_canvas);
            _canvas.MouseLeftButtonDown += (_, e) => HandleCanvasClick(e.GetPosition(_canvas), _canvas.LastBounds);
            Focusable = true;
            IsTabStop = true;
            Latex = @"\placeholder{}";
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _canvas;

        /// <summary>Host notifies the control the user clicked into it.</summary>
        public void Activate() => FocusSlot();

        /// <summary>
        /// Route a key press from the host editor. Returns true when the key was
        /// consumed (Tab between slots, Escape). Arrow keys request exit but
        /// return false so the document caret can move normally.
        /// </summary>
        public bool HandleKey(Key key)
        {
            // autocomplete popup owns navigation keys while open
            if (_acPopup?.IsOpen == true)
            {
                switch (key)
                {
                    case Key.Down: MoveAutocomplete(1); return true;
                    case Key.Up: MoveAutocomplete(-1); return true;
                    case Key.Enter:
                    case Key.Tab: AcceptAutocomplete(); return true;
                    case Key.Escape: CloseAutocomplete(); return true;
                }
            }
            switch (key)
            {
                case Key.Tab: return TabToNextSlot();
                case Key.Back:
                    DeleteBackward();
                    return true;
                case Key.Delete:
                    DeleteForward();
                    return true;
                case Key.Escape:
                    ExitEquationRequested?.Invoke(this, EventArgs.Empty);
                    return true;
                case Key.Left:
                    return MoveCaret(-1) ? true : RequestExit();
                case Key.Right:
                    return MoveCaret(+1) ? true : RequestExit();
                case Key.Up:
                case Key.Down:
                    return RequestExit();
                default:
                    return false;
            }
        }

        private DateTime _lastCharKey = DateTime.MinValue;

        /// <summary>Keyboard input: Tab hops placeholders; printable keys feed the
        /// linear parser directly (TextInput is unreliable for non-text controls).</summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (HandleKey(e.Key)) { e.Handled = true; return; }
            if (!IsReadOnly)
            {
                var ch = KeyToChar(e.Key, Keyboard.Modifiers);
                if (ch is { } c)
                {
                    InputChar(c);
                    _lastCharKey = DateTime.UtcNow;
                    e.Handled = true;
                    return;
                }
            }
            base.OnKeyDown(e);
        }

        /// <summary>Text input fallback (IME / composed text) — skipped when the same
        /// keystroke was already handled via OnKeyDown.</summary>
        protected override void OnTextInput(TextCompositionEventArgs e)
        {
            if (!IsReadOnly && e.Text.Length > 0
                && (DateTime.UtcNow - _lastCharKey).TotalMilliseconds > 150)
            {
                foreach (var ch in e.Text) InputChar(ch);
                e.Handled = true;
            }
            base.OnTextInput(e);
        }

        /// <summary>Map a Key to the character it produces (US-layout best effort).</summary>
        private static char? KeyToChar(Key key, ModifierKeys mods)
        {
            if (mods.HasFlag(ModifierKeys.Control) || mods.HasFlag(ModifierKeys.Alt)
                || mods.HasFlag(ModifierKeys.Windows)) return null;
            var shift = mods.HasFlag(ModifierKeys.Shift);
            char Shifted(char lo, char hi) => shift ? hi : lo;
            return key switch
            {
                >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
                >= Key.A and <= Key.Z => (char)(shift ? 'A' + (key - Key.A) : 'a' + (key - Key.A)),
                Key.Space => ' ',
                Key.OemPlus or Key.Add => Shifted('=', '+'),
                Key.OemMinus or Key.Subtract => Shifted('-', '_'),
                Key.Multiply => '×',
                Key.Divide => '÷',
                Key.OemPeriod or Key.Decimal => Shifted('.', '>'),
                Key.OemComma => Shifted(',', '<'),
                Key.OemQuestion => Shifted('/', '?'),
                Key.OemQuotes => Shifted('\'', '"'),
                Key.OemOpenBrackets => Shifted('[', '{'),
                Key.OemCloseBrackets => Shifted(']', '}'),
                Key.OemBackslash or Key.OemPipe or Key.Oem102 => Shifted('\\', '|'),
                Key.Oem1 or Key.OemSemicolon => Shifted(';', ':'),
                Key.OemTilde => shift ? '~' : '`',
                _ => null,
            };
        }

        private readonly MathRenderer _renderer = new();

        // ---------- bindable properties ----------

        public static readonly DependencyProperty LatexProperty =
            DependencyProperty.Register(nameof(Latex), typeof(string), typeof(MathEditorControl),
                new FrameworkPropertyMetadata(@"", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                    (d, e) => ((MathEditorControl)d).OnLatexChanged((string)e.NewValue)));

        /// <summary>Two-way bindable LaTeX source of the formula.</summary>
        public string Latex
        {
            get => (string)GetValue(LatexProperty);
            set => SetValue(LatexProperty, value);
        }

        public static readonly DependencyProperty DisplayModeProperty =
            DependencyProperty.Register(nameof(DisplayMode), typeof(MathDisplayMode), typeof(MathEditorControl),
                new PropertyMetadata(MathDisplayMode.Inline, (d, _) => ((MathEditorControl)d).Invalidate()));
        public MathDisplayMode DisplayMode { get => (MathDisplayMode)GetValue(DisplayModeProperty); set => SetValue(DisplayModeProperty, value); }

        public static readonly DependencyProperty SyntaxModeProperty =
            DependencyProperty.Register(nameof(SyntaxMode), typeof(MathSyntaxMode), typeof(MathEditorControl),
                new PropertyMetadata(MathSyntaxMode.UnicodeMath));
        public MathSyntaxMode SyntaxMode { get => (MathSyntaxMode)GetValue(SyntaxModeProperty); set => SetValue(SyntaxModeProperty, value); }

        public static readonly DependencyProperty IsReadOnlyProperty =
            DependencyProperty.Register(nameof(IsReadOnly), typeof(bool), typeof(MathEditorControl),
                new PropertyMetadata(false));
        public bool IsReadOnly { get => (bool)GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }

        /// <summary>Math autocorrect: live word/symbol auto-conversion and paren pairing.
        /// When false, typed text stays literal (structural ^ _ / still work).</summary>
        public bool AutoConvert { get; set; } = true;

        public static readonly DependencyProperty TintColorProperty =
            DependencyProperty.Register(nameof(TintColor), typeof(string), typeof(MathEditorControl),
                new PropertyMetadata("", (d, _) => ((MathEditorControl)d).Invalidate()));
        /// <summary>Optional ink color override ("#RRGGBB" or "#AARRGGBB"); empty = default black.</summary>
        public string TintColor { get => (string)GetValue(TintColorProperty); set => SetValue(TintColorProperty, value); }

        public static readonly DependencyProperty MathFontFamilyProperty =
            DependencyProperty.Register(nameof(MathFontFamily), typeof(string), typeof(MathEditorControl),
                new PropertyMetadata("Cambria Math", (d, _) => ((MathEditorControl)d).Invalidate()));
        public string MathFontFamily { get => (string)GetValue(MathFontFamilyProperty); set => SetValue(MathFontFamilyProperty, value); }

        public static readonly DependencyProperty MathFontSizeProperty =
            DependencyProperty.Register(nameof(MathFontSize), typeof(double), typeof(MathEditorControl),
                new PropertyMetadata(16.0, (d, _) => ((MathEditorControl)d).Invalidate()));
        public double MathFontSize { get => (double)GetValue(MathFontSizeProperty); set => SetValue(MathFontSizeProperty, value); }

        // ---------- events ----------

        /// <summary>Raised whenever the formula content changes.</summary>
        public event EventHandler? FormulaChanged;
        /// <summary>Raised when the cursor enters/leaves an array (matrix).</summary>
        public event EventHandler<bool>? SelectionChanged;
        /// <summary>Raised on Right-arrow at formula end or Escape — return to text.</summary>
        public event EventHandler? ExitEquationRequested;

        // ---------- latex sync ----------

        private bool _updating;

        /// <summary>Diagnostics from the most recent LaTeX parse (unknown commands,
        /// unclosed groups, stray braces). Empty when the source is clean.</summary>
        public IReadOnlyList<Parsing.LatexDiagnostic> LastDiagnostics { get; private set; } = Array.Empty<Parsing.LatexDiagnostic>();

        /// <summary>Raised after a parse updates <see cref="LastDiagnostics"/>.</summary>
        public event EventHandler? DiagnosticsChanged;

        private void OnLatexChanged(string value)
        {
            if (_updating) return;
            var diags = new List<Parsing.LatexDiagnostic>();
            try
            {
                _root = LatexParser.Parse(value, diags);
                _slot = FindFirstPlaceholder(_root) ?? _root.Branch(MathListAtom.Body).FirstOrDefault() as PlaceholderAtom;
                _textTarget = null;
                _caretEnd = false;
                _lastInArray = false;
                LastDiagnostics = diags;
                DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
                Invalidate();
                RaiseSelectionChanged();
                FormulaChanged?.Invoke(this, EventArgs.Empty);
            }
            catch { /* keep previous root on parse failure */ }
        }

        private void PushLatex()
        {
            _caretEnd = false;
            _updating = true;
            try { Latex = _root.ToLatex(); }
            finally { _updating = false; }
        }

        // ---------- slot / placeholder navigation ----------

        private static PlaceholderAtom? FindFirstPlaceholder(MathAtom root)
        {
            foreach (var a in root.SelfAndDescendants())
                if (a is PlaceholderAtom p) return p;
            return null;
        }

        private static IEnumerable<PlaceholderAtom> AllPlaceholders(MathAtom root) =>
            root.SelfAndDescendants().OfType<PlaceholderAtom>();

        private void FocusSlot()
        {
            Focus();
            _caretEnd = false;
            CaretPosition(); // drops stale caret references
            if (_textTarget is null && _slot is null)
                _slot = FindFirstPlaceholder(_root);
            Invalidate();
        }

        /// <summary>Tab to next placeholder; returns false at the end.</summary>
        public bool TabToNextSlot()
        {
            var slots = AllPlaceholders(_root).ToList();
            if (slots.Count == 0) return false;
            var idx = _slot is null ? -1 : slots.IndexOf(_slot);
            if (idx >= slots.Count - 1) return false;
            _slot = slots[idx + 1];
            _textTarget = null;
            _caretEnd = false;
            Invalidate();
            RaiseSelectionChanged();
            return true;
        }

        // ---------- command dispatcher ----------

        /// <summary>Single entry point every ribbon button calls.</summary>
        public void ExecuteCommand(MathCommand cmd, object? param = null)
        {
            if (IsReadOnly) return;
            switch (cmd)
            {
                // fractions
                case MathCommand.FractionStacked: WrapSlot(new FractionAtom { Style = FractionStyle.Stacked }); break;
                case MathCommand.FractionSkewed: WrapSlot(new FractionAtom { Style = FractionStyle.Skewed }); break;
                case MathCommand.FractionLinear: WrapSlot(new FractionAtom { Style = FractionStyle.Linear }); break;
                // scripts
                case MathCommand.Superscript: WrapSlot(Scripts(MathScriptLayout.Sup)); break;
                case MathCommand.Subscript: WrapSlot(Scripts(MathScriptLayout.Sub)); break;
                case MathCommand.SubSuperscript: WrapSlot(Scripts(MathScriptLayout.SubSup)); break;
                case MathCommand.UnderOverScript: WrapSlot(Scripts(MathScriptLayout.UnderOver)); break;
                // radicals
                case MathCommand.Radical: WrapSlot(Radical(withDegree: false)); break;
                case MathCommand.RadicalDegree: WrapSlot(Radical(withDegree: true)); break;
                // delimiters
                case MathCommand.DelimiterParen: WrapSlot(Delim("(", ")")); break;
                case MathCommand.DelimiterBracket: WrapSlot(Delim("[", "]")); break;
                case MathCommand.DelimiterBrace: WrapSlot(Delim("{", "}")); break;
                case MathCommand.DelimiterAbs: WrapSlot(Delim("|", "|")); break;
                case MathCommand.DelimiterNorm: WrapSlot(Delim("‖", "‖")); break;
                case MathCommand.DelimiterFloor: WrapSlot(Delim("⌊", "⌋")); break;
                case MathCommand.DelimiterCeil: WrapSlot(Delim("⌈", "⌉")); break;
                case MathCommand.DelimiterAngle: WrapSlot(Delim("⟨", "⟩")); break;
                case MathCommand.DelimiterSingleLeft: WrapSlot(Delim("{", ".")); break;
                case MathCommand.DelimiterSingleRight: WrapSlot(Delim(".", "|")); break;
                // functions / accents
                case MathCommand.Function: InsertFunction(param as string ?? "f"); break;
                case MathCommand.AccentHat: WrapSlot(Accent("hat")); break;
                case MathCommand.AccentVec: WrapSlot(Accent("vec")); break;
                case MathCommand.AccentTilde: WrapSlot(Accent("tilde")); break;
                case MathCommand.AccentDot: WrapSlot(Accent("dot")); break;
                case MathCommand.AccentBar: WrapSlot(Accent("bar")); break;
                case MathCommand.AccentOverline: WrapSlot(Accent("overline"), AccentAtom.BodyB); break;
                case MathCommand.BraceOver: WrapSlot(Accent("braceOver")); break;
                case MathCommand.BraceUnder: WrapSlot(Accent("braceUnder")); break;
                case MathCommand.Cancel: WrapSlot(Accent("cancel")); break;
                case MathCommand.BCancel: WrapSlot(Accent("bcancel")); break;
                // arrays / matrices
                case MathCommand.MatrixArray: InsertMatrix(0, 0); break;
                case MathCommand.MatrixParen: InsertMatrix(2, 2, "(", ")"); break;
                case MathCommand.MatrixBracket: InsertMatrix(2, 2, "[", "]"); break;
                case MathCommand.MatrixDet: InsertMatrix(2, 2, "|", "|"); break;
                case MathCommand.MatrixNorm: InsertMatrix(2, 2, "‖", "‖"); break;
                case MathCommand.MatrixIdentity: InsertMatrixIdentity(); break;
                case MathCommand.Piecewise: InsertMatrix(2, 2, "{", ".", "cases"); break;
                case MathCommand.Cases2: InsertMatrix(2, 2, "{", ".", "cases"); break;
                case MathCommand.Cases3: InsertMatrix(3, 2, "{", ".", "cases"); break;
                case MathCommand.Cases4: InsertMatrix(4, 2, "{", ".", "cases"); break;
                // modify array (no-op unless cursor is inside an ArrayAtom)
                case MathCommand.ArrayInsertRowAbove: ArrayEdit(ArrayOp.InsertRow, -1); break;
                case MathCommand.ArrayInsertRowBelow: ArrayEdit(ArrayOp.InsertRow, +1); break;
                case MathCommand.ArrayInsertColLeft: ArrayEdit(ArrayOp.InsertCol, -1); break;
                case MathCommand.ArrayInsertColRight: ArrayEdit(ArrayOp.InsertCol, +1); break;
                case MathCommand.ArrayDeleteRow: ArrayEdit(ArrayOp.DeleteRow, 0); break;
                case MathCommand.ArrayDeleteCol: ArrayEdit(ArrayOp.DeleteCol, 0); break;
                case MathCommand.ArrayToggleVDivider: ArrayEdit(ArrayOp.ToggleVDiv, 0); break;
                case MathCommand.ArrayToggleHDivider: ArrayEdit(ArrayOp.ToggleHDiv, 0); break;
                case MathCommand.ArrayAlignLeft: ArrayEdit(ArrayOp.Align, (int)ColumnAlign.Left); break;
                case MathCommand.ArrayAlignCenter: ArrayEdit(ArrayOp.Align, (int)ColumnAlign.Center); break;
                case MathCommand.ArrayAlignRight: ArrayEdit(ArrayOp.Align, (int)ColumnAlign.Right); break;
                case MathCommand.NumberToggle: ToggleEquationNumber(); break;
                case MathCommand.FrameToggle: FrameEnabled = !FrameEnabled; break;
                case MathCommand.LinearToggle: LinearMode = !LinearMode; break;
                // calculus templates
                case MathCommand.Limit: InsertTemplate(@"\lim_{x \to a}"); break;
                case MathCommand.LimitRight: InsertTemplate(@"\lim_{x \to a^+}"); break;
                case MathCommand.Derivative: InsertTemplate(@"\frac{dy}{dx}"); break;
                case MathCommand.DerivativeN: InsertTemplate(@"\frac{d^n y}{dx^n}"); break;
                case MathCommand.Partial: InsertTemplate(@"\frac{\partial f}{\partial x}"); break;
                case MathCommand.Integral: InsertTemplate(@"\int f(x)\,dx"); break;
                case MathCommand.IntegralDef: InsertTemplate(@"\int_a^b f(x)\,dx"); break;
                case MathCommand.IntegralDouble: InsertTemplate(@"\iint f(x,y)\,dx\,dy"); break;
                case MathCommand.Sum: InsertTemplate(@"\sum_{i=1}^{n} x_i"); break;
                case MathCommand.SumInfinite: InsertTemplate(@"\sum_{n=0}^{\infty} a_n"); break;
                case MathCommand.Product: InsertTemplate(@"\prod_{i=1}^{n} x_i"); break;
                case MathCommand.Gradient: InsertTemplate(@"\nabla f"); break;
                case MathCommand.Divergence: InsertTemplate(@"\nabla \cdot \mathbf{F}"); break;
                case MathCommand.Curl: InsertTemplate(@"\nabla \times \mathbf{F}"); break;
                case MathCommand.Laplacian: InsertTemplate(@"\nabla^2 f"); break;
                // logic
                case MathCommand.LogicAnd: InsertSymbol("∧"); break;
                case MathCommand.LogicOr: InsertSymbol("∨"); break;
                case MathCommand.LogicNot: InsertSymbol("¬"); break;
                case MathCommand.LogicXor: InsertSymbol("⊕"); break;
                case MathCommand.LogicImplies: InsertSymbol("⇒"); break;
                case MathCommand.LogicIff: InsertSymbol("⇔"); break;
                case MathCommand.Forall: InsertSymbol("∀"); break;
                case MathCommand.Exists: InsertSymbol("∃"); break;
                case MathCommand.Therefore: InsertSymbol("∴"); break;
                case MathCommand.Because: InsertSymbol("∵"); break;
                case MathCommand.Qed: InsertSymbol("■"); break;
                case MathCommand.EmptySet: InsertSymbol("∅"); break;
                case MathCommand.PowerSet: InsertSymbol("𝒫"); break;
                case MathCommand.SetMinus: InsertSymbol("∖"); break;
                case MathCommand.Binomial: InsertTemplate(@"\binom{n}{k}"); break;
                case MathCommand.Factorial: InsertTemplate(@"n!"); break;
                case MathCommand.Congruent: InsertTemplate(@"a \equiv b \pmod{m}"); break;
                case MathCommand.DisplayToggle:
                    DisplayMode = DisplayMode == MathDisplayMode.Display ? MathDisplayMode.Inline : MathDisplayMode.Display;
                    break;
                case MathCommand.InsertLineBreak: InsertLineBreak(); break;
                case MathCommand.Boxed: WrapSlot(Box("box")); break;
                case MathCommand.BoxedDouble: WrapSlot(Box("double")); break;
                case MathCommand.BoxedRounded: WrapSlot(Box("rounded")); break;
                case MathCommand.BoxedShade: WrapSlot(Box("shade")); break;
                case MathCommand.AlignAtEquals: AlignAtEquals(); break;
                case MathCommand.FractionStyleStackedAll: SetFractionStyleAll(FractionStyle.Stacked); break;
                case MathCommand.FractionStyleSkewedAll: SetFractionStyleAll(FractionStyle.Skewed); break;
                case MathCommand.FractionStyleLinearAll: SetFractionStyleAll(FractionStyle.Linear); break;
                case MathCommand.LogicDiagramIecToggle: ToggleLogicDiagramStyle(); break;
            }
            PushLatex();
            Invalidate();
            RaiseSelectionChanged();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        private static BoxedAtom Box(string kind) => new() { Kind = kind };

        /// <summary>Insert a logic gate diagram from a Boolean expression.</summary>
        public void InsertLogicDiagram(string expression, string style = "distinctive")
        {
            if (IsReadOnly || string.IsNullOrWhiteSpace(expression)) return;
            var d = new LogicDiagramAtom { Expression = expression.Trim(), DiagramStyle = style };
            ReplaceTarget(d);
            _slot = FindFirstPlaceholder(_root);
            _textTarget = null;
            PushLatex();
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Returns null when a logic-gate expression fully parses, else an error message.</summary>
        public static string? ValidateLogicExpression(string expr)
            => Rendering.LogicGateRenderer.Check(expr);

        /// <summary>Insert a blank Karnaugh map (Rows×Cols, power-of-two sizes).</summary>
        public void InsertKMap(int rows = 2, int cols = 4, string label = "")
        {
            if (IsReadOnly) return;
            var km = new KMapAtom { Rows = rows, Cols = cols, Label = label };
            ReplaceTarget(km);
            _slot = FindFirstPlaceholder(_root);
            _textTarget = null;
            PushLatex();
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Insert a number line atom.</summary>
        public void InsertNumberLine(double min = -5, double max = 5, string style = "arrow")
        {
            if (IsReadOnly) return;
            var nl = new NumberLineAtom { Min = min, Max = max, EndpointStyle = style };
            ReplaceTarget(nl);
            _slot = FindFirstPlaceholder(_root);
            _textTarget = null;
            PushLatex();
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The NumberLineAtom under the caret, or the first in the formula.</summary>
        public NumberLineAtom? CaretNumberLine =>
            CaretAtom as NumberLineAtom
            ?? _root.SelfAndDescendants().OfType<NumberLineAtom>().FirstOrDefault();

        /// <summary>The KMapAtom under the caret, or the first one in the formula.</summary>
        public KMapAtom? CaretKMap =>
            CaretAtom as KMapAtom
            ?? _root.SelfAndDescendants().OfType<KMapAtom>().FirstOrDefault();

        /// <summary>Set a cell (0/1/-1) on the caret K-map; returns false if none.</summary>
        public bool SetKMapCell(int r, int c, int v)
        {
            var km = CaretKMap;
            if (km is null || IsReadOnly) return false;
            km.SetCell(r, c, v);
            PushLatex();
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        /// <summary>Set the output label on the caret K-map.</summary>
        public bool SetKMapLabel(string label)
        {
            var km = CaretKMap;
            if (km is null || IsReadOnly) return false;
            km.Label = label;
            PushLatex();
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        /// <summary>Flip distinctive↔IEC style on the diagram under the caret.</summary>
        public void ToggleLogicDiagramStyle()
        {
            if (IsReadOnly) return;
            var d = CaretAtom as LogicDiagramAtom
                ?? _root.SelfAndDescendants().OfType<LogicDiagramAtom>().FirstOrDefault();
            if (d is not null)
            {
                d.DiagramStyle = d.DiagramStyle == "iec" ? "distinctive" : "iec";
                PushLatex();
                Invalidate();
                FormulaChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Align all '=' relations in the root sequence into one column
        /// by wrapping rows into an aligned array (best-effort for multi-line formulas).</summary>
        private void AlignAtEquals()
        {
            // find top-level '=' text atoms in the root body and report alignment
            // as a no-op placeholder — real column alignment needs row structure;
            // multi-line formulas already align via InsertLineBreak rows.
        }

        private enum MathScriptLayout { Sup, Sub, SubSup, UnderOver }

        // ---------- command helpers ----------

        /// <summary>Replace the caret atom with a new atom. A text caret gets the
        /// new atom inserted after it; a placeholder caret is replaced.</summary>
        private void ReplaceTarget(MathAtom replacement)
        {
            var (owner, list, idx) = CaretPosition();
            var caret = _textTarget ?? (MathAtom?)_slot;
            _textTarget = null;
            if (list is not null)
            {
                if (caret is TextAtom) list.Insert(idx + 1, replacement);
                else list[idx] = replacement;
                replacement.Parent = owner;
                return;
            }
            _root.Add(MathListAtom.Body, replacement);
        }

        /// <summary>Wrap the caret atom (typed text or active placeholder) in a
        /// structural atom; with no caret, append an empty structure at the end.</summary>
        private void WrapSlot(MathAtom wrapper, string? innerBranch = null)
        {
            innerBranch ??= wrapper switch
            {
                FractionAtom => FractionAtom.Num,
                ScriptsAtom => ScriptsAtom.BaseB,
                RadicalAtom => RadicalAtom.BodyB,
                DelimiterAtom => DelimiterAtom.BodyB,
                AccentAtom => AccentAtom.BodyB,
                _ => "body",
            };
            var (owner, list, idx) = CaretPosition();
            MathAtom inner;
            MathAtom container;
            List<MathAtom> targetList;
            if (list is not null)
            {
                container = owner!;
                targetList = list;
                inner = list[idx];
                targetList[idx] = wrapper;
            }
            else
            {
                container = _root;
                targetList = _root.Branch(MathListAtom.Body);
                inner = new PlaceholderAtom();
                targetList.Add(wrapper);
            }
            wrapper.Parent = container;
            wrapper.Add(innerBranch, inner);
            inner.Parent = wrapper;
            FillPlaceholders(wrapper);
            _slot = FindFirstPlaceholder(wrapper);
            _textTarget = null;
            // no empty slot inside → keep typing in the wrapped text run
            if (_slot is null)
                _textTarget = wrapper.SelfAndDescendants().OfType<TextAtom>().LastOrDefault();
        }

        private static void FillPlaceholders(MathAtom atom)
        {
            // add a placeholder to empty branches of structural atoms
            switch (atom)
            {
                case FractionAtom f:
                    if (f.Branch(FractionAtom.Num).Count == 0) f.Add(FractionAtom.Num, new PlaceholderAtom());
                    if (f.Branch(FractionAtom.Den).Count == 0) f.Add(FractionAtom.Den, new PlaceholderAtom());
                    break;
                case RadicalAtom r:
                    if (r.Branch(RadicalAtom.BodyB).Count == 0) r.Add(RadicalAtom.BodyB, new PlaceholderAtom());
                    break;
                case ScriptsAtom s:
                    if (s.Branch(ScriptsAtom.BaseB).Count == 0) s.Add(ScriptsAtom.BaseB, new PlaceholderAtom());
                    break;
                case DelimiterAtom d:
                    if (d.Branch(DelimiterAtom.BodyB).Count == 0) d.Add(DelimiterAtom.BodyB, new PlaceholderAtom());
                    break;
                case AccentAtom a:
                    if (a.Branch(AccentAtom.BodyB).Count == 0) a.Add(AccentAtom.BodyB, new PlaceholderAtom());
                    break;
                case ArrayAtom arr:
                    if (arr.Cells.Count == 0) arr.Cell(0, 0).Add(new PlaceholderAtom());
                    break;
            }
            foreach (var list in atom.Branches.Values)
                foreach (var c in list) FillPlaceholders(c);
        }

        private static ScriptsAtom Scripts(MathScriptLayout layout)
        {
            var s = new ScriptsAtom();
            s.Layout = layout switch
            {
                MathScriptLayout.Sup => ScriptLayout.Super,
                MathScriptLayout.Sub => ScriptLayout.Sub,
                MathScriptLayout.SubSup => ScriptLayout.SuperSub,
                _ => ScriptLayout.UnderOver,
            };
            return s;
        }

        private static RadicalAtom Radical(bool withDegree)
        {
            var r = new RadicalAtom();
            if (withDegree) r.Add(RadicalAtom.DegreeB, new PlaceholderAtom());
            return r;
        }

        private static DelimiterAtom Delim(string l, string r) => new() { Left = l, Right = r };

        private static AccentAtom Accent(string kind) => new() { Kind = kind };

        private void InsertFunction(string name)
        {
            var fn = new TextAtom(name, "upright");
            var paren = new DelimiterAtom { Left = "(", Right = ")" };
            paren.Add(DelimiterAtom.BodyB, new PlaceholderAtom());
            var wrap = new MathListAtom();
            wrap.Add(MathListAtom.Body, fn);
            wrap.Add(MathListAtom.Body, paren);
            ReplaceTarget(wrap);
            _slot = FindFirstPlaceholder(wrap);
            _textTarget = null;
        }

        /// <summary>Insert a LaTeX fragment at the end of the formula.</summary>
        public void InsertLatexTemplate(string latex)
        {
            if (IsReadOnly) return;
            InsertTemplate(latex);
            PushLatex();
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Restyle every fraction in the formula (Display↔Inline conversion).</summary>
        public void SetFractionStyleAll(FractionStyle style)
        {
            if (IsReadOnly) return;
            foreach (var f in _root.SelfAndDescendants().OfType<FractionAtom>()) f.Style = style;
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Set the font variant on every text atom in the formula.</summary>
        public void SetVariantAll(MathVariant variant)
        {
            if (IsReadOnly) return;
            foreach (var a in _root.SelfAndDescendants())
                if (a is TextAtom) a.Variant = variant;
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Insert a symbol/text atom at the current target slot.</summary>
        public void InsertSymbolText(string text)
        {
            if (IsReadOnly || string.IsNullOrEmpty(text)) return;
            ReplaceTarget(new TextAtom(text, "upright"));
            PushLatex();
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        private void InsertSymbol(string sym) => InsertSymbolText(sym);

        private void InsertTemplate(string latex)
        {
            var atoms = LatexParser.Parse(latex).Branch(MathListAtom.Body);
            if (atoms.Count == 0) return;
            var (owner, list, idx) = CaretPosition();
            var caret = _textTarget ?? (MathAtom?)_slot;
            _textTarget = null;
            if (list is not null)
            {
                // placeholder caret → template takes its place; text caret → insert after
                var at = caret is TextAtom ? idx + 1 : idx;
                if (caret is PlaceholderAtom)
                {
                    list[idx] = atoms[0];
                    atoms[0].Parent = owner;
                    at = idx + 1;
                    atoms.RemoveAt(0);
                }
                foreach (var a in atoms)
                {
                    list.Insert(at++, a);
                    a.Parent = owner;
                }
            }
            else
            {
                foreach (var a in atoms) _root.Add(MathListAtom.Body, a);
            }
            _slot = FindFirstPlaceholder(_root);
        }

        private void InsertMatrix(int rows, int cols, string lf = "", string rf = "", string kind = "array")
        {
            var arr = new ArrayAtom { Kind = kind, LeftFence = lf, RightFence = rf };
            var r = Math.Max(rows, 1); var c = Math.Max(cols, 1);
            for (var i = 0; i < r; i++)
                for (var j = 0; j < c; j++)
                    arr.Cell(i, j).Add(new PlaceholderAtom());
            ReplaceTarget(arr);
            _slot = FindFirstPlaceholder(arr);
            _textTarget = null;
        }

        /// <summary>Public: insert an N×M matrix/array with chosen fences.</summary>
        public void InsertMatrixGrid(int rows, int cols, string leftFence = "", string rightFence = "", string kind = "array")
        {
            if (IsReadOnly) return;
            InsertMatrix(Math.Clamp(rows, 1, 12), Math.Clamp(cols, 1, 12), leftFence, rightFence, kind);
            PushLatex();
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        private void InsertMatrixIdentity()
        {
            var arr = new ArrayAtom { Kind = "matrix" };
            for (var i = 0; i < 3; i++)
                for (var j = 0; j < 3; j++)
                    arr.Cell(i, j).Add(new TextAtom(i == j ? "1" : "0", "upright"));
            ReplaceTarget(arr);
        }

        // ---------- Modify Array ----------

        private enum ArrayOp { InsertRow, InsertCol, DeleteRow, DeleteCol, ToggleVDiv, ToggleHDiv, Align }

        /// <summary>Locate the (array, row, col) containing the active slot.</summary>
        private (ArrayAtom arr, int row, int col)? ActiveCell()
        {
            if (_slot is null) return null;
            foreach (var a in _root.SelfAndDescendants().OfType<ArrayAtom>())
            {
                for (var r = 0; r < a.Rows; r++)
                    for (var c = 0; c < a.Cols; c++)
                    {
                        if (a.Cell(r, c).Any(cell =>
                            cell == _slot || cell.SelfAndDescendants().Contains(_slot)))
                            return (a, r, c);
                    }
            }
            return null;
        }

        /// <summary>True when the cursor is inside a matrix/array (for ribbon enablement).</summary>
        public bool InArray => ActiveCell() is not null;

        private void ArrayEdit(ArrayOp op, int arg)
        {
            if (ActiveCell() is not { } hit) return;
            var (arr, row, col) = hit;
            switch (op)
            {
                case ArrayOp.InsertRow:
                {
                    var nr = arg < 0 ? row : row + 1;
                    var newRow = new List<List<MathAtom>>();
                    for (var c = 0; c < arr.Cols; c++) newRow.Add(new List<MathAtom> { new PlaceholderAtom() });
                    arr.Cells.Insert(Math.Min(nr, arr.Cells.Count), newRow);
                    break;
                }
                case ArrayOp.InsertCol:
                {
                    var nc = arg < 0 ? col : col + 1;
                    foreach (var r in arr.Cells)
                    {
                        var at = Math.Min(nc, r.Count);
                        r.Insert(at, new List<MathAtom> { new PlaceholderAtom() });
                    }
                    break;
                }
                case ArrayOp.DeleteRow:
                    if (arr.Rows > 1) arr.Cells.RemoveAt(row);
                    break;
                case ArrayOp.DeleteCol:
                    if (arr.Cols > 1)
                        foreach (var r in arr.Cells)
                            if (col < r.Count) r.RemoveAt(col);
                    break;
                case ArrayOp.ToggleVDiv:
                {
                    var idx = col + 1;
                    if (!arr.VerticalDividers.Add(idx)) arr.VerticalDividers.Remove(idx);
                    break;
                }
                case ArrayOp.ToggleHDiv:
                {
                    var idx = row + 1;
                    if (!arr.HorizontalDividers.Add(idx)) arr.HorizontalDividers.Remove(idx);
                    break;
                }
                case ArrayOp.Align:
                    while (arr.Alignments.Count <= col) arr.Alignments.Add(ColumnAlign.Center);
                    arr.Alignments[col] = (ColumnAlign)arg;
                    break;
            }
            _slot = FindFirstPlaceholder(arr);
            _textTarget = null;
            RaiseSelectionChanged();
        }

        private void ToggleEquationNumber()
        {
            EquationNumber = EquationNumber > 0 ? 0 : Math.Max(1, NextEquationNumberHint);
            Invalidate();
        }

        /// <summary>Hint for the next number — hosts may override via RenumberEquations.</summary>
        public int NextEquationNumberHint { get; set; } = 1;

        // ---------- frame / linear mode / numbering ----------

        public static readonly DependencyProperty EquationNumberProperty =
            DependencyProperty.Register(nameof(EquationNumber), typeof(int), typeof(MathEditorControl),
                new PropertyMetadata(0, (d, _) => ((MathEditorControl)d).Invalidate()));
        /// <summary>Equation number for numbered display equations (0 = unnumbered).</summary>
        public int EquationNumber { get => (int)GetValue(EquationNumberProperty); set => SetValue(EquationNumberProperty, value); }

        public static readonly DependencyProperty ChapterNumberProperty =
            DependencyProperty.Register(nameof(ChapterNumber), typeof(int), typeof(MathEditorControl),
                new PropertyMetadata(0, (d, _) => ((MathEditorControl)d).Invalidate()));
        /// <summary>Chapter number for (1.1)/(A.1)-style numbering (0 = no chapter).</summary>
        public int ChapterNumber { get => (int)GetValue(ChapterNumberProperty); set => SetValue(ChapterNumberProperty, value); }

        public static readonly DependencyProperty EquationInChapterProperty =
            DependencyProperty.Register(nameof(EquationInChapter), typeof(int), typeof(MathEditorControl),
                new PropertyMetadata(0, (d, _) => ((MathEditorControl)d).Invalidate()));
        /// <summary>Per-chapter equation index used by chapter formats (0 = unset).</summary>
        public int EquationInChapter { get => (int)GetValue(EquationInChapterProperty); set => SetValue(EquationInChapterProperty, value); }

        public static readonly DependencyProperty NumberStyleProperty =
            DependencyProperty.Register(nameof(NumberStyle), typeof(string), typeof(MathEditorControl),
                new PropertyMetadata("(n)", (d, _) => ((MathEditorControl)d).Invalidate()));
        /// <summary>Number format: "(n)", "[n]", "(n.n)" chapter.eq, "(A.n)" appendix.eq.</summary>
        public string NumberStyle { get => (string)GetValue(NumberStyleProperty); set => SetValue(NumberStyleProperty, value); }

        public static readonly DependencyProperty CustomNumberLabelProperty =
            DependencyProperty.Register(nameof(CustomNumberLabel), typeof(string), typeof(MathEditorControl),
                new PropertyMetadata("", (d, _) => ((MathEditorControl)d).Invalidate()));
        /// <summary>Custom label override (e.g. "(*)", "(H1)"); empty = auto number.</summary>
        public string CustomNumberLabel { get => (string)GetValue(CustomNumberLabelProperty); set => SetValue(CustomNumberLabelProperty, value); }

        public static readonly DependencyProperty SubEquationIndexProperty =
            DependencyProperty.Register(nameof(SubEquationIndex), typeof(int), typeof(MathEditorControl),
                new PropertyMetadata(0, (d, _) => ((MathEditorControl)d).Invalidate()));
        /// <summary>0 = none; 1–26 appends a suffix letter for sub-equation grouping (1a, 1b…).</summary>
        public int SubEquationIndex { get => (int)GetValue(SubEquationIndexProperty); set => SetValue(SubEquationIndexProperty, value); }

        /// <summary>Formatted equation label honouring number style, chapter prefix,
        /// sub-equation letter and custom labels. Empty when unnumbered.</summary>
        public string EquationLabel()
        {
            if (!string.IsNullOrWhiteSpace(CustomNumberLabel)) return CustomNumberLabel.Trim();
            if (EquationNumber <= 0) return "";
            var eq = EquationInChapter > 0 ? EquationInChapter : EquationNumber;
            var core = NumberStyle switch
            {
                "[n]" => $"[{EquationNumber}]",
                "(n.n)" => ChapterNumber > 0 ? $"({ChapterNumber}.{eq})" : $"({EquationNumber})",
                "(A.n)" => ChapterNumber > 0 ? $"({(char)('A' + Math.Min(ChapterNumber, 26) - 1)}.{eq})" : $"({EquationNumber})",
                _ => $"({EquationNumber})",
            };
            if (SubEquationIndex is > 0 and <= 26)
            {
                var letter = (char)('a' + SubEquationIndex - 1);
                core = core[..^1] + letter + core[^1];
            }
            return core;
        }

        public static readonly DependencyProperty FrameEnabledProperty =
            DependencyProperty.Register(nameof(FrameEnabled), typeof(bool), typeof(MathEditorControl),
                new PropertyMetadata(false, (d, _) => ((MathEditorControl)d).Invalidate()));
        /// <summary>Draw a border + light shading around the formula.</summary>
        public bool FrameEnabled { get => (bool)GetValue(FrameEnabledProperty); set => SetValue(FrameEnabledProperty, value); }

        public static readonly DependencyProperty LinearModeProperty =
            DependencyProperty.Register(nameof(LinearMode), typeof(bool), typeof(MathEditorControl),
                new PropertyMetadata(false, (d, _) => ((MathEditorControl)d).Invalidate()));
        /// <summary>Render the formula as flat linear text instead of the typeset tree.</summary>
        public bool LinearMode { get => (bool)GetValue(LinearModeProperty); set => SetValue(LinearModeProperty, value); }

        private bool _lastInArray;
        private void RaiseSelectionChanged()
        {
            var inArray = InArray;
            if (inArray != _lastInArray)
            {
                _lastInArray = inArray;
                SelectionChanged?.Invoke(this, inArray);
            }
        }

        private void InsertLineBreak()
        {
            _root.Add(MathListAtom.Body, new TextAtom("\\\\", "upright"));
        }

        // ---------- linear input ----------

        /// <summary>Locate an atom in the tree: returns the owning atom, the list
        /// containing it (a named branch or an array cell), and its index.</summary>
        private (MathAtom? owner, List<MathAtom>? list, int index) Locate(MathAtom caret)
        {
            foreach (var a in _root.SelfAndDescendants())
            {
                foreach (var list in a.Branches.Values)
                {
                    var idx = list.IndexOf(caret);
                    if (idx >= 0) return (a, list, idx);
                }
                if (a is ArrayAtom arr)
                    for (var r = 0; r < arr.Rows; r++)
                        for (var c = 0; c < arr.Cols; c++)
                        {
                            var cell = arr.Cell(r, c);
                            var idx = cell.IndexOf(caret);
                            if (idx >= 0) return (arr, cell, idx);
                        }
            }
            return (null, null, -1);
        }

        /// <summary>Position of the active caret (text target first, then slot);
        /// stale references are dropped. Returns list=null when there is no caret.</summary>
        private (MathAtom? owner, List<MathAtom>? list, int index) CaretPosition()
        {
            foreach (var caret in new MathAtom?[] { _textTarget, _slot })
            {
                if (caret is null) continue;
                var hit = Locate(caret);
                if (hit.list is not null) return hit;
                if (ReferenceEquals(caret, _textTarget)) _textTarget = null; else _slot = null;
            }
            return (null, null, -1);
        }

        private bool RequestExit()
        {
            ExitEquationRequested?.Invoke(this, EventArgs.Empty);
            return false;
        }

        /// <summary>Editable atoms (text runs + placeholders) in document order.</summary>
        private List<MathAtom> EditableAtoms() =>
            _root.SelfAndDescendants()
                .Where(a => a is TextAtom or PlaceholderAtom).ToList();

        private bool _caretEnd;
        private int _caretOffset;   // char offset within _textTarget (0..len)

        private void SetCaretAtom(MathAtom a, int offset = -1)
        {
            _caretEnd = false;
            if (a is PlaceholderAtom p) { _slot = p; _textTarget = null; _caretOffset = 0; }
            else if (a is TextAtom t)
            {
                _textTarget = t; _slot = null;
                _caretOffset = offset < 0 ? t.Text.Length : Math.Clamp(offset, 0, t.Text.Length);
            }
            else { _slot = null; _textTarget = null; _caretOffset = 0; }
            Invalidate();
            RaiseSelectionChanged();
        }

        /// <summary>Position the caret on a specific atom — used by host hit-testing.</summary>
        public void SetCaretTo(MathAtom atom, int charOffset = -1) => SetCaretAtom(atom, charOffset);

        /// <summary>Char offset of the caret inside the active text run.</summary>
        public int CaretCharOffset => _caretOffset;

        /// <summary>Click hit-test: position the caret on the atom under the point.</summary>
        private void HandleCanvasClick(Point pos, IDictionary<MathAtom, Rect>? bounds)
        {
            Focus();
            if (bounds is null || bounds.Count == 0) { FocusSlot(); return; }
            MathAtom? best = null;
            Rect bestR = default;
            var bestArea = double.MaxValue;
            foreach (var kv in bounds)
            {
                if (kv.Key is not (TextAtom or PlaceholderAtom)) continue;
                var r = kv.Value;
                if (pos.X < r.Left - 3 || pos.X > r.Right + 3
                    || pos.Y < r.Top - 3 || pos.Y > r.Bottom + 3) continue;
                var area = r.Width * r.Height;
                if (area < bestArea) { bestArea = area; best = kv.Key; bestR = r; }
            }
            if (best is PlaceholderAtom) { SetCaretAtom(best); return; }
            if (best is TextAtom t)
            {
                // walk char prefixes until the click x is reached
                var rel = Math.Max(0, pos.X - bestR.Left);
                var off = 0;
                while (off < t.Text.Length
                    && _renderer.MeasureText(t.Text[..(off + 1)], t, _renderer.RootStyle) <= rel)
                    off++;
                SetCaretAtom(t, off);
                return;
            }
            FocusSlot();
        }

        /// <summary>Move the caret across editable atoms; +1 right, -1 left.
        /// Right past the last atom parks the caret at formula end so typing
        /// appends after the outermost structure (e.g. past a closing paren).</summary>
        private bool MoveCaret(int dir)
        {
            var atoms = EditableAtoms();
            if (atoms.Count == 0) return false;
            if (_caretEnd)
            {
                if (dir > 0) return false;         // already at end → let host exit
                SetCaretAtom(atoms[^1]);
                return true;
            }
            // step through characters inside the active text run first
            if (_textTarget is TextAtom t)
            {
                var len = t.Text.Length;
                var off = Math.Clamp(_caretOffset, 0, len);
                if (dir > 0 && off < len) { _caretOffset = off + 1; Invalidate(); return true; }
                if (dir < 0 && off > 0) { _caretOffset = off - 1; Invalidate(); return true; }
            }
            var cur = _textTarget ?? (MathAtom?)_slot;
            var i = cur is null ? (dir > 0 ? -1 : atoms.Count) : atoms.IndexOf(cur);
            if (i < 0) i = dir > 0 ? -1 : atoms.Count;
            var next = i + dir;
            if (next < 0 || next >= atoms.Count)
            {
                if (dir > 0 && i == atoms.Count - 1)
                {
                    // step out of the last atom → caret parks at formula end
                    _caretEnd = true;
                    _slot = null;
                    _textTarget = null;
                    _caretOffset = 0;
                    Invalidate();
                    return true;
                }
                return false;
            }
            // crossing atoms: right lands before the next atom's first char,
            // left lands after the previous atom's last char
            SetCaretAtom(atoms[next], dir > 0 ? 0 : -1);
            return true;
        }

        /// <summary>Feed a typed character through the live input parser.</summary>
        public void InputChar(char c)
        {
            if (IsReadOnly) return;
            FeedChar(c);
            PushLatex();
            Invalidate();
            RaiseSelectionChanged();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Core char input without the read-only gate (used by LoadLinear).</summary>
        private void FeedChar(char c)
        {
            switch (_syntax)
            {
                case MathSyntaxMode.Latex:
                    // LaTeX mode: chars accumulate in a buffer, \ + space triggers parse
                    _latexBuffer.Append(c);
                    if (c == ' ') { FlushLatexBuffer(); CloseAutocomplete(); }
                    else UpdateAutocomplete();
                    break;
                case MathSyntaxMode.UnicodeMath:
                case MathSyntaxMode.AsciiMath:
                    // live auto-convert: named functions/greek/large-ops and
                    // symbol pairs convert in place as soon as they complete
                    void MaybeConvert() { if (AutoConvert) TryConvertTail(); }
                    if (c == '/') { MaybeConvert(); WrapCaretAtom(() => new FractionAtom { Style = FractionStyle.Stacked }, FractionAtom.Num, FractionAtom.Den); }
                    else if (c == '^') { MaybeConvert(); if (!TryEnterCounterpartScript(ScriptsAtom.SupB)) WrapCaretAtom(() => new ScriptsAtom { Layout = ScriptLayout.Super }, ScriptsAtom.BaseB, ScriptsAtom.SupB); }
                    else if (c == '_') { MaybeConvert(); if (!TryEnterCounterpartScript(ScriptsAtom.SubB)) WrapCaretAtom(() => new ScriptsAtom { Layout = ScriptLayout.Sub }, ScriptsAtom.BaseB, ScriptsAtom.SubB); }
                    else if (c is '(' or '[' or '{')
                    {
                        MaybeConvert();
                        if (AutoConvert) AutoOpenParen(c); else AppendChar(c);
                    }
                    else if (c == ')')
                    {
                        MaybeConvert();
                        // climb out of script/fraction branches, then close a delimiter
                        if (ScriptTerminators.Contains(c)) TryExitStructure();
                        if (AutoConvert && AutoCloseParen()) { }
                        else { AppendChar(c); MaybeConvert(); }
                    }
                    else
                    {
                        // terminators (space, binary ops) step out of
                        // script/fraction branches before being inserted
                        if (ScriptTerminators.Contains(c) && TryExitStructure())
                        {
                            if (c == ' ') break;
                            AppendChar(c);
                            MaybeConvert();
                            break;
                        }
                        // a non-word char terminates any pending word — convert first
                        if (!char.IsLetterOrDigit(c)) MaybeConvert();
                        AppendChar(c);
                        MaybeConvert();
                    }
                    break;
                default:
                    if (c == '/') { WrapCaretAtom(() => new FractionAtom { Style = FractionStyle.Stacked }, FractionAtom.Num, FractionAtom.Den); }
                    else if (c == '^') { WrapCaretAtom(() => new ScriptsAtom { Layout = ScriptLayout.Super }, ScriptsAtom.BaseB, ScriptsAtom.SupB); }
                    else if (c == '_') { WrapCaretAtom(() => new ScriptsAtom { Layout = ScriptLayout.Sub }, ScriptsAtom.BaseB, ScriptsAtom.SubB); }
                    else AppendChar(c);
                    break;
            }
        }

        private readonly StringBuilder _latexBuffer = new();

        private void FlushLatexBuffer()
        {
            var text = _latexBuffer.ToString().Trim();
            _latexBuffer.Clear();
            if (text.StartsWith('\\') && text.Length > 1)
            {
                var sym = SymbolsLookup(text);
                if (sym is not null) { InsertSymbol(sym); return; }
            }
            InsertSymbol(text);
        }

        // ---------- LaTeX autocomplete ----------

        private Popup? _acPopup;
        private ListBox? _acList;
        private List<(string Cmd, string Desc)> _acMatches = new();
        private int _acSelected;

        private static readonly (string Cmd, string Desc)[] AcCommands =
        {
            // structures
            ("frac", "fraction"), ("dfrac", "display fraction"), ("tfrac", "text fraction"),
            ("cfrac", "continued fraction"), ("binom", "binomial"), ("dbinom", "display binomial"),
            ("sqrt", "square root"), ("root", "nth root"), ("boxed", "box"),
            ("left", "left delimiter"), ("right", "right delimiter"), ("big", "big delimiter"),
            ("Big", "Big delimiter"), ("bigg", "bigg delimiter"), ("Bigg", "Bigg delimiter"),
            ("bigl", "big left"), ("bigr", "big right"), ("Bigl", "Big left"), ("Bigr", "Big right"),
            ("biggl", "bigg left"), ("biggr", "bigg right"), ("Biggl", "Bigg left"), ("Biggr", "Bigg right"),
            // scripts & accents
            ("hat", "hat accent"), ("bar", "overline"), ("overline", "overline"),
            ("underline", "underline"), ("vec", "vector arrow"), ("dot", "dot accent"),
            ("ddot", "double dot"), ("tilde", "tilde accent"), ("widetilde", "wide tilde"),
            ("widehat", "wide hat"), ("overrightarrow", "right arrow over"),
            ("overleftarrow", "left arrow over"), ("overleftrightarrow", "both arrows over"),
            ("overbrace", "over brace"), ("underbrace", "under brace"), ("overarc", "arc over"),
            ("overset", "overset"), ("underset", "underset"), ("stackrel", "stackrel"),
            // cancel / strike
            ("cancel", "cancel"), ("bcancel", "backward cancel"), ("xcancel", "cross cancel"),
            ("cancelto", "cancel to"),
            // large operators
            ("sum", "summation"), ("prod", "product"), ("int", "integral"),
            ("iint", "double integral"), ("iiint", "triple integral"), ("oint", "contour integral"),
            ("bigcap", "big cap"), ("bigcup", "big cup"), ("bigoplus", "big oplus"),
            ("bigotimes", "big otimes"), ("biguplus", "big uplus"), ("bigsqcup", "big sqcup"),
            ("coprod", "coproduct"), ("lim", "limit"), ("limsup", "limit superior"),
            ("liminf", "limit inferior"), ("injlim", "direct limit"), ("projlim", "inverse limit"),
            ("varinjlim", "varinjlim"), ("varprojlim", "varprojlim"), ("sup", "supremum"),
            ("inf", "infimum"), ("max", "maximum"), ("min", "minimum"), ("arg", "argument"),
            ("det", "determinant"), ("dim", "dimension"), ("deg", "degree"),
            ("gcd", "gcd"), ("hom", "homomorphism"), ("ker", "kernel"), ("Pr", "probability"),
            ("exp", "exponential"),
            // functions
            ("sin", "sine"), ("cos", "cosine"), ("tan", "tangent"), ("sec", "secant"),
            ("csc", "cosecant"), ("cot", "cotangent"), ("sinh", "hyperbolic sine"),
            ("cosh", "hyperbolic cosine"), ("tanh", "hyperbolic tangent"),
            ("log", "logarithm"), ("ln", "natural log"), ("lg", "log base 10"),
            ("arcsin", "arcsine"), ("arccos", "arccosine"), ("arctan", "arctangent"),
            ("sinh", "sinh"), ("operatorname", "named operator"), ("pmod", "mod parenthesized"),
            ("mod", "mod"), ("bmod", "mod binary"),
            // greek (lower)
            ("alpha", "α"), ("beta", "β"), ("gamma", "γ"), ("delta", "δ"), ("epsilon", "ε"),
            ("varepsilon", "ε variant"), ("zeta", "ζ"), ("eta", "η"), ("theta", "θ"),
            ("vartheta", "ϑ"), ("iota", "ι"), ("kappa", "κ"), ("lambda", "λ"), ("mu", "μ"),
            ("nu", "ν"), ("xi", "ξ"), ("pi", "π"), ("rho", "ρ"), ("varrho", "ϱ"),
            ("sigma", "σ"), ("varsigma", "ς"), ("tau", "τ"), ("upsilon", "υ"),
            ("phi", "φ"), ("varphi", "φ variant"), ("chi", "χ"), ("psi", "ψ"), ("omega", "ω"),
            // greek (upper)
            ("Gamma", "Γ"), ("Delta", "Δ"), ("Theta", "Θ"), ("Lambda", "Λ"), ("Xi", "Ξ"),
            ("Pi", "Π"), ("Sigma", "Σ"), ("Upsilon", "Υ"), ("Phi", "Φ"), ("Psi", "Ψ"), ("Omega", "Ω"),
            // symbols & relations
            ("times", "×"), ("div", "÷"), ("cdot", "·"), ("pm", "±"), ("mp", "∓"),
            ("le", "≤"), ("leq", "≤"), ("ge", "≥"), ("geq", "≥"), ("ne", "≠"), ("neq", "≠"),
            ("approx", "≈"), ("equiv", "≡"), ("sim", "∼"), ("simeq", "≃"), ("cong", "≅"),
            ("propto", "∝"), ("perp", "⊥"), ("parallel", "∥"), ("mid", "∣"),
            ("to", "→"), ("rightarrow", "→"), ("leftarrow", "←"), ("leftrightarrow", "↔"),
            ("Rightarrow", "⇒"), ("Leftarrow", "⇐"), ("Leftrightarrow", "⇔"),
            ("mapsto", "↦"), ("hookrightarrow", "↪"), ("hookleftarrow", "↩"),
            ("longrightarrow", "⟶"), ("longleftarrow", "⟵"), ("Longrightarrow", "⟹"),
            ("ldots", "…"), ("cdots", "⋯"), ("vdots", "⋮"), ("ddots", "⋱"),
            ("infty", "∞"), ("partial", "∂"), ("nabla", "∇"), ("ell", "ℓ"), ("hbar", "ℏ"),
            ("imath", "ı"), ("jmath", "ȷ"), ("Re", "ℜ"), ("Im", "ℑ"), ("aleph", "ℵ"),
            ("wp", "℘"), ("prime", "′"), ("emptyset", "∅"), ("forall", "∀"), ("exists", "∃"),
            ("nexists", "∄"), ("neg", "¬"), ("land", "∧"), ("lor", "∨"), ("therefore", "∴"),
            ("because", "∵"), ("subset", "⊂"), ("supset", "⊃"), ("subseteq", "⊆"),
            ("supseteq", "⊇"), ("cup", "∪"), ("cap", "∩"), ("setminus", "∖"), ("in", "∈"),
            ("notin", "∉"), ("ni", "∋"), ("vdash", "⊢"), ("dashv", "⊣"), ("models", "⊨"),
            ("prec", "≺"), ("succ", "≻"), ("preceq", "≼"), ("succeq", "≽"),
            ("ll", "≪"), ("gg", "≫"), ("triangleq", "≜"), ("oplus", "⊕"), ("otimes", "⊗"),
            ("odot", "⊙"), ("circ", "∘"), ("bullet", "•"), ("star", "⋆"), ("dagger", "†"),
            ("ddagger", "‡"), ("S", "§"), ("P", "¶"), ("angle", "∠"), ("measuredangle", "∡"),
            ("triangle", "△"), ("square", "□"), ("Box", "□"), ("Diamond", "◇"),
            ("checkmark", "✓"), ("degree", "°"),
            // fonts & styles
            ("mathbb", "blackboard bold"), ("mathbf", "bold"), ("mathcal", "calligraphic"),
            ("mathfrak", "fraktur"), ("mathit", "italic"), ("mathrm", "roman/upright"),
            ("mathsf", "sans-serif"), ("mathtt", "typewriter"), ("mathnormal", "normal"),
            ("boldsymbol", "bold symbol"), ("bm", "bold math"),
            // spacing & style
            ("quad", "space"), ("qquad", "double space"), (",", "thin space"), (";", "thick space"),
            ("!", "negative thin space"), (" ", "control space"), ("displaystyle", "display style"),
            ("textstyle", "text style"), ("scriptstyle", "script style"), ("scriptscriptstyle", "scriptscript"),
            ("limits", "limits above/below"), ("nolimits", "limits to side"),
            // delimiters & fences
            ("langle", "⟨"), ("rangle", "⟩"), ("lceil", "⌈"), ("rceil", "⌉"),
            ("lfloor", "⌊"), ("rfloor", "⌋"), ("lVert", "‖"), ("rVert", "‖"),
            ("lbrace", "{"), ("rbrace", "}"), ("lbrack", "["), ("rbrack", "]"),
            ("vert", "|"), ("lvert", "|"), ("rvert", "|"),
            // environments / specials
            ("begin", "environment begin"), ("end", "environment end"), ("cases", "cases"),
            ("array", "array"), ("matrix", "matrix"), ("pmatrix", "paren matrix"),
            ("bmatrix", "bracket matrix"), ("vmatrix", "det matrix"), ("Vmatrix", "norm matrix"),
            ("substack", "substack"), ("stackrel", "stackrel"), ("underset", "underset"),
            ("overset", "overset"), ("xrightarrow", "arrow with label"), ("xleftarrow", "left arrow with label"),
            ("xmapsto", "mapsto with label"), ("not", "negated relation"), ("mathop", "math operator"),
            ("operatorname", "operator name"), ("mathrlap", "rlap"), ("mathclap", "clap"),
            ("phantom", "phantom"), ("hphantom", "hphantom"), ("vphantom", "vphantom"),
            ("smash", "smash"), ("color", "color"), ("textcolor", "text color"),
            ("colorbox", "color box"), ("fcolorbox", "frame color box"),
            // logic diagrams
            ("logic", "logic gate diagram"), ("logicdiagram", "logic gate diagram (style)"),
            ("kmap", "Karnaugh map"), ("numberline", "number line"),
            ("bra", "bra"), ("ket", "ket"), ("braket", "braket"),
            ("fbox", "frame box"), ("shadowbox", "shadow box"),
            ("tag", "equation tag"), ("label", "label"), ("eqref", "eq ref"), ("ref", "ref"),
            ("cite", "cite"), ("footnote", "footnote"),
        };

        private void EnsureAutocomplete()
        {
            if (_acPopup is not null) return;
            _acList = new ListBox
            {
                MaxHeight = 190,
                MinWidth = 210,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Background = Brushes.Transparent,
            };
            _acList.PreviewMouseLeftButtonUp += (_, _) => AcceptAutocomplete();
            var border = new Border
            {
                Child = _acList,
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x99, 0x99, 0x99)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(3),
            };
            _acPopup = new Popup
            {
                Child = border,
                PlacementTarget = _canvas,
                Placement = PlacementMode.Bottom,
                StaysOpen = true,
            };
            AddLogicalChild(_acPopup);
        }

        private void UpdateAutocomplete()
        {
            EnsureAutocomplete();
            var buf = _latexBuffer.ToString();
            if (!buf.StartsWith('\\') || buf.Length < 2)
            {
                if (buf.Length == 0 || buf[0] != '\\') CloseAutocomplete();
                return;
            }
            var q = buf[1..];
            var m = System.Text.RegularExpressions.Regex.Match(q, @"^[a-zA-Z]+");
            var prefix = m.Success ? m.Value : "";
            _acMatches = AcCommands
                .Where(c => c.Cmd.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Take(14).ToList();
            if (_acMatches.Count == 0) { CloseAutocomplete(); return; }
            _acList!.ItemsSource = _acMatches.Select(c => $"\\{c.Cmd,-16} {c.Desc}").ToList();
            _acSelected = 0;
            _acList.SelectedIndex = 0;
            _acPopup!.HorizontalOffset = Math.Max(0, _canvas.ActualWidth - 230);
            _acPopup.VerticalOffset = 0;
            _acPopup.IsOpen = true;
        }

        private void MoveAutocomplete(int dir)
        {
            if (_acList is null || _acMatches.Count == 0) return;
            _acSelected = (_acSelected + dir + _acMatches.Count) % _acMatches.Count;
            _acList.SelectedIndex = _acSelected;
            _acList.ScrollIntoView(_acList.SelectedItem);
        }

        private void AcceptAutocomplete()
        {
            if (_acMatches.Count == 0) { CloseAutocomplete(); return; }
            var cmd = _acMatches[Math.Clamp(_acSelected, 0, _acMatches.Count - 1)].Cmd;
            CloseAutocomplete();
            _latexBuffer.Clear();
            InsertLatexTemplate("\\" + cmd);
        }

        private void CloseAutocomplete()
        {
            if (_acPopup is not null) _acPopup.IsOpen = false;
        }

        private static string? SymbolsLookup(string cmd) => cmd switch
        {
            @"\alpha" => "α", @"\beta" => "β", @"\gamma" => "γ", @"\delta" => "δ",
            @"\theta" => "θ", @"\lambda" => "λ", @"\mu" => "μ", @"\pi" => "π",
            @"\sigma" => "σ", @"\phi" => "φ", @"\omega" => "ω", @"\infty" => "∞",
            @"\pm" => "±", @"\times" => "×", @"\div" => "÷", @"\cdot" => "·",
            @"\le" => "≤", @"\ge" => "≥", @"\ne" => "≠", @"\approx" => "≈",
            @"\to" => "→", @"\rightarrow" => "→", @"\sum" => "∑", @"\prod" => "∏",
            @"\int" => "∫", @"\partial" => "∂", @"\nabla" => "∇",
            _ => null,
        };

        // ---------- UnicodeMath / AsciiMath live auto-convert ----------

        /// <summary>word → (replacement text, fontKind). "upright" for operators.</summary>
        private static readonly Dictionary<string, (string Text, string Font)> WordReplacements = new()
        {
            // greek
            ["alpha"] = ("α", "italic"), ["beta"] = ("β", "italic"), ["gamma"] = ("γ", "italic"),
            ["delta"] = ("δ", "italic"), ["epsilon"] = ("ε", "italic"), ["zeta"] = ("ζ", "italic"),
            ["eta"] = ("η", "italic"), ["theta"] = ("θ", "italic"), ["iota"] = ("ι", "italic"),
            ["kappa"] = ("κ", "italic"), ["lambda"] = ("λ", "italic"), ["mu"] = ("μ", "italic"),
            ["nu"] = ("ν", "italic"), ["xi"] = ("ξ", "italic"), ["pi"] = ("π", "italic"),
            ["rho"] = ("ρ", "italic"), ["sigma"] = ("σ", "italic"), ["tau"] = ("τ", "italic"),
            ["upsilon"] = ("υ", "italic"), ["phi"] = ("φ", "italic"), ["chi"] = ("χ", "italic"),
            ["psi"] = ("ψ", "italic"), ["omega"] = ("ω", "italic"),
            ["Gamma"] = ("Γ", "italic"), ["Delta"] = ("Δ", "italic"), ["Theta"] = ("Θ", "italic"),
            ["Lambda"] = ("Λ", "italic"), ["Xi"] = ("Ξ", "italic"), ["Pi"] = ("Π", "italic"),
            ["Sigma"] = ("Σ", "italic"), ["Upsilon"] = ("Υ", "italic"), ["Phi"] = ("Φ", "italic"),
            ["Psi"] = ("Ψ", "italic"), ["Omega"] = ("Ω", "italic"),
            ["varepsilon"] = ("ε", "italic"), ["varphi"] = ("φ", "italic"), ["varsigma"] = ("ς", "italic"),
            ["vartheta"] = ("ϑ", "italic"), ["varrho"] = ("ϱ", "italic"),
            // named operators (upright)
            ["sin"] = ("sin", "upright"), ["cos"] = ("cos", "upright"), ["tan"] = ("tan", "upright"),
            ["sec"] = ("sec", "upright"), ["csc"] = ("csc", "upright"), ["cot"] = ("cot", "upright"),
            ["sinh"] = ("sinh", "upright"), ["cosh"] = ("cosh", "upright"), ["tanh"] = ("tanh", "upright"),
            ["coth"] = ("coth", "upright"), ["log"] = ("log", "upright"), ["ln"] = ("ln", "upright"),
            ["lg"] = ("lg", "upright"), ["exp"] = ("exp", "upright"), ["det"] = ("det", "upright"),
            ["dim"] = ("dim", "upright"), ["gcd"] = ("gcd", "upright"), ["lcm"] = ("lcm", "upright"),
            ["lim"] = ("lim", "upright"), ["limsup"] = ("lim sup", "upright"), ["liminf"] = ("lim inf", "upright"),
            ["max"] = ("max", "upright"), ["min"] = ("min", "upright"), ["sup"] = ("sup", "upright"),
            ["inf"] = ("inf", "upright"), ["arg"] = ("arg", "upright"), ["deg"] = ("deg", "upright"),
            ["ker"] = ("ker", "upright"), ["Im"] = ("Im", "upright"), ["Re"] = ("Re", "upright"),
            ["mod"] = ("mod", "upright"),
            // large operators / symbols
            ["sum"] = ("∑", "upright"), ["prod"] = ("∏", "upright"), ["int"] = ("∫", "upright"),
            ["iint"] = ("∬", "upright"), ["iiint"] = ("∭", "upright"), ["oint"] = ("∮", "upright"),
            ["del"] = ("∇", "upright"), ["nabla"] = ("∇", "upright"), ["grad"] = ("∇", "upright"),
            ["partial"] = ("∂", "italic"), ["infty"] = ("∞", "upright"), ["oo"] = ("∞", "upright"),
            // logic / set theory / relations (math autocorrect)
            ["forall"] = ("∀", "upright"), ["exists"] = ("∃", "upright"),
            ["nexists"] = ("∄", "upright"), ["neg"] = ("¬", "upright"),
            ["land"] = ("∧", "upright"), ["lor"] = ("∨", "upright"),
            ["therefore"] = ("∴", "upright"), ["because"] = ("∵", "upright"),
            ["models"] = ("⊨", "upright"), ["vdash"] = ("⊢", "upright"), ["dashv"] = ("⊣", "upright"),
            ["subset"] = ("⊂", "upright"), ["sub"] = ("⊂", "upright"), ["sube"] = ("⊆", "upright"),
            ["supset"] = ("⊃", "upright"), ["supsete"] = ("⊇", "upright"), ["sups"] = ("⊃", "upright"),
            ["cup"] = ("∪", "upright"), ["cap"] = ("∩", "upright"), ["union"] = ("∪", "upright"),
            ["intersect"] = ("∩", "upright"), ["setminus"] = ("∖", "upright"),
            ["in"] = ("∈", "upright"), ["notin"] = ("∉", "upright"), ["ni"] = ("∋", "upright"),
            ["emptyset"] = ("∅", "upright"), ["aleph"] = ("ℵ", "upright"), ["wp"] = ("℘", "upright"),
            ["ell"] = ("ℓ", "italic"), ["hbar"] = ("ℏ", "upright"), ["prime"] = ("′", "upright"),
            ["angle"] = ("∠", "upright"), ["measuredangle"] = ("∡", "upright"),
            ["equiv"] = ("≡", "upright"), ["sim"] = ("∼", "upright"), ["simeq"] = ("≃", "upright"),
            ["cong"] = ("≅", "upright"), ["approx"] = ("≈", "upright"), ["propto"] = ("∝", "upright"),
            ["prec"] = ("≺", "upright"), ["succ"] = ("≻", "upright"),
            ["preceq"] = ("≼", "upright"), ["succeq"] = ("≽", "upright"),
            ["ll"] = ("≪", "upright"), ["gg"] = ("≫", "upright"),
            ["perp"] = ("⊥", "upright"), ["parallel"] = ("∥", "upright"), ["mid"] = ("∣", "upright"),
            ["oplus"] = ("⊕", "upright"), ["otimes"] = ("⊗", "upright"), ["odot"] = ("⊙", "upright"),
            ["circ"] = ("∘", "upright"), ["bullet"] = ("•", "upright"), ["star"] = ("⋆", "upright"),
            ["dagger"] = ("†", "upright"), ["ddagger"] = ("‡", "upright"),
            ["checkmark"] = ("✓", "upright"), ["degree"] = ("°", "upright"),
            ["triangle"] = ("△", "upright"), ["square"] = ("□", "upright"), ["Diamond"] = ("◇", "upright"),
            ["implies"] = ("⇒", "upright"), ["impliedby"] = ("⇐", "upright"), ["iff"] = ("⇔", "upright"),
            ["triangleq"] = ("≜", "upright"),
            ["sqrt"] = ("", "italic"), // handled structurly → RadicalAtom
        };

        /// <summary>symbol tail → (replacement, fontKind, needsLetterBoundary).</summary>
        private static readonly (string Sym, string Rep, string Font, bool Boundary)[] SymbolTails =
        {
            // longest sequences first — EndsWith would otherwise match a suffix
            ("<->", "↔", "italic", false), ("<=>", "⇔", "italic", false),
            ("->>", "↠", "italic", false), ("|->", "↦", "italic", false),
            ("...", "…", "italic", false), ("<<", "≪", "italic", false), (">>", "≫", "italic", false),
            ("->", "→", "italic", false), ("<-", "←", "italic", false),
            ("=>", "⇒", "italic", false), ("=<", "⇐", "italic", false),
            ("<=", "≤", "italic", false), (">=", "≥", "italic", false), ("!=", "≠", "italic", false),
            ("==", "=", "italic", false), ("+-", "±", "italic", false), ("-+", "∓", "italic", false),
            ("~~", "≈", "italic", false), ("**", "∗", "italic", false), ("||", "‖", "italic", false),
            ("oo", "∞", "upright", true),
        };

        /// <summary>
        /// If the caret sits at the end of a text run whose tail is a known
        /// UnicodeMath/AsciiMath token (word or symbol pair), replace it in place.
        /// "sqrt" becomes a RadicalAtom with a focused placeholder body.
        /// </summary>
        private void TryConvertTail()
        {
            if (_textTarget is not TextAtom t || t.Text.Length == 0) return;
            if (_caretOffset != t.Text.Length) return;
            var (owner, list, idx) = CaretPosition();
            if (list is null || idx < 0 || !ReferenceEquals(list[idx], t)) return;
            var text = t.Text;

            // 1) symbol tails — longest first
            foreach (var (sym, rep, font, boundary) in SymbolTails)
            {
                if (!text.EndsWith(sym, StringComparison.Ordinal)) continue;
                var start = text.Length - sym.Length;
                if (boundary && start > 0 && (char.IsLetterOrDigit(text[start - 1]))) continue;
                ReplaceTail(list, idx, t, start, sym.Length,
                    new List<MathAtom> { new TextAtom(rep, font) { Parent = owner } }, null);
                return;
            }

            // 2) word tails [A-Za-z]+ optionally trailed by digits ("log2" → log + 2)
            var m = System.Text.RegularExpressions.Regex.Match(text, @"[A-Za-z]+[0-9]*$");
            if (!m.Success) return;
            var word = m.Value;
            var digits = 0;
            while (digits < word.Length && char.IsDigit(word[word.Length - 1 - digits])) digits++;
            var alpha = digits > 0 ? word[..^digits] : word;
            var key = alpha;
            var removeLen = alpha.Length;
            if (!WordReplacements.TryGetValue(key, out var rep2)) return;
            var startIdx = text.Length - word.Length;
            if (key == "sqrt")
            {
                var rad = new RadicalAtom();
                var ph = new PlaceholderAtom();
                rad.Add(RadicalAtom.BodyB, ph);
                rad.Parent = owner;
                ReplaceTail(list, idx, t, startIdx, removeLen,
                    new List<MathAtom> { rad }, ph);
                return;
            }
            ReplaceTail(list, idx, t, startIdx, removeLen,
                new List<MathAtom> { new TextAtom(rep2.Text, rep2.Font) { Parent = owner } }, null);
        }

        /// <summary>
        /// Replace text[start..start+len) inside caret TextAtom <paramref name="t"/>
        /// (which sits at list[idx]) with <paramref name="inserts"/>; trailing text
        /// after the removed span is preserved as a new TextAtom.
        /// </summary>
        private void ReplaceTail(List<MathAtom> list, int idx, TextAtom t, int start, int len,
            List<MathAtom> inserts, PlaceholderAtom? focusSlot)
        {
            var text = t.Text;
            var prefix = text[..start];
            var suffix = text[(start + len)..];
            list.RemoveAt(idx);
            var pos = idx;
            TextAtom? pre = null, suf = null;
            if (prefix.Length > 0)
            {
                pre = new TextAtom(prefix, t.FontKind);
                pre.Parent = t.Parent ?? _root;
                list.Insert(pos++, pre);
            }
            foreach (var a in inserts) list.Insert(pos++, a);
            if (suffix.Length > 0)
            {
                suf = new TextAtom(suffix, t.FontKind);
                suf.Parent = t.Parent ?? _root;
                list.Insert(pos, suf);
            }
            if (focusSlot is not null) { _slot = focusSlot; _textTarget = null; _caretOffset = 0; }
            else if (suf is not null) { _textTarget = suf; _caretOffset = 0; _slot = null; }
            else if (inserts.Count > 0 && inserts[^1] is TextAtom last)
            { _textTarget = last; _caretOffset = last.Text.Length; _slot = null; }
            else { _textTarget = pre; _caretOffset = pre?.Text.Length ?? 0; _slot = null; }
            Invalidate();
        }

        /// <summary>Chars that end a script/fraction branch and return to parent flow.</summary>
        private static readonly HashSet<char> ScriptTerminators = new(
            " +-*/=<>|!?,;:)".Where(ch => ch != '/' && ch != '_').ToArray());

        /// <summary>
        /// When the caret is directly inside a ScriptsAtom script branch or a
        /// FractionAtom num/den branch, move it to just after that structure so
        /// the terminator char lands at parent level. Returns true if moved.
        /// </summary>
        private bool TryExitStructure()
        {
            var (owner, list, _) = CaretPosition();
            if (owner is null || list is null) return false;
            var inside = owner switch
            {
                ScriptsAtom => ReferenceEquals(list, owner.Branch(ScriptsAtom.SubB))
                            || ReferenceEquals(list, owner.Branch(ScriptsAtom.SupB))
                            || ReferenceEquals(list, owner.Branch(ScriptsAtom.PreSubB))
                            || ReferenceEquals(list, owner.Branch(ScriptsAtom.PreSupB))
                            || ReferenceEquals(list, owner.Branch(ScriptsAtom.UnderB))
                            || ReferenceEquals(list, owner.Branch(ScriptsAtom.OverB)),
                FractionAtom => ReferenceEquals(list, owner.Branch(FractionAtom.Num))
                             || ReferenceEquals(list, owner.Branch(FractionAtom.Den)),
                _ => false,
            };
            if (!inside) return false;
            MoveCaretAfter(owner);
            return true;
        }

        /// <summary>Park the caret immediately after <paramref name="container"/> in
        /// its parent list (or at formula end when it is the last atom).</summary>
        private void MoveCaretAfter(MathAtom container)
        {
            var hit = Locate(container);
            if (hit.list is null || hit.index < 0)
            {
                _caretEnd = true; _slot = null; _textTarget = null; _caretOffset = 0;
                Invalidate();
                RaiseSelectionChanged();
                return;
            }
            var nextIdx = hit.index + 1;
            if (nextIdx < hit.list.Count) { SetCaretAtom(hit.list[nextIdx], 0); return; }
            // no following sibling: at the root end _caretEnd is exact; inside a
            // nested branch (e.g. a delimiter body) park on an empty anchor atom
            // so the caret stays in this branch instead of jumping to formula end
            if (ReferenceEquals(hit.owner, _root))
            {
                _caretEnd = true; _slot = null; _textTarget = null; _caretOffset = 0;
                Invalidate();
                RaiseSelectionChanged();
                return;
            }
            var anchor = new TextAtom("");
            anchor.Parent = hit.owner;
            hit.list.Add(anchor);
            SetCaretAtom(anchor, 0);
        }

        /// <summary>Insert a matched DelimiterAtom at the caret for '(' '[' '{'.</summary>
        private void AutoOpenParen(char open)
        {
            var (l, r) = open switch { '[' => ("[", "]"), '{' => ("{", "}"), _ => ("(", ")") };
            var d = new DelimiterAtom { Left = l, Right = r };
            var ph = new PlaceholderAtom();
            d.Add(DelimiterAtom.BodyB, ph);
            var (owner, list, idx) = CaretPosition();
            var caret = _textTarget ?? (MathAtom?)_slot;
            _textTarget = null;
            if (list is not null)
            {
                if (caret is PlaceholderAtom)
                {
                    list[idx] = d;
                    d.Parent = owner;
                }
                else
                {
                    var at = caret is TextAtom ? idx + 1 : idx;
                    list.Insert(at, d);
                    d.Parent = owner;
                }
            }
            else _root.Add(MathListAtom.Body, d);
            _slot = ph;
            _caretOffset = 0;
            Invalidate();
        }

        /// <summary>')' while the caret is directly inside a DelimiterAtom body —
        /// steps out past it (the right fence is already drawn). Returns true if closed.</summary>
        private bool AutoCloseParen()
        {
            var (owner, list, _) = CaretPosition();
            if (owner is DelimiterAtom && ReferenceEquals(list, owner.Branch(DelimiterAtom.BodyB)))
            {
                MoveCaretAfter(owner);
                return true;
            }
            return false;
        }

        /// <summary>
        /// '^' while inside a subscript branch (or '_' inside superscript) moves
        /// the caret into the counterpart branch of the SAME ScriptsAtom instead
        /// of nesting a new one — gives x_i^2 rather than (x_i)^2 shapes.
        /// </summary>
        private bool TryEnterCounterpartScript(string wantBranch)
        {
            var (owner, list, _) = CaretPosition();
            if (owner is not ScriptsAtom s) return false;
            var inSub = ReferenceEquals(list, s.Branch(ScriptsAtom.SubB));
            var inSup = ReferenceEquals(list, s.Branch(ScriptsAtom.SupB));
            var inPreSub = ReferenceEquals(list, s.Branch(ScriptsAtom.PreSubB));
            var inPreSup = ReferenceEquals(list, s.Branch(ScriptsAtom.PreSupB));
            if (!(inSub || inSup || inPreSub || inPreSup)) return false;
            var wantSub = wantBranch == ScriptsAtom.SubB;
            if ((wantSub && inSub) || (!wantSub && inSup)) return false; // same side → let it nest

            var tb = s.Branch(wantBranch);
            if (tb.Count == 0) tb.Add(new PlaceholderAtom());
            var first = tb[0];
            if (first is PlaceholderAtom p) { _slot = p; _textTarget = null; _caretOffset = 0; }
            else if (first is TextAtom tt) { _textTarget = tt; _slot = null; _caretOffset = tt.Text.Length; }
            else { _slot = FindFirstPlaceholder(s); _textTarget = null; }
            s.Layout = ScriptLayout.SuperSub;
            Invalidate();
            RaiseSelectionChanged();
            return true;
        }

        /// <summary>Wrap the caret atom (or the last root atom) in a new structural
        /// atom, placing the old atom in <paramref name="innerBranch"/>.</summary>
        private void WrapCaretAtom(Func<MathAtom> create, string innerBranch, string scriptBranch)
        {
            var (owner, list, idx) = CaretPosition();
            MathAtom container;
            List<MathAtom> targetList;
            int targetIdx;
            MathAtom inner;
            if (list is not null && idx >= 0)
            {
                container = owner!; targetList = list; targetIdx = idx;
                inner = list[idx];
            }
            else
            {
                var body = _root.Branch(MathListAtom.Body);
                if (body.Count == 0)
                {
                    ExecuteCommand(innerBranch == FractionAtom.Num ? MathCommand.FractionStacked
                        : scriptBranch == ScriptsAtom.SupB ? MathCommand.Superscript : MathCommand.Subscript);
                    return;
                }
                container = _root; targetList = body; targetIdx = body.Count - 1;
                inner = body[^1];
            }
            var wrapper = create();
            targetList[targetIdx] = wrapper;
            wrapper.Parent = container;
            wrapper.Add(innerBranch, inner);
            inner.Parent = wrapper;
            if (wrapper is ScriptsAtom s && scriptBranch.Length > 0)
                s.Add(scriptBranch, new PlaceholderAtom());
            else if (wrapper is FractionAtom)
                wrapper.Add(FractionAtom.Den, new PlaceholderAtom());
            FillPlaceholders(wrapper);
            _slot = FindFirstPlaceholder(wrapper);
            _textTarget = null;
        }

        /// <summary>Backspace: shrink the active text run, remove it when empty,
        /// or dismantle an empty structure when the caret sits on a lone slot.</summary>
        private void DeleteBackward()
        {
            if (_caretEnd)
            {
                var tail = EditableAtoms();
                if (tail.Count == 0) return;
                SetCaretAtom(tail[^1]);
            }
            if (_textTarget is TextAtom t)
            {
                var len = t.Text.Length;
                var off = Math.Clamp(_caretOffset, 0, len);
                if (off > 0)
                {
                    t.Text = t.Text.Remove(off - 1, 1);
                    _caretOffset = off - 1;
                }
                else
                {
                    // at start of run → delete the previous atom instead
                    var atoms = EditableAtoms();
                    var i = atoms.IndexOf(t);
                    if (i > 0) RemoveAtom(atoms[i - 1]);
                    else RemoveCaretAtom();
                }
            }
            else if (_slot is not null)
            {
                DeleteSlot();
            }
            PushLatex();
            Invalidate();
            RaiseSelectionChanged();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Delete key: remove the char/atom under the caret.</summary>
        private void DeleteForward()
        {
            if (_caretEnd) return;
            if (_slot is not null) { DeleteSlot(); }
            else if (_textTarget is TextAtom t)
            {
                var len = t.Text.Length;
                var off = Math.Clamp(_caretOffset, 0, len);
                if (off < len) t.Text = t.Text.Remove(off, 1);
                else
                {
                    var atoms = EditableAtoms();
                    var i = atoms.IndexOf(t);
                    if (i >= 0 && i + 1 < atoms.Count) RemoveAtom(atoms[i + 1]);
                    else return;
                }
            }
            else return;
            PushLatex();
            Invalidate();
            RaiseSelectionChanged();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Remove the caret atom and park the caret where it was.</summary>
        private void RemoveCaretAtom()
        {
            var caret = _textTarget ?? (MathAtom?)_slot;
            if (caret is not null) RemoveAtom(caret);
        }

        /// <summary>Remove any atom from the tree and re-seat the caret nearby.</summary>
        private void RemoveAtom(MathAtom atom)
        {
            var flat = EditableAtoms();
            var pos = flat.IndexOf(atom);
            var (owner, list, idx) = Locate(atom);
            if (list is null || idx < 0) return;
            list.RemoveAt(idx);
            atom.Parent = null;
            // keep a real slot in an emptied branch — ToLatex synthesizes
            // \placeholder{} for display, but the caret needs an actual atom
            if (list.Count == 0) list.Add(new PlaceholderAtom { Parent = owner });
            var after = EditableAtoms();
            if (after.Count == 0)
            {
                _slot = null; _textTarget = null; _caretEnd = false; _caretOffset = 0;
                return;
            }
            SetCaretAtom(after[Math.Clamp(pos < 0 ? after.Count - 1 : pos, 0, after.Count - 1)]);
        }

        /// <summary>True when an atom contains nothing but empty placeholders.</summary>
        private static bool IsEffectivelyEmpty(MathAtom a) =>
            a.SelfAndDescendants().Skip(1).All(x =>
                x is PlaceholderAtom || (x is TextAtom t && t.Text.Length == 0));

        /// <summary>Delete a placeholder slot — or the whole structure when the
        /// slot is the structure's only content (e.g. Backspace removes `( )`).</summary>
        private void DeleteSlot()
        {
            var p = _slot;
            if (p is null) return;
            var (owner, list, idx) = Locate(p);
            if (list is null || idx < 0) { _slot = null; return; }
            if (owner is not null && owner != _root && IsEffectivelyEmpty(owner))
            {
                var flat = EditableAtoms();
                var pos = flat.IndexOf(p);
                var (go, gl, gi) = Locate(owner);
                if (gl is not null && gi >= 0)
                {
                    gl.RemoveAt(gi);
                    owner.Parent = null;
                    var after = EditableAtoms();
                    if (after.Count == 0) { _slot = null; _textTarget = null; _caretEnd = false; return; }
                    SetCaretAtom(after[Math.Clamp(pos < 0 ? after.Count - 1 : pos, 0, after.Count - 1)]);
                    return;
                }
            }
            var flat2 = EditableAtoms();
            var pos2 = flat2.IndexOf(p);
            list.RemoveAt(idx);
            p.Parent = null;
            if (list.Count == 0) list.Add(new PlaceholderAtom { Parent = owner });
            var after2 = EditableAtoms();
            if (after2.Count == 0) { _slot = null; _textTarget = null; _caretEnd = false; return; }
            SetCaretAtom(after2[Math.Clamp(pos2 < 0 ? after2.Count - 1 : pos2, 0, after2.Count - 1)]);
        }

        private void AppendChar(char c)
        {
            var (owner, list, idx) = CaretPosition();
            MathAtom? caret = _textTarget ?? (MathAtom?)_slot;
            if (list is not null)
            {
                if (caret is TextAtom t)
                {
                    var off = Math.Clamp(_caretOffset, 0, t.Text.Length);
                    if (off < t.Text.Length)
                    {
                        t.Text = t.Text.Insert(off, c.ToString());
                        _caretOffset = off + 1;
                    }
                    else
                    {
                        t.Text += c;
                        _caretOffset = t.Text.Length;
                    }
                    return;
                }
                var ta = new TextAtom(c.ToString());
                if (caret is PlaceholderAtom) list[idx] = ta;
                else list.Insert(idx + 1, ta);
                ta.Parent = owner;
                _slot = null;
                _textTarget = ta;
                _caretOffset = 1;
                return;
            }
            // no caret: continue the trailing text run at root, else start one
            var body = _root.Branch(MathListAtom.Body);
            if (body.Count > 0 && body[^1] is TextAtom last)
            {
                last.Text += c;
                _textTarget = last;
                _caretOffset = last.Text.Length;
            }
            else
            {
                var ta = new TextAtom(c.ToString());
                _root.Add(MathListAtom.Body, ta);
                _textTarget = ta;
                _caretOffset = 1;
            }
            _slot = null;
        }

        // ---------- export ----------

        /// <summary>Current formula as LaTeX.</summary>
        public string ToLatex() => _root.ToLatex();

        /// <summary>Replace the formula from a MathML string.</summary>
        public void LoadMathML(string mathml)
        {
            if (IsReadOnly) return;
            try
            {
                _root = Parsing.MathMlImport.Parse(mathml);
                _slot = FindFirstPlaceholder(_root);
                _textTarget = null;
                _lastInArray = false;
                PushLatex();
                Invalidate();
                FormulaChanged?.Invoke(this, EventArgs.Empty);
            }
            catch { /* leave current formula on parse failure */ }
        }

        /// <summary>Current formula as MathML (basic export for common atoms).</summary>
        public string ToMathML() => MathMlExport.Export(_root);

        /// <summary>
        /// Replace the formula by feeding linear text through the caret parser —
        /// used by the paste dialog for AsciiMath/UnicodeMath input. Works even
        /// when IsReadOnly (it builds a fresh tree, not user editing).
        /// </summary>
        public void LoadLinear(string text)
        {
            _root = new MathListAtom();
            _slot = null;
            _textTarget = null;
            _caretOffset = 0;
            _caretEnd = false;
            foreach (var ch in text)
            {
                if (char.IsWhiteSpace(ch)) continue;
                FeedChar(ch);
            }
            if (_root.Branch(MathListAtom.Body).Count == 0)
            {
                var ph = new PlaceholderAtom();
                _root.Add(MathListAtom.Body, ph);
                _slot = ph;
            }
            else _slot = FindFirstPlaceholder(_root);
            PushLatex();
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Replace the formula by parsing AsciiMath text into an atom tree.</summary>
        public void LoadAsciiMath(string text)
        {
            _root = Parsing.AsciiMathParser.Parse(text);
            _slot = FindFirstPlaceholder(_root);
            _textTarget = null;
            _caretOffset = 0;
            _caretEnd = false;
            _lastInArray = false;
            PushLatex();
            Invalidate();
            FormulaChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Render the formula to a PNG byte array at the given DPI.</summary>
        public byte[] RenderToPng(int dpi = 300)
        {
            var scale = dpi / 96.0;
            var size = _renderer.Measure(_root);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(scale, scale));
                _renderer.Draw(dc, _root, new Rect(0, 0, size.Width, size.Height));
                dc.Pop();
            }
            var bmp = new RenderTargetBitmap(
                (int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale),
                dpi, dpi, PixelFormats.Pbgra32);
            bmp.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        }

        /// <summary>Set formula from MathML — parses a minimal subset.</summary>
        public void SetMathML(string mathml)
        {
            // Minimal MathML import: extract <mi>/<mn>/<mo> text and rebuild linearly.
            // Full OMML/MathML tree import is future work.
            var text = System.Text.RegularExpressions.Regex.Replace(mathml, "<[^>]+>", " ");
            Latex = text.Trim();
        }

        /// <summary>Current atom tree (read-only access for hosts).</summary>
        public MathListAtom Root => _root;

        /// <summary>The atom the caret is currently on (text run or placeholder slot).</summary>
        public MathAtom? CaretAtom => (MathAtom?)_textTarget ?? _slot;

        /// <summary>True when the caret is parked at the end of the formula.</summary>
        public bool CaretAtEnd => _caretEnd;

        // ---------- rendering ----------

        private static Brush? _cachedTint;
        private static string? _cachedTintKey;
        private static Brush ParseTint(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return Brushes.Black;
            var key = hex.Trim();
            if (key == _cachedTintKey && _cachedTint is not null) return _cachedTint;
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(key);
                _cachedTint = new SolidColorBrush(c);
                _cachedTintKey = key;
                return _cachedTint;
            }
            catch { return Brushes.Black; }
        }

        private void Invalidate()
        {
            _renderer.FontFamily = MathFontFamily;
            _renderer.FontSize = MathFontSize * (DisplayMode == MathDisplayMode.Display ? 1.3 : 1.0);
            _renderer.RootStyle = DisplayMode == MathDisplayMode.Display ? MathStyle.Display : MathStyle.Text;
            _renderer.Ink = ParseTint(TintColor);
            // InvalidateMeasure too: formula size changes must propagate up
            // through the InlineUIContainer or the box keeps its old bounds
            // and the next inline overlaps the overflow
            _canvas.InvalidateMeasure();
            InvalidateMeasure();
            _canvas.InvalidateVisual();
        }

        private sealed class MathCanvas : FrameworkElement
        {
            private readonly MathEditorControl _owner;
            public MathCanvas(MathEditorControl owner) { _owner = owner; }

            /// <summary>Atom bounds from the last render — used for click hit-testing.</summary>
            public IDictionary<MathAtom, Rect>? LastBounds { get; private set; }

            // custom-drawn element: claim every point inside our bounds so
            // clicks reach MouseLeftButtonDown (default hit-test is geometry-based
            // and can miss anti-aliased/drawn content)
            protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)
            {
                var p = hitTestParameters.HitPoint;
                return p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight
                    ? new PointHitTestResult(this, p)
                    : null;
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                try { _owner._renderer.Dpi = VisualTreeHelper.GetDpi(this); } catch { }
                var s = _owner._renderer.Measure(_owner._root);
                return new Size(s.Width + 8, s.Height + 8);
            }

            protected override void OnRender(DrawingContext dc)
            {
                try { _owner._renderer.Dpi = VisualTreeHelper.GetDpi(this); } catch { }
                if (_owner.LinearMode)
                {
                    // flat linear rendering
                    var text = _owner._root.ToPlainText();
                    var ft = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                        _owner.MathFontSize, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    dc.DrawText(ft, new Point(4, 4));
                }
                else
                {
                    var size = _owner._renderer.Measure(_owner._root);
                    var bounds = new Dictionary<MathAtom, Rect>();
                    _owner._renderer.AtomBounds = bounds;
                    _owner._renderer.Draw(dc, _owner._root, new Rect(4, 4, size.Width, size.Height));
                    _owner._renderer.AtomBounds = null;
                    LastBounds = bounds;
                    // caret visuals only while this control actually has focus —
                    // document previews must not show a permanent caret
                    if (_owner.IsKeyboardFocused) DrawCaret(dc, bounds, size);
                    // equation number, flush right for display equations
                    if (_owner.DisplayMode == MathDisplayMode.Display && _owner.EquationNumber > 0)
                    {
                        var label = _owner.EquationLabel();
                        if (label.Length == 0) label = $"({_owner.EquationNumber})";
                        var num = new FormattedText(label,
                            System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                            new Typeface(new FontFamily(_owner.MathFontFamily), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                            _owner.MathFontSize * 0.85, Brushes.Black,
                            VisualTreeHelper.GetDpi(this).PixelsPerDip);
                        dc.DrawText(num, new Point(ActualWidth - num.Width - 8, 4 + size.Height / 2 - num.Height / 2));
                    }
                    // frame / highlight
                    if (_owner.FrameEnabled)
                    {
                        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x2E, 0x75, 0xB6)), 1);
                        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xE1, 0x00)), pen,
                            new Rect(1, 1, ActualWidth - 2, ActualHeight - 2));
                    }
                }
            }

            /// <summary>Paint a thin caret bar: after the active text run, at the
            /// left edge of the active slot, or at formula end. No fills/frames —
            /// anything boxy reads as a rendering bug to users.</summary>
            private void DrawCaret(DrawingContext dc, Dictionary<MathAtom, Rect> bounds, Size formulaSize)
            {
                var caret = _owner.CaretAtom;
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(230, 0x1E, 0x5A, 0x96)), 1.6);
                double bx, top, bottom;
                if (caret is not null && bounds.TryGetValue(caret, out var r))
                {
                    if (caret is TextAtom t)
                    {
                        // bar at the exact char offset within the run
                        var off = Math.Clamp(_owner.CaretCharOffset, 0, t.Text.Length);
                        var prefixW = _owner._renderer.MeasureText(
                            t.Text[..off], t, _owner._renderer.RootStyle);
                        bx = r.Left + prefixW - 0.5;
                    }
                    else bx = r.Left - 0.5;   // placeholder slot → bar at its left edge
                    top = r.Y + r.Height * 0.15;
                    bottom = r.Y + r.Height * 0.85;
                }
                else if (_owner.CaretAtEnd)
                {
                    bx = 4 + formulaSize.Width;
                    top = 4 + formulaSize.Height * 0.15;
                    bottom = 4 + formulaSize.Height * 0.85;
                }
                else return;
                dc.DrawLine(pen, new Point(bx, top), new Point(bx, bottom));
            }
        }
    }
}
