using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Controls
{
    /// <summary>What kind of listing this block holds.</summary>
    public enum CodeBlockKind { Code, Terminal, Diff, Tree }

    /// <summary>
    /// Block-level code listing hosted in a FlowDocument via BlockUIContainer.
    /// Wraps an AvalonEdit TextEditor: line numbers, syntax highlighting,
    /// themes, per-line highlight/callout annotations, and diff markers.
    /// </summary>
    public sealed class CodeBlockControl : UserControl
    {
        private readonly TextEditor _editor;
        private readonly Border _border;
        private readonly LineAnnotator _annotator;
        private readonly ColumnRuler _ruler;
        private readonly LineColorizer _lineColorizer;
        private readonly TmColorizer _tm;
        private readonly SquiggleRenderer _squiggle;
        private IReadOnlyList<CodeDiagnostic> _diagnostics = Array.Empty<CodeDiagnostic>();

        public CodeBlockControl()
        {
            _editor = new TextEditor
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                ShowLineNumbers = true,
                WordWrap = false,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Options =
                {
                    ConvertTabsToSpaces = true,
                    IndentationSize = 4,
                },
            };
            _annotator = new LineAnnotator(this);
            _ruler = new ColumnRuler(this);
            _lineColorizer = new LineColorizer(this);
            _tm = new TmColorizer(this);
            _squiggle = new SquiggleRenderer(this);
            _editor.TextArea.TextView.BackgroundRenderers.Add(_squiggle);
            _editor.TextArea.TextView.BackgroundRenderers.Add(_annotator);
            _editor.TextArea.TextView.BackgroundRenderers.Add(_ruler);
            _editor.TextArea.TextView.LineTransformers.Add(_lineColorizer);
            _editor.TextArea.TextView.LineTransformers.Add(_tm);
            _editor.TextChanged += (_, _) => { TextChanged?.Invoke(this, EventArgs.Empty); _tm.Invalidate(); if (_autoFit) ApplyAutoFit(); };
            _editor.TextArea.TextView.SizeChanged += (_, _) => { if (_autoFit) ApplyAutoFit(); };
            _editor.GotFocus += (_, _) => Focused?.Invoke(this, EventArgs.Empty);

            _border = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xBB, 0xBB, 0xBB)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Background = Brushes.White,
                SnapsToDevicePixels = true,
            };
            _border.Child = _editor;

            var captionTopTb = new TextBlock
            {
                FontStyle = FontStyles.Italic,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0x59, 0x59, 0x59)),
                Margin = new Thickness(2, 0, 2, 3),
                Visibility = Visibility.Collapsed,
                TextWrapping = TextWrapping.Wrap,
            };
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _captionTop = captionTopTb;
            Grid.SetRow(_border, 1);
            grid.Children.Add(_captionTop);
            grid.Children.Add(_border);
            var captionBottomTb = new TextBlock
            {
                FontStyle = FontStyles.Italic,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0x59, 0x59, 0x59)),
                Margin = new Thickness(2, 3, 2, 0),
                Visibility = Visibility.Collapsed,
                TextWrapping = TextWrapping.Wrap,
            };
            _captionBottom = captionBottomTb;
            Grid.SetRow(_captionBottom, 2);
            grid.Children.Add(_captionBottom);
            Content = grid;
            MinHeight = 44;
            MaxHeight = 480;
            HorizontalAlignment = HorizontalAlignment.Stretch;

            ApplyTheme(_theme);
            ApplyLanguage(_language);
        }

        private TextBlock _captionTop = null!;
        private TextBlock _captionBottom = null!;

        // ---------------- language / highlighting ----------------

        /// <summary>Language id: csharp, python, cpp, javascript, typescript, rust, go, sql, html, css, json, yaml, powershell, bash, text.</summary>
        public string LanguageId
        {
            get => _language;
            set { _language = value; ApplyLanguage(value); _tm?.Invalidate(); }
        }
        private string _language = "csharp";

        private static readonly Dictionary<string, string?> LangToExtension = new(StringComparer.OrdinalIgnoreCase)
        {
            ["csharp"] = ".cs", ["c"] = ".c", ["cpp"] = ".cpp", ["python"] = ".py",
            ["javascript"] = ".js", ["typescript"] = ".ts", ["rust"] = ".rs",
            ["java"] = ".java",
            ["go"] = ".go", ["sql"] = ".sql", ["html"] = ".html", ["css"] = ".css",
            ["json"] = ".json", ["yaml"] = ".yaml", ["powershell"] = ".ps1",
            ["bash"] = ".sh", ["xml"] = ".xml", ["text"] = null, ["plaintext"] = null,
        };

        private void ApplyLanguage(string lang)
        {
            IHighlightingDefinition? def = null;
            if (LangToExtension.TryGetValue(lang, out var ext) && ext is not null)
                def = HighlightingManager.Instance.GetDefinitionByExtension(ext);
            _editor.SyntaxHighlighting = def;
        }

        // ---------------- theme ----------------

        /// <summary>print-light | editorial | solarized | dark | grayscale</summary>
        public string Theme
        {
            get => _theme;
            set { _theme = value; ApplyTheme(value); _tm?.Invalidate(); }
        }
        private string _theme = "print-light";

        private void ApplyTheme(string theme)
        {
            var (bg, fg, gutter, sel, caret) = theme switch
            {
                "editorial" => (Color.FromRgb(0xFB, 0xF8, 0xF1), Color.FromRgb(0x33, 0x33, 0x33),
                                Color.FromRgb(0x99, 0x8F, 0x80), Color.FromRgb(0xD9, 0xE8, 0xF5), Color.FromRgb(0x22, 0x22, 0x22)),
                "solarized" => (Color.FromRgb(0xFD, 0xF6, 0xE3), Color.FromRgb(0x65, 0x73, 0x66),
                                Color.FromRgb(0x93, 0xA1, 0xA1), Color.FromRgb(0xE6, 0xDF, 0xC8), Color.FromRgb(0x65, 0x73, 0x66)),
                "dark" => (Color.FromRgb(0x1E, 0x1E, 0x1E), Color.FromRgb(0xD4, 0xD4, 0xD4),
                           Color.FromRgb(0x6E, 0x6E, 0x6E), Color.FromRgb(0x3E, 0x3E, 0x3E), Color.FromRgb(0xAE, 0xAF, 0xAD)),
                "grayscale" => (Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0x11, 0x11, 0x11),
                                Color.FromRgb(0x77, 0x77, 0x77), Color.FromRgb(0xDD, 0xDD, 0xDD), Color.FromRgb(0x00, 0x00, 0x00)),
                _ => (Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0x1A, 0x1A, 0x1A),
                     Color.FromRgb(0x88, 0x88, 0x88), Color.FromRgb(0xC9, 0xDE, 0xF5), Color.FromRgb(0x1A, 0x1A, 0x1A)),
            };
            _border.Background = new SolidColorBrush(bg);
            _editor.TextArea.Background = new SolidColorBrush(bg);
            _editor.TextArea.Foreground = new SolidColorBrush(fg);
            _editor.LineNumbersForeground = new SolidColorBrush(gutter);
            _editor.TextArea.SelectionBrush = new SolidColorBrush(sel);
            _editor.TextArea.Caret.CaretBrush = new SolidColorBrush(caret);
        }

        // ---------------- text & options ----------------

        public string Text
        {
            get => _editor.Text;
            set => _editor.Text = value;
        }

        public string SelectedText => _editor.SelectedText;
        public int LineCount => _editor.LineCount;
        public int CaretLine => _editor.TextArea.Caret.Line;

        /// <summary>Scroll to a 1-based line and place the caret at its start; focus the editor.</summary>
        public void RevealLine(int line)
        {
            var doc = _editor.Document;
            if (doc is null) return;
            var ln = Math.Clamp(line, 1, doc.LineCount);
            _editor.CaretOffset = doc.GetLineByNumber(ln).Offset;
            _editor.ScrollTo(ln, 1);
            _editor.Focus();
        }

        /// <summary>0-based line range covered by the current selection (caret line when empty).</summary>
        public (int First, int Last) SelectedLineRange()
        {
            var doc = _editor.Document;
            if (doc is null || _editor.SelectionLength <= 0)
            {
                var cl = Math.Max(0, CaretLine - 1);
                return (cl, cl);
            }
            var first = doc.GetLineByOffset(Math.Min(_editor.SelectionStart, doc.TextLength)).LineNumber - 1;
            var last = doc.GetLineByOffset(Math.Min(_editor.SelectionStart + _editor.SelectionLength, doc.TextLength)).LineNumber - 1;
            return (first, last);
        }

        /// <summary>Estimated display height for pagination (content-clamped).</summary>
        public double EstimatedHeight
        {
            get
            {
                var lineH = _editor.FontSize * 1.35;
                var chrome = (_caption.Length > 0 ? 20 : 0) + 14;
                return Math.Clamp(_editor.LineCount * lineH + chrome, 44, 460);
            }
        }

        /// <summary>Estimated height for layout/export (width is unconstrained).</summary>
        public Size ListingSize
        {
            get
            {
                var lineH = _editor.TextArea.TextView.DefaultLineHeight;
                var h = Math.Clamp(_editor.LineCount * lineH + 12, 44, 460);
                return new Size(640, h);
            }
        }

        private void ApplyAutoFit()
        {
            var doc = _editor.Document;
            var avail = _editor.TextArea.TextView.ActualWidth - (_editor.ShowLineNumbers ? 46 : 8);
            if (doc is null || avail < 60) return;
            _baseFontSize = 12;
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            var typeface = new Typeface("Consolas");
            double maxW = 0;
            for (var i = 1; i <= doc.LineCount; i++)
            {
                var line = doc.GetLineByNumber(i);
                var t = line is null ? null : doc.GetText(line.Offset, line.Length);
                if (string.IsNullOrEmpty(t)) continue;
                var ft = new FormattedText(t, culture, FlowDirection.LeftToRight, typeface, _baseFontSize, Brushes.Black, 1.0);
                if (ft.Width > maxW) maxW = ft.Width;
                if (maxW > avail * 4) break; // already tiny; don't scan forever
            }
            if (maxW <= 0) { _editor.FontSize = _baseFontSize; return; }
            var scale = Math.Min(1.0, avail / maxW);
            _editor.FontSize = Math.Clamp(_baseFontSize * scale, 6, _baseFontSize);
        }

        public event EventHandler? TextChanged;
        /// <summary>Raised when the inner editor receives keyboard focus.</summary>
        public event EventHandler? Focused;

        public bool ShowLineNumbers
        {
            get => _editor.ShowLineNumbers;
            set => _editor.ShowLineNumbers = value;
        }
        public bool WordWrapEnabled
        {
            get => _editor.WordWrap;
            set => _editor.WordWrap = value;
        }
        /// <summary>2 or 4 — smart syntax guard tab width.</summary>
        public int IndentSize
        {
            get => _editor.Options.IndentationSize;
            set { _editor.Options.IndentationSize = value; _editor.Options.ConvertTabsToSpaces = true; }
        }
        public bool ReadOnly
        {
            get => _editor.IsReadOnly;
            set => _editor.IsReadOnly = value;
        }

        public void FocusEditor() => _editor.Focus();

        /// <summary>Kind: code | terminal | diff | tree (affects coloring + annotations).</summary>
        public CodeBlockKind Kind
        {
            get => _kind;
            set { _kind = value; _lineColorizer.Invalidate(); _editor.TextArea.TextView.InvalidateVisual(); }
        }
        private CodeBlockKind _kind = CodeBlockKind.Code;

        /// <summary>Show a vertical guide at this column (0 = off).</summary>
        public int GuideColumn { get; set; }
        /// <summary>Tint characters beyond GuideColumn (print-width warning).</summary>
        public bool GuideWarn { get; set; }
        /// <summary>Block must not split across pages (honored by pagination).</summary>
        public bool KeepTogether { get; set; } = true;

        /// <summary>Shrink the editor font so the widest line fits the viewport.</summary>
        public bool AutoFitFont
        {
            get => _autoFit;
            set { _autoFit = value; if (value) ApplyAutoFit(); else _editor.FontSize = _baseFontSize; }
        }
        private bool _autoFit;
        private double _baseFontSize = 12;

        /// <summary>Caption text shown above/below the listing (e.g. "Listing 1.1: …"). Empty = none.</summary>
        public string Caption
        {
            get => _caption;
            set
            {
                _caption = value ?? "";
                var vis = _caption.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                _captionTop.Text = _caption;
                _captionBottom.Text = _caption;
                _captionTop.Visibility = CaptionBelow ? Visibility.Collapsed : vis;
                _captionBottom.Visibility = CaptionBelow ? vis : Visibility.Collapsed;
            }
        }
        private string _caption = "";

        /// <summary>When true the caption renders below the listing instead of above.</summary>
        public bool CaptionBelow
        {
            get => _captionBelow;
            set { _captionBelow = value; Caption = _caption; }
        }
        private bool _captionBelow;

        // ---------------- annotations ----------------

        /// <summary>Per-line background highlight: 1 focus-yellow, 2 added-green, 3 removed-red.</summary>
        private readonly Dictionary<int, int> _lineHighlight = new();
        /// <summary>Per-line callout badge number drawn at the right edge.</summary>
        private readonly Dictionary<int, int> _callouts = new();

        public void SetLineHighlight(int line, int kind)
        {
            if (kind == 0) _lineHighlight.Remove(line); else _lineHighlight[line] = kind;
            _annotator.Invalidate();
        }

        public void SetLineHighlightRange(int firstLine, int lastLine, int kind)
        {
            for (var i = firstLine; i <= lastLine; i++) SetLineHighlight(i, kind);
        }

        public void ClearLineHighlights()
        {
            _lineHighlight.Clear();
            _annotator.Invalidate();
        }

        public void SetCallout(int line, int number)
        {
            if (number <= 0) _callouts.Remove(line); else _callouts[line] = number;
            _annotator.Invalidate();
        }

        public void ClearCallouts()
        {
            _callouts.Clear();
            _annotator.Invalidate();
        }

        /// <summary>Snapshot of annotations for serialization.</summary>
        public Dictionary<int, int> LineHighlights => new(_lineHighlight);
        public Dictionary<int, int> Callouts => new(_callouts);
        public void RestoreAnnotations(Dictionary<int, int>? hl, Dictionary<int, int>? co)
        {
            _lineHighlight.Clear(); _callouts.Clear();
            if (hl is not null) foreach (var kv in hl) _lineHighlight[kv.Key] = kv.Value;
            if (co is not null) foreach (var kv in co) _callouts[kv.Key] = kv.Value;
            _annotator.Invalidate();
        }

        // ---------------- elide / fold lines ----------------

        private sealed record Elision(int MarkerLine, string Text);
        private readonly List<Elision> _elisions = new();

        /// <summary>
        /// Collapse the selected lines into a "// ⋯ (N lines omitted)" marker.
        /// Original text is preserved in _elisions and serialized with the block.
        /// </summary>
        public bool ElideSelectedLines()
        {
            var (first, last) = SelectedLineRange();
            var doc = _editor.Document;
            if (doc is null) return false;
            var lineCount = doc.LineCount;
            if (first < 0 || last >= lineCount || first == last && lineCount <= 1) return false;
            if (first == 0 && last == lineCount - 1) return false; // can't elide everything

            var sb = new System.Text.StringBuilder();
            for (var i = first; i <= last; i++)
            {
                var line = doc.GetLineByNumber(i + 1);
                sb.Append(line is null ? "" : doc.GetText(line.Offset, line.Length));
                if (i < last) sb.Append('\n');
            }
            var hidden = sb.ToString();
            var count = last - first + 1;
            var marker = Kind == CodeBlockKind.Terminal ? $"… ({count} lines omitted)" : $"// ⋯ ({count} lines omitted)";

            var startOffset = doc.GetLineByNumber(first + 1)?.Offset ?? 0;
            var endLine = doc.GetLineByNumber(last + 1);
            var endOffset = endLine is null ? doc.TextLength : endLine.Offset + endLine.TotalLength;
            // include the newline after the last elided line so the marker takes its place
            if (endOffset < doc.TextLength && doc.Text[endOffset] == '\r') endOffset++;
            if (endOffset < doc.TextLength && doc.Text[endOffset] == '\n') endOffset++;

            _editor.Text = _editor.Text.Remove(startOffset, endOffset - startOffset).Insert(startOffset, marker + "\n");
            var markerLine = doc.GetLineByOffset(startOffset).LineNumber - 1;
            _elisions.Add(new Elision(markerLine, hidden));
            _elisions.Sort((a, b) => a.MarkerLine.CompareTo(b.MarkerLine));
            return true;
        }

        /// <summary>Full text with elided content restored (for raw copy/export).</summary>
        public string FullText
        {
            get
            {
                if (_elisions.Count == 0) return Text;
                var lines = Text.Replace("\r\n", "\n").Split('\n').ToList();
                // rebuild by walking markers: elision text replaces its marker line
                var result = new System.Text.StringBuilder();
                var elisionsByLine = _elisions.ToDictionary(e => e.MarkerLine);
                for (var i = 0; i < lines.Count; i++)
                {
                    if (elisionsByLine.TryGetValue(i, out var e))
                        result.Append(e.Text);
                    else
                        result.Append(lines[i]);
                    result.Append('\n');
                }
                return result.ToString().TrimEnd('\n');
            }
        }

        /// <summary>Serialized elisions "line|base64text;…".</summary>
        public string ElisionsJson
        {
            get
            {
                if (_elisions.Count == 0) return "";
                var arr = _elisions.Select(e => new { line = e.MarkerLine, text = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(e.Text)) });
                return System.Text.Json.JsonSerializer.Serialize(arr);
            }
        }

        public void RestoreElisions(string? json)
        {
            _elisions.Clear();
            if (string.IsNullOrEmpty(json)) return;
            try
            {
                var arr = System.Text.Json.JsonSerializer.Deserialize<List<ElisionDto>>(json);
                if (arr is null) return;
                foreach (var d in arr)
                    _elisions.Add(new Elision(d.Line, System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(d.Text))));
                _elisions.Sort((a, b) => a.MarkerLine.CompareTo(b.MarkerLine));
            }
            catch { }
        }

        private sealed class ElisionDto { public int Line { get; set; } public string Text { get; set; } = ""; }

        // ---------------- background renderer ----------------

        private sealed class LineAnnotator : IBackgroundRenderer
        {
            private readonly CodeBlockControl _owner;
            public LineAnnotator(CodeBlockControl owner) => _owner = owner;

            public KnownLayer Layer => KnownLayer.Selection;

            public void Draw(TextView textView, DrawingContext drawingContext)
            {
                if (_owner._lineHighlight.Count == 0 && _owner._callouts.Count == 0) return;
                var doc = textView.Document;
                if (doc is null) return;
                foreach (var visualLine in textView.VisualLines)
                {
                    var dl = visualLine.FirstDocumentLine;
                    var line = doc.GetLineByOffset(dl.Offset).LineNumber - 1;
                    var needRects = _owner._lineHighlight.ContainsKey(line) || _owner._callouts.ContainsKey(line);
                    if (!needRects) continue;
                    var rects = BackgroundGeometryBuilder.GetRectsForSegment(textView,
                        new TextSegment { StartOffset = dl.Offset, Length = dl.TotalLength }, true).ToList();
                    if (_owner._lineHighlight.TryGetValue(line, out var hk) && hk != 0)
                    {
                        var c = hk switch
                        {
                            1 => Color.FromArgb(0x55, 0xFF, 0xE0, 0x00),   // focus yellow
                            2 => Color.FromArgb(0x55, 0x00, 0xC8, 0x00),   // added green
                            _ => Color.FromArgb(0x55, 0xE0, 0x20, 0x20),   // removed red
                        };
                        var brush = new SolidColorBrush(c);
                        foreach (var r in rects) drawingContext.DrawRectangle(brush, null, r);
                    }
                    if (_owner._callouts.TryGetValue(line, out var num) && rects.Count > 0)
                    {
                        var first = rects[0];
                        var right = rects.Max(r => r.Right);
                        DrawBadge(drawingContext, Math.Max(right + 4, first.Right + 4), first.Top + first.Height / 2 - 7, num);
                    }
                }
            }

            private static void DrawBadge(DrawingContext dc, double x, double y, int n)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x1A, 0x3C, 0x8F)), null, new Point(x - 7, y), 7, 7);
                var ft = new FormattedText(n.ToString(), System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface("Segoe UI"), 9, Brushes.White, 1.0);
                dc.DrawText(ft, new Point(x - 7 - ft.Width / 2, y - ft.Height / 2));
            }

            public void Invalidate() => _owner._editor.TextArea.TextView.InvalidateVisual();
        }

        /// <summary>Paint squiggles for the latest code-check diagnostics.</summary>
        public void SetDiagnostics(IReadOnlyList<CodeDiagnostic> diagnostics)
        {
            _diagnostics = diagnostics;
            _squiggle.Invalidate();
        }

        /// <summary>Clear all diagnostic squiggles.</summary>
        public void ClearDiagnostics() => SetDiagnostics(Array.Empty<CodeDiagnostic>());

        /// <summary>Vertical guide at GuideColumn; optionally tints text past it.</summary>
        private sealed class ColumnRuler : IBackgroundRenderer
        {
            private readonly CodeBlockControl _owner;
            public ColumnRuler(CodeBlockControl owner) => _owner = owner;

            public KnownLayer Layer => KnownLayer.Background;

            public void Draw(TextView textView, DrawingContext dc)
            {
                if (_owner.GuideColumn <= 0 || textView.VisualLines.Count == 0) return;
                var col = _owner.GuideColumn;
                // find x of the guide column via the first visual line long enough
                double? x = null;
                foreach (var vl in textView.VisualLines)
                {
                    if (vl.VisualLength <= col) continue;
                    var rects = BackgroundGeometryBuilder.GetRectsFromVisualSegment(textView, vl,
                        col, Math.Min(col + 1, vl.VisualLength)).ToList();
                    if (rects.Count == 0) continue;
                    x = rects[0].Left;
                    break;
                }
                if (x is null)
                {
                    // estimate from the per-character advance of the first usable visual line
                    foreach (var vl in textView.VisualLines)
                    {
                        if (vl.VisualLength < 2) continue;
                        var r0 = BackgroundGeometryBuilder.GetRectsFromVisualSegment(textView, vl, 0, 1).ToList();
                        var r1 = BackgroundGeometryBuilder.GetRectsFromVisualSegment(textView, vl, 1, 2).ToList();
                        if (r0.Count > 0 && r1.Count > 0 && r1[0].Left > r0[0].Left)
                        {
                            x = r0[0].Left + (r1[0].Left - r0[0].Left) * col;
                            break;
                        }
                    }
                }
                if (x is null) return;
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x66, 0x88, 0x88, 0x88)), 1)
                { DashStyle = DashStyles.Dash };
                dc.DrawLine(pen, new Point(x.Value, 0), new Point(x.Value, textView.ActualHeight));

                if (_owner.GuideWarn)
                {
                    var warnBrush = new SolidColorBrush(Color.FromArgb(0x18, 0xE0, 0x20, 0x20));
                    foreach (var vl in textView.VisualLines)
                    {
                        if (vl.VisualLength <= col) continue;
                        var rects = BackgroundGeometryBuilder.GetRectsFromVisualSegment(textView, vl,
                            col, vl.VisualLength).ToList();
                        foreach (var r in rects) dc.DrawRectangle(warnBrush, null, r);
                    }
                }
            }

            public void Invalidate() => _owner._editor.TextArea.TextView.InvalidateVisual();
        }

        /// <summary>
        /// Wavy underline squiggles for CodeCheckService diagnostics. Each
        /// diagnostic underlines the token starting at its line/column.
        /// </summary>
        private sealed class SquiggleRenderer : IBackgroundRenderer
        {
            private readonly CodeBlockControl _owner;
            private static readonly Brush SquiggleBrush =
                new SolidColorBrush(Color.FromRgb(0xD0, 0x32, 0x2D));
            private static readonly Brush WarnBrush =
                new SolidColorBrush(Color.FromRgb(0xBF, 0x8F, 0x00));

            public SquiggleRenderer(CodeBlockControl owner) => _owner = owner;

            public KnownLayer Layer => KnownLayer.Selection;

            public void Draw(TextView textView, DrawingContext dc)
            {
                var diags = _owner._diagnostics;
                if (diags.Count == 0) return;
                var doc = textView.Document;
                if (doc is null) return;
                foreach (var d in diags)
                {
                    if (d.Severity == "info") continue;
                    var line = doc.GetLineByNumber(Math.Clamp(d.Line, 1, doc.LineCount));
                    var col = Math.Clamp(d.Column - 1, 0, Math.Max(0, line.Length - 1));
                    var start = line.Offset + col;
                    if (start >= doc.TextLength) continue;
                    // underline the token: to next whitespace or EOL, capped
                    var remaining = doc.TextLength - start;
                    var probe = doc.GetText(start, Math.Min(remaining, 400));
                    var len = 0;
                    while (len < probe.Length && !char.IsWhiteSpace(probe[len]) && len < 60) len++;
                    if (len == 0) len = Math.Min(8, remaining);
                    var rects = BackgroundGeometryBuilder.GetRectsForSegment(textView,
                        new TextSegment { StartOffset = start, Length = len }, true);
                    var pen = new Pen(d.Severity == "error" ? SquiggleBrush : WarnBrush, 1);
                    foreach (var r in rects) DrawSquiggle(dc, r, pen);
                }
            }

            private static void DrawSquiggle(DrawingContext dc, Rect r, Pen pen)
            {
                var y = r.Bottom - 1.5;
                var x1 = r.Right;
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(new Point(r.Left, y), false, false);
                    var up = true;
                    for (var x = r.Left; x < x1; x += 4)
                    {
                        ctx.LineTo(new Point(Math.Min(x + 2, x1), up ? y - 2.5 : y), true, false);
                        up = !up;
                    }
                    ctx.LineTo(new Point(x1, y), true, false);
                }
                geo.Freeze();
                dc.DrawGeometry(null, pen, geo);
            }

            public void Invalidate() => _owner._editor.TextArea.TextView.InvalidateVisual();
        }

        /// <summary>
        /// TextMateSharp grammar colorizer for plain code blocks. Tokenizes the
        /// whole document (threading state across lines) and caches per-line
        /// colored spans; diff/terminal kinds keep the custom LineColorizer.
        /// </summary>
        private sealed class TmColorizer : DocumentColorizingTransformer
        {
            private readonly CodeBlockControl _owner;
            private bool _dirty = true;
            private Dictionary<int, List<(int Start, int Len, Brush Brush)>>? _spans;
            private TextMateSharp.Grammars.IGrammar? _grammar;
            private TextMateSharp.Themes.Theme? _theme;
            private string _lang = "";
            private string _themeKey = "";
            private static readonly Dictionary<string, Brush?> BrushCache = new(StringComparer.OrdinalIgnoreCase);

            public TmColorizer(CodeBlockControl owner) => _owner = owner;
            public void Invalidate() => _dirty = true;

            protected override void ColorizeLine(DocumentLine line)
            {
                if (_owner.Kind != CodeBlockKind.Code) return;
                EnsureTokenized();
                if (_spans is null || !_spans.TryGetValue(line.LineNumber, out var spans)) return;
                foreach (var s in spans)
                {
                    var start = line.Offset + s.Start;
                    var end = Math.Min(line.Offset + line.Length, start + s.Len);
                    if (end <= start) continue;
                    var brush = s.Brush;
                    ChangeLinePart(start, end, el => el.TextRunProperties.SetForegroundBrush(brush));
                }
            }

            private void EnsureTokenized()
            {
                if (!_dirty) return;
                _dirty = false;
                _spans = null;
                var doc = _owner._editor.Document;
                if (doc is null || doc.LineCount > 5000) return;
                var lang = _owner.LanguageId;
                var themeKey = _owner.Theme;
                if (lang != _lang || themeKey != _themeKey)
                {
                    _lang = lang; _themeKey = themeKey;
                    _grammar = null; _theme = null;
                }
                _grammar ??= Services.TextMateHighlighting.GetGrammar(lang);
                _theme ??= Services.TextMateHighlighting.GetTheme(themeKey);
                if (_grammar is null || _theme is null) return;

                var lines = new List<string>(doc.LineCount);
                for (var i = 1; i <= doc.LineCount; i++)
                {
                    var l = doc.GetLineByNumber(i);
                    lines.Add(l is null ? "" : doc.GetText(l.Offset, l.Length));
                }
                var raw = Services.TextMateHighlighting.Tokenize(_grammar, _theme, lines);
                if (raw is null) return;
                _spans = new Dictionary<int, List<(int, int, Brush)>>(raw.Count);
                for (var i = 0; i < raw.Count; i++)
                {
                    var list = new List<(int, int, Brush)>();
                    foreach (var (st, len, color) in raw[i])
                    {
                        var brush = BrushFor(color);
                        if (brush is not null) list.Add((st, len, brush));
                    }
                    _spans[i + 1] = list;
                }
            }

            private static Brush? BrushFor(string color)
            {
                if (BrushCache.TryGetValue(color, out var cached)) return cached;
                Brush? b = null;
                try { b = (Brush)new BrushConverter().ConvertFromString(color); }
                catch { }
                BrushCache[color] = b;
                return b;
            }
        }

        /// <summary>
        /// Line colorizer for diff (+/-/@@) and terminal (prompt) styles.
        /// Colors whole diff lines; colors only the prompt prefix on terminal lines.
        /// </summary>
        private sealed class LineColorizer : DocumentColorizingTransformer
        {
            private readonly CodeBlockControl _owner;

            public LineColorizer(CodeBlockControl owner) => _owner = owner;
            public void Invalidate() { }

            protected override void ColorizeLine(DocumentLine line)
            {
                if (_owner.Kind is not (CodeBlockKind.Diff or CodeBlockKind.Terminal)) return;
                var doc = _owner._editor.Document;
                var text = doc?.GetText(line.Offset, line.Length) ?? "";
                if (string.IsNullOrEmpty(text)) return;

                if (_owner.Kind == CodeBlockKind.Diff)
                {
                    var c = text[0] switch
                    {
                        '+' when text.StartsWith("+++") => Color.FromRgb(0x88, 0x88, 0x88),
                        '+' => Color.FromRgb(0x00, 0x96, 0x00),
                        '-' when text.StartsWith("---") => Color.FromRgb(0x88, 0x88, 0x88),
                        '-' => Color.FromRgb(0xD0, 0x00, 0x00),
                        '@' => Color.FromRgb(0x20, 0x60, 0xC0),
                        _ => Color.FromRgb(0x60, 0x60, 0x60),
                    };
                    ChangeLinePart(line.Offset, line.Offset + line.Length, el =>
                        el.TextRunProperties.SetForegroundBrush(new SolidColorBrush(c)));
                }
                else // terminal: color the prompt prefix
                {
                    var promptLen = PromptLength(text);
                    if (promptLen == 0) return;
                    ChangeLinePart(line.Offset, line.Offset + promptLen, el =>
                        el.TextRunProperties.SetForegroundBrush(new SolidColorBrush(Color.FromRgb(0x1E, 0x8E, 0x3E))));
                }
            }

            private static int PromptLength(string s)
            {
                if (s.StartsWith(">>> ")) return 4;
                if (s.StartsWith("$ ")) return 2;
                // PS C:\path> or PS C:\> style
                var idx = s.IndexOf('>');
                if (idx > 0 && s.StartsWith("PS ", StringComparison.Ordinal)) return idx + 1;
                return 0;
            }
        }
    }
}
