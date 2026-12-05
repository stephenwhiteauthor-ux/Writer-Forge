using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WFMath.Model;
using WFMath.Rendering;

namespace WFMath.Controls
{
    /// <summary>
    /// Editable math canvas on the layout-tree engine. The caret lives in a
    /// <see cref="MathRow"/> at an item index, or inside a <see cref="MathText"/>
    /// at a character offset. Clicking hit-tests down through fractions, scripts,
    /// radicals, delimiters, accents and matrices to the deepest row. The control
    /// cannot take keyboard focus inside a RichTextBox, so hosts forward input
    /// via <see cref="HandleKey"/>/<see cref="InputText"/> (same pattern as the
    /// document's active-equation routing).
    /// </summary>
    public class WFMathEditor : MathCanvas
    {
        // ---------------- caret state ----------------
        private MathRow? _caretRow;
        private int _caretIndex;
        /// <summary>&gt;=0: caret is inside Items[_caretIndex] (a MathText) at this char offset.</summary>
        private int _caretChar = -1;
        private MathRenderContext? _caretCtx;

        public static readonly DependencyProperty IsReadOnlyProperty =
            DependencyProperty.Register(nameof(IsReadOnly), typeof(bool), typeof(WFMathEditor),
                new FrameworkPropertyMetadata(false));
        public bool IsReadOnly { get => (bool)GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }

        /// <summary>Host-driven "this equation is being edited" flag — draws the caret
        /// even though the control never has keyboard focus inside a document.</summary>
        public static readonly DependencyProperty IsActiveProperty =
            DependencyProperty.Register(nameof(IsActive), typeof(bool), typeof(WFMathEditor),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public bool IsActive { get => (bool)GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }

        /// <summary>Raised after any tree mutation (typing, insert, delete).</summary>
        public event EventHandler? Changed;

        /// <summary>Invalidate cached layouts, notify, repaint — call after any mutation.</summary>
        private void Mutated()
        {
            Root?.InvalidateLayout();
            Changed?.Invoke(this, EventArgs.Empty);
            // content size changes with every edit — without this the element
            // keeps its stale arranged slot and ClipToBounds hides new ink
            InvalidateMeasure();
            InvalidateVisual();
        }
        /// <summary>Raised on Escape / caret leaving the formula (arrow off the edge).</summary>
        public event EventHandler? ExitRequested;

        /// <summary>The row the caret currently sits in, if any.</summary>
        public MathRow? CaretRow => _caretRow;

        // ---------------- activation / focus ----------------

        public WFMathEditor()
        {
            // FrameworkElement isn't focusable by default — the caret/keyboard
            // path needs real focus when hosted outside a RichTextBox
            Focusable = true;
        }

        /// <summary>Place the caret (start of formula if unset) and mark active.</summary>
        public void Activate()
        {
            IsActive = true;
            if (!CaretAlive()) MoveCaretToStart();
            InvalidateVisual();
            try { Focus(); } catch { /* host may route input instead */ }
        }

        private void MoveCaretToStart()
        {
            var row = EffectiveRoot();
            SetCaret(row, 0, -1, Ctx());
        }

        private void SetCaret(MathRow row, int index, int ch, MathRenderContext ctx)
        {
            _caretRow = row;
            _caretIndex = System.Math.Clamp(index, 0, row.Items.Count);
            _caretChar = ch;
            _caretCtx = ctx;
            InvalidateVisual();
        }

        /// <summary>Ensure the caret row is still attached under Root.</summary>
        private bool CaretAlive()
        {
            if (_caretRow is null) return false;
            for (var n = _caretRow.Parent; n is not null; n = n.Parent)
                if (ReferenceEquals(n, Root)) return true;
            return ReferenceEquals(_caretRow, Root);
        }

        private MathRow EffectiveRoot()
        {
            if (Root is MathRow r) return r;
            var row = new MathRow();
            if (Root is not null) row.Add(Root);
            Root = row;
            return row;
        }

        // ---------------- pointer ----------------

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(this);
            var hit = HitTest(pos.X - Pad, pos.Y - TopPad);
            if (hit is { } h)
            {
                SetCaret(h.Row, h.Index, h.Char, h.Ctx);
                IsActive = true;
                Focus();
            }
            e.Handled = true;
            base.OnMouseLeftButtonDown(e);
        }

        /// <summary>Programmatic click at canvas coords — used by tests/hosts
        /// that can't synthesize mouse input. Returns true if a caret was set.</summary>
        public bool ClickAt(double x, double y)
        {
            var hit = HitTest(x - Pad, y - TopPad);
            if (hit is not { } h) return false;
            SetCaret(h.Row, h.Index, h.Char, h.Ctx);
            IsActive = true;
            return true;
        }

        // ---------------- keyboard ----------------

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (HandleKey(e.Key)) { e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnTextInput(TextCompositionEventArgs e)
        {
            if (!IsReadOnly && e.Text.Length > 0) { InputText(e.Text); e.Handled = true; }
            base.OnTextInput(e);
        }

        /// <summary>Route a key — returns true if consumed. Host calls this for
        /// document-embedded instances that can't take focus.</summary>
        public bool HandleKey(Key key)
        {
            if (IsReadOnly) return false;
            switch (key)
            {
                case Key.Left: MoveHorizontal(-1); return true;
                case Key.Right: MoveHorizontal(+1); return true;
                case Key.Up:
                case Key.Down:
                    ExitRequested?.Invoke(this, EventArgs.Empty);
                    return true;
                case Key.Back: DeleteBackward(); return true;
                case Key.Delete: DeleteForward(); return true;
                case Key.Tab: MoveHorizontal(+1); return true;
                case Key.Escape:
                    ExitRequested?.Invoke(this, EventArgs.Empty);
                    return true;
                default: return false;
            }
        }

        /// <summary>Guarantee a live caret — palette inserts and typed input with
        /// no prior click land at the end of the formula rather than vanishing.</summary>
        private void EnsureCaret()
        {
            if (_caretRow is not null && CaretAlive()) return;
            var root = EffectiveRoot();
            SetCaret(root, root.Items.Count, -1, Ctx());
        }

        /// <summary>Insert text (typed chars, IME, palette text buttons).</summary>
        public void InputText(string text)
        {
            if (IsReadOnly) return;
            EnsureCaret();
            foreach (var c in text) InputChar(c);
        }

        private static MathTextKind KindFor(char c) =>
            char.IsLetter(c) ? MathTextKind.Italic : MathTextKind.Upright;

        private void InputChar(char c)
        {
            var row = _caretRow!;
            var ctx = _caretCtx ?? Ctx();

            // inside a text run → splice the char in
            if (_caretChar >= 0 && _caretIndex >= 0 && _caretIndex < row.Items.Count
                && row.Items[_caretIndex] is MathText t)
            {
                t.Text = t.Text.Insert(System.Math.Min(_caretChar, t.Text.Length), c.ToString());
                _caretChar++;
                Mutated();
                InvalidateVisual();
                return;
            }

            // on a placeholder → replace it with the typed char
            if (_caretIndex < row.Items.Count && row.Items[_caretIndex] is MathPlaceholder)
            {
                row.Items.RemoveAt(_caretIndex);
                var nt = new MathText(c.ToString(), KindFor(c)) { Parent = row };
                row.Items.Insert(_caretIndex, nt);
                SetCaret(row, _caretIndex, 1, ctx);
                Mutated();
                return;
            }

            // caret just after a placeholder → fill that slot rather than going past it
            if (_caretIndex > 0 && row.Items[_caretIndex - 1] is MathPlaceholder)
            {
                row.Items.RemoveAt(_caretIndex - 1);
                var pt = new MathText(c.ToString(), KindFor(c)) { Parent = row };
                row.Items.Insert(_caretIndex - 1, pt);
                SetCaret(row, _caretIndex - 1, 1, ctx);
                Mutated();
                return;
            }

            var kind = KindFor(c);
            // extend the text run immediately before the caret when kinds match
            if (_caretIndex > 0 && row.Items[_caretIndex - 1] is MathText prev
                && prev.Kind == kind)
            {
                prev.Text += c;
                SetCaret(row, _caretIndex - 1, prev.Text.Length, ctx);
                Mutated();
                return;
            }
            // prepend to the run immediately after the caret
            if (_caretIndex < row.Items.Count && row.Items[_caretIndex] is MathText next
                && next.Kind == kind)
            {
                next.Text = c + next.Text;
                SetCaret(row, _caretIndex, 1, ctx);
                Mutated();
                return;
            }

            var node = new MathText(c.ToString(), kind) { Parent = row };
            row.Items.Insert(_caretIndex, node);
            SetCaret(row, _caretIndex, 1, ctx);
            Mutated();
        }

        private void DeleteBackward()
        {
            var row = _caretRow;
            if (row is null || !CaretAlive()) return;
            var ctx = _caretCtx ?? Ctx();

            if (_caretChar > 0 && _caretIndex >= 0 && _caretIndex < row.Items.Count
                && row.Items[_caretIndex] is MathText t)
            {
                t.Text = t.Text.Remove(_caretChar - 1, 1);
                _caretChar--;
                if (t.Text.Length == 0)
                {
                    row.Items.RemoveAt(_caretIndex);
                    SetCaret(row, _caretIndex - 1, -1, ctx);
                }
                Mutated();
                InvalidateVisual();
                return;
            }
            if (_caretChar == 0) { _caretChar = -1; InvalidateVisual(); return; }

            // caret sits before a placeholder → backspace removes the placeholder
            if (_caretIndex >= 0 && _caretIndex < row.Items.Count
                && row.Items[_caretIndex] is MathPlaceholder)
            {
                row.Items.RemoveAt(_caretIndex);
                Mutated();
                InvalidateVisual();
                return;
            }

            if (_caretIndex == 0)
            {
                // at row start — step out to the parent if possible
                if (!ClimbCaret(-1)) ExitRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            var prev = row.Items[_caretIndex - 1];
            if (prev is MathText pt)
            {
                if (pt.Text.Length > 1)
                {
                    pt.Text = pt.Text[..^1];
                    SetCaret(row, _caretIndex - 1, pt.Text.Length, ctx);
                }
                else
                {
                    row.Items.RemoveAt(_caretIndex - 1);
                    SetCaret(row, _caretIndex - 1, -1, ctx);
                }
            }
            else
            {
                row.Items.RemoveAt(_caretIndex - 1);
                SetCaret(row, _caretIndex - 1, -1, ctx);
            }
            Mutated();
        }

        private void DeleteForward()
        {
            var row = _caretRow;
            if (row is null || !CaretAlive()) return;
            var ctx = _caretCtx ?? Ctx();

            if (_caretChar >= 0 && _caretIndex >= 0 && _caretIndex < row.Items.Count
                && row.Items[_caretIndex] is MathText t)
            {
                if (_caretChar < t.Text.Length)
                {
                    t.Text = t.Text.Remove(_caretChar, 1);
                    if (t.Text.Length == 0) { row.Items.RemoveAt(_caretIndex); _caretChar = -1; _caretIndex = System.Math.Min(_caretIndex, row.Items.Count); }
                    Mutated();
                    InvalidateVisual();
                }
                return;
            }

            if (_caretIndex >= row.Items.Count)
            {
                if (!ClimbCaret(+1)) ExitRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            var item = row.Items[_caretIndex];
            row.Items.RemoveAt(_caretIndex);
            SetCaret(row, _caretIndex, -1, ctx);
            Mutated();
        }

        /// <summary>Step the caret one position left/right through the whole
        /// tree in reading order: text chars are units, containers are entered
        /// (descending to their first/last inner row) and exited (climbing to
        /// the parent row), leaf nodes (placeholders, gates, circuits) count
        /// as one unit each.</summary>
        private void MoveHorizontal(int dir)
        {
            var guard = 0;
            while (_caretRow is not null && CaretAlive() && guard++ < 4096)
            {
                var row = _caretRow;

                // stale in-text state (item mutated under the caret) → boundary
                if (_caretChar >= 0 && !(_caretIndex >= 0 && _caretIndex < row.Items.Count
                        && row.Items[_caretIndex] is MathText))
                    _caretChar = -1;

                // inside a text run → step a character
                if (_caretChar >= 0 && _caretIndex < row.Items.Count
                    && row.Items[_caretIndex] is MathText t)
                {
                    var nc = _caretChar + dir;
                    if (nc >= 0 && nc <= t.Text.Length)
                    {
                        _caretChar = nc;
                        InvalidateVisual();
                        return;
                    }
                    // leaving the run: right → boundary after it, left → before it
                    _caretChar = -1;
                    if (dir > 0) _caretIndex++;
                    SetCaret(row, _caretIndex, -1, CtxFor(row));
                    return;
                }

                if (dir > 0)
                {
                    if (_caretIndex < row.Items.Count)
                    {
                        var item = row.Items[_caretIndex];
                        var ctx = CtxFor(row);
                        if (item is MathText nt) { SetCaret(row, _caretIndex, 0, ctx); return; }
                        var first = FirstRow(item, ctx);
                        if (first is { } f) { SetCaret(f.Row, 0, -1, f.Ctx); return; }
                        SetCaret(row, _caretIndex + 1, -1, ctx);   // leaf: step over it
                        return;
                    }
                    // end of row → climb to the parent row, land after the ancestor
                    if (!ClimbCaret(+1)) { ExitRequested?.Invoke(this, EventArgs.Empty); return; }
                    return;
                }
                else
                {
                    if (_caretIndex > 0)
                    {
                        var item = row.Items[_caretIndex - 1];
                        var ctx = CtxFor(row);
                        if (item is MathText pt) { SetCaret(row, _caretIndex - 1, pt.Text.Length, ctx); return; }
                        var last = LastRow(item, ctx);
                        if (last is { } l) { SetCaret(l.Row, l.Row.Items.Count, -1, l.Ctx); return; }
                        SetCaret(row, _caretIndex - 1, -1, ctx);   // leaf: step over it
                        return;
                    }
                    // start of row → climb to the parent row, land before the ancestor
                    if (!ClimbCaret(-1)) { ExitRequested?.Invoke(this, EventArgs.Empty); return; }
                    return;
                }
            }
            InvalidateVisual();
        }

        /// <summary>Climb out of the caret row into the nearest ancestor row.
        /// dir>0 lands after the ancestor node, dir<0 before it.
        /// Returns false at the root.</summary>
        private bool ClimbCaret(int dir)
        {
            var node = _caretRow as MathNode;
            while (node?.Parent is not null && node.Parent is not MathRow) node = node.Parent;
            if (node?.Parent is not MathRow parentRow) return false;
            var idx = parentRow.Items.IndexOf(node);
            if (idx < 0) return false;
            SetCaret(parentRow, dir > 0 ? idx + 1 : idx, -1, CtxFor(parentRow));
            return true;
        }

        /// <summary>The render context in effect at a row (scripted sizes etc.).</summary>
        private MathRenderContext CtxFor(MathRow row)
        {
            if (TryFindRow(EffectiveRoot(), row, 0, 0, Ctx(), out _, out _, out var c))
                return c;
            return _caretCtx ?? Ctx();
        }

        /// <summary>First MathRow in DFS order under a node (the node itself if a row).</summary>
        private static (MathRow Row, MathRenderContext Ctx)? FirstRow(MathNode node, MathRenderContext ctx)
        {
            if (node is MathRow r) return (r, ctx);
            foreach (var (child, _, _, _, _, cctx) in ChildRegions(node, ctx))
            {
                var f = FirstRow(child, cctx);
                if (f is not null) return f;
            }
            return null;
        }

        /// <summary>Last MathRow in DFS order under a node.</summary>
        private static (MathRow Row, MathRenderContext Ctx)? LastRow(MathNode node, MathRenderContext ctx)
        {
            if (node is MathRow r) return (r, ctx);
            (MathRow Row, MathRenderContext Ctx)? best = null;
            foreach (var (child, _, _, _, _, cctx) in ChildRegions(node, ctx))
            {
                var l = LastRow(child, cctx);
                if (l is not null) best = l;
            }
            return best;
        }

        // ---------------- palette / structure insertion ----------------

        /// <summary>Insert a structure (or text node) at the caret and move the
        /// caret into its first editable row. Returns false when read-only.</summary>
        public bool InsertNode(MathNode node)
        {
            if (IsReadOnly) return false;
            EnsureCaret();
            var row = _caretRow!;
            var ctx = _caretCtx ?? Ctx();

            // splicing inside a text run: split it around the insertion point
            if (_caretChar >= 0 && _caretIndex >= 0 && _caretIndex < row.Items.Count
                && row.Items[_caretIndex] is MathText t)
            {
                var c = System.Math.Clamp(_caretChar, 0, t.Text.Length);
                var right = c < t.Text.Length ? new MathText(t.Text[c..], t.Kind) { Parent = row } : null;
                t.Text = t.Text[..c];
                var insertAt = _caretIndex;
                if (t.Text.Length == 0) { row.Items.RemoveAt(_caretIndex); }
                else insertAt = _caretIndex + 1;
                row.Items.Insert(insertAt, node);
                if (right is not null) row.Items.Insert(insertAt + 1, right);
                FixTree(Root);
                SetCaret(row, insertAt + 1, -1, ctx);
                Mutated();
                InvalidateVisual();
                return true;
            }

            // on a placeholder → the structure replaces it
            if (_caretIndex >= 0 && _caretIndex < row.Items.Count
                && row.Items[_caretIndex] is MathPlaceholder)
                row.Items.RemoveAt(_caretIndex);

            row.Items.Insert(_caretIndex, node);
            FixTree(Root);
            // caret lands after the inserted node — click into its slots to fill them,
            // so consecutive palette inserts append as siblings instead of nesting
            SetCaret(row, _caretIndex + 1, -1, ctx);
            Mutated();
            InvalidateVisual();
            return true;
        }

        /// <summary>Convenience: insert plain text as a MathText run.</summary>
        public bool InsertText(string text, MathTextKind kind = MathTextKind.Italic)
        {
            if (string.IsNullOrEmpty(text)) return false;
            var row = new MathRow();
            row.Add(new MathText(text, kind));
            return InsertNode(row);
        }

        /// <summary>Insert a palette symbol/string as one MathText node.
        /// Unlike <see cref="InputText"/> this keeps multi-char strings (and
        /// surrogate pairs like mathematical alphanumeric glyphs) intact and
        /// merges into an adjacent run of the same kind.</summary>
        public bool InsertSymbolText(string text, MathTextKind kind = MathTextKind.Upright)
        {
            if (IsReadOnly || string.IsNullOrEmpty(text)) return false;
            EnsureCaret();
            var row = _caretRow!;
            var ctx = _caretCtx ?? Ctx();

            // caret inside a text run → splice at the char offset
            if (_caretChar >= 0 && _caretIndex >= 0 && _caretIndex < row.Items.Count
                && row.Items[_caretIndex] is MathText inner)
            {
                var at = System.Math.Min(_caretChar, inner.Text.Length);
                inner.Text = inner.Text.Insert(at, text);
                _caretChar = at + text.Length;
                Mutated();
                InvalidateVisual();
                return true;
            }

            // fill an adjacent placeholder slot rather than going past it
            if (_caretIndex >= 0 && _caretIndex < row.Items.Count
                && row.Items[_caretIndex] is MathPlaceholder)
                row.Items.RemoveAt(_caretIndex);
            else if (_caretIndex > 0 && row.Items[_caretIndex - 1] is MathPlaceholder)
            {
                row.Items.RemoveAt(_caretIndex - 1);
                _caretIndex--;
            }

            // extend a matching run immediately before the caret
            if (_caretIndex > 0 && row.Items[_caretIndex - 1] is MathText prev
                && prev.Kind == kind)
            {
                prev.Text += text;
                SetCaret(row, _caretIndex - 1, prev.Text.Length, ctx);
                Mutated();
                return true;
            }
            // prepend to a matching run immediately after the caret
            if (_caretIndex < row.Items.Count && row.Items[_caretIndex] is MathText next
                && next.Kind == kind)
            {
                next.Text = text + next.Text;
                SetCaret(row, _caretIndex, text.Length, ctx);
                Mutated();
                return true;
            }

            var node = new MathText(text, kind) { Parent = row };
            row.Items.Insert(_caretIndex, node);
            SetCaret(row, _caretIndex, text.Length, ctx);
            Mutated();
            return true;
        }

        /// <summary>Re-assign Parent pointers after direct Items mutations.</summary>
        private static void FixTree(MathNode? node)
        {
            if (node is null) return;
            foreach (var c in node.Children()) { c.Parent = node; FixTree(c); }
        }

        // ---------------- caret rendering ----------------

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (IsActive || IsKeyboardFocused) DrawCaret(dc);
        }

        private void DrawCaret(DrawingContext dc)
        {
            var g = CaretGeometry();
            if (g is not { } c) return;
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(230, 0x1E, 0x5A, 0x96)), 1.6);
            pen.Freeze();
            dc.DrawLine(pen, new Point(c.X, c.Top), new Point(c.X, c.Bottom));
        }

        private readonly record struct CaretGeom(double X, double Top, double Bottom);

        /// <summary>Absolute (canvas) coords of the caret bar.</summary>
        private CaretGeom? CaretGeometry()
        {
            if (_caretRow is null || !CaretAlive()) return null;
            var ctx = Ctx();
            if (!TryFindRow(EffectiveRoot(), _caretRow, 0, 0, ctx, out var rx, out var ry, out var rctx))
                return null;

            var row = _caretRow;
            var layout = row.LastLayout;
            double x, top, bottom;
            var fs = rctx.FontSize;

            if (_caretChar >= 0 && _caretIndex < row.Items.Count
                && row.Items[_caretIndex] is MathText t && layout is not null
                && _caretIndex < layout.Count)
            {
                var slot = layout[_caretIndex];
                var prefix = t.Text[..System.Math.Min(_caretChar, t.Text.Length)];
                var w = prefix.Length == 0 ? 0 : rctx.Text(prefix, t.Kind).Width;
                x = Pad + rx + slot.X + w - 0.5;
                top = Pad + TopPad + ry + slot.Top + slot.Node.Baseline - fs * 0.75;
                bottom = Pad + TopPad + ry + slot.Top + slot.Node.Baseline + fs * 0.3;
            }
            else
            {
                double rowW = layout?.Sum(s => s.Width) ?? row.Measure(rctx).Width;
                if (_caretIndex < row.Items.Count && layout is not null && _caretIndex < layout.Count)
                {
                    var slot = layout[_caretIndex];
                    x = Pad + rx + slot.X - 0.5;
                    top = Pad + TopPad + ry + slot.Top + slot.Node.Baseline - fs * 0.75;
                    bottom = Pad + TopPad + ry + slot.Top + slot.Node.Baseline + fs * 0.3;
                }
                else
                {
                    x = Pad + rx + rowW;
                    var rb = row.Baseline > 0 ? row.Baseline : fs * 0.8;
                    top = Pad + TopPad + ry + rb - fs * 0.75;
                    bottom = Pad + TopPad + ry + rb + fs * 0.3;
                }
            }
            return new CaretGeom(x, top, bottom);
        }

        /// <summary>Depth-first search for a row; outputs its absolute top-left
        /// (relative to the root node's origin) and the ctx in effect there.</summary>
        private static bool TryFindRow(MathNode node, MathRow target,
            double ax, double ay, MathRenderContext ctx,
            out double fx, out double fy, out MathRenderContext fctx)
        {
            fx = fy = 0; fctx = ctx;
            if (ReferenceEquals(node, target)) { fx = ax; fy = ay; fctx = ctx; return true; }
            foreach (var (child, cx, cy, _, _, cctx) in ChildRegions(node, ctx))
            {
                if (TryFindRow(child, target, ax + cx, ay + cy, cctx, out fx, out fy, out fctx))
                    return true;
            }
            return false;
        }

        // ---------------- hit testing ----------------

        private readonly record struct HitResult(MathRow Row, int Index, int Char, MathRenderContext Ctx);

        /// <summary>Locate the deepest caret position at a root-relative point.</summary>
        private HitResult? HitTest(double px, double py)
        {
            var root = EffectiveRoot();
            var ctx = Ctx();
            var size = root.Measure(ctx);
            var hit = HitContainer(root, px, py, ctx);
            if (hit is not null) return hit;
            // clicks beside/above/below the items still place the caret —
            // snap into the root row at the nearest horizontal position
            var band = System.Math.Max(size.Height, ctx.FontSize) + ctx.FontSize;
            if (py >= -band && py <= band)
                return HitRow(root, px, py, ctx);
            return new HitResult(root, root.Items.Count, -1, ctx);
        }

        private HitResult? HitRow(MathRow row, double lx, double ly, MathRenderContext ctx)
        {
            var layout = row.LastLayout;
            if (layout is null) return null;
            for (var i = 0; i < layout.Count; i++)
            {
                var s = layout[i];
                if (lx < s.X - 1 || lx > s.X + s.Width + 1 || ly < s.Top - 2 || ly > s.Top + s.Height + 2)
                    continue;
                var item = s.Node;
                if (item is MathText t)
                {
                    var chOff = CharOffsetAt(t, lx - s.X, ctx);
                    return new HitResult(row, i, chOff, ctx);
                }
                if (item is MathPlaceholder)
                    return new HitResult(row, i, -1, ctx);
                // container — descend; if the click missed its children, snap
                // to whichever side of the item is nearer
                var r = HitContainer(item, lx - s.X, ly - s.Top, ctx);
                if (r is not null) return r;
                return new HitResult(row, lx < s.X + s.Width / 2 ? i : i + 1, -1, ctx);
            }
            // between items / past the end
            var idx = layout.Count;
            for (var i = 0; i < layout.Count; i++)
                if (lx < layout[i].X + layout[i].Width / 2) { idx = i; break; }
            return new HitResult(row, idx, -1, ctx);
        }

        /// <summary>Hit-test inside a container item using row-local offsets.
        /// Clicks that land inside the node's bounds but miss every child
        /// region (fraction bars, radical strokes, delimiter glyphs, accent
        /// marks, script gaps) descend into the nearest region so every point
        /// of a formula is editable.</summary>
        private HitResult? HitContainer(MathNode node, double lx, double ly, MathRenderContext ctx)
        {
            var size = node.Measure(ctx);
            if (lx < -1 || ly < -1 || lx > size.Width + 1 || ly > size.Height + 1) return null;
            if (node is MathRow row) return HitRow(row, lx, ly, ctx);
            Region? nearest = null;
            var nearestD = double.MaxValue;
            foreach (var r in ChildRegions(node, ctx))
            {
                if (lx >= r.X - 1 && lx <= r.X + r.W + 1 && ly >= r.Y - 1 && ly <= r.Y + r.H + 1)
                {
                    var hit = HitContainer(r.Child, lx - r.X, ly - r.Y, r.Ctx);
                    if (hit is not null) return hit;
                }
                var dx = System.Math.Max(System.Math.Max(r.X - lx, lx - (r.X + r.W)), 0);
                var dy = System.Math.Max(System.Math.Max(r.Y - ly, ly - (r.Y + r.H)), 0);
                var d = dx * dx + dy * dy;
                if (d < nearestD) { nearestD = d; nearest = r; }
            }
            if (nearest is { } n)
            {
                var cx = System.Math.Clamp(lx - n.X, 0, n.W);
                var cy = System.Math.Clamp(ly - n.Y, 0, n.H);
                return HitContainer(n.Child, cx, cy, n.Ctx);
            }
            return null;
        }

        /// <summary>Char index in a MathText nearest to a local x offset.</summary>
        private static int CharOffsetAt(MathText t, double lx, MathRenderContext ctx)
        {
            if (t.Text.Length == 0) return 0;
            var acc = 0.0;
            for (var i = 0; i < t.Text.Length; i++)
            {
                var w = ctx.Text(t.Text[i].ToString(), t.Kind).Width;
                if (lx < acc + w / 2) return i;
                acc += w;
            }
            return t.Text.Length;
        }

        // ---------------- child regions (hit-test geometry) ----------------
        // Mirrors each node's Render layout. Coordinates are node-local.

        private readonly record struct Region(MathNode Child, double X, double Y, double W, double H, MathRenderContext Ctx);

        private static IEnumerable<Region> ChildRegions(MathNode node, MathRenderContext ctx)
        {
            switch (node)
            {
                case MathRow row:
                    row.Measure(ctx);
                    if (row.LastLayout is { } layout)
                        foreach (var s in layout)
                            yield return new Region(s.Node, s.X, s.Top, s.Width, s.Height, ctx);
                    yield break;

                case MathMatrix m:
                    m.Measure(ctx);
                    if (m.LastLayout is { } ml)
                        foreach (var (cell, cx, cy, cw, ch) in ml)
                            yield return new Region(cell, cx, cy, cw, ch, ctx);
                    yield break;

                case MathFraction f:
                    foreach (var r in FractionRegions(f, ctx)) yield return r;
                    yield break;

                case MathScript s:
                    var sctx = ctx.Scripted();
                    var bs = s.Base.Measure(ctx);
                    // Base top = Baseline - Base.Baseline
                    var bTop = s.Baseline - s.Base.Baseline;
                    yield return new Region(s.Base, 0, bTop, bs.Width, bs.Height, ctx);
                    var sx = bs.Width - ctx.FontSize * 0.02;
                    if (s.Sup is { } sup)
                    {
                        var ss = sup.Measure(sctx);
                        var supBaseY = bTop + s.Base.Baseline - ctx.FontSize * 0.34;
                        yield return new Region(sup, sx, supBaseY - sup.Baseline, ss.Width, ss.Height, sctx);
                    }
                    if (s.Sub is { } sub)
                    {
                        var sb = sub.Measure(sctx);
                        var subBaseY = bTop + s.Base.Baseline + ctx.FontSize * 0.16;
                        yield return new Region(sub, sx, subBaseY - sub.Baseline, sb.Width, sb.Height, sctx);
                    }
                    yield break;

                case MathRadical rad:
                    var rs = rad.Radicand.Measure(ctx);
                    var hasDeg = rad.Degree is not null;
                    var rxOff = MathRadical.RadicandOffset(ctx, hasDeg);
                    var radTop = rad.Baseline - rad.Radicand.Baseline;
                    yield return new Region(rad.Radicand, rxOff, radTop, rs.Width, rs.Height, ctx);
                    if (rad.Degree is { } deg)
                    {
                        var dctx = ctx.Scripted();
                        var ds = deg.Measure(dctx);
                        yield return new Region(deg, ctx.FontSize * 0.02,
                            ctx.FontSize * 0.02, ds.Width, ds.Height, dctx);
                    }
                    yield break;

                case MathDelimiter d:
                    var dbs = d.Body.Measure(ctx);
                    var glyphSize = System.Math.Max(ctx.FontSize, dbs.Height * 0.95);
                    var gctx = ctx.AtSize(glyphSize);
                    var dpad = ctx.FontSize * 0.06;
                    var dlw = d.LeftVisible ? gctx.Text(d.Left, MathTextKind.Upright).Width : 0;
                    yield return new Region(d.Body, dpad + dlw, d.Baseline - d.Body.Baseline,
                        dbs.Width, dbs.Height, ctx);
                    yield break;

                case MathAccent a:
                    var abs2 = a.Base.Measure(ctx);
                    var aw = System.Math.Max(abs2.Width, ctx.FontSize * 0.9);
                    yield return new Region(a.Base, (aw - abs2.Width) / 2, a.Baseline - a.Base.Baseline,
                        abs2.Width, abs2.Height, ctx);
                    yield break;

                case MathUnderOver uo:
                    var uctx = ctx.Scripted();
                    var ubs = uo.Base.Measure(ctx);
                    var uos = uo.Over?.Measure(uctx);
                    var uus = uo.Under?.Measure(uctx);
                    var uw = System.Math.Max(ubs.Width, System.Math.Max(uos?.Width ?? 0, uus?.Width ?? 0));
                    var ugap = ctx.FontSize * 0.08;
                    var uby = (uos?.Height ?? 0) + ugap;
                    yield return new Region(uo.Base, (uw - ubs.Width) / 2, uby, ubs.Width, ubs.Height, ctx);
                    if (uo.Over is { } ov && uos is { } osz)
                        yield return new Region(ov, (uw - osz.Width) / 2, 0, osz.Width, osz.Height, uctx);
                    if (uo.Under is { } un && uus is { } usz)
                        yield return new Region(un, (uw - usz.Width) / 2, uby + ubs.Height + ugap, usz.Width, usz.Height, uctx);
                    yield break;

                case MathBoxed b:
                    var bbs = b.Body.Measure(ctx);
                    var bpad = ctx.FontSize * 0.12;
                    var bt = System.Math.Max(0.9, ctx.FontSize * 0.05);
                    yield return new Region(b.Body, bpad + bt, b.Baseline - b.Body.Baseline,
                        bbs.Width, bbs.Height, ctx);
                    yield break;
            }
        }

        private static IEnumerable<Region> FractionRegions(MathFraction f, MathRenderContext ctx)
        {
            if (f.Style == FractionStyle.Linear)
            {
                var ns = f.Num.Measure(ctx);
                var ds = f.Den.Measure(ctx);
                var slash = ctx.Text("/", MathTextKind.Upright);
                var h = System.Math.Max(ns.Height, ds.Height);
                yield return new Region(f.Num, 0, (h - ns.Height) / 2, ns.Width, ns.Height, ctx);
                yield return new Region(f.Den, ns.Width + slash.Width + ctx.FontSize * 0.075,
                    (h - ds.Height) / 2, ds.Width, ds.Height, ctx);
                yield break;
            }
            if (f.Style == FractionStyle.Skewed)
            {
                var sctx = ctx.Scripted();
                var ns = f.Num.Measure(sctx);
                var ds = f.Den.Measure(sctx);
                var slash = ctx.Text("⁄", MathTextKind.Upright, ctx.FontSize * 0.9);
                var h = System.Math.Max(ns.Height, ds.Height);
                yield return new Region(f.Num, 0, (h - ns.Height) / 2, ns.Width, ns.Height, sctx);
                yield return new Region(f.Den, ns.Width + slash.Width * 0.7,
                    (h - ds.Height) / 2, ds.Width, ds.Height, sctx);
                yield break;
            }
            var n = f.Num.Measure(ctx);
            var d = f.Den.Measure(ctx);
            var gap = ctx.FontSize * 0.14;
            var barH = System.Math.Max(0.9, ctx.FontSize * 0.055);
            var pad = ctx.FontSize * 0.18;
            var w = System.Math.Max(n.Width, d.Width) + pad * 2;
            yield return new Region(f.Num, (w - n.Width) / 2, 0, n.Width, n.Height, ctx);
            yield return new Region(f.Den, (w - d.Width) / 2, n.Height + gap + barH + gap, d.Width, d.Height, ctx);
        }
    }
}
