using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;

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
            _editor.TextArea.TextView.BackgroundRenderers.Add(_annotator);
            _editor.TextChanged += (_, _) => TextChanged?.Invoke(this, EventArgs.Empty);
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
            set { _language = value; ApplyLanguage(value); }
        }
        private string _language = "csharp";

        private static readonly Dictionary<string, string?> LangToExtension = new(StringComparer.OrdinalIgnoreCase)
        {
            ["csharp"] = ".cs", ["c"] = ".c", ["cpp"] = ".cpp", ["python"] = ".py",
            ["javascript"] = ".js", ["typescript"] = ".ts", ["rust"] = ".rs",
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
            set { _theme = value; ApplyTheme(value); }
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

        /// <summary>Kind: code | terminal | diff | tree (affects default seed + annotations).</summary>
        public CodeBlockKind Kind { get; set; } = CodeBlockKind.Code;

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
    }
}
