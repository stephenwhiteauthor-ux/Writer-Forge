using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WriterForge.Editor.Documents;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Controls
{
    /// <summary>
    /// Paginated view: renders <see cref="PageModel"/>s grouped into sheets.
    /// Multi-column layouts produce several PageModels per sheet (one per
    /// column); each column gets its own editable body slice.
    /// In editable mode edits are merged back into the master document by the host.
    /// </summary>
    public partial class PagedPreview : UserControl
    {
        private FlowDocument? _source;
        private readonly List<RichTextBox> _bodyEditors = new();
        private readonly List<(TextBox Box, string Slot)> _headerBoxes = new();
        private readonly List<(TextBox Box, string Slot)> _footerBoxes = new();
        private readonly Dictionary<string, string> _headerBySlot = new();
        private readonly Dictionary<string, string> _footerBySlot = new();
        private bool _editable;
        private bool _hfSync;
        private bool _suppressHfEvents;
        private string? _docTitle;
        private int _lineCounter;
        private RichTextBox? _lastFocusedBody;

        /// <summary>Raised when any page-body editor's text changes.</summary>
        public event EventHandler? PagesEdited;

        /// <summary>Raised when the selection/caret moves inside a body editor.</summary>
        public event EventHandler? BodySelectionChanged;

        /// <summary>Raised for each editable page-body RichTextBox as it is created,
        /// so the host can attach interaction handlers (image drag/resize).</summary>
        public event Action<RichTextBox>? BodyEditorCreated;

        /// <summary>Raised when a page header/footer is edited: (slot, header, footer).</summary>
        public event Action<string, string?, string?>? HeaderFooterEdited;

        // ---------- Page chrome (Design tab) ----------
        /// <summary>Page background color (null = white).</summary>
        public Brush? PageColor { get; set; }
        public string? WatermarkText { get; set; }
        public string? WatermarkFont { get; set; }
        /// <summary>Watermark font size in px; 0 = auto-fit.</summary>
        public double WatermarkSize { get; set; }
        public Brush? WatermarkBrush { get; set; }
        public bool WatermarkDiagonal { get; set; } = true;
        public Brush? PageBorderBrush { get; set; }
        /// <summary>Page border width in px.</summary>
        public double PageBorderThickness { get; set; }
        /// <summary>"single" | "double" | "dashed".</summary>
        public string PageBorderStyle { get; set; } = "single";

        // ---------- Page-level features ----------
        /// <summary>top-left|top-center|top-right|bottom-left|bottom-center|bottom-right (null = legacy footer).</summary>
        public string? PageNumberPosition { get; set; }
        public string PageNumberFormat { get; set; } = "decimal";
        /// <summary>"continuous" | "restart-page" | null.</summary>
        public string? LineNumberingMode { get; set; }
        /// <summary>"top" | "center" | "bottom".</summary>
        public string VerticalAlignmentMode { get; set; } = "top";
        public string? HeaderOdd { get; set; }
        public string? FooterOdd { get; set; }
        public string? HeaderEven { get; set; }
        public string? FooterEven { get; set; }
        public string? HeaderFirst { get; set; }
        public string? FooterFirst { get; set; }
        public bool DifferentOddEven { get; set; }
        public bool DifferentFirstPage { get; set; }

        /// <summary>Print/PDF mode: no screen affordances (shadow, gray border, page gaps).</summary>
        public bool PrintMode { get; set; }

        // ---------- Options → Display / Advanced view settings ----------
        /// <summary>Gray gap between sheets on screen (Word's "white space between pages").</summary>
        public bool ShowPageGaps
        {
            get => _showPageGaps;
            set
            {
                _showPageGaps = value;
                Background = value
                    ? new SolidColorBrush(Color.FromRgb(0x5A, 0x5A, 0x5A))
                    : Brushes.White;
            }
        }
        private bool _showPageGaps = true;

        /// <summary>Paragraph/run shading in page view (screen only; print uses PrintFilter).</summary>
        public bool ShowBackgroundColors { get; set; } = true;

        /// <summary>Faint column-boundary guides in multi-column layouts.</summary>
        public bool ShowLayoutGuides { get; set; } = true;

        /// <summary>Show raw {PAGE}/{DATE}-style field codes instead of resolved values.</summary>
        public bool ShowFieldCodes { get; set; }

        /// <summary>Dotted outline around the body text area (Word's text boundaries).</summary>
        public bool ShowTextBoundaries { get; set; }

        /// <summary>Optional transform applied to each page's slice document (print settings).</summary>
        public Func<FlowDocument, FlowDocument>? PrintFilter { get; set; }

        /// <summary>0-based sheet number of the first rendered sheet (subset printing).</summary>
        public int PageNumberOffset { get; set; }

        /// <summary>Total sheet count for "Page X of Y" when printing a subset; null = rendered count.</summary>
        public int? PageCountOverride { get; set; }

        /// <summary>Side-to-side page movement: sheets flow horizontally, wheel scrolls sideways.</summary>
        public bool SidewaysPaging
        {
            get => _sideways;
            set
            {
                _sideways = value;
                PagesPanel.Orientation = value ? Orientation.Horizontal : Orientation.Vertical;
            }
        }
        private bool _sideways;

        private void PageScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!_sideways) return;
            PageScroll.ScrollToHorizontalOffset(PageScroll.HorizontalOffset + e.Delta);
            e.Handled = true;
        }

        /// <summary>The rendered sheet visuals, in page order (for print/PDF export).</summary>
        internal IEnumerable<UIElement> SheetElements => PagesPanel.Children.Cast<UIElement>();

        /// <summary>Push all chrome properties from document metadata.</summary>
        public void ApplyChrome(DocumentMetadata meta)
        {
            PageColor = ThemeService.ParseColor(meta.PageColor);
            WatermarkText = meta.WatermarkText;
            WatermarkFont = meta.WatermarkFont;
            WatermarkSize = meta.WatermarkSize ?? 0;
            WatermarkBrush = ThemeService.ParseColor(meta.WatermarkColor);
            WatermarkDiagonal = !string.Equals(meta.WatermarkLayout, "horizontal", StringComparison.OrdinalIgnoreCase);
            PageBorderBrush = ThemeService.ParseColor(meta.PageBorderColor);
            PageBorderThickness = meta.PageBorderWidth ?? 0;
            PageBorderStyle = meta.PageBorderStyle ?? "single";
            PageNumberPosition = meta.PageNumberPosition;
            PageNumberFormat = meta.PageNumberFormat ?? "decimal";
            LineNumberingMode = meta.LineNumbering;
            VerticalAlignmentMode = meta.VerticalAlignment ?? "top";
            HeaderOdd = meta.Header;
            FooterOdd = meta.Footer;
            HeaderEven = meta.HeaderEven;
            FooterEven = meta.FooterEven;
            HeaderFirst = meta.HeaderFirst;
            FooterFirst = meta.FooterFirst;
            DifferentOddEven = meta.DifferentOddEven;
            DifferentFirstPage = meta.DifferentFirstPage;
            _docTitle = meta.Title;
        }

        public PagedPreview()
        {
            InitializeComponent();
        }

        /// <summary>Render the given pages (column-pages grouped into sheets).</summary>
        internal void ShowPages(
            IReadOnlyList<PageModel> pages, FlowDocument source,
            IReadOnlyDictionary<Paragraph, int> ordinals, bool editable)
        {
            _source = source;
            _editable = editable;
            _bodyEditors.Clear();
            _lastFocusedBody = null;
            _headerBoxes.Clear();
            _footerBoxes.Clear();
            _lineCounter = 0;

            _headerBySlot["odd"] = HeaderOdd ?? "";
            _headerBySlot["even"] = HeaderEven ?? HeaderOdd ?? "";
            _headerBySlot["first"] = HeaderFirst ?? HeaderOdd ?? "";
            _footerBySlot["odd"] = FooterOdd ?? "";
            _footerBySlot["even"] = FooterEven ?? FooterOdd ?? "";
            _footerBySlot["first"] = FooterFirst ?? FooterOdd ?? "";

            PagesPanel.Children.Clear();

            // Group consecutive column-pages into sheets.
            var sheets = new List<List<PageModel>>();
            var current = new List<PageModel>();
            foreach (var p in pages)
            {
                if (current.Count > 0 && p.SheetId != current[0].SheetId)
                {
                    sheets.Add(current);
                    current = new List<PageModel>();
                }
                current.Add(p);
            }
            if (current.Count > 0) sheets.Add(current);

            for (var i = 0; i < sheets.Count; i++)
                PagesPanel.Children.Add(BuildSheet(sheets[i], i, sheets.Count, ordinals));
        }

        /// <summary>The body-slice documents of all pages, in page order.</summary>
        internal IReadOnlyList<FlowDocument> GetPageDocuments() =>
            _bodyEditors.Select(e => e.Document).ToList();

        /// <summary>A rendered body editor (for DPI lookups); null before first layout.</summary>
        internal RichTextBox? FirstBodyEditor => _bodyEditors.FirstOrDefault();

        /// <summary>Caret position inside whichever page editor has focus (null otherwise).</summary>
        internal TextPointer? GetFocusedCaret() =>
            (Keyboard.FocusedElement as RichTextBox)?.CaretPosition;

        /// <summary>Most recently focused body editor — survives pane focus theft.</summary>
        internal RichTextBox? LastFocusedBodyEditor => _lastFocusedBody;

        /// <summary>
        /// Caret position of the focused page editor as (pageIndex, sourceOrdinal, offsetInSlice).
        /// Returns null when no page editor has focus.
        /// </summary>
        internal (int Page, int Ordinal, int Offset)? GetCaretInfo()
        {
            if (Keyboard.FocusedElement is not RichTextBox rtb) return null;
            var page = _bodyEditors.IndexOf(rtb);
            if (page < 0 || rtb.CaretPosition?.Paragraph is not { } para) return (page, -1, 0);
            var ordinal = EditorTags.GetSourceOrdinal(para);
            var offset = para.ContentStart.GetOffsetToPosition(rtb.CaretPosition);
            return (page, ordinal, offset);
        }

        /// <summary>Restore caret to a source ordinal after rebuild (searches all pages).</summary>
        internal void SetCaret(int page, int ordinal, int offset)
        {
            // Prefer the recorded page, then scan the rest — repagination may move it.
            for (var i = 0; i < _bodyEditors.Count; i++)
            {
                var idx = (page + i) % _bodyEditors.Count;
                var rtb = _bodyEditors[idx];
                foreach (var para in BlockTree.AllParagraphs(rtb.Document))
                {
                    if (EditorTags.GetSourceOrdinal(para) != ordinal) continue;
                    var len = para.ContentStart.GetOffsetToPosition(para.ContentEnd);
                    var pos = para.ContentStart.GetPositionAtOffset(Math.Min(offset, len));
                    if (pos is not null)
                    {
                        rtb.CaretPosition = pos;
                        rtb.Focus();
                        para.BringIntoView();
                    }
                    return;
                }
            }
        }

        /// <summary>Header/footer slot for a page: first | even | odd.</summary>
        private string SlotFor(int index) =>
            index == 0 && DifferentFirstPage ? "first"
            : index % 2 == 1 && DifferentOddEven ? "even"
            : "odd";

        private UIElement BuildSheet(
            List<PageModel> columns, int sheetIndex, int sheetCount,
            IReadOnlyDictionary<Paragraph, int> ordinals)
        {
            var first = columns[0];
            var size = first.Size;
            var slot = SlotFor(sheetIndex);
            var border = new Border
            {
                Width = size.Width,
                Height = size.Height,
                Background = PageColor ?? Brushes.White,
                BorderBrush = PrintMode ? Brushes.Transparent : new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)),
                BorderThickness = new Thickness(PrintMode ? 0 : 1),
                Margin = new Thickness(0, 0, 0, PrintMode || !_showPageGaps ? 0 : 28),
                SnapsToDevicePixels = true,
                Effect = PrintMode ? null : new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.Black,
                    Opacity = 0.25,
                    BlurRadius = 8,
                    ShadowDepth = 2,
                },
            };

            var grid = new Grid { Margin = first.SheetPadding };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // header
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // body
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // footer

            var sheetContentWidth = size.Width - first.SheetPadding.Left - first.SheetPadding.Right;
            var sheetNo = sheetIndex + PageNumberOffset + 1;
            var totalSheets = PageCountOverride ?? sheetCount;
            var headerBox = new TextBox
            {
                Text = "",
                FontSize = 10,
                Foreground = Brushes.Gray,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                TextAlignment = TextAlignment.Center,
                Width = sheetContentWidth,
            };
            headerBox.TextChanged += HeaderBox_TextChanged;
            _headerBoxes.Add((headerBox, slot));
            _suppressHfEvents = true;
            var headerTemplate = _headerBySlot.TryGetValue(slot, out var hv2) ? hv2 : "";
            headerBox.Text = ShowFieldCodes ? headerTemplate
                : ResolveFields(headerTemplate, sheetNo, totalSheets);
            _suppressHfEvents = false;
            Grid.SetRow(headerBox, 0);
            grid.Children.Add(headerBox);

            // Body: one canvas column per column-page.
            var bodyCanvas = new Canvas { ClipToBounds = true };
            var bodyHeight = size.Height - first.SheetPadding.Top - first.SheetPadding.Bottom;
            foreach (var cp in columns)
            {
                var host = BuildColumnBody(cp, ordinals);
                var left = cp.Padding.Left - first.SheetPadding.Left;
                host.Width = Math.Max(1, cp.ContentWidth);
                host.Height = bodyHeight;
                Canvas.SetLeft(host, left);
                bodyCanvas.Children.Add(host);
            }
            Grid.SetRow(bodyCanvas, 1);
            grid.Children.Add(bodyCanvas);

            var footerPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 2),
            };
            var footerBox = new TextBox
            {
                Text = _footerBySlot.TryGetValue(slot, out var fv) ? fv : "",
                Width = sheetContentWidth * 0.5,
                FontSize = 10,
                Foreground = Brushes.Gray,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                TextAlignment = TextAlignment.Center,
            };
            footerBox.TextChanged += FooterBox_TextChanged;
            _footerBoxes.Add((footerBox, slot));
            _suppressHfEvents = true;
            var footerTemplate = _footerBySlot.TryGetValue(slot, out var fv2) ? fv2 : "";
            footerBox.Text = ShowFieldCodes ? footerTemplate
                : ResolveFields(footerTemplate, sheetNo, totalSheets);
            _suppressHfEvents = false;
            footerPanel.Children.Add(footerBox);
            if (PageNumberPosition is null)
            {
                var numText = _footerBySlot.TryGetValue(slot, out var ftv) && ftv.Length > 0
                    ? $"    —    Page {sheetIndex + 1 + PageNumberOffset} of {PageCountOverride ?? sheetCount}"
                    : $"Page {sheetIndex + 1 + PageNumberOffset} of {PageCountOverride ?? sheetCount}";
                footerPanel.Children.Add(new TextBlock
                {
                    Text = numText,
                    FontSize = 10,
                    Foreground = Brushes.Gray,
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }
            Grid.SetRow(footerPanel, 2);
            grid.Children.Add(footerPanel);

            var pageGrid = new Grid();
            if (!string.IsNullOrWhiteSpace(WatermarkText))
                pageGrid.Children.Add(BuildWatermark(first));
            pageGrid.Children.Add(grid);

            // Per-column line numbers + column rules (+ faint layout guides).
            var wantGuides = ShowLayoutGuides && columns.Count > 1 && !PrintMode;
            var overlay = new Canvas { IsHitTestVisible = false };
            if (LineNumberingMode is not null || columns.Any(c => c.DrawColumnRule) || wantGuides)
            {
                if (LineNumberingMode == "restart-page") _lineCounter = 0;
                foreach (var cp in columns)
                {
                    if (LineNumberingMode is not null)
                        AddLineNumbers(overlay, cp, first.SheetPadding);
                    // Rule/guides sit mid-gutter: column text ends, ~14px gap, next column.
                    var rx = cp.Padding.Left + cp.ContentWidth + 14 - first.SheetPadding.Left;
                    if (cp.DrawColumnRule)
                    {
                        overlay.Children.Add(new System.Windows.Shapes.Rectangle
                        {
                            Width = 1,
                            Height = size.Height - first.SheetPadding.Top - first.SheetPadding.Bottom,
                            Fill = Brushes.LightGray,
                        }.Also(r =>
                        {
                            Canvas.SetLeft(r, rx);
                            Canvas.SetTop(r, first.SheetPadding.Top);
                        }));
                    }
                    else if (wantGuides)
                    {
                        overlay.Children.Add(new System.Windows.Shapes.Rectangle
                        {
                            Width = 1,
                            Height = size.Height - first.SheetPadding.Top - first.SheetPadding.Bottom,
                            Fill = new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)),
                        }.Also(r =>
                        {
                            Canvas.SetLeft(r, rx);
                            Canvas.SetTop(r, first.SheetPadding.Top);
                        }));
                    }
                }
                pageGrid.Children.Add(overlay);
            }

            var pageNum = BuildPageNumber(first, sheetIndex + PageNumberOffset, sheetCount, slot);
            if (pageNum is not null) pageGrid.Children.Add(pageNum);
            if (PageBorderBrush is not null && PageBorderThickness > 0)
                pageGrid.Children.Add(BuildPageBorder());
            if (ShowTextBoundaries && !PrintMode)
                pageGrid.Children.Add(new Rectangle
                {
                    Stroke = new SolidColorBrush(Color.FromRgb(0xBB, 0xBB, 0xBB)),
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 3, 3 },
                    Fill = Brushes.Transparent,
                    Margin = new Thickness(
                        first.SheetPadding.Left, first.SheetPadding.Top + 22,
                        first.SheetPadding.Right, first.SheetPadding.Bottom + 22),
                    IsHitTestVisible = false,
                });

            border.Child = pageGrid;
            return border;
        }

        /// <summary>Body host (editable RTB or viewer) plus optional footnote area for one column.</summary>
        private FrameworkElement BuildColumnBody(
            PageModel cp, IReadOnlyDictionary<Paragraph, int> ordinals)
        {
            var sliceDoc = _source is null
                ? new FlowDocument()
                : PageSlicer.SliceBody(cp, _source, ordinals);
            if (PrintMode)
            {
                if (!_editable && PrintFilter is not null)
                    sliceDoc = PrintFilter(sliceDoc);
            }
            else if (!ShowBackgroundColors)
            {
                sliceDoc = Services.PrintFilter.StripShading(sliceDoc);
            }

            var cell = new Grid();
            cell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            cell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            FrameworkElement bodyHost;
            if (_editable)
            {
                var rtb = new RichTextBox
                {
                    Document = sliceDoc,
                    Padding = new Thickness(0),
                    BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    FontFamily = new FontFamily("Georgia"),
                    FontSize = 14,
                    AcceptsReturn = true,
                };
                rtb.TextChanged += (_, _) => PagesEdited?.Invoke(this, EventArgs.Empty);
                rtb.GotFocus += (_, _) => _lastFocusedBody = rtb;
                rtb.SelectionChanged += (_, _) => BodySelectionChanged?.Invoke(this, EventArgs.Empty);
                _bodyEditors.Add(rtb);
                BodyEditorCreated?.Invoke(rtb);
                bodyHost = rtb;
            }
            else
            {
                bodyHost = new FlowDocumentScrollViewer
                {
                    Document = sliceDoc,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Focusable = false,
                    Background = Brushes.Transparent,
                };
            }
            ApplyVerticalAlignment(bodyHost, cp);
            Grid.SetRow(bodyHost, 0);
            cell.Children.Add(bodyHost);

            if (cp.Footnotes.Count > 0 && _source is not null)
            {
                var notesHost = new StackPanel();
                notesHost.Children.Add(new Border
                {
                    Height = 1,
                    Background = Brushes.LightGray,
                    Margin = new Thickness(0, 2, 0, 2),
                });
                notesHost.Children.Add(new FlowDocumentScrollViewer
                {
                    Document = PageSlicer.SliceFootnotes(cp),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Focusable = false,
                    Background = Brushes.Transparent,
                    Height = Math.Max(0, cp.FootnoteAreaHeight - 6),
                });
                Grid.SetRow(notesHost, 1);
                cell.Children.Add(notesHost);
            }
            return cell;
        }

        private void AddLineNumbers(Canvas overlay, PageModel cp, Thickness sheetPad)
        {
            var x = Math.Max(2, cp.Padding.Left - sheetPad.Left - 22);
            foreach (var line in cp.Lines)
            {
                if (EditorTags.GetSuppressLineNumbers(line.Paragraph)) continue;
                _lineCounter++;
                var tb = new TextBlock
                {
                    Text = _lineCounter.ToString(),
                    FontSize = 9,
                    Foreground = Brushes.Gray,
                    IsHitTestVisible = false,
                };
                Canvas.SetLeft(tb, x);
                Canvas.SetTop(tb, cp.Padding.Top - sheetPad.Top + line.Top + 1);
                overlay.Children.Add(tb);
            }
        }

        /// <summary>Size the body host to its laid-out content for center/bottom alignment.</summary>
        private void ApplyVerticalAlignment(FrameworkElement bodyHost, PageModel page)
        {
            if (VerticalAlignmentMode == "top" || page.Lines.Count == 0) return;
            var used = page.Lines.Max(l => l.Top + l.Height);
            var available = page.ContentHeight - page.FootnoteAreaHeight;
            bodyHost.Height = Math.Min(used, Math.Max(1, available));
            bodyHost.VerticalAlignment = VerticalAlignmentMode switch
            {
                "center" => VerticalAlignment.Center,
                "bottom" => VerticalAlignment.Bottom,
                _ => VerticalAlignment.Top,
            };
        }

        private UIElement? BuildPageNumber(PageModel page, int index, int pageCount, string slot)
        {
            if (PageNumberPosition is null) return null;
            if (index == 0 && DifferentFirstPage) return null; // Word suppresses it on page 1
            var n = PageNumbers.Format(index + 1, PageNumberFormat);
            var size = page.Size;
            var pad = page.SheetPadding;
            var (halign, valign, margin) = PageNumberPosition switch
            {
                "top-left" => (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(pad.Left, 5, 0, 0)),
                "top-center" => (HorizontalAlignment.Center, VerticalAlignment.Top, new Thickness(0, 5, 0, 0)),
                "top-right" => (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 5, pad.Right, 0)),
                "bottom-left" => (HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(pad.Left, 0, 0, 5)),
                "bottom-right" => (HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, pad.Right, 5)),
                _ => (HorizontalAlignment.Center, VerticalAlignment.Bottom, new Thickness(0, 0, 0, 5)),
            };
            var tb = new TextBlock
            {
                Text = n,
                FontSize = 10,
                Foreground = Brushes.Gray,
                HorizontalAlignment = halign,
                VerticalAlignment = valign,
                Margin = margin,
                IsHitTestVisible = false,
            };
            return tb;
        }

        private UIElement BuildWatermark(PageModel page)
        {
            var size = WatermarkSize > 0 ? WatermarkSize : page.Size.Width / 7;
            var text = new TextBlock
            {
                Text = WatermarkText,
                FontSize = size,
                FontWeight = FontWeights.Bold,
                Foreground = WatermarkBrush ?? Brushes.Gray,
                Opacity = 0.18,
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (!string.IsNullOrWhiteSpace(WatermarkFont))
                text.FontFamily = FontManager.FontFamilyFor(WatermarkFont);
            if (WatermarkDiagonal)
                text.LayoutTransform = new RotateTransform(-45);
            return text;
        }

        private UIElement BuildPageBorder()
        {
            var t = PageBorderThickness;
            var brush = PageBorderBrush!;
            return PageBorderStyle switch
            {
                "double" => new Grid
                {
                    Children =
                    {
                        new Border { BorderBrush = brush, BorderThickness = new Thickness(t * 2), IsHitTestVisible = false },
                        new Border { BorderBrush = brush, BorderThickness = new Thickness(t), Margin = new Thickness(t * 2), IsHitTestVisible = false },
                    },
                },
                "dashed" => new System.Windows.Shapes.Rectangle
                {
                    Stroke = brush,
                    StrokeThickness = t,
                    StrokeDashArray = new DoubleCollection { 4, 3 },
                    IsHitTestVisible = false,
                },
                _ => new Border { BorderBrush = brush, BorderThickness = new Thickness(t), IsHitTestVisible = false },
            };
        }

        private static readonly Regex FieldToken = new(
            @"\{(PAGE|PAGES|NUMPAGES|DATE|TIME|TITLE)(?::([A-Za-z]+))?\}",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Resolve {PAGE}/{PAGES}/{DATE}/{TIME}/{TITLE} field tokens in a
        /// header/footer template for one sheet. {PAGE:fmt} overrides the
        /// document page-number format (decimal|upperLetter|lowerLetter|upperRoman|lowerRoman).
        /// </summary>
        private string ResolveFields(string? template, int sheetNo, int totalSheets)
        {
            if (string.IsNullOrEmpty(template) || template.IndexOf('{') < 0) return template ?? "";
            return FieldToken.Replace(template, m =>
            {
                var name = m.Groups[1].Value.ToUpperInvariant();
                var fmt = m.Groups[2].Success ? m.Groups[2].Value : null;
                return name switch
                {
                    "PAGE" => PageNumbers.Format(sheetNo, fmt ?? PageNumberFormat),
                    "PAGES" or "NUMPAGES" => PageNumbers.Format(totalSheets, fmt ?? PageNumberFormat),
                    "DATE" => DateTime.Now.ToShortDateString(),
                    "TIME" => DateTime.Now.ToShortTimeString(),
                    "TITLE" => _docTitle ?? "",
                    _ => m.Value,
                };
            });
        }

        private static string? Norm(string? s) =>
            string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private void HeaderBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_hfSync || _suppressHfEvents || sender is not TextBox box) return;
            var slot = _headerBoxes.FirstOrDefault(h => ReferenceEquals(h.Box, box)).Slot ?? "odd";
            _headerBySlot[slot] = box.Text;
            _hfSync = true;
            try
            {
                foreach (var (b, s) in _headerBoxes.Where(h => h.Slot == slot)) b.Text = box.Text;
            }
            finally { _hfSync = false; }
            HeaderFooterEdited?.Invoke(slot, Norm(_headerBySlot[slot]), Norm(_footerBySlot.GetValueOrDefault(slot)));
        }

        private void FooterBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_hfSync || _suppressHfEvents || sender is not TextBox box) return;
            var slot = _footerBoxes.FirstOrDefault(f => ReferenceEquals(f.Box, box)).Slot ?? "odd";
            _footerBySlot[slot] = box.Text;
            _hfSync = true;
            try
            {
                foreach (var (b, s) in _footerBoxes.Where(f => f.Slot == slot)) b.Text = box.Text;
            }
            finally { _hfSync = false; }
            HeaderFooterEdited?.Invoke(slot, Norm(_headerBySlot.GetValueOrDefault(slot)), Norm(_footerBySlot[slot]));
        }
    }

    internal static class PagedPreviewExtensions
    {
        public static T Also<T>(this T self, Action<T> act) { act(self); return self; }
    }
}
