using System.Globalization;
using System.IO;
using System.Speech.Synthesis;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WriterForge.Editor.Documents;
using WriterForge.Editor.Services;
using WriterForge.Editor.Windows;

namespace WriterForge.Editor.Controls
{
    /// <summary>
    /// The embeddable manuscript editor. Lives in a class library so
    /// WriterForge.App — and any future host application — can embed it.
    /// </summary>
    public partial class EditorControl : UserControl
    {
        private static readonly Regex WordPattern = new(@"[\p{L}\p{N}]+(?:['’\-][\p{L}\p{N}]+)*", RegexOptions.Compiled);

        private bool _suspendDirty;
        private int _customStyleCounter;
        private readonly List<TemplateStyleRecord> _customStyles = new();

        // Proofing (spell + grammar underlines, suggestions)
        private static readonly Regex ProofWordPattern = new(@"[\p{L}][\p{L}'’\-]*", RegexOptions.Compiled);

        private readonly DispatcherTimer _proofTimer;
        private readonly DispatcherTimer _pageTimer;
        private readonly DispatcherTimer _pageEditTimer;
        private readonly DispatcherTimer _statusTimer = new()
        {
            Interval = TimeSpan.FromMilliseconds(700),
        };
        private bool _pageViewEditable;
        private bool _previewRebuilding;
        private readonly DispatcherTimer _tabReexpTimer = new()
        {
            Interval = TimeSpan.FromMilliseconds(400),
        };
        private bool _reexpandingTabs;
        private bool _suppressPageEditEvents;
        /// <summary>Theme-generated styles for the built-in paragraph styles (pre-override).</summary>
        private Dictionary<string, Style> _themeStyles = new();
        /// <summary>Effective styles: theme base + template/custom overrides + based-on chain.</summary>
        private Dictionary<string, Style> _builtInStyles = new();
        private readonly Dictionary<string, TemplateStyleRecord> _effectiveCache = new();
        private readonly HashSet<string> _styleResolving = new();
        /// <summary>Custom styles the user removed from the ribbon gallery.</summary>
        private readonly HashSet<string> _galleryUnpinned = new(StringComparer.Ordinal);
        /// <summary>Paragraph + following style captured on Enter, applied after the split.</summary>
        private (Paragraph Para, string FollowingKey)? _pendingFollowing;
        private bool _outlineView;
        private readonly HashSet<Paragraph> _outlineCollapsed = new();
        private bool _showMarks;
        private bool _showSpaceMarks = true;
        private bool _showTabMarks = true;
        private bool _showBookmarks;
        private ScrollViewer? _docScrollViewer;
        private readonly DispatcherTimer _marksTimer = new()
        {
            Interval = TimeSpan.FromMilliseconds(250),
        };

        /// <summary>Raised when outline view is toggled (for ribbon sync).</summary>
        public event Action<bool>? OutlineViewChanged;
        private readonly HashSet<string> _knownWords = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _unknownWords = new(StringComparer.OrdinalIgnoreCase);
        private string? _proofText;
        private string? _grammarCheckedText;
        private CancellationTokenSource? _grammarCts;

        /// <summary>Enable/disable live spell checking.</summary>
        public bool SpellCheckEnabled { get; set; } = true;

        /// <summary>Enable/disable live grammar checking.</summary>
        public bool GrammarCheckEnabled { get; set; } = true;
        private bool _hideSpellingErrors;
        private bool _grammarAsYouType = true;

        /// <summary>Raised when the dirty state changes (text edited, loaded, or saved).</summary>
        public event EventHandler? DirtyChanged;

        /// <summary>Raised when the formatting-state snapshot changes (caret/selection moved).</summary>
        public event EventHandler<EditorToolbarState>? ToolbarStateChanged;

        /// <summary>Raised when the set of paragraph styles changes (custom style added).</summary>
        public event EventHandler? ParagraphStylesChanged;

        /// <summary>True when the document has unsaved changes.</summary>
        public bool IsDirty { get; private set; }

        /// <summary>Metadata stored inside .wforge packages.</summary>
        public DocumentMetadata Metadata { get; private set; } = new();

        /// <summary>Current word count of the document.</summary>
        public int WordCount =>
            WordPattern.Matches(new TextRange(Document.Document.ContentStart, Document.Document.ContentEnd).Text).Count;

        public EditorControl()
        {
            InitializeComponent();
            _paneReady = true;
            Document.TextChanged += Document_TextChanged;
            Document.SelectionChanged += Document_SelectionChanged;
            Document.PreviewMouseRightButtonDown += Document_PreviewMouseRightButtonDown;
            Document.PreviewTextInput += Document_PreviewTextInput;
            Document.PreviewMouseLeftButtonDown += Document_PreviewMouseLeftButtonDown;
            Document.PreviewMouseMove += Document_PreviewMouseMove;
            Document.PreviewMouseLeftButtonUp += Document_PreviewMouseLeftButtonUp;
            PreviewKeyDown += EditorControl_PreviewKeyDown;
            // Attach at control level (not just Document) so Copy/Cut executed
            // inside page-view slices also reach the Office Clipboard recorder.
            CommandManager.AddExecutedHandler(this, OnDocumentCommandExecuted);
            CommandManager.AddPreviewExecutedHandler(this, OnDocumentPreviewCommand);
            Document.SizeChanged += (_, _) =>
            {
                if (_showMarks)
                {
                    _marksTimer.Stop();
                    _marksTimer.Start();
                }
            };
            Loaded += (_, _) => { SyncToolbar(); UpdateStatus(); };

            _proofTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _proofTimer.Tick += (_, _) => { _proofTimer.Stop(); RunProofing(); RefreshTrackMarkup(); };

            _pageTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
            _pageTimer.Tick += (_, _) => { _pageTimer.Stop(); UpdatePageCount(); };
            _statusTimer.Tick += (_, _) => { _statusTimer.Stop(); UpdateStatusCounts(); };
            Ruler.SizeChanged += (_, _) => { if (_ruler) DrawRuler(); };

            _pageEditTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _pageEditTimer.Tick += (_, _) =>
            {
                _pageEditTimer.Stop();
                RunTabReexpandPass();
                FlushPageEdits();
            };

            _tabReexpTimer.Tick += (_, _) => { _tabReexpTimer.Stop(); RunTabReexpandPass(); };

            // MainWindow separately refreshes its Paste>Office Clipboard menu.
            OfficeClipboard.Changed += () =>
            {
                if (IsClipboardPaneVisible) RefreshClipboardList();
            };

            ParagraphStylesChanged += (_, _) =>
            {
                if (IsStylesPaneVisible) RefreshStylesPane();
            };

            _marksTimer.Tick += (_, _) => { _marksTimer.Stop(); RefreshMarks(); };
            PagePreview.PagesEdited += (_, _) =>
            {
                if (_previewRebuilding || _suppressPageEditEvents) return;
                _pageEditTimer.Stop();
                _pageEditTimer.Start();
            };
            PagePreview.BodySelectionChanged += (_, _) => { SyncToolbar(); RefreshActiveStyleHighlight(); };
            // Page-view slices are separate RichTextBoxes — give them the same
            // image drag/resize handling as the master editor.
            PagePreview.BodyEditorCreated += rtb =>
            {
                rtb.PreviewMouseLeftButtonDown += Document_PreviewMouseLeftButtonDown;
                rtb.PreviewMouseMove += Document_PreviewMouseMove;
                rtb.PreviewMouseLeftButtonUp += Document_PreviewMouseLeftButtonUp;
                rtb.PreviewMouseRightButtonDown += Document_PreviewMouseRightButtonDown;
            };
            _hitImageFilter = HitImageFilter;
            _hitObjectFilter = HitObjectFilter;
            _imgAdorner.Children.Add(_adornerFrame);
            foreach (var h in new[] { _adornerHandleBR, _adornerHandleR, _adornerHandleB })
            {
                h.Fill = new SolidColorBrush(SystemColors.HighlightColor);
                h.Stroke = Brushes.White;
                h.StrokeThickness = 1;
                _imgAdorner.Children.Add(h);
            }
            OverlayCanvas.Children.Add(_imgAdorner);
            PagePreview.HeaderFooterEdited += (slot, h, f) =>
            {
                switch (slot)
                {
                    case "even": Metadata.HeaderEven = h; Metadata.FooterEven = f; break;
                    case "first": Metadata.HeaderFirst = h; Metadata.FooterFirst = f; break;
                    default: Metadata.Header = h; Metadata.Footer = f; break;
                }
                SetDirty(true);
            };
            _themeStyles = ThemeService.BuildStyles(Metadata);
            _builtInStyles = new Dictionary<string, Style>(_themeStyles);
        }

        /// <summary>Access to the underlying document for services (spell check, stats, export).</summary>
        public RichTextBox DocumentSurface => Document;

        /// <summary>Return keyboard focus to the document.</summary>
        public void FocusDocument() => Document.Focus();

        // ---------- Active selection (draft vs page view) ----------

        /// <summary>
        /// True when format commands should target a page-view body slice
        /// (editable paged view with a body editor that has been focused).
        /// </summary>
        private bool SelectionIsSlice =>
            _pageView && _pageViewEditable && PagePreview.LastFocusedBodyEditor is not null;

        /// <summary>
        /// The selection character/paragraph formatting applies to: the focused
        /// page slice in editable page view, otherwise the master document.
        /// Slice edits merge back to the master via <see cref="FlushPageEdits"/>.
        /// </summary>
        private TextRange ActiveSelection =>
            SelectionIsSlice ? PagePreview.LastFocusedBodyEditor!.Selection : Document.Selection;

        /// <summary>The FlowDocument containing <see cref="ActiveSelection"/>.</summary>
        private FlowDocument ActiveDocument =>
            SelectionIsSlice ? PagePreview.LastFocusedBodyEditor!.Document : Document.Document;

        /// <summary>The RichTextBox owning <see cref="ActiveSelection"/>.</summary>
        private RichTextBox ActiveEditor =>
            SelectionIsSlice ? PagePreview.LastFocusedBodyEditor! : Document;

        /// <summary>Defer a page merge after format-only changes (no TextChanged fires).</summary>
        private void SchedulePageMerge()
        {
            if (!SelectionIsSlice) return;
            _pageEditTimer.Stop();
            _pageEditTimer.Start();
        }

        // ---------- Document lifecycle ----------

        /// <summary>New document based on the default template (Normal.dotm equivalent).</summary>
        public void NewDocument() => NewDocument(TemplateService.LoadDefault());

        /// <summary>
        /// Create a new document. When <paramref name="template"/> is supplied
        /// (a .forgedotm package), its defaults and style definitions are
        /// copied in — the document becomes self-contained like a Word doc
        /// based on Normal.dotm.
        /// </summary>
        public void NewDocument(TemplatePackage? template)
        {
            _suspendDirty = true;
            try
            {
                Document.Document = new FlowDocument(new Paragraph());
            _lastDocPositions = -1;
            }
            finally
            {
                _suspendDirty = false;
            }
            Metadata = new DocumentMetadata();
            if (template is not null)
            {
                if (template.Defaults is not null)
                    Metadata.CopyPresentationFrom(template.Defaults);
                if (template.Styles.Count > 0)
                    Metadata.StyleDefinitions = template.Styles
                        .Select(CloneStyleRecord).ToList();
                Metadata.TemplatePath = template.SourcePath;
            }
            _bookmarks.Clear();
            _captionCounter = 0;
            ActiveCodeBlock = null;
            ActiveTree = null;
            RefreshThemeStyles(markDirty: false);
            ThemeService.ApplySpacing(Document.Document, Metadata);
            if (Metadata.DefaultFontSize is { } dfs)
                Document.FontSize = dfs;
            SetDirty(false);
            ResetProofing();
            SyncToolbar();
        }

        private static TemplateStyleRecord CloneStyleRecord(TemplateStyleRecord r) => new()
        {
            Key = r.Key, Name = r.Name, StyleType = r.StyleType,
            FontFamily = r.FontFamily, FontSize = r.FontSize,
            Bold = r.Bold, Italic = r.Italic, Alignment = r.Alignment, Color = r.Color,
            BasedOn = r.BasedOn, FollowingStyle = r.FollowingStyle, Hidden = r.Hidden,
            Recommended = r.Recommended, GalleryOrder = r.GalleryOrder,
            Underline = r.Underline, Strikethrough = r.Strikethrough, Baseline = r.Baseline,
            TabStops = r.TabStops?.Select(t => t.Clone()).ToList(), Language = r.Language,
            Numbering = r.Numbering, Shortcut = r.Shortcut,
            TableBorder = r.TableBorder, TableShading = r.TableShading,
            TableHeaderBold = r.TableHeaderBold,
            MarginLeft = r.MarginLeft, MarginTop = r.MarginTop,
            MarginRight = r.MarginRight, MarginBottom = r.MarginBottom,
            TextIndent = r.TextIndent, LineHeight = r.LineHeight,
            LineHeightRule = r.LineHeightRule, RuleBelow = r.RuleBelow,
            WidowOrphan = r.WidowOrphan, KeepWithNext = r.KeepWithNext,
            KeepLinesTogether = r.KeepLinesTogether, PageBreakBefore = r.PageBreakBefore,
            SuppressLineNumbers = r.SuppressLineNumbers, NoHyphenate = r.NoHyphenate,
            MirrorIndents = r.MirrorIndents, ContextualSpacing = r.ContextualSpacing,
        };

        public void LoadDocument(string path)
        {
            _suspendDirty = true;
            _bookmarks.Clear();
            try
            {
                if (path.EndsWith(".wforge", StringComparison.OrdinalIgnoreCase))
                {
                    var (document, metadata) = WforgePackage.Load(path);
                    DocumentAnnotations.Apply(document, metadata);
                    RestoreCustomStyles(metadata);
                    Document.Document = document;
            _lastDocPositions = -1;
                    Metadata = metadata;
                    if (metadata.PageWidth is > 0 && metadata.PageHeight is > 0)
                    {
                        Document.Document.PageWidth = metadata.PageWidth.Value;
                        Document.Document.PageHeight = metadata.PageHeight.Value;
                        var gutter = metadata.Gutter ?? 0;
                        Document.Document.PagePadding = new Thickness(
                            (metadata.MarginLeft ?? 96) + gutter, metadata.MarginTop ?? 96,
                            metadata.MarginRight ?? 96, metadata.MarginBottom ?? 96);
                    }
                    _bookmarks.Clear();
                    if (metadata.Bookmarks is { } bms) _bookmarks.AddRange(bms);
                    ApplyImportedStyles();
                    _captionCounter = metadata.CodeBlocks?.Count(r => r.Caption.Length > 0) ?? 0;
                    ActiveCodeBlock = null;
                    ActiveTree = null;
                }
                else if (path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
                {
                    Document.Document = DocxService.Import(path, Metadata);
            _lastDocPositions = -1;
                    ApplyImportedStyles();
                }
                else if (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
                         path.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase))
                {
                    Document.Document = MarkdownService.Import(File.ReadAllText(path));
            _lastDocPositions = -1;
                    ApplyImportedStyles();
                }
                else
                {
                    var range = new TextRange(Document.Document.ContentStart, Document.Document.ContentEnd);
                    var format = path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                        ? DataFormats.Text
                        : DataFormats.Rtf;
                    using var stream = File.OpenRead(path);
                    range.Load(stream, format);
                }
            }
            finally
            {
                _suspendDirty = false;
            }
            FontManager.RebindDocumentFonts(Document.Document);
            RefreshThemeStyles(markDirty: false);
            ThemeService.ApplySpacing(Document.Document, Metadata);
            RefreshCommentHighlights();
            HookCodeBlockEvents();
            // Expand any literal \t chars now that tab stops are restored —
            // deferred so the document has been laid out (rects are empty
            // before first render) and kept out of the dirty flag.
            ScheduleExpandAllTabChars();
            RefreshReferenceFields();
            SetDirty(false);
            ResetProofing();
            SyncToolbar();
        }

        private void ScheduleExpandAllTabChars() =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _suspendDirty = true;
                try { ExpandAllTabChars(); } finally { _suspendDirty = false; }
            }), System.Windows.Threading.DispatcherPriority.Loaded);

        /// <summary>Subscribe Focused on every CodeBlockControl in the document (load/paste path).</summary>
        private void HookCodeBlockEvents()
        {
            void Walk(IEnumerable<Block> blocks)
            {
                foreach (var b in blocks)
                {
                    if (b is BlockUIContainer { Child: CodeBlockControl c })
                        c.Focused += (_, _) => ActiveCodeBlock = c;
                    else if (b is BlockUIContainer { Child: DirectoryTreeControl t })
                        t.Focused += (_, _) => ActiveTree = t;
                    else if (b is Section s) Walk(s.Blocks);
                    else if (b is List l) foreach (var i in l.ListItems) Walk(i.Blocks);
                }
            }
            Walk(Document.Document.Blocks);
        }

        public void SaveDocument(string path)
        {
            if (path.EndsWith(".wforge", StringComparison.OrdinalIgnoreCase))
            {
                DocumentAnnotations.Collect(Document.Document, Metadata);
                Metadata.CustomStyles = _customStyles.Count > 0
                    ? new List<TemplateStyleRecord>(_customStyles)
                    : null;
                Metadata.Bookmarks = _bookmarks.Count > 0
                    ? new List<BookmarkRecord>(_bookmarks)
                    : null;
                WforgePackage.Save(path, Document.Document, Metadata,
                    recordVersions: AppSettings.Load().VersionRecovery);
            }
            else if (path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            {
                DocxService.Export(path, Document.Document, Metadata);
            }
            else if (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
                     path.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase))
            {
                File.WriteAllText(path, MarkdownService.Export(Document.Document));
            }
            else
            {
                var range = new TextRange(Document.Document.ContentStart, Document.Document.ContentEnd);
                var format = path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                    ? DataFormats.Text
                    : DataFormats.Rtf;
                using var stream = File.Create(path);
                range.Save(stream, format);
            }
            SetDirty(false);
        }

        /// <summary>Exports the document to PDF. Does not change dirty state.</summary>
        public void ExportPdf(string path)
        {
            PdfExportService.Export(Document.Document, path, Metadata);
        }

        /// <summary>
        /// Exports a selectable-text, semantically tagged PDF (PDF/UA-1) for
        /// screen readers. Reflows content — layout differs from page view.
        /// </summary>
        public void ExportTaggedPdf(string path)
        {
            PdfExportService.ExportTagged(Document.Document, path, Metadata);
        }

        private void SetDirty(bool dirty)
        {
            // Any mutation can shift tab-expansion geometry — re-measure on idle.
            // Scheduled before the early-out so repeat edits keep refreshing it.
            if (dirty && !_suspendDirty) ScheduleTabReexpand();
            if (IsDirty == dirty) return;
            IsDirty = dirty;
            DirtyChanged?.Invoke(this, EventArgs.Empty);
        }

        // ---------- Events ----------

        /// <summary>Preview text captured before Copy/Cut removes/alters the selection.</summary>
        private string? _clipboardPreviewFallback;

        /// <summary>Capture the selection's text ahead of Copy/Cut for clipboard previews.</summary>
        private void OnDocumentPreviewCommand(object sender, ExecutedRoutedEventArgs e)
        {
            if (e.Command == ApplicationCommands.Paste && _defaultPasteOption != "keep-source")
            {
                e.Handled = true;
                PasteWithOption();
                return;
            }
            if (e.Command != ApplicationCommands.Copy && e.Command != ApplicationCommands.Cut) return;
            var rtb = ActiveBodyEditor;
            _clipboardPreviewFallback = rtb.Selection.IsEmpty ? null : rtb.Selection.Text;
        }

        /// <summary>The editor that currently owns the caret/selection.</summary>
        private RichTextBox ActiveBodyEditor =>
            Keyboard.FocusedElement as RichTextBox
            ?? PagePreview.LastFocusedBodyEditor ?? Document;

        /// <summary>Record clipboard history after Copy/Cut executes.</summary>
        private void OnDocumentCommandExecuted(object sender, ExecutedRoutedEventArgs e)
        {
            if (_officeClipboard &&
                (e.Command == ApplicationCommands.Copy || e.Command == ApplicationCommands.Cut))
                OfficeClipboard.Record(ClipboardSourceName, ClipboardSourcePath,
                    previewFallback: _clipboardPreviewFallback);
        }

        private AppSettings? _acSettings;
        private bool _inAutoCorrect;

        /// <summary>Apply Options → AutoCorrect settings (toggles + entries).</summary>
        public void ApplyAutoCorrectSettings(AppSettings s) => _acSettings = s;

        // ---------- Options → Advanced editing behaviors ----------

        private bool _officeClipboard = true;
        private string _defaultPasteOption = "keep-source";
        private bool _replaceSelectionWhenTyping = true;
        private bool _automaticWordSelection = true;
        private bool _smartCursoring = true;
        private bool _showMiniToolbar = true;

        /// <summary>Apply Options → Advanced editing/cut-copy-paste settings.</summary>
        public void ApplyEditingSettings(AppSettings s)
        {
            _officeClipboard = s.OfficeClipboardBehavior;
            _defaultPasteOption = s.DefaultPasteOption;
            _replaceSelectionWhenTyping = s.ReplaceSelectionWhenTyping;
            _automaticWordSelection = s.AutomaticWordSelection;
            _smartCursoring = s.SmartCursoring;
            _showMiniToolbar = s.ShowMiniToolbarOnSelection;
            Document.AllowDrop = s.DragAndDropEditing;
            UpdateMiniToolbar();
        }

        // ---------- Mini toolbar on selection ----------

        private void UpdateMiniToolbar()
        {
            var sel = Document.Selection;
            if (!_showMiniToolbar || sel.IsEmpty || _pageView || _outlineView
                || IsObjectSelection(sel))
            {
                MiniToolbar.Visibility = Visibility.Collapsed;
                return;
            }
            try
            {
                var rect = sel.Start.GetCharacterRect(LogicalDirection.Forward);
                if (rect.IsEmpty) { MiniToolbar.Visibility = Visibility.Collapsed; return; }
                var pt = Document.TransformToVisual(OverlayCanvas).Transform(rect.TopLeft);
                MiniToolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var x = Math.Clamp(pt.X, 0, Math.Max(0, ActualWidth - MiniToolbar.DesiredSize.Width));
                var y = pt.Y - MiniToolbar.DesiredSize.Height - 6;
                if (y < 0) y = pt.Y + rect.Height + 6;
                Canvas.SetLeft(MiniToolbar, x);
                Canvas.SetTop(MiniToolbar, y);
                MiniToolbar.Visibility = Visibility.Visible;
            }
            catch { MiniToolbar.Visibility = Visibility.Collapsed; }
        }

        /// <summary>True when the selection covers only embedded objects
        /// (images, equations) — text-formatting buttons don't apply.</summary>
        private static bool IsObjectSelection(TextSelection sel)
        {
            var t = sel.Text;
            if (t.Length > 0 && t.All(c => c == '\uFFFC' || char.IsWhiteSpace(c)))
                return true;
            // fall back: both endpoints inside an inline UI container
            return InsideContainer(sel.Start) && InsideContainer(sel.End);

            static bool InsideContainer(TextPointer tp)
            {
                for (var d = tp.Parent as DependencyObject; d is not null;
                     d = LogicalTreeHelper.GetParent(d) as DependencyObject)
                    if (d is InlineUIContainer) return true;
                return false;
            }
        }

        private void MiniBold_Click(object sender, RoutedEventArgs e) => ToggleBold();
        private void MiniItalic_Click(object sender, RoutedEventArgs e) => ToggleItalic();
        private void MiniUnderline_Click(object sender, RoutedEventArgs e) => ToggleUnderline();

        /// <summary>Paste honoring DefaultPasteOption: keep-text/merge paste as plain text.</summary>
        private void PasteWithOption()
        {
            var rtb = ActiveBodyEditor;
            if (_defaultPasteOption == "keep-source") { rtb.Paste(); return; }
            string? text = null;
            try { text = Clipboard.GetText(); } catch { }
            if (text is null) return;
            rtb.Selection.Text = text;
        }

        private void Document_TextChanged(object sender, TextChangedEventArgs e)
        {
            var pos = Document.Document.ContentStart.GetOffsetToPosition(Document.Document.ContentEnd);
            var delta = _lastDocPositions < 0 ? int.MinValue : pos - _lastDocPositions;
            _lastDocPositions = pos;
            if (delta == 1 && !_inAutoCorrect) TryAutoCorrect();
            if (!_suspendDirty) SetDirty(true);
            if (_showMarks)
            {
                _marksTimer.Stop();
                _marksTimer.Start();
            }
            UpdateStatus();
            _proofTimer.Stop();
            _proofTimer.Start();
        }

        // ---------- AutoCorrect (Options → AutoCorrect) ----------

        private int _lastDocPositions = -1;

        /// <summary>
        /// Word-style replace-as-you-type. Runs on single-character inserts:
        /// quote smartening, sentence-start capitalization, two-initial-capital
        /// fixing, ordinal superscripting, and user entries.
        /// </summary>
        private void TryAutoCorrect()
        {
            var s = _acSettings;
            if (s is null || Document.Document is null) return;
            if (Document.Selection is { IsEmpty: false }) return;

            var caret = Document.CaretPosition;
            if (caret is null) return;
            var para = caret.Paragraph;
            if (para is null) return;

            var offset = para.ContentStart.GetOffsetToPosition(caret);
            var text = PlainText(para);
            if (offset < 1 || offset > text.Length) return;
            var typed = text[offset - 1];

            // Smart quotes: straight ' and " become curly on insertion.
            if (s.AutoCorrectReplaceQuotes && (typed == '"' || typed == '\''))
            {
                var prev = offset >= 2 ? text[offset - 2] : '\0';
                var open = prev == '\0' || char.IsWhiteSpace(prev) || prev is '(' or '[' or '{' or '<' or '—' or '–' or '-';
                var rep = typed == '"' ? (open ? "“" : "”") : (open ? "‘" : "’");
                ReplaceTextRange(para, offset - 1, offset, rep);
                return;
            }

            // Capitalize first letter of a sentence.
            if (s.AutoCorrectCapitalizeFirst && char.IsLower(typed))
            {
                var i = offset - 2;
                while (i >= 0 && char.IsWhiteSpace(text[i])) i--;
                if (i < 0 || text[i] is '.' or '!' or '?' or '…')
                {
                    ReplaceTextRange(para, offset - 1, offset, char.ToUpperInvariant(typed).ToString());
                    return;
                }
            }

            // Word-level rules fire when a delimiter completes the word.
            if (!" ,.!.?:;".Contains(typed) && typed != '\t') return;
            var end = offset - 1;
            var start = end;
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '\'')) start--;
            var word = text[start..end];
            if (word.Length < 2) return;

            var entry = s.AutoCorrectEntries?.FirstOrDefault(e =>
                !string.IsNullOrWhiteSpace(e.Trigger) &&
                string.Equals(e.Trigger.Trim(), word, StringComparison.OrdinalIgnoreCase));
            if (entry is not null && !string.IsNullOrEmpty(entry.Replacement))
            {
                ReplaceTextRange(para, start, end, MatchWordCase(word, entry.Replacement));
                return;
            }

            if (s.AutoCorrectTwoInitialCapitals && word.Length > 2 &&
                char.IsUpper(word[0]) && char.IsUpper(word[1]) && word.Skip(2).Any(char.IsLower))
            {
                ReplaceTextRange(para, start, end,
                    char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant());
                return;
            }

            if (s.AutoCorrectOrdinalNumbers && OrdinalPattern.IsMatch(word))
            {
                var suffixStart = end - 2;
                var range = TextRangeBetween(para, suffixStart, end);
                if (range is not null)
                {
                    _inAutoCorrect = true;
                    try { range.ApplyPropertyValue(Typography.VariantsProperty, FontVariants.Ordinal); }
                    finally { _inAutoCorrect = false; }
                    SetDirty(true);
                }
            }
        }

        private static readonly System.Text.RegularExpressions.Regex OrdinalPattern = new(
            @"^\d+(st|nd|rd|th)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase |
            System.Text.RegularExpressions.RegexOptions.Compiled);

        private static string MatchWordCase(string original, string replacement)
        {
            if (original.Length == 0 || replacement.Length == 0) return replacement;
            if (original.All(char.IsUpper)) return replacement.ToUpperInvariant();
            if (char.IsUpper(original[0]))
                return char.ToUpperInvariant(replacement[0]) + replacement[1..];
            return replacement;
        }

        private void ReplaceTextRange(Paragraph para, int start, int end, string replacement)
        {
            var range = TextRangeBetween(para, start, end);
            if (range is null) return;
            _inAutoCorrect = true;
            try
            {
                range.Text = replacement;
                SetDirty(true);
            }
            finally { _inAutoCorrect = false; }
        }

        private static TextRange? TextRangeBetween(Paragraph para, int start, int end)
        {
            var s = para.ContentStart.GetPositionAtOffset(start);
            var e = para.ContentStart.GetPositionAtOffset(end);
            return s is null || e is null ? null : new TextRange(s, e);
        }

        /// <summary>Options → "type overwrites selection": off = insert at caret.</summary>
        private void Document_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (_replaceSelectionWhenTyping || Document.Selection.IsEmpty) return;
            Document.CaretPosition = Document.Selection.End;
        }

        /// <summary>Options → "select entire word": extend double-click to trailing space.</summary>
        // ---------- Image drag-resize / drag-move ----------

        private Image? _resizeImage;
        private Point _resizeGrab;      // mouse offset from image top-left at drag start
        private double _resizeStartW;   // rendered width at drag start
        private double _resizeAspect;   // width / height
        private bool _resizeActive;
        private RichTextBox? _resizeRtb;

        private object? _dragUnit;      // InlineUIContainer or BlockUIContainer being moved
        private bool _dragIsBlock;
        private Paragraph? _dragPara;   // source paragraph for inline units
        private Image? _dragImage;      // for ghost sizing
        private RichTextBox? _dragRtb;  // editor hosting the drag (Document or a page slice)
        private Point _dragDownPt;      // mouse pos (rtb coords) at button-down
        private bool _dragMoved;
        private System.Windows.Shapes.Rectangle? _dragGhost;

        // hover adorner: frame + resize handles shown over the image under the cursor
        private readonly Canvas _imgAdorner = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        private readonly System.Windows.Shapes.Rectangle _adornerFrame = new()
        {
            Stroke = SystemColors.HighlightBrush, StrokeThickness = 1.5,
            Fill = Brushes.Transparent,
        };
        private readonly System.Windows.Shapes.Rectangle _adornerHandleBR = new() { Width = 12, Height = 12 };
        private readonly System.Windows.Shapes.Rectangle _adornerHandleR = new() { Width = 10, Height = 18 };
        private readonly System.Windows.Shapes.Rectangle _adornerHandleB = new() { Width = 18, Height = 10 };
        private Image? _adornerImg;
        private RichTextBox? _adornerRtb;
        private Rect _zoneBR, _zoneR, _zoneB;   // handle hit zones, OverlayCanvas coords
        private string _resizeMode = "br";
        private double _resizeStartH;
        private bool _cursorOwned;
        private Image? _hitImg;
        private RichTextBox? _hitRtb;
        private readonly HitTestResultCallback _hitImageFilter;
        private readonly HitTestResultCallback _hitObjectFilter;
        private DependencyObject? _hitObject;
        private RichTextBox? _hitObjectRtb;

        private void Document_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var rtb = sender as RichTextBox ?? Document;
            if (e.ClickCount == 1)
            {
                if (TryBeginHandleResize(e, rtb)) return;
                var hit = ImageUnitAt(e.OriginalSource as DependencyObject, rtb.Document);
                if (hit is { } h)
                {
                    if (TryBeginImageResize(e, h.Img, rtb)) return;
                    // body click: remember the unit; a drag beyond the threshold
                    // becomes a move (plain clicks still select the image).
                    // Block images can't merge back from page slices, so moves
                    // are main-document only — resizes still work (shared instance).
                    if (!(h.IsBlock && !ReferenceEquals(rtb, Document)))
                    {
                        _dragUnit = h.Unit;
                        _dragIsBlock = h.IsBlock;
                        _dragPara = h.Para;
                        _dragImage = h.Img;
                        _dragRtb = rtb;
                        _dragMoved = false;
                        _dragDownPt = e.GetPosition(rtb);
                    }
                }
            }
            if (!ReferenceEquals(rtb, Document)) return;
            if (!_automaticWordSelection || e.ClickCount != 2) return;
            Dispatcher.BeginInvoke(() =>
            {
                var sel = Document.Selection;
                if (sel.IsEmpty) return;
                var end = sel.End;
                for (var i = 0; i < 8; i++)
                {
                    var next = end.GetPositionAtOffset(1, LogicalDirection.Forward);
                    if (next is null) break;
                    var t = new TextRange(end, next).Text;
                    if (t != " ") break;
                    end = next;
                }
                if (!end.Equals(sel.End)) Document.Selection.Select(sel.Start, end);
            });
        }

        private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
        {
            for (var cur = d; cur is not null;)
            {
                if (cur is T t) return t;
                // GetParent throws on non-visuals (FlowDocument, text elements)
                if (cur is not Visual) return null;
                cur = System.Windows.Media.VisualTreeHelper.GetParent(cur);
            }
            return null;
        }

        /// <summary>The image plus its movable container (inline or block)
        /// under a mouse source, or null when the click isn't on an image.</summary>
        private (Image Img, object Unit, bool IsBlock, Paragraph? Para)? ImageUnitAt(DependencyObject? src, FlowDocument doc)
        {
            var img = FindAncestor<Image>(src) ?? FindDescendant<Image>(src);
            if (img?.Source is null) return null;
            var u = ImageUnitFor(img, doc);
            return u is null ? null : (img, u.Value.Unit, u.Value.IsBlock, u.Value.Para);
        }

        /// <summary>The movable container (InlineUIContainer or BlockUIContainer)
        /// holding this image, found via the logical tree or a document scan.</summary>
        private (object Unit, bool IsBlock, Paragraph? Para)? ImageUnitFor(Image img, FlowDocument doc)
        {
            // logical walk: image → InlineUIContainer / BlockUIContainer
            for (DependencyObject? d = img; d is not null;
                 d = LogicalTreeHelper.GetParent(d) as DependencyObject)
            {
                if (d is InlineUIContainer iuc)
                    return (iuc, false, iuc.Parent as Paragraph);
                if (d is BlockUIContainer buc) return (buc, true, null);
                if (d is Paragraph or Section or FlowDocument) break;
            }

            // fallback: scan the document for the container holding this image
            foreach (var p in BlockTree.AllParagraphs(doc))
                foreach (var inline in p.Inlines)
                    if (inline is InlineUIContainer c &&
                        FindDescendant<Image>(c.Child as DependencyObject) == img)
                        return (c, false, p);
            foreach (var buc in AllBlockUIContainers(doc.Blocks))
                if (FindDescendant<Image>(buc.Child as DependencyObject) == img)
                    return (buc, true, null);
            return null;
        }

        private static IEnumerable<BlockUIContainer> AllBlockUIContainers(BlockCollection blocks)
        {
            foreach (Block b in blocks)
            {
                if (b is BlockUIContainer buc) yield return buc;
                else if (b is Section s)
                    foreach (var x in AllBlockUIContainers(s.Blocks)) yield return x;
                else if (b is List l)
                    foreach (var item in l.ListItems)
                        foreach (var x in AllBlockUIContainers(item.Blocks)) yield return x;
                else if (b is Table t)
                    foreach (var x in AllTableBlockUIContainers(t)) yield return x;
            }
        }

        /// <summary>All Table blocks in document order, including nested tables.</summary>
        private static IEnumerable<Table> AllTablesDeep(IEnumerable<Block> blocks)
        {
            foreach (var b in blocks)
            {
                switch (b)
                {
                    case Table t:
                        yield return t;
                        foreach (TableRowGroup g in t.RowGroups)
                        foreach (TableRow row in g.Rows)
                        foreach (TableCell cell in row.Cells)
                            foreach (var x in AllTablesDeep(cell.Blocks)) yield return x;
                        break;
                    case Section s:
                        foreach (var x in AllTablesDeep(s.Blocks)) yield return x;
                        break;
                    case List l:
                        foreach (ListItem item in l.ListItems)
                            foreach (var x in AllTablesDeep(item.Blocks)) yield return x;
                        break;
                }
            }
        }

        private static IEnumerable<BlockUIContainer> AllTableBlockUIContainers(Table t)
        {
            foreach (var rg in t.RowGroups)
                foreach (var row in rg.Rows)
                    foreach (var cell in row.Cells)
                        foreach (var x in AllBlockUIContainers(cell.Blocks)) yield return x;
        }

        /// <summary>Begin a corner-drag resize when the click lands in the
        /// bottom-right grab zone of an image. Returns true if handled.</summary>
        private bool TryBeginImageResize(MouseButtonEventArgs e, Image img, RichTextBox rtb)
        {
            var w = img.ActualWidth > 0 ? img.ActualWidth : img.RenderSize.Width;
            var h = img.ActualHeight > 0 ? img.ActualHeight : img.RenderSize.Height;
            if (w <= 0 || h <= 0) return false;
            var p = e.GetPosition(img);
            const double grab = 14;
            if (p.X < w - grab || p.Y < h - grab) return false;
            return BeginImageResize(e, img, rtb, p);
        }

        /// <summary>Start resize when the click lands on a visible adorner
        /// handle (corner or edges of the hovered image).</summary>
        private bool TryBeginHandleResize(MouseButtonEventArgs e, RichTextBox rtb)
        {
            if (_adornerImg?.Source is null || _adornerRtb != rtb ||
                _imgAdorner.Visibility != Visibility.Visible) return false;
            var pt = e.GetPosition(OverlayCanvas);
            string? mode = _zoneBR.Contains(pt) ? "br"
                        : _zoneR.Contains(pt) ? "right"
                        : _zoneB.Contains(pt) ? "bottom" : null;
            if (mode is null) return false;
            return BeginImageResize(e, _adornerImg, rtb, e.GetPosition(_adornerImg), mode);
        }

        private bool BeginImageResize(MouseButtonEventArgs e, Image img, RichTextBox rtb, Point grab, string mode = "br")
        {
            var w = img.ActualWidth > 0 ? img.ActualWidth : img.RenderSize.Width;
            var h = img.ActualHeight > 0 ? img.ActualHeight : img.RenderSize.Height;
            if (w <= 0 || h <= 0) return false;

            _resizeImage = img;
            _resizeGrab = grab;
            _resizeStartW = w;
            _resizeStartH = h;
            _resizeMode = mode;
            _resizeAspect = img.Source is BitmapSource bs && bs.PixelHeight > 0
                ? bs.PixelWidth / (double)bs.PixelHeight : w / h;
            // lock the current rendered size and lift any MaxWidth cap so the
            // drag can grow the image past its insert-time limit
            img.Width = w;
            img.Height = h;
            img.MaxWidth = double.PositiveInfinity;
            _resizeActive = true;
            _resizeRtb = rtb;
            rtb.CaptureMouse();
            e.Handled = true;
            return true;
        }

        // ---------- Image hover adorner ----------

        /// <summary>Hit-test callback: first Image (with a source) whose
        /// visual ancestors include a RichTextBox.</summary>
        private HitTestResultBehavior HitImageFilter(HitTestResult r)
        {
            if (r.VisualHit is Image img && img.Source is not null &&
                FindAncestor<RichTextBox>(img) is not null)
            {
                _hitImg = img;
                _hitRtb = FindAncestor<RichTextBox>(img);
                return HitTestResultBehavior.Stop;
            }
            return HitTestResultBehavior.Continue;
        }

        /// <summary>Hit-test callback: first code block or directory tree
        /// (annotatable objects) hosted by a RichTextBox.</summary>
        private HitTestResultBehavior HitObjectFilter(HitTestResult r)
        {
            if (r.VisualHit is not DependencyObject v) return HitTestResultBehavior.Continue;
            var code = FindAncestor<CodeBlockControl>(v);
            var tree = code is null ? FindAncestor<DirectoryTreeControl>(v) : null;
            var hit = (DependencyObject?)code ?? tree;
            if (hit is null) return HitTestResultBehavior.Continue;
            var host = FindAncestor<RichTextBox>(hit);
            if (host is null) return HitTestResultBehavior.Continue;
            _hitObject = hit;
            _hitObjectRtb = host;
            return HitTestResultBehavior.Stop;
        }

        /// <summary>Track the image under the cursor and keep the adorner on it.
        /// Uses a real hit-test rather than OriginalSource, which can be any
        /// wrapper visual and made the lookup unreliable.</summary>
        private void UpdateImageAdorner(RichTextBox rtb, MouseEventArgs e)
        {
            if (_resizeActive || _dragMoved || e.LeftButton == MouseButtonState.Pressed)
            {
                HideImageAdorner();
                return;
            }
            _hitImg = null;
            _hitRtb = null;
            try
            {
                VisualTreeHelper.HitTest(this, null, _hitImageFilter,
                    new PointHitTestParameters(e.GetPosition(this)));
            }
            catch { }
            if (_hitImg?.Source is null || _hitRtb is null) { HideImageAdorner(); return; }
            ShowImageAdorner(_hitRtb, _hitImg);
            UpdateAdornerCursor(rtb, e);
        }

        /// <summary>Resize/move cursor feedback while the adorner is visible.</summary>
        private void UpdateAdornerCursor(RichTextBox rtb, MouseEventArgs e)
        {
            if (_imgAdorner.Visibility == Visibility.Visible && _adornerRtb == rtb)
            {
                var pt = e.GetPosition(OverlayCanvas);
                rtb.Cursor = _zoneBR.Contains(pt) ? Cursors.SizeNWSE
                           : _zoneR.Contains(pt) ? Cursors.SizeWE
                           : _zoneB.Contains(pt) ? Cursors.SizeNS
                           : Cursors.SizeAll;
                _cursorOwned = true;
            }
            else if (_cursorOwned)
            {
                rtb.Cursor = null;
                _cursorOwned = false;
            }
        }

        private void ShowImageAdorner(RichTextBox rtb, Image img)
        {
            _adornerImg = img;
            _adornerRtb = rtb;
            try
            {
                var w = img.RenderSize.Width;
                var h = img.RenderSize.Height;
                if (w <= 0 || h <= 0) { HideImageAdorner(); return; }
                var b = img.TransformToVisual(OverlayCanvas)
                    .TransformBounds(new Rect(0, 0, w, h));
                if (b.IsEmpty) { HideImageAdorner(); return; }
                _imgAdorner.Width = b.Width;
                _imgAdorner.Height = b.Height;
                _adornerFrame.Width = b.Width;
                _adornerFrame.Height = b.Height;
                // bottom-right corner handle
                Canvas.SetLeft(_adornerHandleBR, w - 12);
                Canvas.SetTop(_adornerHandleBR, h - 12);
                _zoneBR = new Rect(b.X + w - 20, b.Y + h - 20, 28, 28);
                // right-edge handle
                Canvas.SetLeft(_adornerHandleR, w - 5);
                Canvas.SetTop(_adornerHandleR, h / 2 - 9);
                _zoneR = new Rect(b.X + w - 13, b.Y + h / 2 - 17, 26, 34);
                // bottom-edge handle
                Canvas.SetLeft(_adornerHandleB, w / 2 - 9);
                Canvas.SetTop(_adornerHandleB, h - 5);
                _zoneB = new Rect(b.X + w / 2 - 17, b.Y + h - 13, 34, 26);
                Canvas.SetLeft(_imgAdorner, b.X);
                Canvas.SetTop(_imgAdorner, b.Y);
                _imgAdorner.Visibility = Visibility.Visible;
            }
            catch { HideImageAdorner(); }
        }

        private void HideImageAdorner()
        {
            _imgAdorner.Visibility = Visibility.Collapsed;
            var host = _adornerRtb;
            _adornerImg = null;
            _adornerRtb = null;
            if (_cursorOwned && host is not null)
            {
                host.Cursor = null;
                _cursorOwned = false;
            }
        }

        private void Document_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            var rtb = sender as RichTextBox ?? Document;
            UpdateImageAdorner(rtb, e);
            if (_resizeActive && _resizeImage is not null)
            {
                var p = e.GetPosition(_resizeImage);
                double newW, newH;
                if (_resizeMode == "bottom")
                {
                    newH = Math.Clamp(_resizeStartH + (p.Y - _resizeGrab.Y), 16, 8192);
                    newW = newH * _resizeAspect;
                }
                else
                {
                    newW = Math.Clamp(_resizeStartW + (p.X - _resizeGrab.X), 16, 8192);
                    newH = newW / _resizeAspect;
                }
                _resizeImage.Width = newW;
                _resizeImage.Height = newH;
                e.Handled = true;
                return;
            }
            if (_dragUnit is null || _dragRtb is null) return;
            var pt = e.GetPosition(rtb);
            if (!_dragMoved)
            {
                if (Math.Abs(pt.X - _dragDownPt.X) < 4 && Math.Abs(pt.Y - _dragDownPt.Y) < 4)
                    return;
                _dragMoved = true;
                rtb.CaptureMouse();
                ShowDragGhost();
            }
            MoveDragGhost(pt);
            e.Handled = true;
        }

        private void Document_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            var rtb = sender as RichTextBox ?? Document;
            if (_resizeActive)
            {
                _resizeActive = false;
                var rr = _resizeRtb ?? rtb;
                _resizeRtb = null;
                if (rr.IsMouseCaptured) rr.ReleaseMouseCapture();
                _resizeImage = null;
                NoteSliceImageEdit(rr);
                e.Handled = true;
                return;
            }
            if (_dragUnit is null || _dragRtb is null) return;
            var dr = _dragRtb;
            var moved = _dragMoved;
            var pt = e.GetPosition(dr);
            if (moved) DropImageDrag(dr, pt);
            HideDragGhost();
            if (dr.IsMouseCaptured) dr.ReleaseMouseCapture();
            _dragUnit = null;
            _dragIsBlock = false;
            _dragPara = null;
            _dragImage = null;
            _dragRtb = null;
            _dragMoved = false;
            if (moved) e.Handled = true;
        }

        /// <summary>Slice-RTB image edits don't raise the main document's
        /// TextChanged — kick the merge timer so they reach the master doc.</summary>
        private void NoteSliceImageEdit(RichTextBox rtb)
        {
            if (ReferenceEquals(rtb, Document)) { SetDirty(true); return; }
            _pageEditTimer.Stop();
            _pageEditTimer.Start();
        }

        // ---------- Image drag-move drop ----------

        private void ShowDragGhost()
        {
            if (_dragGhost is not null || _dragImage is null) return;
            var w = _dragImage.ActualWidth > 0 ? _dragImage.ActualWidth : _dragImage.RenderSize.Width;
            var h = _dragImage.ActualHeight > 0 ? _dragImage.ActualHeight : _dragImage.RenderSize.Height;
            var c = SystemColors.HighlightColor;
            _dragGhost = new System.Windows.Shapes.Rectangle
            {
                Width = w,
                Height = h,
                Stroke = new SolidColorBrush(c),
                StrokeThickness = 1.5,
                Fill = new SolidColorBrush(Color.FromArgb(60, c.R, c.G, c.B)),
                IsHitTestVisible = false,
            };
            OverlayCanvas.Children.Add(_dragGhost);
        }

        private void MoveDragGhost(Point ptRtb)
        {
            if (_dragGhost is null || _dragRtb is null) return;
            var o = _dragRtb.TransformToVisual(OverlayCanvas).Transform(ptRtb);
            Canvas.SetLeft(_dragGhost, o.X - _dragGhost.Width / 2);
            Canvas.SetTop(_dragGhost, o.Y - _dragGhost.Height / 2);
        }

        private void HideDragGhost()
        {
            if (_dragGhost is null) return;
            OverlayCanvas.Children.Remove(_dragGhost);
            _dragGhost = null;
        }

        /// <summary>Esc during a drag abandons the move; the image never left
        /// its original position.</summary>
        private void CancelImageDrag()
        {
            HideDragGhost();
            if (_dragRtb?.IsMouseCaptured == true) _dragRtb.ReleaseMouseCapture();
            _dragUnit = null;
            _dragIsBlock = false;
            _dragPara = null;
            _dragImage = null;
            _dragRtb = null;
            _dragMoved = false;
        }

        /// <summary>The paragraph whose line is vertically nearest the point.</summary>
        private Paragraph? NearestParagraph(FlowDocument doc, Point pt)
        {
            Paragraph? best = null;
            var bestD = double.MaxValue;
            foreach (var p in BlockTree.AllParagraphs(doc))
            {
                var r = p.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                if (r.IsEmpty) continue;
                var d = Math.Abs(pt.Y - (r.Top + r.Height / 2));
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        /// <summary>Insertion pointer inside a paragraph nearest to x —
        /// before the first inline whose midpoint is right of the point.</summary>
        private static TextPointer PointerInParagraph(Paragraph para, double x)
        {
            foreach (var inline in para.Inlines)
            {
                var r = inline.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                if (r.IsEmpty) continue;
                if (x < (r.Left + r.Right) / 2) return inline.ContentStart;
            }
            return para.ContentEnd;
        }

        /// <summary>Move the dragged image unit to the drop point.</summary>
        private void DropImageDrag(RichTextBox rtb, Point pt)
        {
            var doc = rtb.Document;
            var para = NearestParagraph(doc, pt);
            if (para is null) return;

            if (_dragIsBlock && _dragUnit is BlockUIContainer buc)
            {
                var (srcColl, srcList) = SiblingSnapshot(buc);
                srcList.Remove(buc);
                WriteSiblings(srcColl, srcList);
                var (dstColl, dstList) = SiblingSnapshot(para);
                var idx = dstList.IndexOf(para);
                if (idx < 0)
                {
                    srcList.Add(buc);
                    WriteSiblings(srcColl, srcList);
                    return;
                }
                var r = para.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                var after = !r.IsEmpty && pt.Y > r.Top + r.Height / 2;
                dstList.Insert(after ? idx + 1 : idx, buc);
                WriteSiblings(dstColl, dstList);
            }
            else if (!_dragIsBlock && _dragUnit is InlineUIContainer c)
            {
                var pos = PointerInParagraph(para, pt.X);
                var srcPara = _dragPara ?? c.Parent as Paragraph;
                if (srcPara is not null) srcPara.Inlines.Remove(c);
                InsertInlineAtPointer(rtb, c, pos);
            }
            else return;

            if (ReferenceEquals(rtb, Document)) NoteStructureChanged();
            else NoteSliceImageEdit(rtb);
        }

        private void Document_SelectionChanged(object sender, RoutedEventArgs e)
        {
            if (_painterActive && !Document.Selection.IsEmpty)
            {
                ApplyFormatPainter();
                return; // formatting changed; SyncToolbar ran inside
            }
            SyncToolbar();
            NotifyCaretParagraph();
            if (_inspectorVisible) RefreshInspector();
            RefreshActiveStyleHighlight();
            UpdateMiniToolbar();
        }

        // ---------- Status ----------

        private void UpdateStatus()
        {
            PlaceholderText.Visibility = Visibility.Collapsed;
            _pageTimer.Stop();
            _pageTimer.Start();
            // Word/char/paragraph counts scan the whole document — debounce
            // so typing doesn't pay O(document) per keystroke.
            _statusTimer.Stop();
            _statusTimer.Start();
        }

        private void UpdateStatusCounts()
        {
            var text = new TextRange(Document.Document.ContentStart, Document.Document.ContentEnd).Text;
            var words = WordPattern.Matches(text).Count;
            var chars = text.TrimEnd('\r', '\n').Length;
            StatusText.Text = $"Words: {words}    Characters: {chars}    Paragraphs: {CountParagraphs()}";
        }

        /// <summary>Paragraph count for the status bar: all paragraphs minus a trailing empty one.</summary>
        private int CountParagraphs()
        {
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            if (paras.Count == 0) return 0;
            var last = paras[^1];
            var lastEmpty = !DocumentTextMap.EnumerateRuns(last.Inlines).Any(r => r.Text.Trim().Length > 0);
            return paras.Count - (lastEmpty ? 1 : 0);
        }

        private bool _pageView;
        private bool _navPane;
        private bool _gridlines;
        private bool _ruler;
        private bool _navBuilding;
        private string _navSignature = "";
        private int _rulerDragSide;

        // ---------- View options ----------

        /// <summary>Toggle the headings navigation pane.</summary>
        public void SetNavigationPane(bool on)
        {
            _navPane = on;
            NavPane.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on) RefreshNav();
        }

        /// <summary>Open the navigation pane and focus its search box (Find command).</summary>
        public void ShowNavigationPane()
        {
            SetNavigationPane(true);
            NavSearchBox.Focus();
            NavSearchBox.SelectAll();
        }

        /// <summary>Toggle table gridlines (borders) document-wide.</summary>
        public void SetGridlines(bool on)
        {
            _gridlines = on;
            ApplyGridlines();
        }

        /// <summary>Toggle the page ruler with draggable margin markers.</summary>
        public void SetRuler(bool on)
        {
            _ruler = on;
            Ruler.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on) DrawRuler();
        }

        public void SetPageView(bool on)
        {
            _pageView = on;
            _pageViewEditable = on;
            Document.Visibility = (on || _outlineView) ? Visibility.Collapsed : Visibility.Visible;
            PagePreview.Visibility = on && !_outlineView ? Visibility.Visible : Visibility.Collapsed;
            Ruler.Visibility = (on || _outlineView) || !_ruler ? Visibility.Collapsed : Visibility.Visible;
            if (_showMarks || _showBookmarks) RefreshMarks();
            if (on) UpdatePageCount();
            else
            {
                // Back in draft view the master RTB is visible again — expand
                // any \t chars that couldn't expand while it was collapsed.
                ScheduleExpandAllTabChars();
                if (_ruler && !_outlineView) DrawRuler();
            }
        }

        public bool IsPageView => _pageView;

        /// <summary>Show the document as a heading outline for restructuring.</summary>
        public void SetOutlineView(bool on)
        {
            _outlineView = on;
            OutlinePane.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            Document.Visibility = (on || _pageView) ? Visibility.Collapsed : Visibility.Visible;
            PagePreview.Visibility = _pageView && !on ? Visibility.Visible : Visibility.Collapsed;
            Ruler.Visibility = (on || _pageView) || !_ruler ? Visibility.Collapsed : Visibility.Visible;
            if (_showMarks || _showBookmarks) RefreshMarks();
            OutlineViewChanged?.Invoke(on);
            if (on) RefreshOutline();
            else if (_ruler && !_pageView) DrawRuler();
        }

        public bool IsOutlineView => _outlineView;

        private bool _webView;

        /// <summary>
        /// Web layout: continuous text at a modest inset, no page chrome —
        /// an approximation of how the document would flow in a browser.
        /// </summary>
        public void SetWebLayout(bool on)
        {
            if (_webView == on) return;
            _webView = on;
            Document.Padding = on ? new Thickness(24) : new Thickness(48, 24, 48, 24);
            if (on)
            {
                SetOutlineView(false);
                SetPageView(false);
            }
            else if (!_pageView && !_outlineView)
            {
                Document.Visibility = Visibility.Visible;
            }
        }

        public bool IsWebLayout => _webView;

        /// <summary>Focus mode: hide the editor's own status bar.</summary>
        public void SetFocusMode(bool on) =>
            EditorStatusBar.Visibility = on ? Visibility.Collapsed : Visibility.Visible;

        /// <summary>Side-to-side page movement in Print Layout.</summary>
        public void SetSidewaysPaging(bool on)
        {
            PagePreview.SidewaysPaging = on;
            if (_pageView) PagePreview.InvalidateVisual();
        }

        /// <summary>Zoom to fit a named region of the page (or percentage).</summary>
        public void ZoomToFit(string mode)
        {
            var docW = Document.Document.PageWidth > 0 ? Document.Document.PageWidth : 816;
            var docH = Document.Document.PageHeight > 0 ? Document.Document.PageHeight : 1056;
            var pad = Document.Document.PagePadding;
            var availW = EditorHost.ActualWidth;
            var availH = EditorHost.ActualHeight;
            if (availW <= 0 || availH <= 0) return;

            var z = mode switch
            {
                "pageWidth" => availW / docW,
                "textWidth" => availW / Math.Max(1, docW - pad.Left - pad.Right),
                "wholePage" => Math.Min(availW / docW, availH / docH),
                "onePage" => availH / docH,
                "twoPages" => availW / (docW * 2 + 28),
                _ => 1.0,
            };
            SetZoom(z);
        }

        // ---------- Formatting marks (show/hide ¶) ----------

        /// <summary>True when formatting marks (¶ · →) are overlaid on the draft view.</summary>
        public bool ShowFormattingMarks => _showMarks;

        public void SetShowMarks(bool on)
        {
            if (_showMarks == on) return;
            _showMarks = on;
            if (on) RefreshMarks();
            else ClearMarks();
            SyncToolbar();
        }

        /// <summary>Which mark kinds the ¶ overlay draws (spaces ·, tabs →).</summary>
        public void SetMarkKinds(bool spaces, bool tabs)
        {
            if (_showSpaceMarks == spaces && _showTabMarks == tabs) return;
            _showSpaceMarks = spaces;
            _showTabMarks = tabs;
            if (_showMarks || _showBookmarks) RefreshMarks();
        }

        /// <summary>Apply Options → Display/Advanced view settings.</summary>
        public void ApplyViewSettings(AppSettings s)
        {
            _showBookmarks = s.ShowBookmarks;
            PagePreview.ShowPageGaps = s.ShowWhiteSpaceBetweenPages;
            PagePreview.ShowBackgroundColors = s.ShowBackgroundColors;
            PagePreview.ShowLayoutGuides = s.ShowLayoutGuides;
            PagePreview.ShowFieldCodes = s.ShowFieldCodes;
            PagePreview.ShowTextBoundaries = s.ShowTextBoundaries;
            if (_pageView) UpdatePageCount();
            if (_showMarks || _showBookmarks) RefreshMarks();
            else ClearMarks();
            _imagePlaceholders = s.ShowImagePlaceholders;
            ApplyImagePlaceholders();
        }

        // ---------- Options → Display: image placeholders ----------

        private bool _imagePlaceholders;
        private const string ImagePhTag = "WFImgPH";

        /// <summary>
        /// Word's "show placeholders for images": swap each inline Image for a
        /// labeled box (the Image element is kept, just hidden).
        /// </summary>
        private void ApplyImagePlaceholders()
        {
            foreach (var para in BlockTree.AllParagraphs(Document.Document))
                foreach (var inline in para.Inlines)
                    WrapInlinePlaceholders(inline);
        }

        private void WrapInlinePlaceholders(Inline inline)
        {
            switch (inline)
            {
                case InlineUIContainer c:
                    if (c.Child is Image img)
                    {
                        var grid = new Grid();
                        var ph = new TextBlock
                        {
                            Text = "🖼 Picture",
                            Foreground = Brushes.Gray,
                            FontSize = 12,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                        };
                        grid.Children.Add(img);
                        grid.Children.Add(ph);
                        ph.Tag = ImagePhTag + "T";
                        grid.Tag = ImagePhTag;
                        img.Visibility = _imagePlaceholders ? Visibility.Collapsed : Visibility.Visible;
                        ph.Visibility = _imagePlaceholders ? Visibility.Visible : Visibility.Collapsed;
                        c.Child = grid;
                    }
                    else if (c.Child is Grid g)
                    {
                        if (g.Tag as string == ImagePhTag)
                        {
                            var inner = g.Children.OfType<Image>().FirstOrDefault();
                            var ph = g.Children.OfType<TextBlock>().FirstOrDefault(t => t.Tag as string == ImagePhTag + "T");
                            if (inner is not null && ph is not null)
                            {
                                inner.Visibility = _imagePlaceholders ? Visibility.Collapsed : Visibility.Visible;
                                ph.Visibility = _imagePlaceholders ? Visibility.Visible : Visibility.Collapsed;
                            }
                        }
                        else
                        {
                            // Picture content-control chrome: toggle its Image child.
                            var inner = g.Children.OfType<Image>().FirstOrDefault();
                            if (inner is not null)
                            {
                                var ph = g.Children.OfType<TextBlock>()
                                    .FirstOrDefault(t => t.Tag as string == ImagePhTag + "T");
                                if (ph is null)
                                {
                                    ph = new TextBlock
                                    {
                                        Text = "🖼 Picture",
                                        Foreground = Brushes.Gray,
                                        FontSize = 12,
                                        HorizontalAlignment = HorizontalAlignment.Center,
                                        VerticalAlignment = VerticalAlignment.Center,
                                        Tag = ImagePhTag + "T",
                                        IsHitTestVisible = false,
                                    };
                                    g.Children.Add(ph);
                                }
                                inner.Visibility = _imagePlaceholders ? Visibility.Collapsed : Visibility.Visible;
                                ph.Visibility = _imagePlaceholders ? Visibility.Visible : Visibility.Collapsed;
                            }
                        }
                    }
                    break;
                case Span span:
                    foreach (var child in span.Inlines) WrapInlinePlaceholders(child);
                    break;
            }
        }

        private void ClearMarks()
        {
            MarksCanvas.Children.Clear();
            MarksCanvas.Visibility = Visibility.Collapsed;
        }

        private ScrollViewer? FindDocScrollViewer()
        {
            if (_docScrollViewer is not null) return _docScrollViewer;
            _docScrollViewer = FindScrollViewer(Document);
            if (_docScrollViewer is not null)
                _docScrollViewer.ScrollChanged += (_, _) =>
                {
                    _marksTimer.Stop();
                    _marksTimer.Start();
                };
            return _docScrollViewer;
        }

        private static ScrollViewer? FindScrollViewer(DependencyObject root)
        {
            if (root is ScrollViewer sv) return sv;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var found = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
                if (found is not null) return found;
            }
            return null;
        }

        /// <summary>Redraw the ¶/·/→ overlay for the currently visible draft viewport.</summary>
        private void RefreshMarks()
        {
            if ((!_showMarks && !_showBookmarks) || _pageView || _outlineView || Document.Document is null)
            {
                ClearMarks();
                return;
            }
            var sv = FindDocScrollViewer();
            if (sv is null || sv.ViewportHeight <= 0)
            {
                ClearMarks();
                return;
            }

            var pad = Document.Padding;
            var visible = new Rect(
                sv.HorizontalOffset - pad.Left,
                sv.VerticalOffset - pad.Top,
                Math.Max(1, sv.ViewportWidth),
                Math.Max(1, sv.ViewportHeight));
            var marks = FormattingMarksService.Collect(
                Document.Document, visible,
                _showMarks && _showSpaceMarks, _showMarks && _showTabMarks,
                _showBookmarks ? _bookmarks : null,
                _showMarks);

            MarksCanvas.Children.Clear();
            if (marks.Count == 0)
            {
                MarksCanvas.Visibility = Visibility.Collapsed;
                return;
            }
            var brush = new SolidColorBrush(Color.FromRgb(0x99, 0x99, 0x99));
            brush.Freeze();
            foreach (var m in marks)
            {
                var tb = new TextBlock
                {
                    Text = m.Glyph,
                    FontSize = 10,
                    Foreground = brush,
                    IsHitTestVisible = false,
                };
                Canvas.SetLeft(tb, pad.Left + m.X - sv.HorizontalOffset);
                Canvas.SetTop(tb, pad.Top + m.Y - sv.VerticalOffset);
                MarksCanvas.Children.Add(tb);
            }
            MarksCanvas.Visibility = Visibility.Visible;
        }

        // ---------- Drop caps ----------

        /// <summary>True when the caret sits inside a drop-cap table.</summary>
        public bool CaretHasDropCap()
        {
            for (var d = Document.CaretPosition.Paragraph as DependencyObject;
                 d is not null; d = ParentOf(d))
            {
                if (d is Table t) return EditorTags.GetDropCap(t);
            }
            return false;
        }

        private static DependencyObject? ParentOf(DependencyObject d) => d switch
        {
            TextElement te => te.Parent,
            FrameworkElement fe => fe.Parent,
            _ => null,
        };

        /// <summary>
        /// Wrap the caret paragraph in a borderless two-cell table: a large
        /// initial letter on the left and the remaining text on the right.
        /// </summary>
        public bool ApplyDropCap()
        {
            var para = Document.CaretPosition.Paragraph;
            if (para is null || para.Parent is ListItem || EditorTags.GetStyleKey(para) is { } k && k.StartsWith("Heading"))
                return false;
            var text = new TextRange(para.ContentStart, para.ContentEnd).Text;
            var first = text.TrimStart().FirstOrDefault();
            if (first == '\0' || char.IsWhiteSpace(first)) return false;

            var bodySize = para.FontSize > 0 ? para.FontSize : Document.FontSize;
            var letterSize = bodySize * 3.2;

            var letterPara = new Paragraph(new Run(first.ToString())
            {
                FontSize = letterSize,
                FontWeight = FontWeights.Bold,
            }) { Margin = new Thickness(0) };
            var letterCell = new TableCell { Blocks = { letterPara } };

            var rest = text.TrimStart()[1..];
            var restPara = new Paragraph { Margin = para.Margin };
            CopyParaChrome(para, restPara);
            restPara.Inlines.Add(new Run(rest));
            var textCell = new TableCell { Blocks = { restPara } };

            var row = new TableRow { Cells = { letterCell, textCell } };
            var table = new Table
            {
                RowGroups = { new TableRowGroup { Rows = { row } } },
                CellSpacing = 0,
                Margin = para.Margin,
            };
            EditorTags.SetDropCap(table, true);

            var blocks = ParentBlocksOf(para);
            if (blocks is null) return false;
            var next = NextSibling(blocks, para);
            var prev = PrevSibling(blocks, para);
            blocks.Remove(para);
            if (next is not null) blocks.InsertBefore(next, table);
            else if (prev is not null) blocks.InsertAfter(prev, table);
            else blocks.Add(table);
            NoteStructureChanged();
            SyncToolbar();
            return true;
        }

        private static void CopyParaChrome(Paragraph src, Paragraph dst)
        {
            dst.FontFamily = src.FontFamily;
            dst.FontSize = src.FontSize;
            dst.FontStyle = src.FontStyle;
            dst.FontWeight = src.FontWeight;
            dst.Foreground = src.Foreground;
            dst.TextAlignment = src.TextAlignment;
            dst.LineHeight = src.LineHeight;
            dst.LineStackingStrategy = src.LineStackingStrategy;
        }

        private static Block? NextSibling(BlockCollection blocks, Block target)
        {
            var seen = false;
            foreach (var b in blocks)
            {
                if (seen) return b;
                if (ReferenceEquals(b, target)) seen = true;
            }
            return null;
        }

        private static Block? PrevSibling(BlockCollection blocks, Block target)
        {
            Block? prev = null;
            foreach (var b in blocks)
            {
                if (ReferenceEquals(b, target)) return prev;
                prev = b;
            }
            return null;
        }

        /// <summary>Remove the drop cap at the caret, restoring a plain paragraph.</summary>
        public bool RemoveDropCap()
        {
            for (var d = Document.CaretPosition.Paragraph as DependencyObject;
                 d is not null; d = ParentOf(d))
            {
                if (d is not Table table || !EditorTags.GetDropCap(table)) continue;
                var cell = table.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).LastOrDefault();
                var blocks = ParentBlocksOf(table);
                if (cell is null || blocks is null) return false;
                var cellBlocks = cell.Blocks.ToList();
                var prev = PrevSibling(blocks, table);
                var next = NextSibling(blocks, table);
                blocks.Remove(table);
                Block? anchor = prev;
                foreach (var b in cellBlocks)
                {
                    if (anchor is not null) { blocks.InsertAfter(anchor, b); anchor = b; }
                    else if (next is not null) { blocks.InsertBefore(next, b); }
                    else { blocks.Add(b); anchor = b; }
                }
                NoteStructureChanged();
                SyncToolbar();
                return true;
            }
            return false;
        }

        // ---------- Signature line ----------

        /// <summary>Insert a signature line (rule with × ends) plus caption at the caret.</summary>
        public void InsertSignatureLine()
        {
            var line = new Paragraph(new Run("×____________________________×"))
            {
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 24, 0, 0),
            };
            var caption = new Paragraph(new Run("Signature"))
            {
                TextAlignment = TextAlignment.Center,
                FontSize = 10,
                Foreground = Brushes.Gray,
                Margin = new Thickness(0, 2, 0, 12),
            };
            var caret = Document.CaretPosition;
            var para = caret.Paragraph;
            if (para is null)
            {
                Document.Document.Blocks.Add(line);
                Document.Document.Blocks.Add(caption);
                Document.CaretPosition = caption.ContentEnd;
            }
            else
            {
                var blocks = ParentBlocksOf(para);
                if (blocks is null) return;
                var tailText = new TextRange(caret, para.ContentEnd).Text;
                new TextRange(caret, para.ContentEnd).Text = "";

                blocks.InsertAfter(para, line);
                blocks.InsertAfter(line, caption);
                if (!string.IsNullOrWhiteSpace(tailText))
                {
                    var rest = new Paragraph { Margin = para.Margin };
                    CopyParaChrome(para, rest);
                    rest.Inlines.Add(new Run(tailText));
                    blocks.InsertAfter(caption, rest);
                }
                Document.CaretPosition = caption.ContentEnd;
            }
            NoteStructureChanged();
            SyncToolbar();
        }

        // ---------- WordArt ----------

        /// <summary>Insert styled display text as an inline graphic at the caret.</summary>
        public void InsertWordArt(string text, string preset)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var (size, brush, shadow, italic) = WordArtStyle(preset);
            var tb = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = FontWeights.Bold,
                FontStyle = italic ? FontStyles.Italic : FontStyles.Normal,
                Foreground = brush,
                Effect = shadow
                    ? new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = Colors.Black, Opacity = 0.4, BlurRadius = 6, ShadowDepth = 2,
                    }
                    : null,
            };
            var container = new InlineUIContainer(tb);
            InsertInlineAtCaret(container);
            NoteStructureChanged();
            SyncToolbar();
        }

        /// <summary>Custom WordArt with explicit size, colors and shadow.</summary>
        public void InsertCustomWordArt(string text, double size, string colorHex, bool shadow, bool italic)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var brush = ThemeService.ParseColor(colorHex) ?? Brushes.DarkSlateGray;
            var tb = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = FontWeights.Bold,
                FontStyle = italic ? FontStyles.Italic : FontStyles.Normal,
                Foreground = brush,
                Effect = shadow
                    ? new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = Colors.Black, Opacity = 0.4, BlurRadius = 6, ShadowDepth = 2,
                    }
                    : null,
            };
            InsertInlineAtCaret(new InlineUIContainer(tb));
            NoteStructureChanged();
            SyncToolbar();
        }

        private static (double Size, Brush Brush, bool Shadow, bool Italic) WordArtStyle(string preset) =>
            preset switch
            {
                "gradient-blue" => (40, GradientBrush("#1E62D0", "#7EC0EE"), true, false),
                "gradient-silver" => (40, GradientBrush("#8A8A8A", "#F2F2F2"), false, false),
                "gradient-gold" => (40, GradientBrush("#B8860B", "#F5D97A"), true, false),
                "gradient-purple" => (40, GradientBrush("#5B2C8A", "#C99BF0"), true, false),
                "gradient-red" => (40, GradientBrush("#A01818", "#F0907A"), true, false),
                "gradient-teal" => (40, GradientBrush("#0E6E6E", "#8FE3D4"), true, false),
                "solid-navy" => (36, Freeze(Brushes.Navy), true, false),
                "solid-crimson" => (36, Freeze(Brushes.Crimson), true, false),
                "solid-forest" => (36, Freeze(Brushes.ForestGreen), false, false),
                "outline" => (36, Brushes.White, true, false),
                "shadow-heavy" => (40, Freeze(new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33))), true, true),
                _ => (36, Freeze(new SolidColorBrush(Color.FromRgb(0x1F, 0x3B, 0x63))), true, false),
            };

        private static Brush GradientBrush(string a, string b)
        {
            var brush = new LinearGradientBrush(HexColor(a), HexColor(b), 90);
            brush.Freeze();
            return brush;
        }

        private static Color HexColor(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return Color.FromRgb(0x1F, 0x3B, 0x63); }
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }

        // ---------- Office Clipboard ----------

        /// <summary>Display name stamped onto clipboard entries (set by the host app).</summary>
        public string? ClipboardSourceName { get; set; }
        /// <summary>File path stamped onto clipboard entries (null until first save).</summary>
        public string? ClipboardSourcePath { get; set; }

        /// <summary>Paste a history entry at the caret (restores its RTF/text onto the clipboard first).</summary>
        public bool PasteClipboardItem(int index)
        {
            var item = OfficeClipboard.Items.ElementAtOrDefault(index);
            if (item is null || !OfficeClipboard.Restore(item)) return false;
            // Paste into whichever editor holds the caret — the focused body
            // editor in page view, or the last-focused one when the clipboard
            // pane stole focus. Document is collapsed in page view.
            var rtb = ActiveBodyEditor;
            rtb.Focus();
            rtb.Paste();
            return true;
        }

        /// <summary>Show or hide the Office Clipboard pane.</summary>
        public void SetClipboardPaneVisible(bool on)
        {
            ClipboardPane.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on) RefreshClipboardList();
        }

        /// <summary>Toggle the Office Clipboard pane (ribbon launcher).</summary>
        public void ToggleClipboardPane() =>
            SetClipboardPaneVisible(ClipboardPane.Visibility != Visibility.Visible);

        public bool IsClipboardPaneVisible => ClipboardPane.Visibility == Visibility.Visible;

        private void RefreshClipboardList()
        {
            ClipboardList.ItemsSource = null;
            ClipboardList.ItemsSource = OfficeClipboard.Items;
        }

        private void ClipboardPane_Closed(object sender, RoutedEventArgs e) =>
            SetClipboardPaneVisible(false);

        private void ClipboardClearAll_Click(object sender, RoutedEventArgs e) =>
            OfficeClipboard.Clear();

        private void ClipboardList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Single click pastes the entry, like Word's Office Clipboard.
            if (ClipboardList.SelectedItem is OfficeClipboardItem item)
            {
                var index = OfficeClipboard.Items.IndexOf(item);
                ClipboardList.SelectedItem = null;
                if (index >= 0) PasteClipboardItem(index);
            }
        }

        private void ClipboardList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Right-click selects the item under the cursor so the context
            // menu acts on it, not on whatever was previously selected.
            if (e.OriginalSource is DependencyObject src
                && ItemsControl.ContainerFromElement(ClipboardList, src) is ListBoxItem item
                && item.DataContext is OfficeClipboardItem)
                ClipboardList.SelectedItem = item.DataContext;
        }

        private void ClipboardItem_Paste_Click(object sender, RoutedEventArgs e)
        {
            if (ClipboardList.SelectedItem is OfficeClipboardItem item)
            {
                var index = OfficeClipboard.Items.IndexOf(item);
                if (index >= 0) PasteClipboardItem(index);
            }
        }

        private void ClipboardItem_Remove_Click(object sender, RoutedEventArgs e)
        {
            if (ClipboardList.SelectedItem is OfficeClipboardItem item)
                OfficeClipboard.RemoveAt(OfficeClipboard.Items.IndexOf(item));
        }

        /// <summary>Selected text for "Save Selection to Quick Part".</summary>
        public string GetSelectionPlainText() => Document.Selection.Text;

        /// <summary>True when the selection is non-empty.</summary>
        public bool HasSelection => !Document.Selection.IsEmpty;

        // ---------- Comments ----------

        private readonly HashSet<Paragraph> _commentParas = new();
        private static readonly SolidColorBrush CommentHighlight = CreateFrozenBrush(0xFF, 0xF2, 0xCC);

        /// <summary>Comment records stored in document metadata.</summary>
        public IReadOnlyList<CommentRecord> Comments => Metadata.Comments ?? (IReadOnlyList<CommentRecord>)Array.Empty<CommentRecord>();

        private List<CommentRecord> CommentList => Metadata.Comments ??= new List<CommentRecord>();

        /// <summary>Add a comment on the caret's paragraph. Returns the record index or -1.</summary>
        public int AddComment(string text, string? author = null)
        {
            var para = Document.CaretPosition.Paragraph;
            if (para is null) return -1;
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            var index = paras.IndexOf(para);
            if (index < 0) return -1;
            var record = new CommentRecord
            {
                ParagraphIndex = index,
                Author = string.IsNullOrWhiteSpace(author) ? Environment.UserName : author,
                Text = text,
                Timestamp = DateTimeOffset.Now,
            };
            CommentList.Add(record);
            RefreshCommentHighlights();
            SetDirty(true);
            return CommentList.Count - 1;
        }

        /// <summary>
        /// Add a comment anchored to an embedded object (image, etc.) via its
        /// stable ObjectId — survives paragraph edits that would break a
        /// paragraph-ordinal anchor.
        /// </summary>
        public int AddObjectComment(DependencyObject unit, string text, string? author = null)
        {
            var record = new CommentRecord
            {
                ParagraphIndex = -1,
                ObjectId = EditorTags.EnsureObjectId(unit),
                Author = string.IsNullOrWhiteSpace(author) ? Environment.UserName : author,
                Text = text,
                Timestamp = DateTimeOffset.Now,
            };
            CommentList.Add(record);
            RefreshCommentHighlights();
            SetDirty(true);
            return CommentList.Count - 1;
        }

        /// <summary>Map object ids → (container, nearest paragraph) for comment anchors.</summary>
        private Dictionary<string, (DependencyObject Unit, Paragraph? Para)> ObjectUnitMap()
        {
            var map = new Dictionary<string, (DependencyObject Unit, Paragraph? Para)>();
            Paragraph? NearestPara(Block block)
            {
                var (_, list) = SiblingSnapshot(block);
                return list.OfType<Paragraph>().FirstOrDefault();
            }
            foreach (var p in BlockTree.AllParagraphs(Document.Document))
                foreach (var inline in p.Inlines) WalkTop(p, inline, map);
            foreach (var buc in AllBlockUIContainers(Document.Document.Blocks))
            {
                var id = EditorTags.GetObjectId(buc);
                if (id is not null) map[id] = (buc, NearestPara(buc));
            }
            foreach (var t in AllTablesDeep(Document.Document.Blocks))
            {
                var id = EditorTags.GetObjectId(t);
                if (id is not null) map[id] = (t, NearestPara(t));
            }
            return map;

            static void WalkTop(Paragraph p, Inline inline,
                Dictionary<string, (DependencyObject, Paragraph?)> map)
            {
                if (inline is InlineUIContainer c)
                {
                    var id = EditorTags.GetObjectId(c);
                    if (id is not null) map[id] = (c, p);
                }
                else if (inline is Span s)
                    foreach (var child in s.Inlines) WalkTop(p, child, map);
                else if (inline is Hyperlink h)
                    foreach (var child in h.Inlines) WalkTop(p, child, map);
            }
        }

        /// <summary>Effective paragraph ordinal for a comment (object anchors resolve via ObjectId).</summary>
        private int EffectiveCommentParagraph(CommentRecord c,
            Dictionary<string, (DependencyObject Unit, Paragraph? Para)>? map = null)
        {
            if (c.ObjectId is null) return c.ParagraphIndex;
            map ??= ObjectUnitMap();
            if (!map.TryGetValue(c.ObjectId, out var found) || found.Para is null) return -1;
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            return paras.IndexOf(found.Para);
        }

        /// <summary>Remove the comment at the given record index.</summary>
        public void RemoveComment(int index)
        {
            if (index < 0 || index >= CommentList.Count) return;
            CommentList.RemoveAt(index);
            RefreshCommentHighlights();
            SetDirty(true);
        }

        /// <summary>Remove the comment anchored at the caret's paragraph, if any.</summary>
        public void RemoveCommentAtCaret()
        {
            var para = Document.CaretPosition.Paragraph;
            if (para is null) return;
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            var index = paras.IndexOf(para);
            var recIndex = CommentList.FindIndex(c => c.ParagraphIndex == index);
            if (recIndex >= 0) RemoveComment(recIndex);
        }

        /// <summary>Move the caret to the next/previous commented paragraph.</summary>
        public bool NavigateComment(bool forward)
        {
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            var caretIndex = Document.CaretPosition.Paragraph is { } p ? paras.IndexOf(p) : -1;
            var objMap = CommentList.Any(c => c.ObjectId is not null) ? ObjectUnitMap() : null;
            var ordered = CommentList
                .Select(c => EffectiveCommentParagraph(c, objMap))
                .Where(i => i >= 0 && i < paras.Count)
                .Distinct()
                .OrderBy(i => i)
                .ToList();
            if (ordered.Count == 0) return false;
            int target;
            if (forward)
                target = ordered.FirstOrDefault(i => i > caretIndex, ordered[0]);
            else
                target = ordered.LastOrDefault(i => i < caretIndex, ordered[^1]);
            if (target < 0 || target >= paras.Count) return false;
            var tp = paras[target];
            Document.CaretPosition = tp.ContentStart;
            tp.BringIntoView();
            return true;
        }

        /// <summary>Re-apply comment highlights from metadata (indices may have shifted).</summary>
        private void RefreshCommentHighlights()
        {
            foreach (var p in _commentParas) p.ClearValue(TextElement.BackgroundProperty);
            _commentParas.Clear();
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            var objMap = CommentList.Any(c => c.ObjectId is not null) ? ObjectUnitMap() : null;
            foreach (var c in CommentList)
            {
                var pi = EffectiveCommentParagraph(c, objMap);
                if (pi < 0 || pi >= paras.Count) continue;
                var p = paras[pi];
                p.SetValue(TextElement.BackgroundProperty, CommentHighlight);
                _commentParas.Add(p);
            }
        }

        /// <summary>All comment texts for a "show comments" summary.</summary>
        public string CommentsSummary()
        {
            if (CommentList.Count == 0) return "No comments.";
            return string.Join("\n", CommentList.Select((c, i) =>
                $"[{i + 1}] {c.Author}: {c.Text}"));
        }

        // ---------- Track changes (baseline diff) ----------

        private FlowDocument? _trackBaseline;
        private bool _tracking;

        /// <summary>True while track-changes baseline capture is active.</summary>
        public bool IsTrackingChanges => _tracking;

        /// <summary>
        /// Toggle change tracking. Turning on snapshots the document; edits
        /// proceed normally and Accept/Reject compare against the snapshot.
        /// </summary>
        public void SetTrackChanges(bool on)
        {
            if (on == _tracking) return;
            _tracking = on;
            _trackBaseline = on ? DocumentCopier.Copy(Document.Document) : null;
            RefreshTrackMarkup();
            SyncToolbar();
        }

        /// <summary>(added, removed, modified) paragraph counts vs the baseline.</summary>
        public (int Added, int Removed, int Modified) TrackedChangesSummary()
        {
            if (!_tracking || _trackBaseline is null) return (0, 0, 0);
            var before = ParagraphTexts(_trackBaseline).ToList();
            var after = ParagraphTexts(Document.Document).ToList();
            // LCS-free approximation: multiset diff by text.
            var remaining = new Dictionary<string, int>();
            foreach (var t in before) remaining[t] = remaining.GetValueOrDefault(t) + 1;
            var added = 0;
            foreach (var t in after)
            {
                if (remaining.TryGetValue(t, out var n) && n > 0) remaining[t] = n - 1;
                else added++;
            }
            var removed = remaining.Values.Sum();
            return (added, removed, 0);
        }

        private static IEnumerable<string> ParagraphTexts(FlowDocument doc) =>
            BlockTree.AllParagraphs(doc).Select(p => PlainText(p));

        /// <summary>Accept all changes: the current document becomes the new baseline.</summary>
        public void AcceptAllChanges()
        {
            if (!_tracking) return;
            _trackBaseline = DocumentCopier.Copy(Document.Document);
            SetDirty(true);
        }

        /// <summary>Reject all changes: restore the document to the tracking baseline.</summary>
        public void RejectAllChanges()
        {
            if (!_tracking || _trackBaseline is null) return;
            var restore = DocumentCopier.Copy(_trackBaseline);
            _suspendDirty = true;
            try
            {
                Document.Document.Blocks.Clear();
                foreach (var b in restore.Blocks) Document.Document.Blocks.Add(b);
                Document.Document.PageWidth = restore.PageWidth;
                Document.Document.PageHeight = restore.PageHeight;
                Document.Document.PagePadding = restore.PagePadding;
            }
            finally { _suspendDirty = false; }
            RefreshCommentHighlights();
            NoteStructureChanged();
            SyncToolbar();
            SetDirty(true);
        }

        // ---------- Review pane (spelling, grammar, comments, track changes, accessibility) ----------

        private enum ReviewMode { Spelling, Grammar, Comments, Track, Accessibility, Code }

        private sealed class ReviewItem
        {
            public required string Text { get; init; }
            public Paragraph? Paragraph { get; init; }
            public TextPointer? Start { get; init; }
            public TextPointer? End { get; init; }
            public string Word { get; init; } = "";
            public List<string> Suggestions { get; init; } = new();
            public int CommentIndex { get; init; } = -1;
            public bool CommentResolved { get; init; }
            public bool CommentIsObject { get; init; }
            public int GlobalOffset { get; init; } = -1;
            /// <summary>Set for code-check findings: the block and 1-based line to jump to.</summary>
            public CodeBlockControl? CodeBlock { get; init; }
            public int CodeLine { get; init; }
            public override string ToString() => Text;
        }

        private ReviewMode _reviewMode = ReviewMode.Spelling;
        private List<ReviewItem>? _reviewItems;
        private RoutedEventHandler? _reviewActionA;
        private bool _reviewPaneOpen;
        private readonly List<Paragraph> _trackMarkupParas = new();
        private bool _trackMarkupVisible = true;
        private SpeechSynthesizer? _speaker;

        /// <summary>Open the review pane on the given mode.</summary>
        public void OpenReviewPane(string mode)
        {
            _reviewMode = mode switch
            {
                "grammar" => ReviewMode.Grammar,
                "comments" => ReviewMode.Comments,
                "track" => ReviewMode.Track,
                "access" => ReviewMode.Accessibility,
                "code" => ReviewMode.Code,
                _ => ReviewMode.Spelling,
            };
            if (_reviewMode == ReviewMode.Grammar) RequestGrammarCheck();
            ReviewModeBox.SelectedIndex = _reviewMode switch
            {
                ReviewMode.Grammar => 1,
                ReviewMode.Comments => 2,
                ReviewMode.Track => 3,
                ReviewMode.Accessibility => 4,
                ReviewMode.Code => 5,
                _ => 0,
            };
            OutlinePane.Visibility = Visibility.Collapsed;
            _reviewPaneOpen = true;
            ReviewPane.Visibility = Visibility.Visible;
            CommentFilterBox.Visibility = _reviewMode == ReviewMode.Comments
                ? Visibility.Visible : Visibility.Collapsed;
            RefreshReviewPane();
        }

        public void CloseReviewPane()
        {
            _reviewPaneOpen = false;
            ReviewPane.Visibility = Visibility.Collapsed;
        }

        public bool IsReviewPaneOpen => _reviewPaneOpen;

        private void ReviewMode_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!_reviewPaneOpen || ReviewModeBox.SelectedItem is not ComboBoxItem item) return;
            _reviewMode = (item.Tag as string) switch
            {
                "grammar" => ReviewMode.Grammar,
                "comments" => ReviewMode.Comments,
                "track" => ReviewMode.Track,
                "access" => ReviewMode.Accessibility,
                "code" => ReviewMode.Code,
                _ => ReviewMode.Spelling,
            };
            CommentFilterBox.Visibility = _reviewMode == ReviewMode.Comments
                ? Visibility.Visible : Visibility.Collapsed;
            RefreshReviewPane();
        }

        private void CommentFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_reviewMode == ReviewMode.Comments) RefreshReviewPane();
        }

        private void ReviewRefresh_Click(object sender, RoutedEventArgs e) => RefreshReviewPane();
        private void ReviewClose_Click(object sender, RoutedEventArgs e) => CloseReviewPane();

        private void RefreshReviewPane()
        {
            if (!_reviewPaneOpen) return;
            if (_reviewMode == ReviewMode.Track) RefreshTrackMarkup();
            _reviewItems = _reviewMode switch
            {
                ReviewMode.Grammar => CollectGrammarItems(),
                ReviewMode.Comments => CollectCommentItems(),
                ReviewMode.Track => CollectTrackItems(),
                ReviewMode.Accessibility => CollectAccessibilityItems(),
                ReviewMode.Code => CollectCodeItems(),
                _ => CollectSpellingItems(),
            };
            if (_reviewMode == ReviewMode.Comments && _reviewItems is { } commentItems
                && CommentFilterBox.SelectedItem is ComboBoxItem filter)
            {
                _reviewItems = filter.Tag as string switch
                {
                    "objects" => commentItems.Where(i => i.CommentIsObject).ToList(),
                    "text" => commentItems.Where(i => !i.CommentIsObject).ToList(),
                    _ => commentItems,
                };
            }
            ReviewList.ItemsSource = _reviewItems;
            ConfigureReviewButtons();
        }

        private ReviewItem? SelectedReviewItem =>
            ReviewList.SelectedItem as ReviewItem;

        private void ReviewList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SelectedReviewItem is { } item) GoToReviewItem(item);
            ConfigureReviewButtons();
        }

        private void ReviewList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (SelectedReviewItem is null) return;
            _reviewActionA?.Invoke(ReviewBtnA, e);
        }

        private void GoToReviewItem(ReviewItem item)
        {
            try
            {
                if (item.CodeBlock is { } cb)
                {
                    cb.BringIntoView();
                    cb.RevealLine(item.CodeLine);
                    return;
                }
                if (item.Start is { } s) Document.CaretPosition = s;
                else if (item.Paragraph is { } p) Document.CaretPosition = p.ContentStart;
                (item.Paragraph ?? item.Start?.Paragraph)?.BringIntoView();
            }
            catch { }
        }

        private void ConfigureReviewButtons()
        {
            var buttons = new[] { ReviewBtnA, ReviewBtnB, ReviewBtnC, ReviewBtnD };
            foreach (var b in buttons) { b.Visibility = Visibility.Collapsed; b.Content = ""; }
            switch (_reviewMode)
            {
                case ReviewMode.Spelling:
                    Show(ReviewBtnA, "Change", ReviewChange_Click, enabled: SelectedHasSuggestions());
                    Show(ReviewBtnB, "Ignore", ReviewIgnore_Click);
                    Show(ReviewBtnC, "Add to Dict", ReviewAddDict_Click);
                    break;
                case ReviewMode.Grammar:
                    Show(ReviewBtnA, "Replace", ReviewReplaceGrammar_Click, enabled: SelectedHasReplacements());
                    break;
                case ReviewMode.Comments:
                    Show(ReviewBtnA, "Delete", ReviewDeleteComment_Click);
                    Show(ReviewBtnB, SelectedReviewItem is { CommentIndex: >= 0, CommentResolved: true }
                        ? "Reopen" : "Resolve", ReviewResolveComment_Click);
                    break;
                case ReviewMode.Track:
                    Show(ReviewBtnA, "Accept All", ReviewAcceptAll_Click);
                    Show(ReviewBtnB, "Reject All", ReviewRejectAll_Click);
                    break;
                case ReviewMode.Accessibility:
                case ReviewMode.Code:
                    Show(ReviewBtnA, "Go To", (_, _) => { if (SelectedReviewItem is { } i) GoToReviewItem(i); });
                    break;
            }
            void Show(Button b, string label, RoutedEventHandler handler, bool enabled = true)
            {
                b.Content = label; b.IsEnabled = enabled;
                b.Click -= handler; b.Click += handler;
                if (ReferenceEquals(b, ReviewBtnA)) _reviewActionA = handler;
                b.Visibility = Visibility.Visible;
            }
        }

        private bool SelectedHasSuggestions() =>
            SelectedReviewItem?.Suggestions.Count > 0;

        private bool SelectedHasReplacements() =>
            _reviewMode == ReviewMode.Grammar && SelectedReviewItem is { } i &&
            _grammarIssues?.Any(g => g.Offset == i.GlobalOffset && g.Replacements.Count > 0) == true;

        // ---------- pane data collectors ----------

        /// <summary>Every CodeBlockControl in the document (same walk as HookCodeBlockEvents).</summary>
        private IEnumerable<CodeBlockControl> EnumerateCodeBlocks()
        {
            IEnumerable<CodeBlockControl> Walk(IEnumerable<Block> blocks)
            {
                foreach (var b in blocks)
                {
                    if (b is BlockUIContainer { Child: CodeBlockControl c })
                        yield return c;
                    else if (b is Section s)
                        foreach (var x in Walk(s.Blocks)) yield return x;
                    else if (b is List l)
                        foreach (var i in l.ListItems)
                            foreach (var x in Walk(i.Blocks)) yield return x;
                }
            }
            return Walk(Document.Document.Blocks);
        }

        private List<ReviewItem> CollectCodeItems()
        {
            var items = new List<ReviewItem>();
            var blockNo = 0;
            foreach (var block in EnumerateCodeBlocks())
            {
                blockNo++;
                var lang = block.LanguageId;
                var caption = $"Block {blockNo} ({lang})";
                var diags = CodeCheckService.Check(lang, block.Text);
                block.SetDiagnostics(diags);
                foreach (var d in diags)
                {
                    var sev = d.Severity == "error" ? "✕" : "⚠";
                    items.Add(new ReviewItem
                    {
                        Text = $"{sev} {caption} — line {d.Line}:{d.Column}  {d.Message}",
                        CodeBlock = block,
                        CodeLine = d.Line,
                    });
                }
            }
            if (items.Count == 0 && blockNo > 0)
                items.Add(new ReviewItem { Text = $"No issues found in {blockNo} code block{(blockNo == 1 ? "" : "s")}." });
            return items;
        }

        private List<ReviewItem> CollectSpellingItems()
        {
            var items = new List<ReviewItem>();
            var checker = SpellCheckService.Instance;
            if (!checker.IsAvailable) return items;

            foreach (var run in DocumentTextMap.EnumerateRuns(Document.Document))
            {
                var text = run.Text;
                if (string.IsNullOrEmpty(text)) continue;
                foreach (Match m in ProofWordPattern.Matches(text))
                {
                    var word = m.Value;
                    if (word.Length < 2 || word.Any(char.IsDigit)) continue;
                    if (word.All(c => !char.IsLetter(c) || char.IsUpper(c))) continue;
                    if (IsKnownWord(word)) continue;
                    var s = run.ContentStart.GetPositionAtOffset(m.Index);
                    var e = run.ContentStart.GetPositionAtOffset(m.Index + m.Length);
                    if (s is null || e is null) continue;
                    items.Add(new ReviewItem
                    {
                        Text = $"{word}  —  {string.Join(", ", checker.Suggest(word).Take(4))}",
                        Word = word,
                        Start = s, End = e,
                        Paragraph = s.Paragraph,
                        Suggestions = checker.Suggest(word),
                    });
                }
            }
            return items;
        }

        private List<ReviewItem> CollectGrammarItems()
        {
            var items = new List<ReviewItem>();
            if (_grammarIssues is null || _grammarIssues.Count == 0) return items;
            DocumentTextMap? map;
            try { map = DocumentTextMap.Build(Document.Document); }
            catch { return items; }
            if (!string.Equals(map.Text, _grammarCheckedText, StringComparison.Ordinal)) return items;

            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            foreach (var issue in _grammarIssues)
            {
                var range = map.RangeForSpan(issue.Offset, issue.Length);
                if (range is null) continue;
                var excerpt = issue.Offset >= 0 && issue.Offset + issue.Length <= map.Text.Length
                    ? map.Text.Substring(issue.Offset, Math.Min(issue.Length, 60)) : "";
                var msg = issue.ShortMessage ?? issue.Message ?? "Grammar issue";
                items.Add(new ReviewItem
                {
                    Text = $"{msg}  —  \"{excerpt}\"",
                    Start = range.Start, End = range.End,
                    Paragraph = range.Start.Paragraph,
                    Suggestions = issue.Replacements,
                    GlobalOffset = issue.Offset,
                });
            }
            return items;
        }

        /// <summary>
        /// Build a plain-text review log of all comments (resolved marked),
        /// for the spec's standalone unresolved-comments export.
        /// </summary>
        public string ExportCommentsLog()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("WriterForge comment log");
            sb.AppendLine($"Exported: {DateTimeOffset.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine();
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            var objMap = CommentList.Any(c => c.ObjectId is not null) ? ObjectUnitMap() : null;
            var unresolved = 0;
            foreach (var c in CommentList)
            {
                if (!c.Resolved) unresolved++;
                var pi = EffectiveCommentParagraph(c, objMap);
                var anchor = "";
                if (c.ObjectId is not null)
                {
                    anchor = objMap is not null && objMap.TryGetValue(c.ObjectId, out var u)
                        ? (EditorTags.GetObjectAltText(u.Unit) ?? "object") : "object";
                    anchor = $"[{anchor}]";
                }
                else if (pi >= 0 && pi < paras.Count)
                {
                    var t = PlainText(paras[pi]).Trim();
                    if (t.Length > 60) t = t[..60] + "…";
                    anchor = $"[{t}]";
                }
                var when = c.Timestamp?.ToString("yyyy-MM-dd HH:mm") ?? "";
                sb.AppendLine($"{(c.Resolved ? "[resolved] " : "[open]     ")}{c.Author} {when} {anchor}");
                sb.AppendLine($"    {c.Text}");
                sb.AppendLine();
            }
            sb.AppendLine($"{CommentList.Count} comment(s), {unresolved} unresolved.");
            return sb.ToString();
        }

        private List<ReviewItem> CollectCommentItems()
        {
            var items = new List<ReviewItem>();
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            var objMap = CommentList.Any(c => c.ObjectId is not null) ? ObjectUnitMap() : null;
            for (var i = 0; i < CommentList.Count; i++)
            {
                var c = CommentList[i];
                var pi = EffectiveCommentParagraph(c, objMap);
                var para = pi >= 0 && pi < paras.Count ? paras[pi] : null;
                string preview;
                if (c.ObjectId is not null)
                {
                    preview = objMap is not null && objMap.TryGetValue(c.ObjectId, out var u)
                        ? (EditorTags.GetObjectAltText(u.Unit) ?? "object")
                        : "object";
                }
                else
                {
                    preview = para is null ? "" : PlainText(para).Trim();
                }
                if (preview.Length > 60) preview = preview[..60] + "…";
                var when = c.Timestamp?.ToString("MMM d") ?? "";
                items.Add(new ReviewItem
                {
                    Text = $"{(c.Resolved ? "✓ " : "")}{c.Author}{(when.Length > 0 ? $" ({when})" : "")}: {c.Text}   ({preview})",
                    Paragraph = para,
                    CommentIndex = i,
                    CommentResolved = c.Resolved,
                    CommentIsObject = c.ObjectId is not null,
                });
            }
            return items;
        }

        private List<ReviewItem> CollectTrackItems()
        {
            var items = new List<ReviewItem>();
            if (!_tracking || _trackBaseline is null)
            {
                items.Add(new ReviewItem { Text = "Track Changes is off — enable it on the Review tab." });
                return items;
            }
            var before = ParagraphTexts(_trackBaseline)
                .GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
            var afterParas = BlockTree.AllParagraphs(Document.Document).ToList();
            var added = 0;
            foreach (var p in afterParas)
            {
                var t = PlainText(p);
                if (before.TryGetValue(t, out var n) && n > 0) before[t] = n - 1;
                else
                {
                    added++;
                    var preview = t.Trim();
                    if (preview.Length > 60) preview = preview[..60] + "…";
                    items.Add(new ReviewItem
                    {
                        Text = $"Added: \"{preview}\"",
                        Paragraph = p,
                    });
                }
            }
            var removed = before.Values.Sum();
            items.Insert(0, new ReviewItem
            {
                Text = $"{added} added, {removed} removed vs baseline",
            });
            return items;
        }

        private List<ReviewItem> CollectAccessibilityItems()
        {
            var items = new List<ReviewItem>();
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            var prevLevel = 0;
            foreach (var p in paras)
            {
                var level = StyleKeys.HeadingLevel(EditorTags.GetStyleKey(p));
                if (level == 0) continue;
                if (prevLevel > 0 && level > prevLevel + 1)
                {
                    var t = PlainText(p).Trim();
                    items.Add(new ReviewItem
                    {
                        Text = $"Heading level skips from H{prevLevel} to H{level}: \"{(t.Length > 50 ? t[..50] + "…" : t)}\"",
                        Paragraph = p,
                    });
                }
                prevLevel = level;
            }
            var objectCount = 0;
            void CheckObject(DependencyObject unit, string kind, Paragraph? para)
            {
                objectCount++;
                var alt = EditorTags.GetObjectAltText(unit);
                if (EditorTags.GetObjectDecorative(unit) || !string.IsNullOrWhiteSpace(alt))
                    return;
                items.Add(new ReviewItem
                {
                    Text = $"{kind} has no alt text (screen readers cannot describe it)",
                    Paragraph = para,
                });
            }
            foreach (var inline in BlockTree.AllInlines(Document.Document))
            {
                if (inline is InlineUIContainer c && c.Child is System.Windows.Controls.Image)
                    CheckObject(c, "Image", c.Parent as Paragraph ?? FindAncestorParagraph(c));
            }
            foreach (var buc in DocumentObjects())
            {
                var kind = buc.Child switch
                {
                    CodeBlockControl => "Code block",
                    DirectoryTreeControl => "Directory tree",
                    _ => FindDescendant<System.Windows.Controls.Image>(buc.Child as DependencyObject) is not null
                        ? "Image" : null,
                };
                if (kind is not null) CheckObject(buc, kind, null);
            }
            foreach (var t in AllTablesDeep(Document.Document.Blocks))
            {
                objectCount++;
                var alt = EditorTags.GetObjectAltText(t);
                if (EditorTags.GetObjectDecorative(t) || !string.IsNullOrWhiteSpace(alt)) continue;
                items.Add(new ReviewItem
                {
                    Text = "Table has no alt text (screen readers cannot describe it)",
                });
            }
            if (items.Count == 0 && objectCount == 0)
                items.Add(new ReviewItem { Text = "No accessibility issues found." });
            return items;
        }

        private static Paragraph? FindAncestorParagraph(Inline inline)
        {
            for (DependencyObject? cur = inline.Parent; cur is not null;)
            {
                if (cur is Paragraph p) return p;
                cur = cur is FrameworkContentElement fce ? fce.Parent : LogicalTreeHelper.GetParent(cur);
            }
            return null;
        }

        // ---------- pane actions ----------

        private void ReviewChange_Click(object sender, RoutedEventArgs e)
        {
            var item = SelectedReviewItem;
            if (item is null || item.Suggestions.Count == 0 || item.Start is null || item.End is null) return;
            var range = new TextRange(item.Start, item.End);
            range.Text = item.Suggestions[0];
            _knownWords.Remove(item.Word);
            _unknownWords.Remove(item.Word);
            RefreshReviewPane();
            ResetProofing();
        }

        private void ReviewIgnore_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedReviewItem is { Word.Length: > 0 } item)
            {
                SpellCheckService.Instance.Ignore(item.Word);
                _knownWords.Remove(item.Word);
                _unknownWords.Remove(item.Word);
                RefreshReviewPane();
                ResetProofing();
            }
        }

        private void ReviewAddDict_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedReviewItem is { Word.Length: > 0 } item)
            {
                SpellCheckService.Instance.AddToDictionary(item.Word);
                _knownWords.Remove(item.Word);
                _unknownWords.Remove(item.Word);
                RefreshReviewPane();
                ResetProofing();
            }
        }

        private void ReviewReplaceGrammar_Click(object sender, RoutedEventArgs e)
        {
            var item = SelectedReviewItem;
            if (item is null || item.Start is null || item.End is null) return;
            var issue = _grammarIssues?.FirstOrDefault(g => g.Offset == item.GlobalOffset);
            if (issue is null || issue.Replacements.Count == 0) return;
            new TextRange(item.Start, item.End).Text = issue.Replacements[0];
            RefreshReviewPane();
            ResetProofing();
        }

        private void ReviewDeleteComment_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedReviewItem is { CommentIndex: >= 0 } item)
            {
                RemoveComment(item.CommentIndex);
                RefreshReviewPane();
            }
        }

        /// <summary>Toggle the resolved flag on a comment record.</summary>
        public void ToggleCommentResolved(int index)
        {
            if (index < 0 || index >= CommentList.Count) return;
            CommentList[index].Resolved = !CommentList[index].Resolved;
            SetDirty(true);
            RefreshReviewPane();
        }

        private void ReviewResolveComment_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedReviewItem is { CommentIndex: >= 0 } item)
                ToggleCommentResolved(item.CommentIndex);
        }

        private void ReviewAcceptAll_Click(object sender, RoutedEventArgs e) => AcceptAllChanges();
        private void ReviewRejectAll_Click(object sender, RoutedEventArgs e) => RejectAllChanges();

        // ---------- track-changes markup ----------

        /// <summary>Show/hide green highlighting of paragraphs added since tracking began.</summary>
        public void SetTrackMarkupVisible(bool visible)
        {
            _trackMarkupVisible = visible;
            RefreshTrackMarkup();
        }

        private void RefreshTrackMarkup()
        {
            foreach (var p in _trackMarkupParas) p.ClearValue(TextElement.BackgroundProperty);
            _trackMarkupParas.Clear();
            if (!_tracking || _trackBaseline is null || !_trackMarkupVisible) return;

            var before = ParagraphTexts(_trackBaseline)
                .GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
            var addedBrush = CreateFrozenBrush(0xE6, 0xF4, 0xEA); // light green
            foreach (var p in BlockTree.AllParagraphs(Document.Document))
            {
                var t = PlainText(p);
                if (before.TryGetValue(t, out var n) && n > 0) before[t] = n - 1;
                else
                {
                    p.SetValue(TextElement.BackgroundProperty, addedBrush);
                    _trackMarkupParas.Add(p);
                }
            }
        }

        // ---------- Read Aloud ----------

        /// <summary>Speak the selection (or whole document) via SAPI. Call again to stop.</summary>
        public void ToggleReadAloud()
        {
            _speaker ??= new SpeechSynthesizer();
            if (_speaker.State == SynthesizerState.Speaking)
            {
                _speaker.SpeakAsyncCancelAll();
                return;
            }
            var text = !Document.Selection.IsEmpty
                ? Document.Selection.Text
                : string.Join(" ", BlockTree.AllParagraphs(Document.Document).Select(PlainText));
            if (string.IsNullOrWhiteSpace(text)) return;
            _speaker.SpeakAsync(text);
        }

        // ---------- Compare documents ----------

        /// <summary>
        /// Compare the current document against another file (.wforge/.docx/.rtf/.txt)
        /// and show a paragraph-level diff (deletions struck through, insertions
        /// in green) in a dialog.
        /// </summary>
        public void CompareDocument(string path)
        {
            FlowDocument other;
            try
            {
                other = LoadComparisonDocument(path);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Could not open comparison file:\n{ex.Message}",
                    "Compare", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var diff = BuildComparison(other);
            new Windows.CompareWindow(diff, Path.GetFileName(path)) { Owner = Window.GetWindow(this) }.ShowDialog();
        }

        private static FlowDocument LoadComparisonDocument(string path)
        {
            if (path.EndsWith(".wforge", StringComparison.OrdinalIgnoreCase))
                return WforgePackage.Load(path).Document;
            if (path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
                return DocxService.Import(path);
            if (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase))
                return MarkdownService.Import(File.ReadAllText(path));
            var doc = new FlowDocument();
            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            var format = path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                ? DataFormats.Text : DataFormats.Rtf;
            using var stream = File.OpenRead(path);
            range.Load(stream, format);
            return doc;
        }

        /// <summary>LCS paragraph diff: equal / deleted / inserted runs.</summary>
        private FlowDocument BuildComparison(FlowDocument other)
        {
            var a = BlockTree.AllParagraphs(Document.Document).Select(PlainText).ToList();
            var b = BlockTree.AllParagraphs(other).Select(PlainText).ToList();

            // LCS lengths table.
            var n = a.Count; var m = b.Count;
            var dp = new int[n + 1, m + 1];
            for (var i = n - 1; i >= 0; i--)
            for (var j = m - 1; j >= 0; j--)
                dp[i, j] = a[i] == b[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);

            var result = new FlowDocument { PagePadding = new Thickness(48) };
            result.Blocks.Add(new Paragraph(new Run($"Comparison with other document — {n} vs {m} paragraphs")
            { FontWeight = FontWeights.Bold, FontSize = 14 }));

            var i2 = 0; var j2 = 0;
            var otherParas = BlockTree.AllParagraphs(other).ToList();
            var thisParas = BlockTree.AllParagraphs(Document.Document).ToList();
            var ops = new List<(int Op, Paragraph Para, string Text)>(); // 0=eq 1=del 2=ins
            while (i2 < n && j2 < m)
            {
                if (a[i2] == b[j2])
                {
                    ops.Add((0, thisParas[i2], a[i2]));
                    i2++; j2++;
                }
                else if (dp[i2 + 1, j2] >= dp[i2, j2 + 1])
                {
                    ops.Add((1, thisParas[i2], a[i2]));
                    i2++;
                }
                else
                {
                    ops.Add((2, otherParas[j2], b[j2]));
                    j2++;
                }
            }
            while (i2 < n) ops.Add((1, thisParas[i2++], a[i2]));
            while (j2 < m) ops.Add((2, otherParas[j2++], b[j2]));

            // Pair adjacent delete+insert runs into word-level "modified" lines.
            for (var k = 0; k < ops.Count; k++)
            {
                var (op, para, text) = ops[k];
                if (op == 0)
                {
                    result.Blocks.Add(DocumentCopier.Copy(para));
                }
                else if (op == 1 && k + 1 < ops.Count && ops[k + 1].Op == 2)
                {
                    result.Blocks.Add(WordDiffParagraph(text, ops[k + 1].Text));
                    k++;
                }
                else if (op == 1)
                {
                    result.Blocks.Add(DeletedParagraph(para));
                }
                else
                {
                    result.Blocks.Add(InsertedParagraph(para));
                }
            }
            return result;
        }

        /// <summary>Word-level diff of two paragraph texts into one marked paragraph.</summary>
        private static Paragraph WordDiffParagraph(string oldText, string newText)
        {
            var a = Tokenize(oldText);
            var b = Tokenize(newText);
            var n = a.Count; var m = b.Count;
            var dp = new int[n + 1, m + 1];
            for (var i = n - 1; i >= 0; i--)
            for (var j = m - 1; j >= 0; j--)
                dp[i, j] = a[i] == b[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);

            var p = new Paragraph();
            var i2 = 0; var j2 = 0;
            void Emit(string text, bool del, bool ins)
            {
                if (text.Length == 0) return;
                var run = new Run(text);
                if (del)
                {
                    run.Foreground = Brushes.DarkRed;
                    run.TextDecorations = new TextDecorationCollection
                    { new TextDecoration { Location = TextDecorationLocation.Strikethrough } };
                }
                else if (ins)
                {
                    run.Foreground = Brushes.DarkGreen;
                }
                p.Inlines.Add(run);
            }

            while (i2 < n && j2 < m)
            {
                if (a[i2] == b[j2]) { Emit(a[i2], false, false); i2++; j2++; }
                else if (dp[i2 + 1, j2] >= dp[i2, j2 + 1]) { Emit(a[i2], true, false); i2++; }
                else { Emit(b[j2], false, true); j2++; }
            }
            while (i2 < n) Emit(a[i2++], true, false);
            while (j2 < m) Emit(b[j2++], false, true);
            return p;
        }

        private static List<string> Tokenize(string text) =>
            Regex.Split(text, @"(\s+)").Where(t => t.Length > 0).ToList();

        private static Paragraph MarkedParagraph(Paragraph source, Brush fg, TextDecorationCollection? deco)
        {
            var copy = DocumentCopier.Copy(source);
            copy.Foreground = fg;
            // Apply decorations to all runs inside.
            foreach (var run in DocumentTextMap.EnumerateRuns(copy.Inlines))
                run.TextDecorations = deco;
            return copy;
        }

        private static Paragraph DeletedParagraph(Paragraph source) =>
            MarkedParagraph(source, Brushes.DarkRed,
                new TextDecorationCollection { new TextDecoration { Location = TextDecorationLocation.Strikethrough } });

        private static Paragraph InsertedParagraph(Paragraph source) =>
            MarkedParagraph(source, Brushes.DarkGreen, null);

        // ---------- Draw table ----------

        private bool _drawTableMode;
        private Point _drawStart;
        private Border? _drawPreview;

        /// <summary>True while the draw-table overlay is active.</summary>
        public bool IsDrawTableMode => _drawTableMode;

        /// <summary>Enter drag-to-draw table mode (overlay grid over the editor).</summary>
        public void BeginDrawTable()
        {
            _drawTableMode = true;
            DrawTableOverlay.Visibility = Visibility.Visible;
            DrawTableOverlay.CaptureMouse();
        }

        /// <summary>Leave draw-table mode without inserting.</summary>
        public void CancelDrawTable()
        {
            _drawTableMode = false;
            DrawTableOverlay.Visibility = Visibility.Collapsed;
            DrawTableOverlay.ReleaseMouseCapture();
            if (_drawPreview is not null)
            {
                DrawTableCanvas.Children.Remove(_drawPreview);
                _drawPreview = null;
            }
        }

        private void DrawTableOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!_drawTableMode) return;
            _drawStart = e.GetPosition(DrawTableCanvas);
            _drawPreview = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x44, 0x7F, 0xD8)),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(0x33, 0x44, 0x7F, 0xD8)),
            };
            DrawTableCanvas.Children.Add(_drawPreview);
            e.Handled = true;
        }

        private void DrawTableOverlay_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_drawTableMode || _drawPreview is null || e.LeftButton != MouseButtonState.Pressed) return;
            var cell = 24.0;
            var cur = e.GetPosition(DrawTableCanvas);
            var c0 = Math.Min(_drawStart.X, cur.X);
            var r0 = Math.Min(_drawStart.Y, cur.Y);
            var cols = Math.Max(1, (int)Math.Ceiling(Math.Abs(cur.X - _drawStart.X) / cell));
            var rows = Math.Max(1, (int)Math.Ceiling(Math.Abs(cur.Y - _drawStart.Y) / cell));
            Canvas.SetLeft(_drawPreview, c0);
            Canvas.SetTop(_drawPreview, r0);
            _drawPreview.Width = cols * cell;
            _drawPreview.Height = rows * cell;
        }

        private void DrawTableOverlay_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { CancelDrawTable(); e.Handled = true; }
        }

        private void DrawTableOverlay_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_drawTableMode || _drawPreview is null) return;
            var cell = 24.0;
            var cols = Math.Max(1, (int)Math.Round(_drawPreview.Width / cell));
            var rows = Math.Max(1, (int)Math.Round(_drawPreview.Height / cell));
            CancelDrawTable();
            if (cols >= 1 && rows >= 1) InsertTable(rows, cols);
            e.Handled = true;
        }

        // ---------- Numbering ----------

        /// <summary>Set the list's start number (Word's "Set Numbering Value").</summary>
        public void SetListStartIndex(int value)
        {
            var list = ListAtCaret();
            if (list is null || value < 0) return;
            list.StartIndex = value;
            SetDirty(true);
        }

        /// <summary>Current list start index at the caret (1 when not in a list).</summary>
        public int ListStartIndexAtCaret()
        {
            var list = ListAtCaret();
            return list?.StartIndex ?? 1;
        }

        /// <summary>Split the caret's list so numbering restarts at 1 from this item.</summary>
        public bool RestartNumbering()
        {
            var para = Document.CaretPosition.Paragraph;
            var list = ListAtCaret();
            var blocks = para is null ? null : ParentBlocksOf(para);
            if (para is null || list is null || blocks is null) return false;

            var items = list.ListItems.Cast<ListItem>().ToList();
            var itemIndex = items.FindIndex(li => BlockTree.WalkBlocks(li.Blocks).Contains(para));
            if (itemIndex <= 0) return false; // already first — nothing to restart

            var tailItems = items.Skip(itemIndex).ToList();
            foreach (var li in tailItems) list.ListItems.Remove(li);
            var newList = new List { MarkerStyle = list.MarkerStyle, StartIndex = 1 };
            foreach (var li in tailItems) newList.ListItems.Add(li);
            blocks.InsertAfter(list, newList);
            NoteStructureChanged();
            SyncToolbar();
            return true;
        }

        /// <summary>Merge the caret's list into a preceding compatible list (continue numbering).</summary>
        public bool ContinueNumbering()
        {
            var para = Document.CaretPosition.Paragraph;
            var list = ListAtCaret();
            var blocks = para is null ? null : ParentBlocksOf(para);
            if (para is null || list is null || blocks is null) return false;
            var prev = PrevSibling(blocks, list);
            if (prev is not List prevList || prevList.MarkerStyle != list.MarkerStyle) return false;
            foreach (ListItem li in list.ListItems.Cast<ListItem>().ToList())
            {
                list.ListItems.Remove(li);
                prevList.ListItems.Add(li);
            }
            blocks.Remove(list);
            NoteStructureChanged();
            SyncToolbar();
            return true;
        }

        private List? ListAtCaret()
        {
            var para = Document.CaretPosition.Paragraph;
            return para is null ? null : BlockTree.ParentList(para);
        }

        // ---------- Zoom ----------

        private double _zoom = 1.0;

        /// <summary>Set editing-view zoom (0.5–3.0). Text reflows at the new width.</summary>
        public void SetZoom(double zoom)
        {
            _zoom = Math.Clamp(zoom, 0.1, 5.0);
            ApplyZoom();
        }

        public double Zoom => _zoom;

        private void ApplyZoom()
        {
            if (EditorHost.ActualWidth <= 0) return;
            Document.Width = EditorHost.ActualWidth / _zoom;
            Document.HorizontalAlignment = HorizontalAlignment.Left;
            Document.LayoutTransform = new ScaleTransform(_zoom, _zoom);
        }

        private void EditorHost_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyZoom();

        /// <summary>Recompute the live page count (debounced; engine is too heavy per keystroke).</summary>
        private void UpdatePageCount()
        {
            try
            {
                var pages = PaginationEngine.Paginate(Document.Document, Metadata.Header, Metadata.Footer, Metadata);
                var sheetCount = pages.Select(p => p.SheetId).Distinct().Count();
                var footnotes = pages.Sum(p => p.Footnotes.Count);
                PageCountText.Text = $"Pages: {sheetCount}" + (footnotes > 0 ? $"    Notes: {footnotes}" : "");
                if (_pageView)
                {
                    var ordinals = BlockTree.AllParagraphs(Document.Document)
                        .Select((p, i) => (p, i))
                        .ToDictionary(x => x.p, x => x.i);
                    _previewRebuilding = true;
                    try
                    {
                        PagePreview.ShowPages(pages, Document.Document, ordinals, _pageViewEditable);
                    }
                    finally
                    {
                        _previewRebuilding = false;
                    }
                }
                if (_navPane) RefreshNav();
                if (_outlineView) RefreshOutline();
                if (_ruler) DrawRuler();
                if (_gridlines) ApplyGridlines();
            }
            catch
            {
                PageCountText.Text = "";
            }
        }

        /// <summary>Merge edited page slices back into the master document and re-paginate.</summary>
        private void FlushPageEdits()
        {
            if (!_pageView || !_pageViewEditable) return;
            var caret = PagePreview.GetCaretInfo();
            var merged = PageMerger.Merge(PagePreview.GetPageDocuments(), Document.Document);

            _suspendDirty = true;
            try
            {
                Document.Document = merged;
            _lastDocPositions = -1;
            }
            finally
            {
                _suspendDirty = false;
            }
            SetDirty(true);
            UpdatePageCount();
            if (caret is { Ordinal: >= 0 } c) PagePreview.SetCaret(c.Page, c.Ordinal, c.Offset);
        }

        // ---------- Outline view ----------

        /// <summary>Outline level: 1–9 for headings, 10 for body/other paragraphs.</summary>
        private static int OutlineLevel(Paragraph para) =>
            StyleKeys.HeadingLevel(EditorTags.GetStyleKey(para)) is > 0 and var h ? h : 10;

        private Paragraph? SelectedOutlineParagraph() =>
            OutlineList.SelectedItem is ListBoxItem { Tag: Paragraph p } ? p : null;

        private void RefreshOutline()
        {
            var paras = BlockTree.AllParagraphs(Document.Document)
                .Where(p => !StyleKeys.IsNoteStyle(EditorTags.GetStyleKey(p)))
                .ToList();
            _outlineCollapsed.IntersectWith(paras);

            // A heading "has children" if the next paragraph sits deeper.
            var hasKids = new HashSet<Paragraph>();
            for (var i = 0; i + 1 < paras.Count; i++)
            {
                var level = OutlineLevel(paras[i]);
                if (level <= 9 && OutlineLevel(paras[i + 1]) > level)
                    hasKids.Add(paras[i]);
            }

            var stack = new List<(int Level, bool Collapsed)>();
            {
                OutlineList.Items.Clear();
                foreach (var para in paras)
                {
                    var level = OutlineLevel(para);
                    bool hidden;
                    if (level <= 9)
                    {
                        while (stack.Count > 0 && stack[^1].Level >= level)
                            stack.RemoveAt(stack.Count - 1);
                        hidden = stack.Any(s => s.Collapsed);
                        stack.Add((level, _outlineCollapsed.Contains(para)));
                    }
                    else
                    {
                        hidden = stack.Any(s => s.Collapsed);
                    }
                    if (hidden) continue;

                    var text = PlainText(para).Trim();
                    if (text.Length == 0) text = " ";
                    if (text.Length > 90) text = text[..90] + "…";

                    var row = new StackPanel { Orientation = Orientation.Horizontal };
                    var kids = level <= 9 && hasKids.Contains(para);
                    var collapsed = _outlineCollapsed.Contains(para);
                    var toggle = new Button
                    {
                        Content = kids ? (collapsed ? "+" : "−") : " ",
                        Padding = new Thickness(2, 0, 4, 0),
                        BorderThickness = new Thickness(0),
                        Background = Brushes.Transparent,
                        FontWeight = FontWeights.Bold,
                        MinWidth = 18,
                        IsEnabled = kids,
                        Tag = para,
                        ToolTip = collapsed ? "Expand" : "Collapse",
                    };
                    toggle.Click += OutlineCollapse_Click;
                    row.Children.Add(toggle);
                    row.Children.Add(new TextBlock
                    {
                        Text = level <= 9 ? $"L{level}" : "Body",
                        Width = 36,
                        FontSize = 10,
                        Foreground = Brushes.Gray,
                        VerticalAlignment = VerticalAlignment.Center,
                    });
                    row.Children.Add(new TextBlock
                    {
                        Text = text,
                        FontWeight = level <= 9 ? FontWeights.SemiBold : FontWeights.Normal,
                        FontStyle = level <= 9 ? FontStyles.Normal : FontStyles.Italic,
                        Foreground = level <= 9 ? Brushes.Black : Brushes.Gray,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                    });

                    OutlineList.Items.Add(new ListBoxItem
                    {
                        Content = row,
                        Tag = para,
                        Padding = new Thickness(level <= 9 ? (level - 1) * 24 + 22 : 94, 3, 8, 3),
                    });
                }
            }
        }

        private void OutlineCollapse_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is Button { Tag: Paragraph para })
            {
                if (!_outlineCollapsed.Remove(para)) _outlineCollapsed.Add(para);
                RefreshOutline();
            }
        }

        /// <summary>Word-style outline shortcuts: Alt+Shift+arrows.</summary>
        private void OutlineList_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != (ModifierKeys.Alt | ModifierKeys.Shift)) return;
            switch (e.Key)
            {
                case Key.Left: OutlineAdjustLevel(-1); e.Handled = true; break;
                case Key.Right: OutlineAdjustLevel(1); e.Handled = true; break;
                case Key.Up: OutlineMove(true); e.Handled = true; break;
                case Key.Down: OutlineMove(false); e.Handled = true; break;
            }
        }

        private void OutlineList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (SelectedOutlineParagraph() is { } para)
            {
                Document.CaretPosition = para.ContentStart;
                para.BringIntoView();
                SetOutlineView(false);
            }
        }

        /// <summary>Promote: heading/body moves one level toward Heading 1.</summary>
        private void OutlinePromote_Click(object sender, RoutedEventArgs e) => OutlineAdjustLevel(-1);

        /// <summary>Demote: heading/body moves one level toward body text.</summary>
        private void OutlineDemote_Click(object sender, RoutedEventArgs e) => OutlineAdjustLevel(1);

        private void OutlineAdjustLevel(int delta)
        {
            if (SelectedOutlineParagraph() is not { } para) return;
            var level = OutlineLevel(para);
            var target = Math.Clamp(level + delta, 1, 10);
            if (target == level) return;

            var key = target >= 10 ? "StyleNormal" : StyleKeys.KeyForLevel(target);
            if (key is null) return;
            if (FindResource(key) is Style style) para.Style = style;
            EditorTags.SetStyleKey(para, key);
            SetDirty(true);
            RefreshOutline();
            UpdatePageCount();
        }

        private void OutlineMoveUp_Click(object sender, RoutedEventArgs e) => OutlineMove(true);
        private void OutlineMoveDown_Click(object sender, RoutedEventArgs e) => OutlineMove(false);

        /// <summary>
        /// Move the selected paragraph — or, for a heading, its whole section
        /// (everything until the next heading of same-or-higher level) —
        /// within its parent block collection.
        /// </summary>
        private void OutlineMove(bool up)
        {
            if (SelectedOutlineParagraph() is not { } para) return;
            if (ParentBlocksOf(para) is not { } parent) return;
            var siblings = parent.Cast<Block>().ToList();
            var index = siblings.IndexOf(para);
            if (index < 0) return;

            var level = StyleKeys.HeadingLevel(EditorTags.GetStyleKey(para));
            var start = index;
            var end = index;
            if (level > 0)
            {
                while (end + 1 < siblings.Count &&
                       siblings[end + 1] is Paragraph next &&
                       StyleKeys.HeadingLevel(EditorTags.GetStyleKey(next)) is var nl &&
                       (nl == 0 || nl > level))
                    end++;
            }

            var range = siblings.Skip(start).Take(end - start + 1).ToList();
            Block? insertBefore = null;
            if (up)
            {
                if (start == 0) return;
                insertBefore = siblings[start - 1];
            }
            else
            {
                if (end == siblings.Count - 1) return;
                insertBefore = end + 2 < siblings.Count ? siblings[end + 2] : null;
            }

            foreach (var b in range) parent.Remove(b);
            if (insertBefore is not null)
                foreach (var b in range) parent.InsertBefore(insertBefore, b);
            else
                foreach (var b in range) parent.Add(b);

            SetDirty(true);
            RefreshOutline();
            UpdatePageCount();
        }

        // ---------- Navigation pane ----------

        private sealed class NavResult
        {
            public required TextPointer Start;
            public required TextPointer End;
        }

        private void NavSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (NavList is not null) RefreshNav();
        }

        // Nav pane tabs: 0 = Results (search), 1 = Headings, 2 = Pages.
        private int _navMode;

        private void NavTab_Checked(object sender, RoutedEventArgs e)
        {
            if (NavResultsTab is null || NavList is null) return;
            _navMode = NavPagesTab.IsChecked == true ? 2
                    : NavHeadingsTab.IsChecked == true ? 1 : 0;
            NavSearchPanel.Visibility = _navMode == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshNav();
        }

        private void RefreshNav()
        {
            var query = NavSearchBox.Text.Trim();
            // Search mode always rebuilds (the query itself is the signature);
            // headings/pages use a cheap content signature to skip no-op refreshes.
            var signature = _navMode == 0 && query.Length > 0 ? $"s:{query}"
                : $"m{_navMode}:" + (_navMode == 2
                    ? $"pages:{PagePreview.GetPageDocuments().Count}"
                    : _navMode == 1 ? NavContentSignature() : "");
            if (signature == _navSignature) return;
            _navSignature = signature;

            _navBuilding = true;
            try
            {
                NavList.Items.Clear();
                NavCountText.Text = "";
                switch (_navMode)
                {
                    case 0:
                        if (query.Length > 0) PopulateSearchResults(query);
                        else
                        {
                            NavList.Items.Add(new ListBoxItem
                            {
                                Content = new TextBlock
                                {
                                    Text = "Type to search the document.",
                                    Foreground = Brushes.Gray,
                                },
                                IsEnabled = false,
                            });
                        }
                        break;
                    case 1: PopulateHeadings(); break;
                    default: PopulatePages(); break;
                }
            }
            finally
            {
                _navBuilding = false;
            }
        }

        private string NavContentSignature()
        {
            return "h|" + string.Join("|", BlockTree.AllParagraphs(Document.Document)
                .Select(p => $"{StyleKeys.HeadingLevel(EditorTags.GetStyleKey(p))}:" +
                    string.Concat(DocumentTextMap.EnumerateRuns(p.Inlines).Select(r => r.Text)).Trim()));
        }

        private void PopulateHeadings()
        {
            var headings = BlockTree.AllParagraphs(Document.Document)
                .Select(p => (Para: p, Level: StyleKeys.HeadingLevel(EditorTags.GetStyleKey(p))))
                .Where(x => x.Level > 0)
                .Select(x =>
                {
                    var text = string.Concat(DocumentTextMap.EnumerateRuns(x.Para.Inlines).Select(r => r.Text)).Trim();
                    return (Text: text, Para: x.Para, Level: x.Level - 1);
                })
                .Where(x => x.Text.Length > 0)
                .ToList();

            foreach (var h in headings)
            {
                NavList.Items.Add(new ListBoxItem
                {
                    Content = new TextBlock
                    {
                        Text = h.Text,
                        FontSize = h.Level == 0 ? 14 : h.Level == 1 ? 13 : 12,
                        FontWeight = h.Level == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Margin = new Thickness(h.Level * 14, 3, 0, 3),
                    },
                    Tag = h.Para,
                    Padding = new Thickness(8, 2, 8, 2),
                });
            }
        }

        private void PopulatePages()
        {
            var count = PagePreview.GetPageDocuments().Count;
            if (count == 0)
            {
                NavList.Items.Add(new ListBoxItem
                {
                    Content = new TextBlock { Text = "Switch to page view to see pages.", Foreground = Brushes.Gray },
                    IsEnabled = false,
                });
                return;
            }
            for (var i = 1; i <= count; i++)
            {
                NavList.Items.Add(new ListBoxItem
                {
                    Content = $"Page {i}",
                    Tag = i,
                    Padding = new Thickness(8, 2, 8, 2),
                });
            }
        }

        private const int MaxNavResults = 200;

        private void PopulateSearchResults(string query)
        {
            var comparison = StringComparison.OrdinalIgnoreCase;
            var found = 0;
            foreach (var run in EnumerateDocRuns())
            {
                var text = run.Text;
                if (string.IsNullOrEmpty(text)) continue;
                var index = 0;
                while (found < MaxNavResults && index <= text.Length - query.Length)
                {
                    var at = text.IndexOf(query, index, comparison);
                    if (at < 0) break;
                    var s = run.ContentStart.GetPositionAtOffset(at);
                    var e = run.ContentStart.GetPositionAtOffset(at + query.Length);
                    if (s is not null && e is not null)
                    {
                        NavList.Items.Add(new ListBoxItem
                        {
                            Content = ResultContent(text, at, query.Length),
                            Tag = new NavResult { Start = s, End = e },
                            Padding = new Thickness(8, 2, 8, 2),
                            ToolTip = $"{at + 1}",
                        });
                        found++;
                    }
                    index = at + Math.Max(1, query.Length);
                }
                if (found >= MaxNavResults) break;
            }
            if (found == 0)
            {
                NavList.Items.Add(new ListBoxItem
                {
                    Content = new TextBlock { Text = "No results", Foreground = Brushes.Gray },
                    IsEnabled = false,
                });
            }
            else if (found >= MaxNavResults)
            {
                NavList.Items.Add(new ListBoxItem
                {
                    Content = new TextBlock { Text = $"First {MaxNavResults} results shown", Foreground = Brushes.Gray },
                    IsEnabled = false,
                });
            }
            NavCountText.Text = found == 0 ? "No results"
                : found >= MaxNavResults ? $"{found}+ results"
                : $"{found} result{(found == 1 ? "" : "s")}";
        }

        private static TextBlock ResultContent(string text, int at, int len)
        {
            const int ctx = 30;
            var lo = Math.Max(0, at - ctx);
            var hi = Math.Min(text.Length, at + len + ctx);
            var tb = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            if (lo > 0) tb.Inlines.Add(new Run("…"));
            if (lo < at) tb.Inlines.Add(new Run(text[lo..at]));
            var hit = new Bold { Foreground = Brushes.DarkOrange };
            hit.Inlines.Add(new Run(text[at..(at + len)]));
            tb.Inlines.Add(hit);
            if (at + len < hi) tb.Inlines.Add(new Run(text[(at + len)..hi]));
            if (hi < text.Length) tb.Inlines.Add(new Run("…"));
            return tb;
        }

        private IEnumerable<Run> EnumerateDocRuns()
        {
            foreach (var p in BlockTree.AllParagraphs(Document.Document))
                foreach (var r in DocumentTextMap.EnumerateRuns(p.Inlines))
                    yield return r;
        }

        private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_navBuilding || NavList.SelectedItem is not ListBoxItem item) return;
            switch (item.Tag)
            {
                case Paragraph para:
                    Document.CaretPosition = para.ContentStart;
                    para.BringIntoView();
                    break;
                case NavResult result:
                    Document.Selection.Select(result.Start, result.End);
                    result.Start.Paragraph?.BringIntoView();
                    break;
                case int page:
                    GoToTarget("page", page.ToString());
                    break;
            }
        }

        // ---------- Gridlines ----------

        private void ApplyGridlines()
        {
            var thickness = _gridlines ? new Thickness(0.5) : new Thickness(0);
            foreach (var table in AllTables(Document.Document.Blocks))
            {
                table.BorderThickness = thickness;
                foreach (TableRowGroup group in table.RowGroups)
                foreach (TableRow row in group.Rows)
                foreach (TableCell cell in row.Cells)
                    cell.BorderThickness = thickness;
            }
        }

        private static IEnumerable<Table> AllTables(IEnumerable<Block> blocks)
        {
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case Table table:
                        yield return table;
                        foreach (TableRowGroup group in table.RowGroups)
                        foreach (TableRow row in group.Rows)
                        foreach (TableCell cell in row.Cells)
                        foreach (var t in AllTables(cell.Blocks)) yield return t;
                        break;
                    case Section section:
                        foreach (var t in AllTables(section.Blocks)) yield return t;
                        break;
                    case List list:
                        foreach (var item in list.ListItems)
                        foreach (var t in AllTables(item.Blocks)) yield return t;
                        break;
                }
            }
        }

        // ---------- Ruler ----------

        private double PageWidth => Document.Document.PageWidth > 0 ? Document.Document.PageWidth : 816;

        private string _measurementUnit = "in";

        /// <summary>Options → Advanced → Measurement unit: ruler tick spacing.</summary>
        public void SetMeasurementUnit(string unit)
        {
            _measurementUnit = string.IsNullOrWhiteSpace(unit) ? "in" : unit;
            if (_ruler) DrawRuler();
        }

        private void DrawRuler()
        {
            if (Ruler.ActualWidth <= 0) return;
            Ruler.Children.Clear();

            var pageW = PageWidth;
            var scale = Ruler.ActualWidth / pageW;
            var pad = Document.Document.PagePadding;

            // Tick step per Options measurement unit (96dpi): minor = unit/8,
            // major = one whole unit.
            var unitPx = _measurementUnit switch
            {
                "cm" => 96.0 / 2.54,
                "mm" => 96.0 / 25.4,
                "pt" => 96.0 / 72.0,
                _ => 96.0,
            };
            var minor = unitPx / 8;
            var majorEvery = unitPx;
            for (var x = 0.0; x <= pageW; x += minor)
            {
                var major = Math.Abs(x % majorEvery) < minor * 0.5;
                Ruler.Children.Add(new System.Windows.Shapes.Line
                {
                    X1 = x * scale, X2 = x * scale,
                    Y1 = major ? 10 : 13, Y2 = 18,
                    Stroke = Brushes.Gray,
                    StrokeThickness = 1,
                });
            }

            // Margin markers.
            AddMarginMarker(pad.Left * scale, "L");
            AddMarginMarker((pageW - pad.Right) * scale, "R");
        }

        private void AddMarginMarker(double x, string kind)
        {
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = 5,
                Height = 8,
                Fill = new SolidColorBrush(Color.FromRgb(0x2B, 0x6C, 0xB0)),
                Tag = kind,
                Cursor = Cursors.SizeWE,
            };
            Canvas.SetLeft(rect, x - 2.5);
            Canvas.SetTop(rect, 0);
            Ruler.Children.Add(rect);
        }

        private void Ruler_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(Ruler);
            var pageW = PageWidth;
            var scale = Ruler.ActualWidth / pageW;
            var pad = Document.Document.PagePadding;
            var leftX = pad.Left * scale;
            var rightX = (pageW - pad.Right) * scale;

            if (Math.Abs(pos.X - leftX) < 6) _rulerDragSide = 1;
            else if (Math.Abs(pos.X - rightX) < 6) _rulerDragSide = 2;
            if (_rulerDragSide != 0) Ruler.CaptureMouse();
        }

        private void Ruler_MouseMove(object sender, MouseEventArgs e)
        {
            if (_rulerDragSide == 0 || e.LeftButton != MouseButtonState.Pressed) return;
            var pos = e.GetPosition(Ruler);
            var pageW = PageWidth;
            var scale = Ruler.ActualWidth / pageW;
            var pad = Document.Document.PagePadding;
            var margin = Math.Clamp(pos.X / scale, 0, pageW / 2);

            var newPad = _rulerDragSide == 1
                ? new Thickness(margin, pad.Top, pad.Right, pad.Bottom)
                : new Thickness(pad.Left, pad.Top, pageW - margin, pad.Bottom);
            if (newPad == pad) return;

            var w = Document.Document.PageWidth > 0 ? Document.Document.PageWidth : 816;
            var h = Document.Document.PageHeight > 0 ? Document.Document.PageHeight : 1056;
            ApplyPageSetup(new Size(w, h), newPad, Metadata.Header, Metadata.Footer);
            DrawRuler();
        }

        private void Ruler_MouseUp(object sender, MouseButtonEventArgs e)
        {
            _rulerDragSide = 0;
            Ruler.ReleaseMouseCapture();
        }

        // ---------- Toolbar sync ----------

        /// <summary>Recompute and publish the current formatting state to ribbon hosts.</summary>
        public void SyncToolbar()
        {
            var sel = ActiveSelection;
            var paragraph = sel.Start.Paragraph;
            var list = paragraph is { } p ? BlockTree.ParentList(p) : null;

            ToolbarStateChanged?.Invoke(this, new EditorToolbarState
            {
                CanUndo = Document.CanUndo,
                CanRedo = Document.CanRedo,
                Bold = GetValue(sel, TextElement.FontWeightProperty) is FontWeight w && w == FontWeights.Bold,
                Italic = GetValue(sel, TextElement.FontStyleProperty) is FontStyle s && s == FontStyles.Italic,
                Underline = HasDecoration(sel, TextDecorationLocation.Underline),
                Strikethrough = HasDecoration(sel, TextDecorationLocation.Strikethrough),
                Subscript = GetValue(sel, Inline.BaselineAlignmentProperty) is BaselineAlignment b && b == BaselineAlignment.Subscript,
                Superscript = GetValue(sel, Inline.BaselineAlignmentProperty) is BaselineAlignment b2 && b2 == BaselineAlignment.Superscript,
                FontFamily = (GetValue(sel, TextElement.FontFamilyProperty) as FontFamily)?.Source,
                FontSize = GetValue(sel, TextElement.FontSizeProperty) as double?,
                StyleKey = paragraph is null ? null : EditorTags.GetStyleKey(paragraph),
                Alignment = paragraph?.TextAlignment,
                Bullets = list?.MarkerStyle is TextMarkerStyle.Disc or TextMarkerStyle.Circle
                    or TextMarkerStyle.Square or TextMarkerStyle.Box,
                Numbers = list?.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerRoman
                    or TextMarkerStyle.UpperRoman or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin,
                InTable = TableContextAtCaret() is not null,
                TableBanded = TableBandedState(),
                ShowMarks = _showMarks,
                TrackingChanges = _tracking,
            });
        }

        private static object? GetValue(TextRange sel, DependencyProperty property)
        {
            var value = sel.GetPropertyValue(property);
            return ReferenceEquals(value, DependencyProperty.UnsetValue) ? null : value;
        }

        private static bool HasDecoration(TextRange sel, TextDecorationLocation location)
        {
            if (sel.GetPropertyValue(Inline.TextDecorationsProperty) is not TextDecorationCollection decorations)
                return false;
            foreach (var d in decorations)
                if (d.Location == location)
                    return true;
            return false;
        }

        // ---------- Ribbon commands ----------

        private void ApplyProperty(DependencyProperty property, object? value)
        {
            ActiveSelection.ApplyPropertyValue(property, value);
            SchedulePageMerge();
        }

        /// <summary>Undo the last edit.</summary>
        public void Undo()
        {
            if (Document.CanUndo) Document.Undo();
            SyncToolbar();
        }

        /// <summary>Redo the last undone edit.</summary>
        public void Redo()
        {
            if (Document.CanRedo) Document.Redo();
            SyncToolbar();
        }

        /// <summary>Apply a named paragraph style (key from <see cref="GetParagraphStyles"/>).</summary>
        public void SetStyle(string key)
        {
            if (IsCharacterStyle(key)) ApplyCharacterStyle(key);
            else if (IsTableStyle(key)) ApplyTableStyle(key);
            else ApplyParagraphStyle(key);
            MacroRecorder.Record("Style", key);
        }

        /// <summary>True when the style's explicit record marks it as a character style.</summary>
        private bool IsCharacterStyle(string key) =>
            FindExplicitStyleRecord(key)?.StyleType == "Character";

        /// <summary>True when the style's explicit record marks it as a table style.</summary>
        private bool IsTableStyle(string key) =>
            FindExplicitStyleRecord(key)?.StyleType == "Table";

        /// <summary>Keys of all table styles (custom + template definitions).</summary>
        private IEnumerable<string> GetTableStyleKeys()
        {
            var defs = Metadata.StyleDefinitions?
                .Where(d => d.StyleType == "Table" && d.Key.Length > 0)
                .Select(d => d.Key) ?? Enumerable.Empty<string>();
            return defs.Concat(_customStyles
                .Where(r => r.StyleType == "Table")
                .Select(r => r.Key))
                .Distinct();
        }

        /// <summary>
        /// Apply a table style to every table touched by the selection: cell
        /// borders/shading, font defaults on cell text, and header-row bold.
        /// The table is tagged so usage counts and the inspector can see it.
        /// </summary>
        private void ApplyTableStyle(string key)
        {
            var rec = EffectiveStyleRecord(key);
            if (rec is null) return;
            var tables = TablesTouchingSelection().ToList();
            if (tables.Count == 0) return;

            var borderBrush = ThemeService.ParseColor(rec.Color)
                ?? ThemeService.ParseColor(Metadata.AccentColor) ?? Brushes.Gray;
            var shading = ThemeService.ParseColor(rec.TableShading);
            foreach (var table in tables)
            {
                EditorTags.SetTableStyleKey(table, key);
                var rows = table.RowGroups.SelectMany(g => g.Rows).ToList();
                var headerRow = rows.FirstOrDefault();
                foreach (var row in rows)
                foreach (var cell in row.Cells)
                {
                    if (rec.TableBorder is { } tb)
                    {
                        cell.BorderThickness = new Thickness(tb);
                        cell.BorderBrush = borderBrush;
                    }
                    if (shading is { } sh)
                        cell.Background = sh;
                    var isHeader = headerRow is not null && headerRow.Cells.Contains(cell);
                    foreach (var p in BlockTree.WalkBlocks(cell.Blocks).OfType<Paragraph>())
                    {
                        ApplyStyleCharProps(p, rec);
                        if (isHeader && rec.TableHeaderBold is { } hb)
                            p.SetValue(TextElement.FontWeightProperty,
                                hb ? FontWeights.Bold : FontWeights.Normal);
                    }
                }
            }
            NoteStructureChanged();
            SyncToolbar();
        }

        /// <summary>Banded-rows state of the table at the caret (null when not in a table).</summary>
        private bool? TableBandedState() =>
            TableContextAtCaret() is { } ctx ? EditorTags.GetTableBanded(ctx.Table) : null;

        /// <summary>
        /// Toggle alternating-row shading on every table touching the selection.
        /// Row 0 is never banded (treated as the header row). Original cell
        /// backgrounds are snapshotted so toggling off restores them exactly.
        /// Returns the new state of the caret's table.
        /// </summary>
        public bool ToggleTableBanding()
        {
            var bandBrush = BandingBrush();
            foreach (var table in TablesTouchingSelection())
            {
                var rows = table.RowGroups.SelectMany(g => g.Rows).ToList();
                if (EditorTags.GetTableBanded(table))
                {
                    if (EditorTags.GetTableBandingOriginals(table) is Dictionary<TableCell, Brush?> orig)
                        foreach (var (cell, brush) in orig) cell.Background = brush;
                    EditorTags.SetTableBandingOriginals(table, null);
                    EditorTags.SetTableBanded(table, false);
                }
                else
                {
                    var originals = new Dictionary<TableCell, Brush?>();
                    for (var r = 1; r < rows.Count; r++)
                    {
                        if (r % 2 == 0) continue; // band odd data rows only
                        foreach (var cell in rows[r].Cells)
                        {
                            if (!originals.ContainsKey(cell)) originals[cell] = cell.Background;
                            cell.Background = bandBrush;
                        }
                    }
                    EditorTags.SetTableBandingOriginals(table, originals);
                    EditorTags.SetTableBanded(table, true);
                }
            }
            NoteStructureChanged();
            SyncToolbar();
            return TableBandedState() == true;
        }

        private Brush BandingBrush()
        {
            if (ThemeService.ParseColor(Metadata.AccentColor) is SolidColorBrush { Color: var c })
                return new SolidColorBrush(Color.FromArgb(0x1F, c.R, c.G, c.B));
            return new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
        }

        /// <summary>Set a record's character-level props as local values on a paragraph.</summary>
        private static void ApplyStyleCharProps(Paragraph p, TemplateStyleRecord rec)
        {
            if (rec.FontFamily is { Length: > 0 } ff)
                p.SetValue(TextElement.FontFamilyProperty, FontManager.FontFamilyFor(ff));
            if (rec.FontSize is { } fs)
                p.SetValue(TextElement.FontSizeProperty, fs);
            if (rec.Bold is { } b)
                p.SetValue(TextElement.FontWeightProperty,
                    b ? FontWeights.Bold : FontWeights.Normal);
            if (rec.Italic is { } i)
                p.SetValue(TextElement.FontStyleProperty,
                    i ? FontStyles.Italic : FontStyles.Normal);
            if (rec.Color is { Length: > 0 } hex &&
                ThemeService.ParseColor(hex) is { } brush)
                p.SetValue(TextElement.ForegroundProperty, brush);
            if (ThemeService.BuildTextDecorations(rec) is { } decs)
                p.SetValue(Inline.TextDecorationsProperty, decs);
            if (rec.Baseline is { Length: > 0 } bl &&
                Enum.TryParse<BaselineAlignment>(bl, out var ba))
                p.SetValue(Inline.BaselineAlignmentProperty, ba);
        }

        /// <summary>All tables whose content intersects the active selection
        /// (including tables nested inside other tables' cells). The ancestor
        /// walk is bounded — a cyclic logical tree must never hang the UI.</summary>
        private IEnumerable<Table> TablesTouchingSelection()
        {
            var found = new HashSet<Table>();
            var sel = ActiveSelection;
            foreach (var ptr in new[] { sel.Start, sel.End })
            {
                var visited = new HashSet<DependencyObject>();
                for (var node = ptr.Parent as DependencyObject;
                     node is not null && visited.Add(node) && visited.Count < 64;)
                {
                    if (node is Table t) found.Add(t);
                    node = (node as FrameworkContentElement)?.Parent
                        ?? LogicalTreeHelper.GetParent(node);
                }
            }
            return found;
        }

        /// <summary>Keys of all character styles (custom + template definitions).</summary>
        private IEnumerable<string> GetCharacterStyleKeys()
        {
            var defs = Metadata.StyleDefinitions?
                .Where(d => d.StyleType == "Character" && d.Key.Length > 0)
                .Select(d => d.Key) ?? Enumerable.Empty<string>();
            return defs.Concat(_customStyles
                .Where(r => r.StyleType == "Character")
                .Select(r => r.Key))
                .Distinct();
        }

        /// <summary>
        /// Apply a character style to the selection: character-level properties
        /// only (font, size, weight, style, colour, decorations, baseline), then
        /// tag the covered runs so the style can be identified later.
        /// </summary>
        private void ApplyCharacterStyle(string key)
        {
            var rec = EffectiveStyleRecord(key);
            if (rec is null) return;

            if (rec.FontFamily is { Length: > 0 } ff)
                ApplyProperty(TextElement.FontFamilyProperty, FontManager.FontFamilyFor(ff));
            if (rec.FontSize is { } fs)
                ApplyProperty(TextElement.FontSizeProperty, fs);
            if (rec.Bold is { } b)
                ApplyProperty(TextElement.FontWeightProperty,
                    b ? FontWeights.Bold : FontWeights.Normal);
            if (rec.Italic is { } i)
                ApplyProperty(TextElement.FontStyleProperty,
                    i ? FontStyles.Italic : FontStyles.Normal);
            if (rec.Color is { Length: > 0 } hex &&
                ThemeService.ParseColor(hex) is { } brush)
                ApplyProperty(TextElement.ForegroundProperty, brush);
            if (ThemeService.BuildTextDecorations(rec) is { } decs)
                ApplyProperty(Inline.TextDecorationsProperty, decs);
            if (rec.Baseline is { Length: > 0 } bl &&
                Enum.TryParse<BaselineAlignment>(bl, out var ba))
                ApplyProperty(Inline.BaselineAlignmentProperty, ba);

            // Tag the covered runs directly — TextRange.ApplyPropertyValue
            // rejects non-formatting properties. On a collapsed caret the tag
            // sits on the editor so inherited runs pick it up as typed.
            var sel = ActiveSelection;
            foreach (var p in BlockTree.AllParagraphs(ActiveDocument)
                         .Where(p => p.ContentStart.CompareTo(sel.End) <= 0 &&
                                     p.ContentEnd.CompareTo(sel.Start) >= 0))
            foreach (var run in DocumentTextMap.EnumerateRuns(p.Inlines))
                if (run.ContentStart.CompareTo(sel.End) <= 0 &&
                    run.ContentEnd.CompareTo(sel.Start) >= 0)
                    EditorTags.SetCharacterStyleKey(run, key);
            if (sel.IsEmpty)
                ActiveEditor.SetValue(EditorTags.CharacterStyleKeyProperty, key);
            SyncToolbar();
        }

        private void ApplyParagraphStyle(string key)
        {
            // Paragraph.Style can't go through TextRange.ApplyPropertyValue
            // ("not valid for text formatting") — set it on each paragraph in
            // the selection directly instead.
            var style = _builtInStyles.TryGetValue(key, out var s) ? s : FindResource(key) as Style;
            var sel = ActiveSelection;
            var paragraphs = BlockTree.AllParagraphs(ActiveDocument)
                .Where(p => p.ContentStart.CompareTo(sel.End) <= 0 &&
                            p.ContentEnd.CompareTo(sel.Start) >= 0)
                .ToList();
            if (paragraphs.Count == 0)
            {
                var caretPara = (Keyboard.FocusedElement as RichTextBox)?.CaretPosition?.Paragraph
                                ?? Document.CaretPosition.Paragraph;
                if (caretPara is not null &&
                    BlockTree.AllParagraphs(ActiveDocument).Contains(caretPara))
                    paragraphs.Add(caretPara);
            }
            foreach (var p in paragraphs)
            {
                if (style is not null) p.Style = style;
                EditorTags.SetStyleKey(p, key);
            }
            ApplyStyleNumbering(key);
        }

        /// <summary>
        /// Word's style-linked numbering: when the applied style's effective
        /// record names a marker style, paragraphs not already in a list are
        /// wrapped in one. "None"/inherit leaves existing lists untouched —
        /// numbering is only ever added, never auto-removed.
        /// </summary>
        private void ApplyStyleNumbering(string key)
        {
            var numbering = EffectiveStyleRecord(key)?.Numbering;
            if (numbering is not { Length: > 0 } || numbering == "None" ||
                !Enum.TryParse<TextMarkerStyle>(numbering, out var marker))
                return;
            var sel = ActiveSelection;
            var paragraphs = BlockTree.AllParagraphs(ActiveDocument)
                .Where(p => p.ContentStart.CompareTo(sel.End) <= 0 &&
                            p.ContentEnd.CompareTo(sel.Start) >= 0)
                .ToList();
            if (paragraphs.Count == 0) return;
            // Paragraphs already in a list get their marker updated (a list
            // style redefines numbering); the rest are wrapped in a new list.
            var listed = paragraphs.Where(p => BlockTree.ParentList(p) is not null).ToList();
            var unlisted = paragraphs.Where(p => BlockTree.ParentList(p) is null).ToList();
            foreach (var l in listed.Select(BlockTree.ParentList).Distinct())
                if (l is not null) l.MarkerStyle = marker;
            if (unlisted.Count > 0) WrapInList(unlisted, marker);
            NoteStructureChanged();
            SyncToolbar();
        }

        /// <summary>
        /// After an Enter split, apply the captured "style for following
        /// paragraph" to the paragraph now holding the caret. Skipped when the
        /// caret never left the original paragraph (split didn't happen).
        /// </summary>
        private void ApplyPendingFollowingStyle()
        {
            if (_pendingFollowing is not { } pending) return;
            _pendingFollowing = null;
            var caretPara = (Keyboard.FocusedElement as RichTextBox)?.CaretPosition?.Paragraph
                            ?? Document.CaretPosition.Paragraph;
            if (caretPara is null || ReferenceEquals(caretPara, pending.Para)) return;
            ApplyParagraphStyle(pending.FollowingKey);
            SyncToolbar();
        }

        /// <summary>After a .docx import, resolve style tags to the built-in style objects.</summary>
        private void ApplyImportedStyles()
        {
            foreach (var paragraph in BlockTree.AllParagraphs(Document.Document))
            {
                var key = EditorTags.GetStyleKey(paragraph);
                if (key is null) continue;
                var style = _builtInStyles.TryGetValue(key, out var s) ? s : FindResource(key) as Style;
                if (style is not null) paragraph.Style = style;
            }
        }

        /// <summary>Apply a font family to the selection (and typing default when collapsed).</summary>
        public void SetFontFamily(string name)
        {
            ApplyFontName(name);
            MacroRecorder.Record("Font", name);
        }

        private void ApplyFontName(string name)
        {
            var family = FontManager.FontFamilyFor(name);
            ApplyProperty(TextElement.FontFamilyProperty, family);
            if (ActiveSelection.IsEmpty) ActiveEditor.FontFamily = family;
        }

        /// <summary>Apply a font size to the selection (and typing default when collapsed).</summary>
        public void SetFontSize(double size)
        {
            ApplyFontSize(size);
            MacroRecorder.Record("Size", size.ToString(CultureInfo.InvariantCulture));
        }

        private void ApplyFontSize(double size)
        {
            ApplyProperty(TextElement.FontSizeProperty, size);
            if (ActiveSelection.IsEmpty) ActiveEditor.FontSize = size;
        }

        private void ToggleFontWeight()
        {
            var current = GetValue(ActiveSelection, TextElement.FontWeightProperty);
            var weight = current is FontWeight w && w == FontWeights.Bold ? FontWeights.Normal : FontWeights.Bold;
            ApplyProperty(TextElement.FontWeightProperty, weight);
        }

        /// <summary>Toggle bold on the selection.</summary>
        public void ToggleBold() { ToggleFontWeight(); SyncToolbar(); MacroRecorder.Record("Bold"); }

        private void ToggleFontStyle()
        {
            var current = GetValue(ActiveSelection, TextElement.FontStyleProperty);
            var style = current is FontStyle s && s == FontStyles.Italic ? FontStyles.Normal : FontStyles.Italic;
            ApplyProperty(TextElement.FontStyleProperty, style);
        }

        /// <summary>Toggle italic on the selection.</summary>
        public void ToggleItalic() { ToggleFontStyle(); SyncToolbar(); MacroRecorder.Record("Italic"); }

        private void ToggleDecoration(TextDecorationLocation location)
        {
            SetDecoration(location, !HasDecoration(ActiveSelection, location));
        }

        private void SetDecoration(TextDecorationLocation location, bool on)
        {
            var decorations = new TextDecorationCollection();

            if (ActiveSelection.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection current)
            {
                foreach (var d in current)
                    if (d.Location != location)
                        decorations.Add(d);
            }
            if (on)
            {
                var add = location == TextDecorationLocation.Underline ? TextDecorations.Underline : TextDecorations.Strikethrough;
                foreach (var d in add)
                    decorations.Add(d);
            }
            ApplyProperty(Inline.TextDecorationsProperty, decorations.Count > 0 ? decorations : null);
        }

        /// <summary>Toggle underline on the selection.</summary>
        public void ToggleUnderline() { ToggleDecoration(TextDecorationLocation.Underline); SyncToolbar(); MacroRecorder.Record("Underline"); }

        /// <summary>Toggle strikethrough on the selection.</summary>
        public void ToggleStrikethrough() { ToggleDecoration(TextDecorationLocation.Strikethrough); SyncToolbar(); MacroRecorder.Record("Strike"); }

        private void ToggleBaseline(BaselineAlignment target, BaselineAlignment off)
        {
            var current = GetValue(ActiveSelection, Inline.BaselineAlignmentProperty);
            var value = current is BaselineAlignment b && b == target ? off : target;
            ApplyProperty(Inline.BaselineAlignmentProperty, value);
        }

        /// <summary>Toggle subscript on the selection.</summary>
        public void ToggleSubscript() { ToggleBaseline(BaselineAlignment.Subscript, BaselineAlignment.Baseline); SyncToolbar(); MacroRecorder.Record("Subscript"); }

        /// <summary>Toggle superscript on the selection.</summary>
        public void ToggleSuperscript() { ToggleBaseline(BaselineAlignment.Superscript, BaselineAlignment.Baseline); SyncToolbar(); MacroRecorder.Record("Superscript"); }

        /// <summary>Set bold explicitly on/off (used by the Font dialog's live apply).</summary>
        public void SetBold(bool on)
        {
            var weight = on ? FontWeights.Bold : FontWeights.Normal;
            ApplyProperty(TextElement.FontWeightProperty, weight);
            if (ActiveSelection.IsEmpty) ActiveEditor.FontWeight = weight;
            SyncToolbar();
            MacroRecorder.Record("Bold");
        }

        /// <summary>Set italic explicitly on/off.</summary>
        public void SetItalic(bool on)
        {
            var style = on ? FontStyles.Italic : FontStyles.Normal;
            ApplyProperty(TextElement.FontStyleProperty, style);
            if (ActiveSelection.IsEmpty) ActiveEditor.FontStyle = style;
            SyncToolbar();
            MacroRecorder.Record("Italic");
        }

        /// <summary>Set strikethrough explicitly on/off.</summary>
        public void SetStrikethrough(bool on)
        {
            SetDecoration(TextDecorationLocation.Strikethrough, on);
            SyncToolbar();
            MacroRecorder.Record("Strike");
        }

        /// <summary>Set baseline alignment explicitly (Baseline/Subscript/Superscript).</summary>
        public void SetBaselineAlignment(BaselineAlignment alignment)
        {
            ApplyProperty(Inline.BaselineAlignmentProperty, alignment);
            SyncToolbar();
            MacroRecorder.Record("Baseline", alignment.ToString());
        }

        /// <summary>Set small caps on/off via the OpenType capitals feature.</summary>
        public void SetSmallCaps(bool on)
        {
            ApplyProperty(Typography.CapitalsProperty,
                on ? FontCapitals.AllSmallCaps : FontCapitals.Normal);
            SyncToolbar();
            MacroRecorder.Record("SmallCaps");
        }

        /// <summary>
        /// Set an OpenType feature on the selection (Font dialog → Advanced tab).
        /// Keys: Ligatures, Contextual, SlashedZero, Historical, Fractions.
        /// </summary>
        public void SetTypographyFeature(string key, bool on)
        {
            if (key == "Fractions")
            {
                ApplyProperty(Typography.FractionProperty,
                    on ? FontFraction.Slashed : FontFraction.Normal);
            }
            else
            {
                var prop = key switch
                {
                    "Ligatures" => Typography.StandardLigaturesProperty,
                    "Contextual" => Typography.ContextualAlternatesProperty,
                    "SlashedZero" => Typography.SlashedZeroProperty,
                    "Historical" => Typography.HistoricalFormsProperty,
                    _ => null,
                };
                if (prop is null) return;
                ApplyProperty(prop, on);
            }
            SyncToolbar();
        }

        /// <summary>Set paragraph alignment on the selection.</summary>
        public void SetAlignment(TextAlignment align)
        {
            ApplyProperty(Paragraph.TextAlignmentProperty, align);
            SyncToolbar();
            MacroRecorder.Record("Align", align.ToString());
        }

        // ---------- Colour ----------

        public static readonly (string Name, string Hex)[] FontColorPalette =
        {
            ("Dark Red", "#C00000"), ("Dark Green", "#00703C"), ("Dark Blue", "#1F4E9C"),
            ("Purple", "#5B2C8A"), ("Orange", "#C55A11"), ("Gray", "#595959"), ("Black", "#000000"),
        };

        public static readonly (string Name, string Hex)[] HighlightPalette =
        {
            ("Yellow", "#FFF2A8"), ("Light Green", "#C6EFCE"), ("Light Blue", "#DDEBF7"),
            ("Pink", "#FCE4EC"), ("Orange", "#FBE5D6"), ("Gray", "#D9D9D9"),
        };

        private enum ColourMenuKind { Font, Highlight, Underline }

        /// <summary>Show the font-colour palette anchored to <paramref name="target"/>.</summary>
        public void ShowFontColorMenu(FrameworkElement target) => ShowColorMenu(target, ColourMenuKind.Font);

        /// <summary>Show the highlight-colour palette anchored to <paramref name="target"/>.</summary>
        public void ShowHighlightMenu(FrameworkElement target) => ShowColorMenu(target, ColourMenuKind.Highlight);

        /// <summary>
        /// Word-style colour menu: Automatic/No Colour entry, preset palette,
        /// recent colours and a "More Colours…" custom picker.
        /// </summary>
        private void ShowColorMenu(FrameworkElement target, ColourMenuKind kind)
        {
            var popup = new Popup
            {
                PlacementTarget = target,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
            };
            var panel = new StackPanel { Margin = new Thickness(4) };

            void Pick(string hex)
            {
                switch (kind)
                {
                    case ColourMenuKind.Font: ApplyColour(hex, true); break;
                    case ColourMenuKind.Highlight: ApplyColour(hex, false); break;
                    case ColourMenuKind.Underline: SetUnderlineColor(hex); break;
                }
                ColourHistory.Record(hex);
                popup.IsOpen = false;
            }

            // Special first entry: Automatic (font) / No Colour (highlight).
            if (kind == ColourMenuKind.Font)
                panel.Children.Add(MenuRow("Automatic", () => { ClearFontColor(); popup.IsOpen = false; }));
            else if (kind == ColourMenuKind.Highlight)
                panel.Children.Add(MenuRow("No Colour", () => { ClearHighlight(); popup.IsOpen = false; }));

            var palette = kind == ColourMenuKind.Highlight ? HighlightPalette : FontColorPalette;
            var wrap = new WrapPanel { Margin = new Thickness(0, kind == ColourMenuKind.Font || kind == ColourMenuKind.Highlight ? 4 : 0, 0, 4) };
            foreach (var (name, hex) in palette)
            {
                var h = hex;
                wrap.Children.Add(Swatch(h, name, () => Pick(h)));
            }
            panel.Children.Add(wrap);

            // Recent colours not already in the preset row.
            var paletteSet = new HashSet<string>(palette.Select(p => p.Hex), StringComparer.OrdinalIgnoreCase);
            var recents = ColourHistory.Items.Where(h => !paletteSet.Contains(h)).Take(10).ToList();
            if (recents.Count > 0)
            {
                panel.Children.Add(new TextBlock { Text = "Recent:", FontSize = 11, Foreground = Brushes.Gray });
                var recentWrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
                foreach (var h in recents)
                    recentWrap.Children.Add(Swatch(h, h, () => Pick(h)));
                panel.Children.Add(recentWrap);
            }

            panel.Children.Add(new Border { Height = 1, Background = SystemColors.ControlDarkBrush, Margin = new Thickness(0, 2, 0, 4) });
            panel.Children.Add(MenuRow("More Colours…", () =>
            {
                popup.IsOpen = false;
                var owner = Window.GetWindow(target);
                var dlg = new Windows.ColourPickerWindow() { Owner = owner };
                if (dlg.ShowDialog() == true && dlg.ResultHex is { } hex)
                    Pick(hex);
            }));

            popup.Child = new Border
            {
                BorderBrush = SystemColors.ControlDarkBrush,
                BorderThickness = new Thickness(1),
                Background = SystemColors.WindowBrush,
                Child = panel,
            };
            popup.IsOpen = true;
        }

        private static FrameworkElement MenuRow(string text, Action onClick)
        {
            var row = new Border
            {
                Padding = new Thickness(8, 3, 16, 3),
                Cursor = Cursors.Hand,
            };
            var tb = new TextBlock { Text = text };
            row.Child = tb;
            row.MouseEnter += (_, _) => row.Background = SystemColors.HighlightBrush;
            row.MouseLeave += (_, _) => row.Background = null;
            row.MouseLeftButtonDown += (_, _) => onClick();
            return row;
        }

        private static Border Swatch(string hex, string tip, Action onClick)
        {
            var swatch = new Border
            {
                Width = 20,
                Height = 20,
                Margin = new Thickness(1),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(0.5),
                Cursor = Cursors.Hand,
                ToolTip = tip,
            };
            swatch.MouseLeftButtonDown += (_, _) => onClick();
            return swatch;
        }

        private void ApplyColour(string hex, bool foreground)
        {
            var property = foreground ? TextElement.ForegroundProperty : TextElement.BackgroundProperty;
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            ApplyProperty(property, brush);
            MacroRecorder.Record(foreground ? "Color" : "Highlight", hex);
        }

        /// <summary>Reset the font colour to automatic (window text colour).</summary>
        public void ClearFontColor()
        {
            var brush = SystemColors.WindowTextBrush;
            brush.Freeze();
            ApplyProperty(TextElement.ForegroundProperty, brush);
            SyncToolbar();
            MacroRecorder.Record("Color", "auto");
        }

        /// <summary>Remove highlighting (no background colour).</summary>
        public void ClearHighlight()
        {
            ApplyProperty(TextElement.BackgroundProperty, Brushes.Transparent);
            SyncToolbar();
            MacroRecorder.Record("Highlight", "none");
        }

        /// <summary>Set font color from a hex string ("#RRGGBB") — macro API.</summary>
        public void SetFontColorHex(string hex) { ApplyColour(hex, true); SyncToolbar(); }

        /// <summary>Set highlight color from a hex string — macro API.</summary>
        public void SetHighlightHex(string hex) { ApplyColour(hex, false); SyncToolbar(); }

        // ---------- Line spacing, paragraph spacing, indent ----------

        /// <summary>Set line spacing multiplier ("1", "1.15", "1.5", "2").</summary>
        public void SetLineSpacing(string tag)
        {
            PlaySpacing(tag);
            MacroRecorder.Record("Spacing", tag);
        }

        private void PlaySpacing(string tag)
        {
            if (Document?.Document is null || !double.TryParse(tag, out var spacing)) return;
            var size = GetValue(ActiveSelection, TextElement.FontSizeProperty) is double s && !double.IsNaN(s)
                ? s
                : ActiveEditor.FontSize;
            var family = GetValue(ActiveSelection, TextElement.FontFamilyProperty) as FontFamily ?? ActiveEditor.FontFamily;
            var lineHeight = size * (family?.LineSpacing ?? 1.2) * spacing;
            foreach (var p in SelectedParagraphs())
                p.LineHeight = lineHeight;
            SchedulePageMerge();
        }

        /// <summary>Set space-before-paragraph in points ("" = auto).</summary>
        public void SetSpaceBefore(string tag)
        {
            PlayParaSpacing(true, tag);
            MacroRecorder.Record("SpaceBefore", tag);
        }

        /// <summary>Set space-after-paragraph in points ("" = auto).</summary>
        public void SetSpaceAfter(string tag)
        {
            PlayParaSpacing(false, tag);
            MacroRecorder.Record("SpaceAfter", tag);
        }

        private void PlayParaSpacing(bool before, string tag)
        {
            if (Document?.Document is null) return;
            const double dipPerPoint = 96.0 / 72.0;
            double? points = double.TryParse(tag, out var pt) ? pt : null;
            foreach (var p in SelectedParagraphs())
            {
                if (points is null)
                {
                    p.Margin = new Thickness(double.NaN);
                    continue;
                }
                var m = EffectiveMargin(p);
                var value = points.Value * dipPerPoint;
                p.Margin = before
                    ? new Thickness(m.Left, value, m.Right, m.Bottom)
                    : new Thickness(m.Left, m.Top, m.Right, value);
            }
            SchedulePageMerge();
        }

        /// <summary>Adjust left indent of selected paragraphs by <paramref name="delta"/> DIPs.</summary>
        public void Indent(double delta)
        {
            PlayIndent(delta);
            MacroRecorder.Record("Indent", delta.ToString(CultureInfo.InvariantCulture));
        }

        private void PlayIndent(double delta)
        {
            if (Document?.Document is null) return;
            foreach (var p in SelectedParagraphs())
            {
                var m = EffectiveMargin(p);
                p.Margin = new Thickness(Math.Max(0, m.Left + delta), m.Top, m.Right, m.Bottom);
            }
            SchedulePageMerge();
        }

        // ---------- Layout tab: page setup presets & absolute indents ----------

        private const double DipPerInch = 96.0;

        /// <summary>Standard paper sizes in DIPs (portrait).</summary>
        public static readonly (string Key, string Label, double W, double H)[] PageSizePresets =
        {
            ("letter", "Letter (8.5 × 11 in)", 8.5 * DipPerInch, 11 * DipPerInch),
            ("tabloid", "Tabloid (11 × 17 in)", 11 * DipPerInch, 17 * DipPerInch),
            ("legal", "Legal (8.5 × 14 in)", 8.5 * DipPerInch, 14 * DipPerInch),
            ("statement", "Statement (5.5 × 8.5 in)", 5.5 * DipPerInch, 8.5 * DipPerInch),
            ("executive", "Executive (7.25 × 10.5 in)", 7.25 * DipPerInch, 10.5 * DipPerInch),
            ("a3", "A3 (29.7 × 42 cm)", 11.69 * DipPerInch, 16.54 * DipPerInch),
            ("a4", "A4 (21 × 29.7 cm)", 8.27 * DipPerInch, 11.69 * DipPerInch),
            ("a5", "A5 (14.8 × 21 cm)", 5.83 * DipPerInch, 8.27 * DipPerInch),
            ("b4", "B4 JIS (25.7 × 36.4 cm)", 10.12 * DipPerInch, 14.33 * DipPerInch),
            ("b5", "B5 JIS (18.2 × 25.7 cm)", 7.17 * DipPerInch, 10.12 * DipPerInch),
            ("env10", "Envelope #10 (9.5 × 4.125 in)", 4.125 * DipPerInch, 9.5 * DipPerInch),
            ("envdl", "Envelope DL (110 × 220 mm)", 4.33 * DipPerInch, 8.66 * DipPerInch),
            ("envc5", "Envelope C5 (162 × 229 mm)", 6.38 * DipPerInch, 9.02 * DipPerInch),
        };

        /// <summary>Margin presets in inches (T, B, L, R). "mirrored" approximates Normal.</summary>
        public static readonly (string Name, double T, double B, double L, double R)[] MarginPresets =
        {
            ("Normal", 1, 1, 1, 1),
            ("Narrow", 0.5, 0.5, 0.5, 0.5),
            ("Moderate", 1, 1, 0.75, 0.75),
            ("Wide", 1, 1, 2, 2),
            ("Mirrored", 1, 1, 1, 1),   // inside/outside mirroring not supported
            ("Office 2003", 1, 1, 1.25, 1.25),
        };

        private (Size Size, Thickness Pad) CurrentPageGeometry() =>
            (new Size(
                Document.Document.PageWidth > 0 ? Document.Document.PageWidth : 816,
                Document.Document.PageHeight > 0 ? Document.Document.PageHeight : 1056),
             Document.Document.PagePadding);

        /// <summary>Apply a named margin preset, keeping current page size.</summary>
        public void ApplyMarginPreset(string name)
        {
            var preset = MarginPresets.FirstOrDefault(m => m.Name == name);
            if (preset.Name is null) return;
            var (size, _) = CurrentPageGeometry();
            ApplyPageSetup(size, new Thickness(
                preset.L * DipPerInch, preset.T * DipPerInch,
                preset.R * DipPerInch, preset.B * DipPerInch),
                Metadata.Header, Metadata.Footer);
        }

        /// <summary>Swap page width/height for landscape (or back to portrait).</summary>
        public void SetOrientation(bool landscape)
        {
            var (size, pad) = CurrentPageGeometry();
            var isLandscape = size.Width > size.Height;
            if (landscape == isLandscape) return;
            ApplyPageSetup(new Size(size.Height, size.Width), pad,
                Metadata.Header, Metadata.Footer);
        }

        /// <summary>Apply a standard paper size (keeps current orientation).</summary>
        public void SetPageSizePreset(string key)
        {
            var preset = PageSizePresets.FirstOrDefault(p => p.Key == key);
            if (preset.Key is null) return;
            var (_, pad) = CurrentPageGeometry();
            var w = preset.W; var h = preset.H;
            var (size, _) = CurrentPageGeometry();
            if (size.Width > size.Height) (w, h) = (h, w); // keep landscape
            ApplyPageSetup(new Size(w, h), pad, Metadata.Header, Metadata.Footer);
        }

        /// <summary>Set absolute left/right indent in points ("" = auto).</summary>
        public void SetIndentLeft(string tag) => PlayAbsoluteIndent(true, tag);
        public void SetIndentRight(string tag) => PlayAbsoluteIndent(false, tag);

        private void PlayAbsoluteIndent(bool left, string tag)
        {
            if (Document?.Document is null) return;
            const double dipPerPoint = 96.0 / 72.0;
            double? points = double.TryParse(tag, out var pt) ? pt : null;
            foreach (var p in SelectedParagraphs())
            {
                if (points is null)
                {
                    p.Margin = new Thickness(double.NaN);
                    continue;
                }
                var m = EffectiveMargin(p);
                var value = points.Value * dipPerPoint;
                p.Margin = left
                    ? new Thickness(value, m.Top, m.Right, m.Bottom)
                    : new Thickness(m.Left, m.Top, value, m.Bottom);
            }
            SchedulePageMerge();
            NoteStructureChanged();
            SyncToolbar();
        }

        private List<Paragraph> SelectedParagraphs()
        {
            var sel = ActiveSelection;
            return BlockTree.AllParagraphs(ActiveDocument)
                .Where(p => p.ContentStart.CompareTo(sel.End) <= 0 && p.ContentEnd.CompareTo(sel.Start) >= 0)
                .ToList();
        }

        private static Thickness EffectiveMargin(Paragraph p) =>
            ParagraphMetrics.EffectiveMargin(p);

        /// <summary>Show the image picker and insert the chosen file.</summary>
        public void PromptInsertImage()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Insert Image",
                Filter = "Images (*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp",
            };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true)
                InsertImage(dialog.FileName);
        }

        /// <summary>Insert an image file at the caret as an inline element.</summary>
        public void InsertImage(string path)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();

                var image = new Image
                {
                    Source = bitmap,
                    MaxWidth = 480,
                    Stretch = Stretch.Uniform,
                };
                var container = new InlineUIContainer(image);
                EditorTags.EnsureObjectId(container);
                InsertInlineAtCaret(container);
                if (_imagePlaceholders) ApplyImagePlaceholders();
            }
            catch
            {
                // Unreadable/unsupported image — ignore.
            }
        }

        private void InsertInlineAtCaret(Inline container)
            => InsertInlineAtPointer(Document, container, Document.CaretPosition);

        /// <summary>Insert an inline at an arbitrary text position in the given
        /// editor (used by drag-move drops as well as caret inserts).</summary>
        private void InsertInlineAtPointer(RichTextBox rtb, Inline container, TextPointer pos)
        {
            var paragraph = pos.Paragraph;
            if (paragraph is null)
            {
                paragraph = new Paragraph();
                rtb.Document.Blocks.Add(paragraph);
                pos = paragraph.ContentStart;
            }

            var offset = paragraph.ContentStart.GetOffsetToPosition(pos);
            var acc = 0;
            Inline? before = null;
            Inline? after = null;
            foreach (var inline in paragraph.Inlines)
            {
                var len = InlineLength(inline);
                if (offset < acc + len)
                {
                    after = inline;
                    break;
                }
                before = inline;
                acc += len;
            }

            if (after is not null) paragraph.Inlines.InsertBefore(after, container);
            else if (before is not null) paragraph.Inlines.InsertAfter(before, container);
            else paragraph.Inlines.Add(container);
            // caret lands just after the inserted inline, not at paragraph end —
            // consecutive inserts stay sequential instead of jumping away
            rtb.CaretPosition = container.ContentEnd;
        }

        /// <summary>Insert a sequence of inlines at the caret (equations, etc.).
        /// Caret lands just after the last inserted inline.</summary>
        public void InsertInlinesAtCaret(IReadOnlyList<Inline> inlines)
        {
            if (inlines.Count == 0) return;
            var caret = Document.CaretPosition;
            var paragraph = caret.Paragraph;
            if (paragraph is null)
            {
                paragraph = new Paragraph();
                Document.Document.Blocks.Add(paragraph);
            }

            var offset = paragraph.ContentStart.GetOffsetToPosition(caret);
            var acc = 0;
            Inline? before = null;
            Inline? after = null;
            foreach (var inline in paragraph.Inlines)
            {
                var len = InlineLength(inline);
                if (offset < acc + len) { after = inline; break; }
                before = inline;
                acc += len;
            }

            if (after is not null)
                foreach (var i in inlines) paragraph.Inlines.InsertBefore(after, i);
            else
                foreach (var i in inlines) paragraph.Inlines.Add(i);

            Document.CaretPosition = inlines[^1].ContentEnd;
            NoteStructureChanged();
            SyncToolbar();
        }

        private static int InlineLength(Inline inline) => inline switch
        {
            Run run => run.Text.Length,
            LineBreak => 1,
            InlineUIContainer => 1,
            Span span => span.Inlines.Sum(InlineLength),
            _ => 0,
        };

        /// <summary>Remove all direct formatting from the selection.</summary>
        public void ClearFormatting()
        {
            ClearAllFormatting();
            SyncToolbar();
            MacroRecorder.Record("Clear");
        }

        private void ClearAllFormatting()
        {
            var sel = ActiveSelection;
            foreach (var prop in new[]
            {
                TextElement.FontWeightProperty,
                TextElement.FontStyleProperty,
                TextElement.FontSizeProperty,
                TextElement.FontFamilyProperty,
                Inline.TextDecorationsProperty,
                Inline.BaselineAlignmentProperty,
            })
            {
                sel.ApplyPropertyValue(prop, DependencyProperty.UnsetValue);
            }
            SchedulePageMerge();
        }

        // ---------- Macro replay ----------

        /// <summary>Replay a recorded sequence of editor actions.</summary>
        public void PlayMacro(IEnumerable<MacroAction> actions)
        {
            foreach (var a in actions)
            {
                switch (a.Name)
                {
                    case "Bold": ToggleFontWeight(); break;
                    case "Italic": ToggleFontStyle(); break;
                    case "Underline": ToggleDecoration(TextDecorationLocation.Underline); break;
                    case "Strike": ToggleDecoration(TextDecorationLocation.Strikethrough); break;
                    case "Subscript": ToggleBaseline(BaselineAlignment.Subscript, BaselineAlignment.Baseline); break;
                    case "Superscript": ToggleBaseline(BaselineAlignment.Superscript, BaselineAlignment.Baseline); break;
                    case "Bullets": ToggleList(TextMarkerStyle.Disc); break;
                    case "Numbers": ToggleList(TextMarkerStyle.Decimal); break;
                    case "ListStyle" when a.Arg is not null && Enum.TryParse<TextMarkerStyle>(a.Arg, out var ms): SetListStyle(ms); break;
                    case "ListLevelUp": IncreaseListLevel(); break;
                    case "ListLevelDown": DecreaseListLevel(); break;
                    case "Clear": ClearAllFormatting(); break;
                    case "Style" when a.Arg is not null: ApplyParagraphStyle(a.Arg); break;
                    case "Font" when a.Arg is not null: ApplyFontName(a.Arg); break;
                    case "Size" when a.Arg is not null && double.TryParse(a.Arg, out var size): ApplyFontSize(size); break;
                    case "Align" when a.Arg is not null && Enum.TryParse<TextAlignment>(a.Arg, true, out var align):
                        ApplyProperty(Paragraph.TextAlignmentProperty, align);
                        break;
                    case "Color" when a.Arg is not null: ApplyRecordedBrush(TextElement.ForegroundProperty, a.Arg); break;
                    case "Highlight" when a.Arg is not null: ApplyRecordedBrush(TextElement.BackgroundProperty, a.Arg); break;
                    case "Spacing": PlaySpacing(a.Arg ?? "1"); break;
                    case "SpaceBefore": PlayParaSpacing(true, a.Arg ?? ""); break;
                    case "SpaceAfter": PlayParaSpacing(false, a.Arg ?? ""); break;
                    case "Indent" when a.Arg is not null && double.TryParse(a.Arg, out var ind): PlayIndent(ind); break;
                    case "SmartQuotes": RunTypographyTool(TypographyTools.SmartQuotes); break;
                    case "Ellipsis": RunTypographyTool(TypographyTools.NormalizeEllipsis); break;
                    case "Whitespace": RunTypographyTool(TypographyTools.CleanWhitespace); break;
                    case "EmptyParagraphs": RunTypographyTool(TypographyTools.RemoveEmptyParagraphs); break;
                    case "TypographyAll": RunTypographyTool(TypographyTools.RunAll); break;
                }
            }
            SyncToolbar();
        }

        // ---------- Developer tab: content controls, design mode, form protection ----------

        /// <summary>Insert an interactive form field (content control) at the caret.</summary>
        public void InsertContentControl(ControlKind kind)
        {
            var el = ContentControlService.Build(kind);
            InsertInlineAtCaret(new InlineUIContainer(el));
        }

        /// <summary>
        /// Insert a mail-merge field at the caret: a plain-text content control
        /// whose Tag is the data-source column name it merges from.
        /// </summary>
        public void InsertMergeField(string fieldName)
        {
            var el = ContentControlService.Build(ControlKind.PlainText, fieldName, fieldName);
            if (el is System.Windows.Controls.Border { Child: System.Windows.Controls.TextBox tb })
                tb.Text = fieldName;
            InsertInlineAtCaret(new InlineUIContainer(el));
            MarkDirty();
        }

        /// <summary>Assign the caret's content control to a protected group.</summary>
        public bool GroupCaretControl(string groupName)
        {
            var root = ContentControlAtCaret();
            var props = root is null ? null : ControlProps.Get(root);
            if (props is null) return false;
            props.Group = groupName.Trim();
            MarkDirty();
            return true;
        }

        /// <summary>Remove the caret's content control from its group.</summary>
        public bool UngroupCaretControl()
        {
            var root = ContentControlAtCaret();
            var props = root is null ? null : ControlProps.Get(root);
            if (props is null || props.Group.Length == 0) return false;
            props.Group = "";
            MarkDirty();
            return true;
        }

        /// <summary>Insert a repeating-section block at the caret.</summary>
        public RepeatingSectionControl InsertRepeatingSection(IReadOnlyList<string> fields, int rows = 3)
        {
            var rs = new RepeatingSectionControl();
            var data = new List<string?[]>();
            for (var i = 0; i < Math.Max(1, rows); i++) data.Add(new string?[fields.Count]);
            rs.SetData(fields, data);
            InsertBlocksAtCaret(new List<Block> { new BlockUIContainer(rs) });
            return rs;
        }

        /// <summary>The document's custom XML part (Developer → XML Mapping).</summary>
        public string CustomXml
        {
            get => CustomXmlPart.GetXml(Document.Document);
            set => CustomXmlPart.SetXml(Document.Document, value ?? "");
        }

        /// <summary>Enumerate content controls with live values for the mapping pane.</summary>
        public List<(FrameworkElement Root, ControlProps Props, string? Value)> EnumerateContentControls()
        {
            var list = new List<(FrameworkElement, ControlProps, string?)>();
            void WalkBlocks(IEnumerable<Block> blocks)
            {
                foreach (var b in blocks)
                {
                    if (b is Paragraph p)
                    {
                        foreach (Inline inline in p.Inlines)
                        {
                            if (inline is not InlineUIContainer c) continue;
                            for (var d = c.Child as DependencyObject; d is not null;
                                 d = System.Windows.Media.VisualTreeHelper.GetParent(d))
                            {
                                if (d is FrameworkElement fe && ControlProps.Get(fe) is { } props)
                                {
                                    list.Add((fe, props, ContentControlService.ReadValue(fe)));
                                    break;
                                }
                            }
                        }
                    }
                    else if (b is Section s) WalkBlocks(s.Blocks);
                    else if (b is List l) foreach (var item in l.ListItems) WalkBlocks(item.Blocks);
                }
            }
            WalkBlocks(Document.Document.Blocks);
            return list;
        }

        /// <summary>Design Mode: show control boundaries and titles.</summary>
        public bool DesignMode => ContentControlService.DesignMode;
        public void SetDesignMode(bool on) => ContentControlService.SetDesignMode(on);

        /// <summary>Properties of the content control at the caret, if any.</summary>
        public FrameworkElement? ContentControlAtCaret() => ContentControlService.AtCaret(Document);

        /// <summary>
        /// Restrict Editing → fill-in-forms mode: locks the document text while
        /// content controls (separate UI elements) stay interactive.
        /// </summary>
        public bool FormProtection
        {
            get => Document.IsReadOnly;
            set => Document.IsReadOnly = value;
        }

        /// <summary>Path of the attached document template (Developer → Document Template).</summary>
        public string? TemplatePath
        {
            get => Metadata.TemplatePath;
            set => Metadata.TemplatePath = value;
        }

        /// <summary>Re-apply template styles on open.</summary>
        public bool UpdateStylesOnOpen
        {
            get => Metadata.UpdateStylesOnOpen;
            set => Metadata.UpdateStylesOnOpen = value;
        }

        /// <summary>Flag the document as modified (metadata-only changes).</summary>
        public void MarkDirty() => SetDirty(true);

        // ---------------- code blocks (Coding tab) ----------------

        /// <summary>The code block the user last clicked into, if any.</summary>
        public CodeBlockControl? ActiveCodeBlock { get; private set; }

        /// <summary>Insert a block-level code listing after the caret's paragraph.</summary>
        public CodeBlockControl InsertCodeBlock(CodeBlockKind kind = CodeBlockKind.Code, string? seedText = null)
        {
            var code = new CodeBlockControl { Kind = kind };
            switch (kind)
            {
                case CodeBlockKind.Terminal:
                    code.LanguageId = "powershell";
                    code.Text = "$ ";
                    break;
                case CodeBlockKind.Diff:
                    code.LanguageId = "csharp";
                    code.Text = "- var x = OldCall();\n+ var x = NewCall();";
                    break;
                case CodeBlockKind.Tree:
                    code.LanguageId = "text";
                    code.Text = "root\n├── src\n│   └── main.cs\n└── README.md";
                    break;
                default:
                    if (seedText is not null) code.Text = seedText;
                    break;
            }
            code.Focused += (_, _) => ActiveCodeBlock = code;

            var container = new BlockUIContainer(code);
            var caretPara = CaretParagraph();
            if (caretPara?.Parent is Section sec)
                sec.Blocks.InsertAfter(caretPara, container);
            else if (caretPara?.Parent is ListItem item)
                item.Blocks.InsertAfter(caretPara, container);
            else if (caretPara is not null)
                Document.Document.Blocks.InsertAfter(caretPara, container);
            else
                Document.Document.Blocks.Add(container);

            NoteStructureChanged();
            Dispatcher.BeginInvoke(() => code.FocusEditor());
            return code;
        }

        private Paragraph? CaretParagraph()
        {
            // TextPointer.Parent chain: Run → (Hyperlink) → Paragraph
            TextElement? el = Document.CaretPosition?.Parent as TextElement;
            while (el is not null)
            {
                if (el is Paragraph para) return para;
                el = el.Parent as TextElement;
            }
            return null;
        }

        // ---------------- inline code / keycaps / snippets ----------------

        /// <summary>Wrap the selection (or insert prompt text) as inline monospace code.</summary>
        public void ToggleInlineCode()
        {
            var sel = ActiveSelection;
            if (sel.IsEmpty) return;
            var text = sel.Text;
            sel.Text = "";
            var tb = new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Consolas"),
                FontSize = Document.FontSize * 0.92,
                Foreground = new SolidColorBrush(Color.FromRgb(0xA3, 0x15, 0x15)),
            };
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(2, 0, 2, 0),
                Child = tb,
            };
            InsertInlineAtCaret(new InlineUIContainer(border) { BaselineAlignment = BaselineAlignment.TextBottom });
            NoteStructureChanged();
        }

        /// <summary>Format the selection as keyboard-keycap badges (split on '+').</summary>
        public void InsertKeycaps()
        {
            var sel = Document.Selection;
            if (sel.IsEmpty) return;
            var keys = sel.Text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (keys.Length == 0) return;
            sel.Text = "";

            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var key in keys)
            {
                var tb = new TextBlock
                {
                    Text = key.Trim(),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = Document.FontSize * 0.85,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)),
                };
                var cap = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x99, 0x99, 0x99)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(0, 0, 2, 0),
                    Child = tb,
                };
                panel.Children.Add(cap);
            }
            InsertInlineAtCaret(new InlineUIContainer(panel) { BaselineAlignment = BaselineAlignment.TextBottom });
            NoteStructureChanged();
        }

        // ---------------- snippet library ----------------

        /// <summary>A named reusable text snippet.</summary>
        public sealed record SnippetItem(string Name, string Content);

        private static readonly (string Name, string Content)[] BuiltinSnippets =
        {
            ("C# file header", "// <copyright file=\"{file}\">\n// </copyright>\n\nnamespace {namespace}\n{\n}\n"),
            ("Using directives", "using System;\nusing System.Collections.Generic;\nusing System.Linq;\n"),
            ("Python shebang", "#!/usr/bin/env python3\n\"\"\"Module docstring.\"\"\"\n\n"),
            ("MIT license", "MIT License\n\nCopyright (c) {year} {author}\n\nPermission is hereby granted, free of charge, to any person obtaining a copy\nof this software and associated documentation files (the \"Software\"), to deal\nin the Software without restriction, including without limitation the rights\nto use, copy, modify, merge, publish, distribute, sublicense, and/or sell\ncopies of the Software, and to permit persons to whom the Software is\nfurnished to do so, subject to the following conditions:\n\nThe above copyright notice and this permission notice shall be included in all\ncopies or substantial portions of the Software.\n"),
            ("TODO marker", "// TODO: describe the work\n"),
        };

        private static string SnippetStorePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "WriterForge", "snippets.json");

        /// <summary>Built-in + user snippets.</summary>
        public List<SnippetItem> GetSnippets()
        {
            var list = BuiltinSnippets.Select(s => new SnippetItem(s.Name, s.Content)).ToList();
            try
            {
                if (File.Exists(SnippetStorePath))
                {
                    var json = File.ReadAllText(SnippetStorePath);
                    var items = System.Text.Json.JsonSerializer.Deserialize<List<SnippetItem>>(json);
                    if (items is not null) list.AddRange(items);
                }
            }
            catch { /* corrupt store shouldn't break the menu */ }
            return list;
        }

        /// <summary>Save the current selection as a named snippet.</summary>
        public void SaveSelectionAsSnippet(string name)
        {
            var text = Document.Selection.Text;
            if (string.IsNullOrWhiteSpace(text)) return;
            var store = new List<SnippetItem>();
            try
            {
                if (File.Exists(SnippetStorePath))
                {
                    var items = System.Text.Json.JsonSerializer.Deserialize<List<SnippetItem>>(File.ReadAllText(SnippetStorePath));
                    if (items is not null) store = items;
                }
            }
            catch { }
            store.RemoveAll(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            store.Add(new SnippetItem(name, text));
            Directory.CreateDirectory(Path.GetDirectoryName(SnippetStorePath)!);
            File.WriteAllText(SnippetStorePath, System.Text.Json.JsonSerializer.Serialize(store));
        }

        /// <summary>Insert snippet text at the caret.</summary>
        public void InsertSnippet(string content)
        {
            Document.Selection.Text = content;
            NoteStructureChanged();
        }

        /// <summary>Replace the current selection with text. False when nothing is selected.</summary>
        public bool ReplaceSelectionText(string text)
        {
            var sel = Document.Selection;
            if (sel.IsEmpty) return false;
            sel.Text = text;
            NoteStructureChanged();
            return true;
        }

        // ---------------- code block ribbon actions ----------------

        public void SetActiveCodeLanguage(string lang) { if (ActiveCodeBlock is { } c) c.LanguageId = lang; }
        public void SetActiveCodeTheme(string theme) { if (ActiveCodeBlock is { } c) c.Theme = theme; }
        public void SetActiveCodeLineNumbers(bool on) { if (ActiveCodeBlock is { } c) c.ShowLineNumbers = on; }
        public void SetActiveCodeWordWrap(bool on) { if (ActiveCodeBlock is { } c) c.WordWrapEnabled = on; }
        public void SetActiveCodeIndent(int size) { if (ActiveCodeBlock is { } c) c.IndentSize = size; }
        public void SetActiveCodeReadOnly(bool ro) { if (ActiveCodeBlock is { } c) c.ReadOnly = ro; }

        /// <summary>Highlight kind: 0 clear, 1 focus, 2 added, 3 removed — applied to the editor's selected lines (or caret line).</summary>
        public void HighlightActiveCodeLines(int kind)
        {
            var c = ActiveCodeBlock;
            if (c is null) return;
            var (first, last) = c.SelectedLineRange();
            c.SetLineHighlightRange(first, last, kind);
        }

        /// <summary>Add a numbered callout badge to the caret line of the active code block.</summary>
        public void AddCalloutToActiveCode()
        {
            var c = ActiveCodeBlock;
            if (c is null) return;
            var next = c.Callouts.Values.DefaultIfEmpty(0).Max() + 1;
            c.SetCallout(c.CaretLine, next);
        }

        /// <summary>Copy the active code block as raw / markdown / svg / png.</summary>
        public void CopyActiveCodeAs(string format)
        {
            var c = ActiveCodeBlock;
            if (c is null) return;
            switch (format)
            {
                case "raw":
                    ClipboardWrites.SetText(c.FullText);
                    break;
                case "markdown":
                    ClipboardWrites.SetText($"```{c.LanguageId}\n{c.FullText}\n```");
                    break;
                case "svg":
                    ClipboardWrites.SetText(CodeBlockSvg.Export(c));
                    break;
                case "png":
                    try
                    {
                        var scale = 2.0;
                        c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        c.Arrange(new Rect(c.ListingSize));
                        var w = Math.Max(10, (int)Math.Ceiling(c.ActualWidth > 0 ? c.ActualWidth * scale : 640));
                        var h = Math.Max(10, (int)Math.Ceiling(c.ActualHeight > 0 ? c.ActualHeight * scale : 120));
                        var rtb = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                        rtb.Render(c);
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(rtb));
                        using var ms = new MemoryStream();
                        enc.Save(ms);
                        ClipboardWrites.SetImage(rtb);
                    }
                    catch { ClipboardWrites.SetText(c.Text); }
                    break;
            }
        }

        // ---------------- captions ----------------

        private string _captionLabel = "Listing";
        private int _captionCounter;

        /// <summary>"Listing N." style auto caption for the active code block.</summary>
        public void InsertActiveCodeCaption(bool below = false)
        {
            if (ActiveCodeBlock is not { } c) return;
            c.Caption = $"{_captionLabel} {_captionCounter + 1}.";
            c.CaptionBelow = below;
            _captionCounter++;
        }

        /// <summary>Move the existing caption below/above the active block.</summary>
        public void SetActiveCodeCaptionBelow(bool below)
        {
            if (ActiveCodeBlock is { } c)
            {
                c.CaptionBelow = below;
                if (c.Caption.Length == 0) InsertActiveCodeCaption(below);
            }
        }

        public void SetCaptionLabel(string label) => _captionLabel = label;

        /// <summary>Fold the selected lines of the active code block into an omission marker.</summary>
        public void ElideActiveCodeLines() => ActiveCodeBlock?.ElideSelectedLines();

        /// <summary>Toggle keep-together on whichever embedded block is active.</summary>
        public void ToggleActiveBlockKeepTogether()
        {
            if (ActiveCodeBlock is { } c) c.KeepTogether = !c.KeepTogether;
            else if (ActiveTree is { } t) t.KeepTogether = !t.KeepTogether;
        }

        /// <summary>Set/clear the print-width guide on the active code block.</summary>
        public void SetActiveCodeGuide(int column, bool warn)
        {
            if (ActiveCodeBlock is { } c) { c.GuideColumn = column; c.GuideWarn = warn; }
        }

        /// <summary>Toggle auto-scale-font-to-fit on the active code block.</summary>
        public void ToggleActiveCodeAutoFit() { if (ActiveCodeBlock is { } c) c.AutoFitFont = !c.AutoFitFont; }

        /// <summary>Set connector style ("box"/"vector") on the active tree.</summary>
        public void SetTreeStyle(string style) { if (ActiveTree is { } t) t.ConnectorStyle = style; }

        /// <summary>Focus the aligned comment column on the active tree's selected node.</summary>
        public void EditActiveTreeComment() => ActiveTree?.EditSelectedComment();

        /// <summary>The directory tree the user last clicked into, if any.</summary>
        public DirectoryTreeControl? ActiveTree { get; private set; }

        /// <summary>Insert a directory tree block after the caret's paragraph.</summary>
        public DirectoryTreeControl InsertDirectoryTree(TreeNode? root = null)
        {
            root ??= new TreeNode { Name = "project", IsFolder = true };
            // ensure a usable starter structure
            if (root.Children.Count == 0)
            {
                var src = new TreeNode { Name = "src", IsFolder = true, Parent = root };
                var main = new TreeNode { Name = "main.cs", IsFolder = false, Parent = src };
                src.Children.Add(main);
                var readme = new TreeNode { Name = "README.md", IsFolder = false, Parent = root };
                root.Children.Add(src);
                root.Children.Add(readme);
            }
            var tree = new DirectoryTreeControl { Root = root };
            tree.Focused += (_, _) => ActiveTree = tree;

            var container = new BlockUIContainer(tree);
            var caretPara = CaretParagraph();
            if (caretPara?.Parent is Section sec)
                sec.Blocks.InsertAfter(caretPara, container);
            else if (caretPara?.Parent is ListItem item)
                item.Blocks.InsertAfter(caretPara, container);
            else if (caretPara is not null)
                Document.Document.Blocks.InsertAfter(caretPara, container);
            else
                Document.Document.Blocks.Add(container);

            NoteStructureChanged();
            Dispatcher.BeginInvoke(() => tree.Focus());
            return tree;
        }

        // ---------------- tree node ops (act on ActiveTree.SelectedNode) ----------------

        public void TreeIndent() { if (ActiveTree?.SelectedNode is { } n && DirectoryTree.IndentNode(n)) ActiveTree.Rebuild(); }
        public void TreeOutdent() { if (ActiveTree?.SelectedNode is { } n && DirectoryTree.OutdentNode(n)) ActiveTree.Rebuild(); }
        public void TreeAddFolder() { if (ActiveTree?.SelectedNode is { } n) { DirectoryTree.AddChild(n, "New Folder", true); ActiveTree.Rebuild(); } }
        public void TreeAddFile() { if (ActiveTree?.SelectedNode is { } n) { DirectoryTree.AddChild(n, "New File", false); ActiveTree.Rebuild(); } }
        public void TreeDelete() { if (ActiveTree?.SelectedNode is { } n && n.Parent is not null) { DirectoryTree.DeleteNode(n); ActiveTree.Rebuild(); } }
        public void TreeMoveUp() { if (ActiveTree?.SelectedNode is { } n && DirectoryTree.MoveNode(n, -1)) ActiveTree.Rebuild(); }
        public void TreeMoveDown() { if (ActiveTree?.SelectedNode is { } n && DirectoryTree.MoveNode(n, +1)) ActiveTree.Rebuild(); }
        public void TreeSort() { if (ActiveTree?.SelectedNode is { } n) { DirectoryTree.SortChildren(n); ActiveTree.Rebuild(); } }

        /// <summary>Parse pasted tree text into a block.</summary>
        public DirectoryTreeControl InsertParsedTree(string text)
            => InsertDirectoryTree(DirectoryTree.ParseTreeText(text));

        /// <summary>Import a folder into a new tree block (depth-limited, ignore presets).</summary>
        /// <param name="live">When true the tree re-scans the folder on each open.</param>
        public DirectoryTreeControl InsertImportedTree(string folderPath, int maxDepth = 4, bool live = true)
        {
            var tree = InsertDirectoryTree(DirectoryTree.ImportFolder(folderPath, maxDepth));
            if (live)
            {
                tree.SourcePath = folderPath;
                tree.SourceDepth = maxDepth;
            }
            return tree;
        }

        /// <summary>Point the active tree at a real folder and re-scan it.</summary>
        public bool TreeLinkFolder(string folderPath)
        {
            if (ActiveTree is null) return false;
            ActiveTree.SourcePath = folderPath;
            ActiveTree.SourceDepth = 4;
            ActiveTree.Root = DirectoryTree.ImportFolder(folderPath, 4);
            return true;
        }

        /// <summary>Re-scan the active tree's source folder, if linked.</summary>
        public bool TreeRefresh()
        {
            if (ActiveTree is not { SourcePath.Length: > 0 } t || !Directory.Exists(t.SourcePath)) return false;
            t.Root = DirectoryTree.ImportFolder(t.SourcePath, t.SourceDepth);
            return true;
        }

        /// <summary>Plain-text rendering of the active tree (for copy).</summary>
        public string? ActiveTreeText
        {
            get
            {
                var t = ActiveTree;
                if (t is null) return null;
                var sb = new System.Text.StringBuilder();
                foreach (var r in DirectoryTree.Flatten(t.Root, t.Root.Name != "root" || t.Root.Children.Count == 0))
                {
                    var name = r.Node.IsFolder ? r.Node.Name + "/" : r.Node.Name;
                    sb.Append(r.Prefix).Append(name);
                    if (r.Node.Comment.Length > 0) sb.Append("   # ").Append(r.Node.Comment);
                    sb.Append('\n');
                }
                return sb.ToString();
            }
        }

        /// <summary>Insert a bordered table from row data (truth tables etc.).</summary>
        public void InsertTableData(IReadOnlyList<IReadOnlyList<string>> rows)
        {
            if (rows.Count == 0) return;
            var cols = rows.Max(r => r.Count);
            var group = new TableRowGroup();
            foreach (var rowData in rows)
            {
                var row = new TableRow();
                for (var c = 0; c < cols; c++)
                {
                    var text = c < rowData.Count ? rowData[c] : "";
                    var cell = NewTableCell();
                    cell.Blocks.Clear();
                    var para = new Paragraph(new Run(text));
                    para.TextAlignment = c == 0 ? TextAlignment.Center : TextAlignment.Left;
                    cell.Blocks.Add(para);
                    row.Cells.Add(cell);
                }
                group.Rows.Add(row);
            }
            var table = new Table
            {
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(0.5),
            };
            table.RowGroups.Add(group);
            var caretParagraph = Document.CaretPosition.Paragraph;
            var blocks = caretParagraph is null ? null : ParentBlocksOf(caretParagraph);
            if (blocks is null) Document.Document.Blocks.Add(table);
            else if (caretParagraph is not null) blocks.InsertBefore(caretParagraph, table);
            else blocks.Add(table);
            NoteStructureChanged();
            SyncToolbar();
        }


        /// <summary>
        /// Canonical chord string for a key+modifiers pair ("Ctrl+Alt+1"),
        /// shared by style shortcuts and the Format→Shortcut Key dialog.
        /// </summary>
        internal static string ChordOf(Key key, ModifierKeys mods)
        {
            var parts = new List<string>();
            if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
            if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
            parts.Add(KeyName(key));
            return string.Join("+", parts);
        }

        private static string KeyName(Key key) => key switch
        {
            >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => ((int)(key - Key.NumPad0)).ToString(),
            >= Key.A and <= Key.Z => ((char)('A' + (key - Key.A))).ToString(),
            _ => key.ToString(),
        };

        /// <summary>
        /// Style shortcuts (Format → Shortcut Key): a chord matching a style's
        /// record applies that style. Checked before other key handling.
        /// </summary>
        private bool TryStyleShortcut(KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.None) return false;
            var chord = ChordOf(e.Key, Keyboard.Modifiers);
            var candidates = GetParagraphStyles().Select(s => s.Key)
                .Concat(GetCharacterStyleKeys());
            foreach (var key in candidates)
            {
                if (EffectiveStyleRecord(key)?.Shortcut == chord)
                {
                    SetStyle(key);
                    return true;
                }
            }
            return false;
        }

        private void EditorControl_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_dragMoved && e.Key == Key.Escape)
            {
                CancelImageDrag();
                e.Handled = true;
                return;
            }
            if (TryStyleShortcut(e))
            {
                e.Handled = true;
                return;
            }
            // Options → Smart cursoring: Ctrl+←/→ jump by whole words.
            if (_smartCursoring && Keyboard.Modifiers == ModifierKeys.Control &&
                (e.Key == Key.Left || e.Key == Key.Right) &&
                Keyboard.FocusedElement is RichTextBox navRtb)
            {
                MoveCaretWord(navRtb, e.Key == Key.Right);
                e.Handled = true;
                return;
            }
            // Tab in any RichTextBox descendant — the master Document AND the
            // paged page-slice editors. Document_KeyDown only sees the master
            // RTB, so slice keystrokes are handled here where PreviewKeyDown
            // tunnels down to them. Code blocks use AvalonEdit (not RTB) and
            // are unaffected.
            if (e.Key == Key.Tab && Keyboard.FocusedElement is RichTextBox)
            {
                var tabHandled = Keyboard.Modifiers == ModifierKeys.Shift
                    ? OutdentListItem()
                    : Keyboard.Modifiers == ModifierKeys.None && IndentListItem();
                if (!tabHandled && Keyboard.Modifiers == ModifierKeys.None)
                    tabHandled = InsertTabAtCaret();
                if (tabHandled)
                {
                    e.Handled = true;
                    NoteStructureChanged();
                    SyncToolbar();
                }
                return;
            }
            // Enter in a body editor: the split paragraph takes the style's
            // "style for following paragraph" (Word behaviour). Detected after
            // the split via a queued callback — see ApplyPendingFollowingStyle.
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None &&
                Keyboard.FocusedElement is RichTextBox rtb &&
                (ReferenceEquals(rtb, Document) || PagePreview.GetPageDocuments().Contains(rtb.Document)))
            {
                var para = rtb.CaretPosition?.Paragraph;
                var key = para is null ? null : EditorTags.GetStyleKey(para);
                var following = key is null ? null : EffectiveStyleRecord(key)?.FollowingStyle;
                if (following is not null && following != key)
                {
                    _pendingFollowing = (para!, following);
                    Dispatcher.BeginInvoke(new Action(ApplyPendingFollowingStyle),
                        DispatcherPriority.Input);
                }
            }
        }

        /// <summary>Ctrl+arrow word-wise caret move (Smart cursoring option).</summary>
        private static void MoveCaretWord(RichTextBox rtb, bool forward)
        {
            var caret = rtb.CaretPosition;
            var para = caret?.Paragraph;
            if (para is null) return;
            var offset = para.ContentStart.GetOffsetToPosition(caret!);
            var text = PlainText(para);
            if (offset > text.Length) offset = text.Length;
            var i = offset;
            if (forward)
            {
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                while (i < text.Length && !char.IsWhiteSpace(text[i])) i++;
            }
            else
            {
                while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
                while (i > 0 && !char.IsWhiteSpace(text[i - 1])) i--;
            }
            var target = para.ContentStart.GetPositionAtOffset(i);
            if (target is not null) rtb.CaretPosition = target;
        }

        private void ApplyRecordedBrush(DependencyProperty property, string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            ApplyProperty(property, brush);
        }

        // ---------- Services: stats, typography, find/replace ----------

        /// <summary>Apply Title/Author from the Document Properties dialog; marks the document dirty when changed.</summary>
        public void SetDocumentProperties(string? title, string? author)
        {
            var t = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
            var a = string.IsNullOrWhiteSpace(author) ? null : author.Trim();
            if (Metadata.Title == t && Metadata.Author == a) return;
            Metadata.Title = t;
            Metadata.Author = a;
            SetDirty(true);
        }

        /// <summary>Show the document statistics dialog.</summary>
        public void ShowStatistics()
        {
            var stats = DocumentStatsService.Analyze(Document.Document);
            var structure = DocumentStructureService.Analyze(Document.Document);
            var owner = Window.GetWindow(this);
            new DocumentStatsWindow(stats, structure) { Owner = owner }.ShowDialog();
        }

        /// <summary>Run a typography cleanup tool; returns the number of changes made.</summary>
        private int RunTypographyTool(Func<FlowDocument, int> tool)
        {
            var changes = tool(Document.Document);
            if (changes > 0) SetDirty(true);
            return changes;
        }

        public int SmartQuotes() => RunTypographyTool(TypographyTools.SmartQuotes);
        public int NormalizeEllipsis() => RunTypographyTool(TypographyTools.NormalizeEllipsis);
        public int CleanWhitespace() => RunTypographyTool(TypographyTools.CleanWhitespace);
        public int RemoveEmptyParagraphs() => RunTypographyTool(TypographyTools.RemoveEmptyParagraphs);
        public int RunAllTypography() => RunTypographyTool(TypographyTools.RunAll);

        // ---------- Writing analysis ----------

        private static readonly SolidColorBrush AnalysisBrush = CreateFrozenBrush(0xFF, 0xEB, 0x3B);
        private readonly List<TextRange> _analysisHighlights = new();

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>Apply page size, margins, and running header/footer text.</summary>
        public void ApplyPageSetup(Size pageSize, Thickness margins, string? header, string? footer)
        {
            _suspendDirty = true;
            try
            {
                Document.Document.PageWidth = pageSize.Width;
                Document.Document.PageHeight = pageSize.Height;
                var gutter = Metadata.Gutter ?? 0;
                Document.Document.PagePadding = new Thickness(
                    margins.Left + gutter, margins.Top, margins.Right, margins.Bottom);
            }
            finally
            {
                _suspendDirty = false;
            }
            Metadata.Header = string.IsNullOrWhiteSpace(header) ? null : header.Trim();
            Metadata.Footer = string.IsNullOrWhiteSpace(footer) ? null : footer.Trim();
            Metadata.PageWidth = pageSize.Width;
            Metadata.PageHeight = pageSize.Height;
            Metadata.MarginLeft = margins.Left;
            Metadata.MarginTop = margins.Top;
            Metadata.MarginRight = margins.Right;
            Metadata.MarginBottom = margins.Bottom;
            // If the caret sits inside a section, update that section's overrides too.
            if (ActiveSectionRecord() is { } rec)
            {
                rec.PageWidth = pageSize.Width;
                rec.PageHeight = pageSize.Height;
                rec.MarginLeft = margins.Left;
                rec.MarginTop = margins.Top;
                rec.MarginRight = margins.Right;
                rec.MarginBottom = margins.Bottom;
            }
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        // ---------- Design tab (themes, style sets, page background) ----------

        /// <summary>Rebuild built-in styles from metadata and re-apply to styled paragraphs.</summary>
        private void RefreshThemeStyles(bool markDirty = true)
        {
            _themeStyles = ThemeService.BuildStyles(Metadata);
            _effectiveCache.Clear();
            var ruleBrush = ThemeService.ParseColor(Metadata.AccentColor) ?? Brushes.Gray;
            _builtInStyles = new Dictionary<string, Style>(_themeStyles);

            // Rebuild every key that carries an explicit record (template def or
            // custom style) or sits under a non-default based-on chain.
            var keys = new HashSet<string>(_themeStyles.Keys, StringComparer.Ordinal);
            if (Metadata.StyleDefinitions is { } defs)
                foreach (var d in defs)
                    if (!string.IsNullOrEmpty(d.Key)) keys.Add(d.Key);
            foreach (var c in _customStyles) keys.Add(c.Key);

            foreach (var key in keys)
            {
                if (FindExplicitStyleRecord(key) is null && DefaultParentFor(key) is null)
                    continue; // untouched root style — keep the theme style as-is
                var eff = EffectiveStyleRecord(key);
                if (eff is not null)
                    _builtInStyles[key] = ThemeService.BuildStyleFromRecord(eff, ruleBrush);
            }

            foreach (var para in BlockTree.AllParagraphs(Document.Document))
            {
                var key = EditorTags.GetStyleKey(para);
                if (key is not null && _builtInStyles.TryGetValue(key, out var style))
                    para.Style = style;
            }
            Document.FontFamily = FontManager.FontFamilyFor(ThemeService.BodyFontFor(Metadata));
            SyncPageChrome();
            if (markDirty) SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        /// <summary>Push page-background settings (color, watermark, border) to the preview.</summary>
        private void SyncPageChrome()
        {
            PagePreview.ApplyChrome(Metadata);
            Document.Background = ThemeService.ParseColor(Metadata.PageColor) ?? Brushes.White;
        }

        /// <summary>Apply a built-in theme (font pair + accent reset).</summary>
        public void ApplyTheme(string name)
        {
            var theme = ThemeService.Themes.FirstOrDefault(t => t.Name == name);
            if (theme is null) return;
            Metadata.ThemeName = theme.Name;
            Metadata.HeadingFont = theme.HeadingFont;
            Metadata.BodyFont = theme.BodyFont;
            Metadata.StyleSet = null;
            RefreshThemeStyles();
        }

        /// <summary>Apply a style set ("Basic (Simple)" resets to base).</summary>
        public void ApplyStyleSet(string name)
        {
            Metadata.StyleSet = name == "Basic (Simple)" ? null : name;
            RefreshThemeStyles();
        }

        /// <summary>Set heading/body fonts independently of a theme.</summary>
        public void SetThemeFonts(string headingFont, string bodyFont)
        {
            Metadata.HeadingFont = headingFont;
            Metadata.BodyFont = bodyFont;
            Metadata.ThemeName = null;
            RefreshThemeStyles();
        }

        /// <summary>Set the theme accent color (drives heading rules + hyperlinks).</summary>
        public void SetAccentColor(string hex)
        {
            Metadata.AccentColor = hex;
            var brush = ThemeService.ParseColor(hex);
            if (brush is not null)
            {
                foreach (var link in BlockTree.AllInlines(Document.Document).OfType<Hyperlink>())
                    link.Foreground = brush;
            }
            RefreshThemeStyles();
        }

        /// <summary>Apply a paragraph-spacing preset document-wide.</summary>
        public void ApplySpacingPreset(string name)
        {
            Metadata.ParagraphSpacing = name == "Default" ? null : name;
            ThemeService.ApplySpacing(Document.Document, Metadata);
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        /// <summary>Set the page background color (null/empty = white).</summary>
        public void SetPageColor(string? hex)
        {
            Metadata.PageColor = string.IsNullOrWhiteSpace(hex) ? null : hex;
            SyncPageChrome();
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        /// <summary>Set a text watermark (null text removes it).</summary>
        public void SetWatermark(string? text, string? font = null, double size = 0,
            string? color = null, bool diagonal = true, bool semitransparent = true)
        {
            Metadata.WatermarkText = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            Metadata.WatermarkFont = font;
            Metadata.WatermarkSize = size > 0 ? size : null;
            Metadata.WatermarkColor = color;
            Metadata.WatermarkLayout = diagonal ? "diagonal" : "horizontal";
            SyncPageChrome();
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        /// <summary>Set the page border (null color removes it).</summary>
        public void SetPageBorder(string? colorHex, double widthPt = 1, string style = "single")
        {
            Metadata.PageBorderColor = string.IsNullOrWhiteSpace(colorHex) ? null : colorHex;
            Metadata.PageBorderWidth = widthPt;
            Metadata.PageBorderStyle = style;
            SyncPageChrome();
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        // ---------- Page-level features (numbers, lines, alignment, headers) ----------

        /// <summary>Set the page-number position (null = legacy "Page X of Y" footer) and format.</summary>
        public void SetPageNumber(string? position, string format = "decimal")
        {
            Metadata.PageNumberPosition = position;
            Metadata.PageNumberFormat = format;
            SyncPageChrome();
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        /// <summary>Set margin line numbering: "continuous" | "restart-page" | null = off.</summary>
        public void SetLineNumbering(string? mode)
        {
            Metadata.LineNumbering = mode;
            SyncPageChrome();
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        /// <summary>Vertical alignment of page content: "top" | "center" | "bottom".</summary>
        public void SetVerticalAlignment(string? mode)
        {
            Metadata.VerticalAlignment = mode;
            SyncPageChrome();
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        /// <summary>Set the binding gutter (extra left margin), in DIPs.</summary>
        public void SetGutter(double? dips)
        {
            var oldGutter = Metadata.Gutter ?? 0;
            Metadata.Gutter = dips is > 0 ? dips : null;
            var w = Document.Document.PageWidth > 0 ? Document.Document.PageWidth : 816;
            var h = Document.Document.PageHeight > 0 ? Document.Document.PageHeight : 1056;
            var pad = Document.Document.PagePadding;
            var rawLeft = Math.Max(0, pad.Left - oldGutter);
            ApplyPageSetup(new Size(w, h),
                new Thickness(rawLeft, pad.Top, pad.Right, pad.Bottom),
                Metadata.Header, Metadata.Footer);
        }

        /// <summary>Re-render pages after header/footer metadata was changed externally (e.g. the Header/Footer dialog).</summary>
        public void HeaderFooterChanged()
        {
            SyncPageChrome();
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        /// <summary>Toggle different odd/even and first-page headers/footers.</summary>
        public void SetHeaderFooterVariants(bool differentOddEven, bool differentFirstPage)
        {
            Metadata.DifferentOddEven = differentOddEven;
            Metadata.DifferentFirstPage = differentFirstPage;
            SyncPageChrome();
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        // ---------- Columns & section breaks (Layout tab) ----------

        /// <summary>The SectionRecord in effect at the caret, or null before the first break.</summary>
        private SectionRecord? ActiveSectionRecord()
        {
            if (Metadata.Sections is not { Count: > 0 } sections) return null;
            var caretPara = Document.CaretPosition.Paragraph;
            SectionRecord? active = null;
            foreach (var b in BlockTree.FlowBlocks(Document.Document))
            {
                if (ReferenceEquals(b, caretPara)) break;
                if (b is Paragraph p && EditorTags.GetSectionBreak(p) is > 0 and var v
                    && v - 1 < sections.Count)
                    active = sections[v - 1];
            }
            return active;
        }

        /// <summary>
        /// Set the column count (1 = single) and column-rule flag for the
        /// section at the caret (or the whole document before the first break).
        /// </summary>
        public void SetColumns(int count, bool rule = false)
        {
            count = Math.Clamp(count, 1, 8);
            Metadata.Columns = count;
            Metadata.ColumnRule = rule && count > 1;
            if (ActiveSectionRecord() is { } rec)
            {
                rec.Columns = count;
                rec.ColumnRule = Metadata.ColumnRule;
            }
            SetDirty(true);
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        /// <summary>Current column state for ribbon checkmarks.</summary>
        public (int Count, bool Rule) GetColumnsState()
        {
            var rec = ActiveSectionRecord();
            return rec is not null ? (rec.Columns, rec.ColumnRule) : (Metadata.Columns, Metadata.ColumnRule);
        }

        /// <summary>
        /// Insert a section break at the caret. The current page geometry and
        /// column settings are snapshotted into a new <see cref="SectionRecord"/>
        /// so later sections can diverge; <paramref name="breakType"/> is
        /// nextPage | continuous | evenPage | oddPage.
        /// </summary>
        public void InsertSectionBreak(string breakType = "nextPage")
        {
            var caret = Document.CaretPosition;
            if (caret.Paragraph is null) return;

            Metadata.Sections ??= new List<SectionRecord>();
            var rec = new SectionRecord
            {
                BreakType = breakType,
                Columns = Metadata.Columns,
                ColumnRule = Metadata.ColumnRule,
                PageWidth = Metadata.PageWidth,
                PageHeight = Metadata.PageHeight,
                MarginLeft = Metadata.MarginLeft,
                MarginTop = Metadata.MarginTop,
                MarginRight = Metadata.MarginRight,
                MarginBottom = Metadata.MarginBottom,
            };
            Metadata.Sections.Add(rec);

            // Split at the caret, then insert a dedicated empty marker paragraph
            // between the head and tail so no real text is swallowed by the marker.
            caret.InsertParagraphBreak();
            if (caret.Paragraph is not { } tail) { NoteStructureChanged(); return; }

            var siblings = tail.Parent switch
            {
                FlowDocument d => d.Blocks,
                Section s => s.Blocks,
                ListItem li => li.Blocks,
                _ => null,
            };
            if (siblings is null) { NoteStructureChanged(); return; }

            var marker = new Paragraph { FontSize = 1 };
            EditorTags.SetSectionBreak(marker, Metadata.Sections.Count);
            var blocks = siblings.Cast<Block>().ToList();
            var idx = blocks.IndexOf(tail);
            if (idx > 0) siblings.InsertAfter(blocks[idx - 1], marker);
            else siblings.InsertBefore(tail, marker);

            NoteStructureChanged();
            SyncToolbar();
        }

        /// <summary>Remove the section break at the caret's paragraph, if any.</summary>
        public void RemoveSectionBreak()
        {
            var para = Document.CaretPosition.Paragraph;
            if (para is null || EditorTags.GetSectionBreak(para) == 0) return;
            var siblings = para.Parent switch
            {
                FlowDocument d => d.Blocks,
                Section s => s.Blocks,
                ListItem li => li.Blocks,
                _ => null,
            };
            siblings?.Remove(para);
            NoteStructureChanged();
            SyncToolbar();
        }

        /// <summary>Current design values for the ribbon galleries.</summary>
        public (string? Theme, string? StyleSet, string? HeadingFont, string? BodyFont,
                string? Accent, string? Spacing, string? PageColor, string? Watermark) GetDesignState() =>
            (Metadata.ThemeName, Metadata.StyleSet, Metadata.HeadingFont, Metadata.BodyFont,
             Metadata.AccentColor, Metadata.ParagraphSpacing, Metadata.PageColor, Metadata.WatermarkText);

        /// <summary>Apply the user's saved default design to a fresh document.</summary>
        public void ApplyDefaultDesign(AppSettings settings)
        {
            if (settings.DefaultThemeName is not null) Metadata.ThemeName = settings.DefaultThemeName;
            if (settings.DefaultHeadingFont is not null) Metadata.HeadingFont = settings.DefaultHeadingFont;
            if (settings.DefaultBodyFont is not null) Metadata.BodyFont = settings.DefaultBodyFont;
            if (settings.DefaultAccentColor is not null) Metadata.AccentColor = settings.DefaultAccentColor;
            if (settings.DefaultStyleSet is not null) Metadata.StyleSet = settings.DefaultStyleSet;
            if (settings.DefaultSpacing is not null) Metadata.ParagraphSpacing = settings.DefaultSpacing;
            if (settings.DefaultFontSize is { } dfs)
            {
                Metadata.DefaultFontSize = dfs;
                Document.FontSize = dfs;
            }
            RefreshThemeStyles(markDirty: false);
            ThemeService.ApplySpacing(Document.Document, Metadata);
        }

        /// <summary>Lock the current design as the default for new documents.</summary>
        public void SaveDesignAsDefault(AppSettings settings)
        {
            settings.DefaultThemeName = Metadata.ThemeName;
            settings.DefaultHeadingFont = Metadata.HeadingFont;
            settings.DefaultBodyFont = Metadata.BodyFont;
            settings.DefaultAccentColor = Metadata.AccentColor;
            settings.DefaultStyleSet = Metadata.StyleSet;
            settings.DefaultSpacing = Metadata.ParagraphSpacing;
            settings.Save();
        }

        /// <summary>
        /// Capture the document's current presentation settings and paragraph
        /// styles into a .forgedotm template package (Save as Template).
        /// </summary>
        public TemplatePackage ExportTemplatePackage(string name)
        {
            var defaults = new DocumentMetadata();
            defaults.CopyPresentationFrom(Metadata);

            var styles = new List<TemplateStyleRecord>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            void Capture(string key, string styleName, Style? style)
            {
                if (style is null || !seen.Add(key)) return;
                styles.Add(ThemeService.CaptureStyle(key, styleName, style));
            }

            // Built-ins + template-defined styles live in _builtInStyles.
            foreach (var (styleName, key) in GetParagraphStyles())
            {
                if (BuiltInStyles.Any(b => b.Key == key) ||
                    Metadata.StyleDefinitions?.Any(d => d.Key == key) == true)
                    Capture(key, styleName, _builtInStyles.TryGetValue(key, out var s) ? s : null);
            }
            // Session custom styles live as resources.
            foreach (var r in _customStyles)
                Capture(r.Key, r.Name, Resources.Contains(r.Key) ? Resources[r.Key] as Style : null);

            return new TemplatePackage
            {
                Name = name,
                Defaults = defaults,
                Styles = styles,
            };
        }

        /// <summary>Run the pagination engine; returns page/footnote counts for diagnostics.</summary>
        public string GetPaginationDebug()
        {
            var pages = PaginationEngine.Paginate(Document.Document, Metadata.Header, Metadata.Footer, Metadata);
            var sheets = pages.Select(p => p.SheetId).Distinct().Count();
            var footnotes = pages.Sum(p => p.Footnotes.Count);
            var lines = pages.Sum(p => p.Lines.Count);
            return $"Pages: {sheets}    Lines: {lines}    Page-footnotes: {footnotes}";
        }

        /// <summary>Run the writing-analysis pass over the document.</summary>
        /// <param name="characterNames">Configured character names to count (may be null/empty).</param>
        public AnalysisReport AnalyzeDocument(IReadOnlyList<string>? characterNames = null) =>
            WriterAnalysisService.Analyze(Document.Document, characterNames);

        /// <summary>Select the text at a <see cref="DocumentTextMap"/> offset/length and scroll it into view.</summary>
        public bool SelectTextSpan(int offset, int length)
        {
            DocumentTextMap map;
            try { map = DocumentTextMap.Build(Document.Document); }
            catch { return false; }
            var range = map.RangeForSpan(offset, length);
            if (range is null) return false;
            Document.Selection.Select(range.Start, range.End);
            range.Start.Paragraph?.BringIntoView();
            Document.Focus();
            return true;
        }

        /// <summary>Highlight the given findings in the document (replaces any previous highlights).</summary>
        public void HighlightFindings(IEnumerable<AnalysisFinding> findings)
        {
            ClearAnalysisHighlights();
            var map = DocumentTextMap.Build(Document.Document);
            foreach (var f in findings)
            {
                var range = map.RangeForSpan(f.Offset, f.Length);
                if (range is null) continue;
                range.ApplyPropertyValue(TextElement.BackgroundProperty, AnalysisBrush);
                _analysisHighlights.Add(range);
            }
        }

        /// <summary>Remove all analysis highlights.</summary>
        public void ClearAnalysisHighlights()
        {
            foreach (var range in _analysisHighlights)
                range.ApplyPropertyValue(TextElement.BackgroundProperty, DependencyProperty.UnsetValue);
            _analysisHighlights.Clear();
        }

        private FindReplaceDialog? _findDialog;

        /// <summary>Apply spell/grammar check toggles from user settings.</summary>
        /// <param name="hideSpellingErrors">Show no red squiggles (checks still run).</param>
        /// <param name="grammarAsYouType">False = grammar only via the review pane.</param>
        public void ApplyProofingSettings(bool spellCheck, bool grammarCheck,
            bool hideSpellingErrors = false, bool grammarAsYouType = true)
        {
            SpellCheckEnabled = spellCheck;
            GrammarCheckEnabled = grammarCheck;
            _hideSpellingErrors = hideSpellingErrors;
            _grammarAsYouType = grammarAsYouType;
            if (!spellCheck || hideSpellingErrors) ClearProofDecorations(ProofDecorations.SpellBrush);
            if (!grammarCheck || !grammarAsYouType)
            {
                ClearProofDecorations(ProofDecorations.GrammarBrush);
                _grammarIssues = new List<GrammarIssue>();
                _grammarCheckedText = null;
                _grammarCts?.Cancel();
            }
            if (SpellCheckEnabled || GrammarCheckEnabled)
            {
                _proofText = null;
                _proofTimer.Start();
            }
            else
            {
                _proofTimer.Stop();
            }
        }

        /// <summary>Force a grammar pass now (review pane) regardless of as-you-type.</summary>
        public void RequestGrammarCheck()
        {
            if (!GrammarCheckEnabled || Document.Document is null) return;
            try
            {
                var map = DocumentTextMap.Build(Document.Document);
                _proofText = map.Text;
                QueueGrammarCheck(map);
            }
            catch { }
        }

        /// <summary>Show the find/replace dialog (reuses a single instance).</summary>
        public void ShowFindReplace()
        {
            if (_findDialog is null)
            {
                _findDialog = new FindReplaceDialog(Document);
                _findDialog.Closed += (_, _) => _findDialog = null;
            }
            _findDialog.Show();
            _findDialog.Activate();
        }

        // ---------- Proofing: spell + grammar underlines ----------

        private void ResetProofing()
        {
            _knownWords.Clear();
            _unknownWords.Clear();
            _proofText = null;
            _grammarCheckedText = null;
            _grammarCts?.Cancel();
            _proofTimer.Stop();
        }

        private void RunProofing()
        {
            // Proofing is best-effort: a failure here must never crash typing.
            try
            {
                RunProofingCore();
            }
            catch
            {
            }
        }

        private void RunProofingCore()
        {
            if (!SpellCheckEnabled && !GrammarCheckEnabled) return;

            DocumentTextMap map;
            try
            {
                map = DocumentTextMap.Build(Document.Document);
            }
            catch
            {
                return;
            }

            if (map.Text == _proofText) return;
            _proofText = map.Text;

            if (SpellCheckEnabled && !_hideSpellingErrors) CheckSpelling();
            if (GrammarCheckEnabled && _grammarAsYouType) QueueGrammarCheck(map);
        }

        private bool IsKnownWord(string word)
        {
            if (_knownWords.Contains(word)) return true;
            if (_unknownWords.Contains(word)) return false;

            var known = SpellCheckService.Instance.Check(word);
            (_ = known ? _knownWords : _unknownWords).Add(word);
            return known;
        }

        private void CheckSpelling()
        {
            var checker = SpellCheckService.Instance;
            ClearProofDecorations(ProofDecorations.SpellBrush);
            if (!checker.IsAvailable) return;

            foreach (var run in DocumentTextMap.EnumerateRuns(Document.Document))
            {
                var text = run.Text;
                if (string.IsNullOrEmpty(text)) continue;

                foreach (Match match in ProofWordPattern.Matches(text))
                {
                    var word = match.Value;
                    if (word.Length < 2) continue;
                    if (word.Any(char.IsDigit)) continue;
                    if (word.All(c => !char.IsLetter(c) || char.IsUpper(c))) continue;
                    if (IsKnownWord(word)) continue;

                    var range = RangeWithinRun(run, match.Index, match.Length);
                    if (range is not null) AddProofUnderline(range, ProofDecorations.SpellBrush);
                }
            }
        }

        private void QueueGrammarCheck(DocumentTextMap map)
        {
            var text = map.Text;
            if (text.Trim().Length < 20)
            {
                _grammarCheckedText = text;
                _grammarIssues = new List<GrammarIssue>();
                ClearProofDecorations(ProofDecorations.GrammarBrush);
                return;
            }
            if (!GrammarCheckService.IsAvailable) return;
            if (string.Equals(text, _grammarCheckedText, StringComparison.Ordinal)) return;

            _grammarCts?.Cancel();
            var cts = new CancellationTokenSource();
            _grammarCts = cts;

            Task.Run(() => GrammarCheckService.Check(text)).ContinueWith(task =>
            {
                if (cts.IsCancellationRequested || task.IsCanceled || task.IsFaulted) return;
                var issues = task.Result;

                Dispatcher.BeginInvoke(() =>
                {
                    try
                    {
                        if (cts.IsCancellationRequested) return;
                        if (_proofText != text) return; // document changed since the check started
                        _grammarCheckedText = text;
                        ApplyGrammarUnderlines(issues, map);
                    }
                    catch
                    {
                    }
                });
            });
        }

        private void ApplyGrammarUnderlines(List<GrammarIssue> issues, DocumentTextMap map)
        {
            _grammarIssues = issues;
            ClearProofDecorations(ProofDecorations.GrammarBrush);
            foreach (var issue in issues)
            {
                var range = map.RangeForOffset(issue.Offset, issue.Length);
                if (range is not null) AddProofUnderline(range, ProofDecorations.GrammarBrush);
            }
        }

        private static TextRange? RangeWithinRun(Run run, int start, int length)
        {
            var s = run.ContentStart.GetPositionAtOffset(start);
            var e = run.ContentStart.GetPositionAtOffset(start + length);
            return s is null || e is null ? null : new TextRange(s, e);
        }

        private static void AddProofUnderline(TextRange range, SolidColorBrush brush)
        {
            var decorations = new TextDecorationCollection();
            if (range.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection existing)
            {
                foreach (var d in existing)
                    if (!ProofDecorations.IsProof(d, ProofDecorations.SpellBrush) && !ProofDecorations.IsProof(d, ProofDecorations.GrammarBrush))
                        decorations.Add(d);
            }
            decorations.Add(new TextDecoration { Pen = new Pen(brush, 1.2) });
            range.ApplyPropertyValue(Inline.TextDecorationsProperty, decorations);
        }

        private void ClearProofDecorations(SolidColorBrush brush)
        {
            foreach (var run in DocumentTextMap.EnumerateRuns(Document.Document))
            {
                if (run.GetValue(Inline.TextDecorationsProperty) is not TextDecorationCollection decorations)
                    continue;

                TextDecorationCollection? kept = null;
                foreach (var d in decorations)
                {
                    if (ProofDecorations.IsProof(d, brush)) continue;
                    kept ??= new TextDecorationCollection();
                    kept.Add(d);
                }
                if (HasProofDecoration(decorations, brush))
                    run.SetValue(Inline.TextDecorationsProperty, kept);
            }
        }

        private static bool HasProofDecoration(TextDecorationCollection decorations, SolidColorBrush brush)
        {
            foreach (var d in decorations)
                if (ProofDecorations.IsProof(d, brush)) return true;
            return false;
        }

        // ---------- Lists ----------

        /// <summary>Toggle a bulleted list on the selected paragraphs.</summary>
        public void ToggleBullets() { ToggleList(TextMarkerStyle.Disc); MacroRecorder.Record("Bullets"); }

        /// <summary>Toggle a numbered list on the selected paragraphs.</summary>
        public void ToggleNumbered() { ToggleList(TextMarkerStyle.Decimal); MacroRecorder.Record("Numbers"); }

        /// <summary>
        /// Gallery semantics: set the marker style on the selection. Paragraphs
        /// already in lists get their list's MarkerStyle changed; mixed or
        /// unlisted selections are unwrapped and re-wrapped in one list.
        /// </summary>
        public void SetListStyle(TextMarkerStyle markerStyle)
        {
            var sel = Document.Selection;
            var selected = BlockTree.AllParagraphs(Document.Document)
                .Where(p => p.ContentStart.CompareTo(sel.End) <= 0 && p.ContentEnd.CompareTo(sel.Start) >= 0)
                .ToList();
            if (selected.Count == 0) return;

            var inList = selected.Where(p => BlockTree.ParentList(p) is not null).ToList();
            if (inList.Count == selected.Count)
            {
                foreach (var l in inList.Select(BlockTree.ParentList).Distinct())
                    if (l is not null) l.MarkerStyle = markerStyle;
            }
            else
            {
                UnwrapListItems(inList);
                WrapInList(selected, markerStyle);
            }
            SyncToolbar();
            MacroRecorder.Record("ListStyle", markerStyle.ToString());
        }

        /// <summary>Multilevel list: indent the caret's item one level (Tab equivalent).</summary>
        public void IncreaseListLevel()
        {
            if (IndentListItem()) { NoteStructureChanged(); SyncToolbar(); }
            MacroRecorder.Record("ListLevelUp");
        }

        /// <summary>Multilevel list: outdent the caret's item one level (Shift+Tab equivalent).</summary>
        public void DecreaseListLevel()
        {
            if (OutdentListItem()) { NoteStructureChanged(); SyncToolbar(); }
            MacroRecorder.Record("ListLevelDown");
        }

        private void ToggleList(TextMarkerStyle markerStyle)
        {
            var sel = Document.Selection;
            var selected = BlockTree.AllParagraphs(Document.Document)
                .Where(p => p.ContentStart.CompareTo(sel.End) <= 0 && p.ContentEnd.CompareTo(sel.Start) >= 0)
                .ToList();
            if (selected.Count == 0) return;

            // If everything selected is already in a list with this marker style, unwrap it.
            var allInSameList = selected.All(p =>
            {
                var l = BlockTree.ParentList(p);
                return l is not null && l.MarkerStyle == markerStyle;
            }) && selected.Select(BlockTree.ParentList).Distinct().Count() == 1;

            if (allInSameList)
            {
                UnwrapListItems(selected);
            }
            else
            {
                // Normalise: pull any selected list items out first, then wrap.
                UnwrapListItems(selected.Where(p => BlockTree.ParentList(p) is not null).ToList());
                WrapInList(selected, markerStyle);
            }
            SyncToolbar();
        }

        private void UnwrapListItems(List<Paragraph> paragraphs)
        {
            var lastInserted = new Dictionary<List, Block>();
            foreach (var p in paragraphs)
            {
                var list = BlockTree.ParentList(p);
                if (list is null || p.Parent is not ListItem item) continue;
                var parentBlocks = ParentBlocksOf(list);
                if (parentBlocks is null) continue;

                var anchor = lastInserted.TryGetValue(list, out var last) ? last : list;
                item.Blocks.Remove(p);
                parentBlocks.InsertAfter(anchor, p);
                lastInserted[list] = p;

                if (item.Blocks.Count == 0) list.ListItems.Remove(item);
                if (list.ListItems.Count == 0) parentBlocks.Remove(list);
            }
        }

        private void WrapInList(List<Paragraph> paragraphs, TextMarkerStyle markerStyle)
        {
            foreach (var group in paragraphs.GroupBy(ParentBlocksOf))
            {
                var blocks = group.Key;
                if (blocks is null) continue;
                var items = group.ToList();

                var list = new List { MarkerStyle = markerStyle };
                blocks.InsertBefore(items[0], list);
                foreach (var p in items)
                {
                    blocks.Remove(p);
                    var item = new ListItem();
                    item.Blocks.Add(p);
                    list.ListItems.Add(item);
                }
            }
        }

        // ---------- List indent/outdent (Tab / Shift+Tab) ----------

        private static ListItem ItemAt(List list, int index)
        {
            var i = 0;
            foreach (var li in list.ListItems)
                if (i++ == index) return li;
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        private (List List, ListItem Item, int Index)? ListItemAtCaret()
        {
            if (Document.CaretPosition.Paragraph?.Parent is not ListItem item ||
                item.Parent is not List list)
                return null;
            var index = -1; var i = 0;
            foreach (var li in list.ListItems)
            {
                if (ReferenceEquals(li, item)) { index = i; break; }
                i++;
            }
            return index < 0 ? null : (list, item, index);
        }

        /// <summary>Tab: nest the caret's list item under the previous item.</summary>
        private bool IndentListItem()
        {
            var ctx = ListItemAtCaret();
            if (ctx is null || ctx.Value.Index == 0) return false;
            var (list, item, index) = ctx.Value;
            var prevItem = ItemAt(list, index - 1);

            var nested = prevItem.Blocks.OfType<List>().LastOrDefault();
            if (nested is null)
            {
                nested = new List { MarkerStyle = list.MarkerStyle, StartIndex = 1 };
                prevItem.Blocks.Add(nested);
            }

            list.ListItems.Remove(item);
            nested.ListItems.Add(item);
            return true;
        }

        /// <summary>Shift+Tab: promote the caret's list item one level out.</summary>
        private bool OutdentListItem()
        {
            var ctx = ListItemAtCaret();
            if (ctx is null) return false;
            var (list, item, _) = ctx.Value;
            if (list.Parent is not ListItem outerItem || outerItem.Parent is not List outerList)
                return false;

            var outerItems = new List<ListItem>();
            var outerIndex = -1; var i = 0;
            foreach (var li in outerList.ListItems)
            {
                if (ReferenceEquals(li, outerItem)) outerIndex = i;
                outerItems.Add(li); i++;
            }
            if (outerIndex < 0) return false;

            list.ListItems.Remove(item);
            if (list.ListItems.Count == 0 && ParentBlocksOf(list) is { } host)
                host.Remove(list);

            // ListItemCollection has no Insert — rebuild with the item spliced in.
            outerList.ListItems.Clear();
            for (var j = 0; j <= outerIndex; j++) outerList.ListItems.Add(outerItems[j]);
            outerList.ListItems.Add(item);
            for (var j = outerIndex + 1; j < outerItems.Count; j++) outerList.ListItems.Add(outerItems[j]);
            return true;
        }

        private void Document_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _painterActive)
            {
                CancelFormatPainter();
                e.Handled = true;
                return;
            }
            if ((e.Key == Key.D8 || e.Key == Key.NumPad8) &&
                Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                SetShowMarks(!_showMarks);
                e.Handled = true;
                return;
            }
            // Tab is handled in EditorControl_PreviewKeyDown so it reaches the
            // paged slice editors too, not just this master RichTextBox.
        }

        private static BlockCollection? ParentBlocksOf(Block block) =>
            block.Parent switch
            {
                Section section => section.Blocks,
                FlowDocument document => document.Blocks,
                ListItem item => item.Blocks,
                TableCell cell => cell.Blocks,
                _ => null,
            };

        // ---------- Home ribbon parity ----------

        /// <summary>Change-case modes matching Word's Change Case menu.</summary>
        public enum TextCase { Sentence, Lower, Upper, Title, Toggle }

        /// <summary>
        /// Apply a case transform to the selection, preserving run formatting.
        /// Runs partially covered by the selection are split so only the
        /// selected characters change case.
        /// </summary>
        public void ChangeTextCase(TextCase mode)
        {
            var sel = ActiveSelection;
            if (sel.IsEmpty) return;
            foreach (var para in BlockTree.AllParagraphs(ActiveDocument)
                .Where(p => p.ContentStart.CompareTo(sel.End) <= 0 && p.ContentEnd.CompareTo(sel.Start) >= 0))
            {
                foreach (var run in para.Inlines.ToList().OfType<Run>())
                {
                    var rs = run.ContentStart;
                    var re = run.ContentEnd;
                    if (re.CompareTo(sel.Start) <= 0 || rs.CompareTo(sel.End) >= 0) continue;

                    var start = rs.CompareTo(sel.Start) < 0 ? sel.Start : rs;
                    var end = re.CompareTo(sel.End) > 0 ? sel.End : re;
                    var i0 = rs.GetOffsetToPosition(start);
                    var i1 = rs.GetOffsetToPosition(end);
                    var text = run.Text;
                    if (i0 < 0 || i1 < 0 || i1 > text.Length || i0 >= i1) continue;

                    if (i0 == 0 && i1 == text.Length)
                    {
                        run.Text = ApplyCase(text, mode);
                        continue;
                    }

                    var mid = new Run(ApplyCase(text.Substring(i0, i1 - i0), mode));
                    CopyRunProps(run, mid);
                    var tail = text.Substring(i1);
                    if (tail.Length > 0)
                    {
                        var after = new Run(tail);
                        CopyRunProps(run, after);
                        para.Inlines.InsertBefore(run, after);
                    }
                    var head = text.Substring(0, i0);
                    if (head.Length > 0)
                    {
                        var before = new Run(head);
                        CopyRunProps(run, before);
                        para.Inlines.InsertBefore(run, before);
                    }
                    para.Inlines.InsertBefore(run, mid);
                    para.Inlines.Remove(run);
                }
            }
            NoteStructureChanged();
            MacroRecorder.Record("Case", mode.ToString());
        }

        private static void CopyRunProps(Run src, Run dst)
        {
            dst.FontFamily = src.FontFamily;
            dst.FontSize = src.FontSize;
            dst.FontWeight = src.FontWeight;
            dst.FontStyle = src.FontStyle;
            dst.Foreground = src.Foreground;
            dst.Background = src.Background;
            dst.BaselineAlignment = src.BaselineAlignment;
            if (src.TextDecorations is { } td && td.Count > 0)
                dst.TextDecorations = new TextDecorationCollection(td);
        }

        private static string ApplyCase(string text, TextCase mode) => mode switch
        {
            TextCase.Lower => text.ToLowerInvariant(),
            TextCase.Upper => text.ToUpperInvariant(),
            TextCase.Toggle => new string(text.Select(c => char.IsLetter(c)
                ? char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c) : c).ToArray()),
            TextCase.Title => TitleCase(text),
            _ => SentenceCase(text),
        };

        private static string TitleCase(string text)
        {
            var chars = text.ToCharArray();
            var boundary = true;
            for (var i = 0; i < chars.Length; i++)
            {
                var c = chars[i];
                if (char.IsLetter(c))
                {
                    chars[i] = boundary ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c);
                    boundary = false;
                }
                else if (c != '\'' && !char.IsDigit(c))
                    boundary = true;
            }
            return new string(chars);
        }

        private static string SentenceCase(string text)
        {
            var chars = text.ToLowerInvariant().ToCharArray();
            var start = true;
            for (var i = 0; i < chars.Length; i++)
            {
                if (char.IsLetter(chars[i]))
                {
                    if (start) chars[i] = char.ToUpperInvariant(chars[i]);
                    start = false;
                }
                else if (chars[i] is '.' or '!' or '?' or '\n' or '\r')
                    start = true;
            }
            return new string(chars);
        }

        private static readonly double[] FontSizePresets =
            { 8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72 };

        /// <summary>Step the selection's font size up or down the standard preset list.</summary>
        public void AdjustFontSize(bool increase)
        {
            var current = ActiveSelection.GetPropertyValue(TextElement.FontSizeProperty) as double? ?? 11;
            double target;
            if (increase)
                target = FontSizePresets.FirstOrDefault(s => s > current + 0.01) is { } up && up > 0 ? up : FontSizePresets[^1];
            else
                target = FontSizePresets.LastOrDefault(s => s < current - 0.01) is { } down && down > 0 ? down : FontSizePresets[0];
            ApplyProperty(TextElement.FontSizeProperty, target);
            SyncToolbar();
            MacroRecorder.Record("Size", target.ToString(CultureInfo.InvariantCulture));
        }

        // ---------- Underline styles ----------

        /// <summary>
        /// Set an underline style on the selection. Keys: Single, Thick, Dotted,
        /// Dashed, DashDot, DashDotDot; null/"None" removes underlining.
        /// </summary>
        public void SetUnderlineStyle(string? key)
        {
            var sel = ActiveSelection;
            if (sel.GetPropertyValue(Inline.TextDecorationsProperty) is not TextDecorationCollection current)
                current = new TextDecorationCollection();

            var decorations = new TextDecorationCollection();
            foreach (var d in current)
                if (d.Location != TextDecorationLocation.Underline)
                    decorations.Add(d);

            if (key is not null && key != "None")
            {
                var fg = sel.GetPropertyValue(TextElement.ForegroundProperty) as Brush ?? Brushes.Black;
                var (thickness, dash) = key switch
                {
                    "Thick" => (2.2, DashStyles.Solid),
                    "Dotted" => (1.0, DashStyles.Dot),
                    "Dashed" => (1.0, DashStyles.Dash),
                    "DashDot" => (1.0, DashStyles.DashDot),
                    "DashDotDot" => (1.0, DashStyles.DashDotDot),
                    _ => (1.0, DashStyles.Solid),
                };
                decorations.Add(new TextDecoration
                {
                    Location = TextDecorationLocation.Underline,
                    Pen = new Pen(fg, thickness) { DashStyle = dash },
                });
            }
            ApplyProperty(Inline.TextDecorationsProperty, decorations.Count > 0 ? decorations : null);
            SyncToolbar();
            MacroRecorder.Record("UnderlineStyle", key ?? "None");
        }

        /// <summary>Recolour the underline (keeps its line style) on the selection.</summary>
        public void SetUnderlineColor(string hex)
        {
            var sel = ActiveSelection;
            if (sel.GetPropertyValue(Inline.TextDecorationsProperty) is not TextDecorationCollection current)
                return;
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            var decorations = new TextDecorationCollection();
            foreach (var d in current)
            {
                if (d.Location == TextDecorationLocation.Underline && d.Pen is { } pen)
                {
                    var clone = new TextDecoration
                    {
                        Location = d.Location,
                        Pen = new Pen(brush, pen.Thickness) { DashStyle = pen.DashStyle },
                    };
                    decorations.Add(clone);
                }
                else decorations.Add(d);
            }
            ApplyProperty(Inline.TextDecorationsProperty, decorations);
        }

        /// <summary>Show the underline-colour palette anchored to <paramref name="target"/>.</summary>
        public void ShowUnderlineColorMenu(FrameworkElement target) => ShowColorMenu(target, ColourMenuKind.Underline);

        // ---------- Format Painter ----------

        private bool _painterActive;
        private bool _painterLocked;
        private readonly Dictionary<DependencyProperty, object?> _paintCharProps = new();
        private readonly Dictionary<DependencyProperty, object?> _paintParaProps = new();

        private static readonly DependencyProperty[] PaintCharProps =
        {
            TextElement.FontFamilyProperty, TextElement.FontSizeProperty,
            TextElement.FontWeightProperty, TextElement.FontStyleProperty,
            TextElement.ForegroundProperty, TextElement.BackgroundProperty,
            Inline.BaselineAlignmentProperty, Inline.TextDecorationsProperty,
        };

        private static readonly DependencyProperty[] PaintParaProps =
        {
            Paragraph.TextAlignmentProperty, Paragraph.MarginProperty,
            Paragraph.BorderBrushProperty, Paragraph.BorderThicknessProperty,
        };

        /// <summary>Capture formatting from the selection; applied to the next selection.</summary>
        public void FormatPainter(bool locked)
        {
            if (_painterActive && !_painterLocked) { _painterActive = false; return; }
            if (_painterActive && _painterLocked && !locked) { _painterActive = false; return; }

            var sel = ActiveSelection;
            _paintCharProps.Clear();
            _paintParaProps.Clear();
            foreach (var dp in PaintCharProps)
            {
                var v = sel.GetPropertyValue(dp);
                if (!ReferenceEquals(v, DependencyProperty.UnsetValue) && v is not null)
                    _paintCharProps[dp] = v;
            }
            var para = sel.Start.Paragraph ?? sel.End.Paragraph;
            if (para is not null)
                foreach (var dp in PaintParaProps)
                {
                    var v = para.GetValue(dp);
                    if (!ReferenceEquals(v, DependencyProperty.UnsetValue) && v is not null)
                        _paintParaProps[dp] = v;
                }

            _painterActive = true;
            _painterLocked = locked;
            SyncToolbar();
        }

        private void ApplyFormatPainter()
        {
            var sel = ActiveSelection;
            foreach (var (dp, v) in _paintCharProps)
                sel.ApplyPropertyValue(dp, v);
            foreach (var p in SelectedParagraphs())
                foreach (var (dp, v) in _paintParaProps)
                    p.SetValue(dp, v);
            SchedulePageMerge();
            if (!_painterLocked) _painterActive = false;
            SyncToolbar();
        }

        /// <summary>Cancel an active Format Painter session (Esc).</summary>
        public void CancelFormatPainter()
        {
            if (_painterActive) { _painterActive = false; SyncToolbar(); }
        }

        // ---------- Sort, borders, selection, paste ----------

        /// <summary>Sort contiguous selected top-level paragraphs alphabetically.</summary>
        public void SortParagraphs(bool ascending)
        {
            var sel = Document.Selection;
            var selected = BlockTree.AllParagraphs(Document.Document)
                .Where(p => p.ContentStart.CompareTo(sel.End) <= 0 && p.ContentEnd.CompareTo(sel.Start) >= 0 &&
                            p.Parent is Section or FlowDocument)
                .ToList();
            if (selected.Count < 2) return;

            var sorted = false;
            foreach (var group in selected.GroupBy(ParentBlocksOf).Where(g => g.Key is not null))
            {
                var coll = group.Key!;
                // Maximal runs of adjacent selected paragraphs (document order).
                var runs = new List<(List<Paragraph> Paras, Block? Anchor)>();
                List<Paragraph>? run = null;
                foreach (var p in group)
                {
                    if (run is not null && ReferenceEquals(NextBlockIn(run[^1], coll), p))
                        run.Add(p);
                    else
                    {
                        run = new List<Paragraph> { p };
                        runs.Add((run, null));
                    }
                }
                foreach (var (paras, _) in runs.Where(r => r.Paras.Count > 1))
                {
                    var anchor = NextBlockIn(paras[^1], coll);
                    var ordered = paras
                        .OrderBy(p => PlainText(p).Trim(), StringComparer.CurrentCultureIgnoreCase)
                        .ToList();
                    if (!ascending) ordered.Reverse();
                    foreach (var p in paras) coll.Remove(p);
                    foreach (var p in ordered)
                    {
                        if (anchor is not null) coll.InsertBefore(anchor, p);
                        else coll.Add(p);
                    }
                    sorted = true;
                }
            }
            if (sorted) { NoteStructureChanged(); SyncToolbar(); }
        }

        private static Block? NextBlockIn(Block block, BlockCollection coll)
        {
            var seen = false;
            foreach (var b in coll)
            {
                if (seen) return b;
                if (ReferenceEquals(b, block)) seen = true;
            }
            return null;
        }

        /// <summary>Apply a paragraph border preset: none/bottom/top/left/right/all.</summary>
        public void SetParagraphBorder(string preset)
        {
            var black = Brushes.Black;
            foreach (var p in SelectedParagraphs())
            {
                var thickness = preset switch
                {
                    "bottom" => new Thickness(0, 0, 0, 1),
                    "top" => new Thickness(0, 1, 0, 0),
                    "left" => new Thickness(1, 0, 0, 0),
                    "right" => new Thickness(0, 0, 1, 0),
                    "all" or "box" => new Thickness(1),
                    _ => new Thickness(0),
                };
                p.BorderBrush = black;
                p.BorderThickness = thickness;
            }
            SchedulePageMerge();
            NoteStructureChanged();
        }

        /// <summary>Select the entire document (Ctrl+A equivalent for ribbon use).</summary>
        public void SelectAllText() => Document.SelectAll();

        /// <summary>Paste unformatted text at the caret (Word's "Keep Text Only").
        /// Swaps the clipboard to plain text for the paste, then restores it.</summary>
        public void PasteKeepText()
        {
            if (!Clipboard.ContainsText()) return;
            var original = Clipboard.GetDataObject();
            var text = Clipboard.GetText();
            try
            {
                ClipboardWrites.SetText(text);
                Document.Paste();
            }
            finally
            {
                if (original is not null) ClipboardWrites.SetDataObject(original);
            }
        }

        /// <summary>Paste with the source's own formatting (Word's "Keep Source Formatting").</summary>
        public void PasteKeepFormatting() => Document.Paste();

        // ---------- Pages, cover, links, bookmarks, text ----------

        /// <summary>Insert a page break at the caret: split the paragraph and
        /// force everything after the caret onto a fresh page.</summary>
        public void InsertPageBreak()
        {
            var caret = Document.CaretPosition;
            var para = caret.Paragraph;
            if (para is null) return;
            caret.InsertParagraphBreak();
            if (caret.Paragraph is { } tail) tail.BreakPageBefore = true;
            NoteStructureChanged();
            SyncToolbar();
        }

        /// <summary>Insert a blank page: two consecutive page breaks.</summary>
        public void InsertBlankPage()
        {
            InsertPageBreak();
            InsertPageBreak();
        }

        /// <summary>
        /// Insert a simple cover page at the very start of the document.
        /// Variants: "title", "half", "titleauthor". Text is real editable
        /// paragraphs (title, author, date) — not locked placeholders.
        /// </summary>
        public void InsertCoverPage(string kind)
        {
            Paragraph P(string text, double size, bool bold = false, string? color = null,
                        double before = 0, double after = 0)
            {
                var p = new Paragraph(new Run(text))
                {
                    FontSize = size,
                    FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, before, 0, after),
                };
                if (color is not null)
                {
                    var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
                    b.Freeze();
                    p.Foreground = b;
                }
                return p;
            }

            var blocks = new List<Block>();
            switch (kind)
            {
                case "half":
                    blocks.Add(P("Document Title", 36, true));
                    break;
                case "titleauthor":
                    blocks.Add(P("Document Title", 30, true));
                    blocks.Add(P("by Author Name", 16, false, "#555555", 12));
                    blocks.Add(P(DateTime.Now.ToString("MMMM d, yyyy"), 12, false, "#555555", 24));
                    break;
                default:
                    blocks.Add(P("Document Title", 32, true));
                    blocks.Add(P("Subtitle", 18, false, "#555555", 10, 30));
                    blocks.Add(P("Author Name", 14, false, null, 0, 6));
                    blocks.Add(P(DateTime.Now.ToString("MMMM d, yyyy"), 12, false, "#555555"));
                    break;
            }
            blocks.Add(new Paragraph { Margin = new Thickness(0, 0, 0, 120) });
            blocks.Add(new Paragraph { BreakPageBefore = true });

            var first = Document.Document.Blocks.FirstOrDefault();
            var coll = first switch
            {
                Section s => s.Blocks,
                _ => Document.Document.Blocks,
            };
            var anchor = coll?.FirstOrDefault();
            if (coll is null) return;
            foreach (var b in blocks)
            {
                if (anchor is null) coll.Add(b);
                else coll.InsertBefore(anchor, b);
            }
            NoteStructureChanged();
            SyncToolbar();
        }

        // ---------------- technical document presets ----------------

        /// <summary>
        /// Create a new document pre-filled with a technical preset's
        /// structure: headings, placeholder text, lists, and code blocks.
        /// kind: "api" | "runbook" | "readme".
        /// </summary>
        public void NewTechPreset(string kind)
        {
            NewDocument();
            var blocks = BuildPresetBlocks(kind);
            var first = Document.Document.Blocks.FirstOrDefault();
            var coll = first is Section s ? s.Blocks : Document.Document.Blocks;
            foreach (var b in blocks) coll.Add(b);
            NoteStructureChanged();
            SetDirty(true);
            SyncToolbar();
        }

        private Paragraph StyledPara(string text, string styleKey)
        {
            var p = new Paragraph(new Run(text));
            if (FindResource(styleKey) is Style s) p.Style = s;
            EditorTags.SetStyleKey(p, styleKey);
            return p;
        }

        private static Paragraph Body(string text) =>
            new(new Run(text)) { Margin = new Thickness(0, 0, 0, 8) };

        private static List BulletList(params string[] items)
        {
            var list = new List { MarkerStyle = TextMarkerStyle.Disc };
            foreach (var i in items) list.ListItems.Add(new ListItem(new Paragraph(new Run(i))));
            return list;
        }

        private static List NumberList(params string[] items)
        {
            var list = new List { MarkerStyle = TextMarkerStyle.Decimal };
            foreach (var i in items) list.ListItems.Add(new ListItem(new Paragraph(new Run(i))));
            return list;
        }

        private static BlockUIContainer Code(string language, string text) =>
            new(new CodeBlockControl { LanguageId = language, Text = text });

        private List<Block> BuildPresetBlocks(string kind) => kind switch
        {
            "api" => new List<Block>
            {
                StyledPara("API Reference", "StyleHeading1"),
                Body("Endpoint summary, authentication, versioning, and examples."),
                StyledPara("Overview", "StyleHeading2"),
                Body("Describe what the API does, who it's for, and the base URL."),
                StyledPara("Endpoints", "StyleHeading2"),
                BulletList("GET /v1/widgets — list widgets",
                           "POST /v1/widgets — create a widget",
                           "GET /v1/widgets/{id} — fetch one widget",
                           "DELETE /v1/widgets/{id} — remove a widget"),
                StyledPara("Request example", "StyleHeading2"),
                Code("json", "{\n  \"name\": \"example\",\n  \"count\": 3\n}"),
                StyledPara("Response codes", "StyleHeading2"),
                BulletList("200 OK — success",
                           "400 Bad Request — invalid parameters",
                           "401 Unauthorized — missing or bad API key",
                           "404 Not Found — unknown endpoint or id",
                           "500 Internal Server Error"),
                StyledPara("Changelog", "StyleHeading2"),
                Body("v1.0 — initial release."),
            },
            "runbook" => new List<Block>
            {
                StyledPara("Operations Runbook", "StyleHeading1"),
                Body("Purpose, scope, and when to use this procedure."),
                StyledPara("Prerequisites", "StyleHeading2"),
                BulletList("Access to the production console",
                           "Appropriate on-call credentials",
                           "Change ticket number"),
                StyledPara("Procedure", "StyleHeading2"),
                NumberList("Confirm the maintenance window.",
                           "Run the pre-check script.",
                           "Apply the change.",
                           "Verify with the post-check script."),
                StyledPara("Verification", "StyleHeading2"),
                Code("powershell", "# post-check\nGet-Service WidgetService | Select-Object Status"),
                StyledPara("Rollback", "StyleHeading2"),
                Body("Steps to undo the change if verification fails."),
                StyledPara("Escalation", "StyleHeading2"),
                Body("Who to contact and how, if the procedure fails."),
            },
            _ => new List<Block>
            {
                StyledPara("Project Name", "StyleHeading1"),
                Body("One-line description of what the project does."),
                StyledPara("Features", "StyleHeading2"),
                BulletList("Feature one",
                           "Feature two",
                           "Feature three"),
                StyledPara("Install", "StyleHeading2"),
                Code("powershell", "git clone <repo-url>\ncd project-name"),
                StyledPara("Usage", "StyleHeading2"),
                Code("powershell", "project-name --help"),
                StyledPara("Directory layout", "StyleHeading2"),
                Body("Insert → New Directory Tree → Import from Folder to diagram the real structure."),
                StyledPara("License", "StyleHeading2"),
                Body("State the license here."),
            },
        };

        /// <summary>Markdown rendering of the whole document.</summary>
        public string ExportMarkdown() => MarkdownService.Export(Document.Document);

        /// <summary>Insert plain text at the caret inheriting paragraph formatting.</summary>
        public void InsertTextAtCaret(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            InsertInlineAtCaret(new Run(text));
            NoteStructureChanged();
        }

        /// <summary>
        /// Insert a tab at the caret. Paragraphs with custom tab stops get the
        /// advance expanded into spaces/leader characters sized to land on the
        /// next stop. The expansion is prefixed with an invisible marker char
        /// (ZWSP at 1pt) so <see cref="RunTabReexpandPass"/> can find and
        /// re-measure it when geometry changes — Word stores \t and re-layouts,
        /// we re-expand. Paragraphs without custom stops (or inside lists/tables,
        /// where the measurement origin is unreliable) get a raw \t.
        /// </summary>
        private bool InsertTabAtCaret()
        {
            var rtb = Keyboard.FocusedElement as RichTextBox ?? Document;
            var caret = rtb.CaretPosition;
            var para = caret?.Paragraph;
            var stops = para is null ? null : EditorTags.GetTabStops(para);
            if (para is null || stops is not { Count: > 0 } || InsideListOrTable(para))
            {
                rtb.Selection.Text = "\t";
                // Selection.Text leaves the inserted text selected — collapse
                // the caret or the next keystroke would replace it.
                rtb.CaretPosition = rtb.Selection.End;
                return true;
            }
            var dpi = VisualTreeHelper.GetDpi(rtb).PixelsPerDip;
            var exp = ComputeTabExpansion(caret!, para, stops, dpi);
            if (exp is null)
            {
                rtb.Selection.Text = "\t";
                rtb.CaretPosition = rtb.Selection.End;
                return true;
            }
            rtb.Selection.Text = TabMarkChar + exp;
            rtb.CaretPosition = rtb.Selection.End;
            ShrinkTabMarker(rtb, exp.Length + 1);
            return true;
        }

        /// <summary>
        /// Shrink the leading marker char of just-inserted tab text to 1pt so
        /// it renders sub-pixel. <paramref name="insertedLength"/> is the char
        /// count inserted (marker + expansion); the caret sits at its end.
        /// </summary>
        private static void ShrinkTabMarker(RichTextBox rtb, int insertedLength)
        {
            var end = rtb.CaretPosition;
            var start = end?.GetPositionAtOffset(-insertedLength, LogicalDirection.Backward);
            var afterMark = start?.GetPositionAtOffset(1, LogicalDirection.Forward);
            if (start is null || afterMark is null) return;
            new TextRange(start, afterMark)
                .ApplyPropertyValue(TextElement.FontSizeProperty, TabMarkFontSize);
        }

        /// <summary>
        /// Replace literal \t characters in a paragraph with measured
        /// expansions for its custom tab stops — Word applies stops
        /// retroactively, so tabs typed before the stops existed (or loaded
        /// from a file) still land correctly. No-op inside lists/tables or
        /// when the paragraph isn't currently rendered.
        /// </summary>
        private void ExpandTabCharsIn(Paragraph para, RichTextBox? rtb)
        {
            var stops = EditorTags.GetTabStops(para);
            if (stops is not { Count: > 0 } || InsideListOrTable(para)) return;
            rtb ??= Document;
            var dpi = VisualTreeHelper.GetDpi(rtb).PixelsPerDip;
            var runs = new List<Run>();
            var stack = new Stack<Inline>(para.Inlines);
            while (stack.Count > 0)
            {
                var inline = stack.Pop();
                if (inline is Run r && r.Text?.Contains('\t') == true) runs.Add(r);
                else if (inline is Span s) foreach (var c in s.Inlines) stack.Push(c);
            }
            foreach (var run in runs)
            {
                var text = run.Text;
                if (text is null) continue;
                // Right-to-left so earlier offsets stay valid after each replace.
                for (var i = text.Length - 1; i >= 0; i--)
                {
                    if (text[i] != '\t') continue;
                    var pos = run.ContentStart.GetPositionAtOffset(i, LogicalDirection.Forward);
                    var end = pos?.GetPositionAtOffset(1, LogicalDirection.Forward);
                    if (pos is null || end is null) continue;
                    // caret = before the \t (its left edge is the insertion x);
                    // segment starts after it so the \t's own width is excluded.
                    var exp = ComputeTabExpansion(pos, para, stops, dpi, end);
                    if (exp is null) continue;
                    var ins = new TextRange(pos, end);
                    ins.Text = TabMarkChar + exp;
                    // ins tracks the inserted text — shrink its first char
                    // (the marker) to 1pt, verifying it really is the ZWSP.
                    var markStart = ins.Start;
                    var markEnd = markStart?.GetPositionAtOffset(1, LogicalDirection.Forward);
                    if (markStart is not null && markEnd is not null
                        && new TextRange(markStart, markEnd).Text == "\u200B")
                        new TextRange(markStart, markEnd)
                            .ApplyPropertyValue(TextElement.FontSizeProperty, TabMarkFontSize);
                }
            }
        }

        /// <summary>
        /// Expand every \t in the document that has custom tab stops, then
        /// re-measure any marked expansions (loaded docs may carry stale ones).
        /// </summary>
        private void ExpandAllTabChars()
        {
            if (Document?.Document is not { } doc) return;
            var dpi = VisualTreeHelper.GetDpi(Document).PixelsPerDip;
            _reexpandingTabs = true;
            try
            {
                // Materialize: expansion edits invalidate the lazy enumerator.
                foreach (var para in BlockTree.AllParagraphs(doc).ToList())
                {
                    ExpandTabCharsIn(para, Document);
                    var stops = EditorTags.GetTabStops(para);
                    if (stops is { Count: > 0 } && !InsideListOrTable(para)
                        && ParagraphHasTabMark(para))
                        ReexpandMarkedTabsInParagraph(para, stops, null, dpi);
                }
            }
            finally { _reexpandingTabs = false; }
        }

        private static bool InsideListOrTable(Paragraph p)
        {
            for (DependencyObject? e = p.Parent; e is not null; e = (e as FrameworkContentElement)?.Parent)
            {
                if (e is ListItem or TableCell) return true;
                if (e is FlowDocument or Section) return false;
            }
            return false;
        }

        /// <summary>
        /// Compute the literal text (spaces and/or leader characters) that
        /// advances the caret to the next applicable tab stop. Returns null
        /// when measurement fails and the caller should fall back to \t.
        /// </summary>
        private static string? ComputeTabExpansion(TextPointer caret, Paragraph para,
            IReadOnlyList<TabStop> stops, double dpi, TextPointer? segmentOrigin = null)
        {
            // Insertion x = position of the caret (GetCharacterRect returns a
            // zero-width point rect at each text offset).
            var caretRect = caret.GetCharacterRect(LogicalDirection.Forward);
            if (caretRect.IsEmpty) return null;
            var caretX = caretRect.Left;
            var caretTop = caretRect.Top;

            // Walk back to the start of the caret's line by comparing rect tops
            // (text-position offsets don't map cleanly onto string indices —
            // a LineBreak occupies several positions).
            TextPointer? lineStart = caret;
            var probe = caret;
            for (var guard = 0; guard < 20000; guard++)
            {
                var back = probe.GetPositionAtOffset(-1, LogicalDirection.Backward);
                if (back is null || back.CompareTo(para.ContentStart) < 0) break;
                var r = back.GetCharacterRect(LogicalDirection.Forward);
                if (r.IsEmpty || r.Top < caretTop - 0.5) break;
                lineStart = back;
                probe = back;
            }

            var lineStartX = lineStart?.GetCharacterRect(LogicalDirection.Forward).Left ?? caretX;
            // First line = same visual line as the paragraph's first character
            // (position offsets can't be compared directly — the first char
            // has two positions with identical rects).
            var firstLineTop = para.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top;
            var lineStartTop = lineStart?.GetCharacterRect(LogicalDirection.Forward).Top ?? caretTop;
            var isFirstLine = Math.Abs(lineStartTop - firstLineTop) < 0.5;
            var textIndent = para.TextIndent;
            var paraLeftX = isFirstLine && !double.IsNaN(textIndent)
                ? lineStartX - textIndent
                : lineStartX;

            // Segment = text after the tab up to the next tab/break/object,
            // capped to keep measurement cheap. segmentOrigin lets callers
            // re-expand existing content: the caret supplies the insertion x
            // (line start, first-line indent) while the segment — and its char
            // rects — begin at segmentOrigin, skipping whatever sits between
            // (a \t's own width, or a previous expansion run).
            var segPos = segmentOrigin ?? caret;
            var after = new TextRange(segPos, para.ContentEnd).Text ?? "";
            var limit = Math.Min(after.Length, 400);
            for (var i = 0; i < limit; i++)
            {
                if (after[i] is '\t' or '\n' or '\r' or '\v' or '￼') { limit = i; break; }
            }
            if (limit < after.Length && after[limit] == '￼') return null; // inline object — can't measure

            // Char rects for offsets 0..limit; index i is the boundary
            // before char i. Stop at line wraps / paragraph end — a tab can't
            // cross a line, and positions past ContentEnd belong to the next block.
            var rects = new List<Rect>();
            for (var i = 0; i <= limit; i++)
            {
                var pos = segPos.GetPositionAtOffset(i, LogicalDirection.Forward);
                if (pos is null || pos.CompareTo(para.ContentEnd) > 0) break;
                var r = pos.GetCharacterRect(LogicalDirection.Forward);
                if (r.IsEmpty || Math.Abs(r.Top - caretTop) > 0.5) break;
                rects.Add(r);
            }
            var segStartX = rects.Count > 0 ? rects[0].Left : caretX;
            var segEndX = rects.Count > 0 ? rects[^1].Left : segStartX;
            var segW = Math.Max(0, segEndX - segStartX);

            var typeface = new Typeface(
                para.FontFamily ?? new FontFamily("Georgia"),
                para.FontStyle, para.FontWeight, FontStretches.Normal);
            var fontSize = para.FontSize > 0 ? para.FontSize : 14.0;
            double ProbeWidth(string s) => new FormattedText(s, CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, typeface, fontSize, Brushes.Black, dpi).Width;
            // A lone space collapses to zero width in FormattedText — measure
            // it embedded between two 'a's instead.
            var spaceW = Math.Max(1.0, ProbeWidth("a a") - ProbeWidth("aa"));

            foreach (var stop in stops.OrderBy(s => s.Position))
            {
                var stopX = paraLeftX + stop.Position;
                var segStart = stop.Alignment switch
                {
                    TabAlignment.Center => stopX - segW / 2,
                    TabAlignment.Right => stopX - segW,
                    TabAlignment.Decimal => stopX - DecimalOffset(rects, after, limit, segStartX),
                    _ => stopX, // Left, Bar (bar line can't be drawn — treated as left)
                };
                var advance = segStart - caretX;
                if (advance < spaceW * 0.4) continue; // would overlap — try next stop

                // Bar tabs draw a vertical rule at the stop; approximated with
                // a box-drawing glyph since WPF has no drawn bar primitive.
                var bar = stop.Alignment == TabAlignment.Bar ? "│" : "";
                if (stop.Leader == TabLeader.None)
                {
                    var n = Math.Max(1, (int)Math.Round(advance / spaceW));
                    return new string(' ', n) + bar;
                }

                var leaderChar = stop.Leader switch
                {
                    TabLeader.Dots => ".",
                    TabLeader.Dashes => "-",
                    _ => "_",
                };
                var charW = Math.Max(1.0, ProbeWidth(leaderChar));
                var count = (int)Math.Floor(advance / charW);
                var rem = advance - count * charW;
                var spaces = Math.Max(0, (int)Math.Round(rem / spaceW));
                return new string(leaderChar[0], count) + new string(' ', spaces) + bar;
            }
            return null;
        }

        // ---------- Tab-expansion markers ----------
        // Each expanded tab is stored as: ZWSP (rendered at 1pt ≈ invisible)
        // followed by the expansion characters (spaces / leader glyphs / │).
        // The marker lets RunTabReexpandPass find every expansion and re-measure
        // it when text, formatting or stops change — the closest we get to
        // Word's layout-time tab resolution without a custom text engine.

        private const char TabMarkChar = '\u200B';
        private const double TabMarkFontSize = 1.0;
        private const double TabMarkMaxFontSize = 4.0;
        private static readonly HashSet<char> TabExpansionChars = new(" .-_│");

        /// <summary>Schedule a debounced re-measure of all marked tab expansions.</summary>
        private void ScheduleTabReexpand()
        {
            if (_reexpandingTabs) return;
            _tabReexpTimer.Stop();
            _tabReexpTimer.Start();
        }

        /// <summary>
        /// Re-measure every marked tab expansion against current geometry and
        /// rewrite the ones that changed. Runs on the page slices in page view
        /// (so edits flow through the normal merge pipeline) or on the master
        /// document otherwise. Suppresses dirty/page-edit side effects — the
        /// changes are derived, not user input.
        /// </summary>
        private void RunTabReexpandPass()
        {
            if (_reexpandingTabs) return;
            _reexpandingTabs = true;
            var wasSuspended = _suspendDirty;
            var wasSuppressed = _suppressPageEditEvents;
            _suspendDirty = true;
            _suppressPageEditEvents = true;
            var changed = false;
            try
            {
                if (_pageView && _pageViewEditable)
                {
                    var pages = PagePreview.GetPageDocuments();
                    if (pages.Count > 0)
                    {
                        var dpi = VisualTreeHelper.GetDpi(
                            PagePreview.FirstBodyEditor ?? Document).PixelsPerDip;
                        var caret = PagePreview.GetFocusedCaret();
                        foreach (var doc in pages)
                            changed |= ReexpandMarkedTabsIn(doc, caret, dpi);
                    }
                }
                else if (Document?.Document is { } master)
                {
                    var dpi = VisualTreeHelper.GetDpi(Document).PixelsPerDip;
                    var caret = Document.IsKeyboardFocusWithin ? Document.CaretPosition : null;
                    changed = ReexpandMarkedTabsIn(master, caret, dpi);
                }
            }
            finally
            {
                _suppressPageEditEvents = wasSuppressed;
                _suspendDirty = wasSuspended;
                _reexpandingTabs = false;
            }
            // Slice edits were suppressed from PagesEdited — if the pass changed
            // anything, re-arm the normal merge pipeline so master catches up.
            if (changed && _pageView && _pageViewEditable)
            {
                _pageEditTimer.Stop();
                _pageEditTimer.Start();
            }
        }

        /// <summary>Re-expand all marked tabs in one flow document. Returns true if anything changed.</summary>
        private bool ReexpandMarkedTabsIn(FlowDocument doc, TextPointer? caret, double dpi)
        {
            var changed = false;
            // Materialize: re-expansion edits text, which invalidates the
            // lazy block enumerator mid-iteration.
            foreach (var para in BlockTree.AllParagraphs(doc).ToList())
            {
                var stops = EditorTags.GetTabStops(para);
                if (stops is not { Count: > 0 } || InsideListOrTable(para)) continue;
                if (!ParagraphHasTabMark(para)) continue;
                changed |= ReexpandMarkedTabsInParagraph(para, stops, caret, dpi);
            }
            return changed;
        }

        /// <summary>True when any run in the paragraph contains the marker char.</summary>
        private static bool ParagraphHasTabMark(Paragraph para)
        {
            var stack = new Stack<Inline>(para.Inlines);
            while (stack.Count > 0)
            {
                var inline = stack.Pop();
                if (inline is Run r && r.Text?.Contains(TabMarkChar) == true) return true;
                if (inline is Span s) foreach (var c in s.Inlines) stack.Push(c);
            }
            return false;
        }

        /// <summary>
        /// Find every marker in a paragraph, measure the expansion that should
        /// follow it, and rewrite regions whose length changed. Regions are
        /// processed right-to-left so replacements don't shift earlier offsets.
        /// A region is the marker plus the maximal run of expansion characters
        /// after it; typed letters terminate the run, so user text is never
        /// absorbed. Regions containing the caret are skipped this pass.
        /// </summary>
        private bool ReexpandMarkedTabsInParagraph(Paragraph para,
            IReadOnlyList<TabStop> stops, TextPointer? caret, double dpi)
        {
            var changed = false;
            // Collect (position, char, runFontSize) for every char in the
            // paragraph, in document order. Run text maps 1:1 to positions.
            var chars = new List<(TextPointer Pos, char Ch, double FontSize)>();
            var stack = new Stack<Inline>();
            foreach (var i in para.Inlines) stack.Push(i);
            // Stack pops reverse order — collect then rely on position sort.
            while (stack.Count > 0)
            {
                var inline = stack.Pop();
                if (inline is Run run && run.Text is { Length: > 0 } text)
                {
                    var fs = run.FontSize;
                    for (var i = 0; i < text.Length; i++)
                    {
                        var pos = run.ContentStart.GetPositionAtOffset(i, LogicalDirection.Forward);
                        if (pos is not null) chars.Add((pos, text[i], fs));
                    }
                }
                else if (inline is Span span)
                {
                    foreach (var c in span.Inlines) stack.Push(c);
                }
            }
            if (chars.Count == 0) return false;
            chars.Sort((a, b) => a.Pos.CompareTo(b.Pos));

            // Locate marker indices (tiny-font ZWSP only — our markers always
            // carry an explicit small FontSize, which also survives RTF as \fs2).
            var marks = new List<int>();
            for (var i = 0; i < chars.Count; i++)
                if (chars[i].Ch == TabMarkChar && chars[i].FontSize > 0
                    && chars[i].FontSize <= TabMarkMaxFontSize)
                    marks.Add(i);
            if (marks.Count == 0) return false;

            // Build regions right-to-left: [markIndex .. end of expansion run).
            for (var m = marks.Count - 1; m >= 0; m--)
            {
                var mi = marks[m];
                var end = mi + 1;
                while (end < chars.Count && TabExpansionChars.Contains(chars[end].Ch))
                    end++;
                var markPos = chars[mi].Pos;
                // Measure from AFTER the marker: the 1pt ZWSP has a distorted
                // character rect (different top/left), which breaks the
                // line-start walk. The next char's rect is reliable.
                var afterMark = markPos.GetPositionAtOffset(1, LogicalDirection.Forward);
                // Region end = one position past the last expansion char
                // (or just past the marker when the expansion is empty).
                // Bounding by char positions — not chars[end] — keeps LineBreaks
                // and inline objects out of the replaced range.
                var lastCharPos = end > mi + 1 ? chars[end - 1].Pos : markPos;
                var endPos = lastCharPos.GetPositionAtOffset(1, LogicalDirection.Forward);
                if (afterMark is null || endPos is null) continue;

                // Don't touch the region under the caret — the user may be
                // typing inside it; the next pass will catch it once they move.
                if (caret is not null && caret.Paragraph == para
                    && caret.CompareTo(markPos) >= 0 && caret.CompareTo(endPos) < 0)
                    continue;

                // Replace ONLY the expansion chars [afterMark, endPos) — the
                // marker itself is never touched, so it keeps its tiny font
                // and no position reacquisition is needed after the edit.
                var actual = new TextRange(afterMark, endPos).Text;
                if (actual is null) continue;
                var pure = true;
                for (var k = 0; k < actual.Length; k++)
                    if (!TabExpansionChars.Contains(actual[k])) { pure = false; break; }
                if (!pure) continue;

                var oldExp = actual;
                var newExp = ComputeTabExpansion(afterMark, para, stops, dpi, endPos);
                if (newExp is null || newExp == oldExp) continue;

                // Capture the font size the expansion should have — inserted
                // text inherits the marker's 1pt font, so it must be reset.
                // Prefer the char after the region, else the char before the
                // marker; TextElement.GetFontSize resolves inheritance.
                var sizePos = end < chars.Count ? chars[end].Pos
                    : mi > 0 ? chars[mi - 1].Pos : null;
                var expFontSize = (sizePos?.Parent ?? para) is DependencyObject dob
                    ? TextElement.GetFontSize(dob) : double.NaN;

                var ins = new TextRange(afterMark, endPos);
                ins.Text = newExp;
                if (!double.IsNaN(expFontSize) && ins.Start is not null && ins.End is not null
                    && ins.Start.CompareTo(ins.End) < 0)
                    new TextRange(ins.Start, ins.End)
                        .ApplyPropertyValue(TextElement.FontSizeProperty, expFontSize);
                changed = true;
            }
            return changed;
        }

        /// <summary>
        /// Width from segment start to the centre of the first '.' or ',' —
        /// used so decimal-aligned tabs land the separator on the stop.
        /// </summary>
        private static double DecimalOffset(List<Rect> rects, string after, int limit, double segStartX)
        {
            for (var i = 0; i < limit && i < rects.Count; i++)
            {
                if (after[i] is '.' or ',')
                {
                    var r = rects[i];
                    // Rects are zero-width points at char left edges; estimate
                    // the glyph centre from the next char's advance.
                    var advance = i + 1 < rects.Count ? rects[i + 1].Left - r.Left : 0;
                    return r.Left + advance / 2 - segStartX;
                }
            }
            return 0;
        }

        /// <summary>Insert a clickable hyperlink at the caret.</summary>
        public void InsertHyperlink(string url, string text)
        {
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return;
            var link = new Hyperlink(new Run(string.IsNullOrWhiteSpace(text) ? uri.Host : text.Trim()))
            {
                NavigateUri = uri,
            };
            var blue = new SolidColorBrush(Color.FromRgb(0x05, 0x63, 0xC1));
            blue.Freeze();
            link.Foreground = blue;
            link.TextDecorations = TextDecorations.Underline;
            link.RequestNavigate += (_, e) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
                catch { /* no handler for scheme */ }
                e.Handled = true;
            };
            InsertInlineAtCaret(link);
            NoteStructureChanged();
        }

        // ---------- Bookmarks ----------

        private readonly List<BookmarkRecord> _bookmarks = new();

        /// <summary>
        /// Insert a named bookmark at the caret. Stored as a paragraph index +
        /// char offset + text hint in document metadata (persisted in .wforge).
        /// Positions can drift if large edits happen far from the bookmark.
        /// </summary>
        public void InsertBookmark(string name)
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0 || name.Any(char.IsWhiteSpace)) return;

            var caret = Document.CaretPosition;
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            var index = paras.FindIndex(p =>
                caret.CompareTo(p.ContentStart) >= 0 && caret.CompareTo(p.ContentEnd) <= 0);
            if (index < 0) index = 0;
            var para = paras[index];
            var offset = Math.Max(0, para.ContentStart.GetOffsetToPosition(caret));
            var text = PlainText(para);
            var context = text.Length > 40 ? text[..40] : text;

            _bookmarks.RemoveAll(b => b.Name == name);
            _bookmarks.Add(new BookmarkRecord
            {
                Name = name,
                ParagraphIndex = index,
                Offset = offset,
                Context = context,
            });
            NoteStructureChanged();
            SyncToolbar();
        }

        /// <summary>All bookmark names in the document.</summary>
        public IReadOnlyList<string> GetBookmarks() =>
            _bookmarks.Select(b => b.Name).Distinct().ToList();

        /// <summary>Move the caret to a bookmark. Returns false when not found.</summary>
        public bool GoToBookmark(string name)
        {
            var rec = _bookmarks.FirstOrDefault(b => b.Name == name);
            if (rec is null) return false;

            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            if (paras.Count == 0) return false;

            // Prefer a paragraph whose text still matches the recorded hint,
            // searching near the recorded index first (edits may have shifted it).
            Paragraph? para = null;
            if (!string.IsNullOrEmpty(rec.Context))
            {
                var lo = Math.Max(0, rec.ParagraphIndex - 20);
                para = paras.Skip(lo).Take(41)
                    .FirstOrDefault(p => PlainText(p).StartsWith(rec.Context, StringComparison.Ordinal));
            }
            para ??= paras[Math.Clamp(rec.ParagraphIndex, 0, paras.Count - 1)];

            var maxOff = para.ContentStart.GetOffsetToPosition(para.ContentEnd);
            var target = para.ContentStart.GetPositionAtOffset(
                Math.Min(rec.Offset, maxOff), LogicalDirection.Forward) ?? para.ContentEnd;
            Document.CaretPosition = target;
            Document.Focus();
            return true;
        }

        // ---------- Go To ----------

        /// <summary>
        /// Jump to a document location. <paramref name="target"/> is one of
        /// page|section|line|bookmark|heading|table|graphic|footnote|endnote|
        /// comment; <paramref name="arg"/> is the 1-based index or bookmark name.
        /// Returns false when the target doesn't exist.
        /// </summary>
        public bool GoToTarget(string target, string arg)
        {
            switch (target)
            {
                case "bookmark": return GoToBookmark(arg);
                case "heading": return GoToNth(Headings(), arg);
                case "section": return GoToNth(Sections(), arg);
                case "line": return GoToNth(Lines(), arg);
                case "table": return GoToNth(Tables(), arg);
                case "graphic": return GoToNth(Graphics(), arg);
                case "footnote": return GoToNth(Notes(endnote: false), arg);
                case "endnote": return GoToNth(Notes(endnote: true), arg);
                case "comment": return GoToNth(CommentTargets(), arg);
                case "page": return GoToPage(arg);
                default: return false;
            }
        }

        private static bool TryIndex(string arg, int count, out int index)
        {
            index = int.TryParse(arg, out var n) ? n : 0;
            return index >= 1 && index <= count;
        }

        private bool GoToNth(List<TextPointer> targets, string arg)
        {
            if (!TryIndex(arg, targets.Count, out var i)) return false;
            Document.CaretPosition = targets[i - 1];
            Document.Focus();
            return true;
        }

        private List<TextPointer> Headings() =>
            BlockTree.AllParagraphs(Document.Document)
                .Where(p => StyleKeys.HeadingLevel(EditorTags.GetStyleKey(p)) > 0)
                .Select(p => p.ContentStart).ToList();

        private List<TextPointer> Sections() =>
            BlockTree.AllParagraphs(Document.Document)
                .Where(p => EditorTags.GetSectionBreak(p) > 0)
                .Select(p => p.ContentStart).ToList();

        // "Line" targets document paragraphs — the closest stable unit to a
        // visual line in the draft view.
        private List<TextPointer> Lines() =>
            BlockTree.AllParagraphs(Document.Document)
                .Select(p => p.ContentStart).ToList();

        private List<TextPointer> Tables() =>
            BlockTree.FlowTables(Document.Document)
                .Select(t => PositionNear(t)).ToList();

        private List<TextPointer> Graphics() =>
            BlockTree.FlowBlocks(Document.Document)
                .OfType<BlockUIContainer>()
                .Select(b => PositionNear(b)).ToList();

        /// <summary>Caret position just after a non-text block (table/image).</summary>
        private static TextPointer PositionNear(Block block)
        {
            var next = block.ContentEnd.GetNextInsertionPosition(LogicalDirection.Forward);
            return next ?? block.ContentStart;
        }

        private List<TextPointer> Notes(bool endnote)
        {
            var styleKey = endnote
                ? FootnoteService.EndnoteStyleKey : FootnoteService.FootnoteStyleKey;
            var noteParas = new HashSet<Paragraph>(BlockTree.AllParagraphs(Document.Document)
                .Where(p => EditorTags.GetStyleKey(p) == styleKey));
            // Marker runs live in body paragraphs; note paragraphs are excluded.
            // Order by document position via paragraph order + run order.
            return BlockTree.AllParagraphs(Document.Document)
                .Where(p => !noteParas.Contains(p))
                .SelectMany(p => DocumentTextMap.EnumerateRuns(p.Inlines)
                    .Where(r => EditorTags.GetFootnoteId(r) != 0)
                    .Select(r => r.ContentStart))
                .ToList();
        }

        private List<TextPointer> CommentTargets()
        {
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            var objMap = CommentList.Any(c => c.ObjectId is not null) ? ObjectUnitMap() : null;
            return CommentList
                .Select(c => EffectiveCommentParagraph(c, objMap))
                .Where(i => i >= 0 && i < paras.Count)
                .Distinct()
                .OrderBy(i => i)
                .Select(i => paras[i].ContentStart)
                .ToList();
        }

        private bool GoToPage(string arg)
        {
            if (!int.TryParse(arg, out var page) || page < 1) return false;
            var pages = PagePreview.GetPageDocuments();
            if (pages.Count == 0 || page > pages.Count) return false;
            // First paragraph on the page carries the source ordinal that
            // PagePreview.SetCaret uses to locate the master-document spot.
            var firstPara = BlockTree.AllParagraphs(pages[page - 1])
                .FirstOrDefault(p => EditorTags.GetSourceOrdinal(p) > 0);
            var ordinal = firstPara is null ? 0 : EditorTags.GetSourceOrdinal(firstPara);
            PagePreview.SetCaret(page - 1, ordinal, 0);
            return true;
        }

        /// <summary>Open the Go To dialog.</summary>
        public void ShowGoTo()
        {
            var dlg = new Windows.GoToWindow(this)
            {
                Owner = Window.GetWindow(this),
            };
            dlg.ShowDialog();
        }

        // ---------- Selection pane (document objects) ----------

        /// <summary>A selectable document object (image, code block, tree).</summary>
        public sealed class DocumentObjectInfo
        {
            public required int Index { get; init; }
            public required string Name { get; init; }
            public required bool Visible { get; init; }
        }

        private IEnumerable<BlockUIContainer> DocumentObjects() =>
            BlockTree.FlowBlocks(Document.Document)
                .OfType<BlockUIContainer>()
                .Where(b => FindDescendant<Image>(b.Child) is not null
                         || b.Child is CodeBlockControl or DirectoryTreeControl);

        /// <summary>All selectable objects in document order.</summary>
        public List<DocumentObjectInfo> GetDocumentObjects() =>
            DocumentObjects().Select((b, i) => new DocumentObjectInfo
            {
                Index = i,
                Name = $"Object {i + 1}",
                Visible = (b.Child as UIElement)?.Visibility != Visibility.Collapsed,
            }).ToList();

        private BlockUIContainer? ObjectAt(int index) =>
            DocumentObjects().ElementAtOrDefault(index);

        /// <summary>Scroll to and select the object at the given index.</summary>
        public bool SelectDocumentObject(int index)
        {
            var block = ObjectAt(index);
            if (block is null) return false;
            block.BringIntoView();
            var pos = PositionNear(block);
            Document.CaretPosition = pos;
            Document.Focus();
            return true;
        }

        /// <summary>Show/hide an object without deleting it.</summary>
        public bool SetDocumentObjectVisible(int index, bool visible)
        {
            var block = ObjectAt(index);
            if (block?.Child is not UIElement el) return false;
            el.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            return true;
        }

        /// <summary>Delete an object from the document.</summary>
        public bool DeleteDocumentObject(int index)
        {
            var block = ObjectAt(index);
            if (block is null) return false;
            var (coll, list) = SiblingSnapshot(block);
            if (!list.Remove(block)) return false;
            WriteSiblings(coll, list);
            return true;
        }

        /// <summary>Reorder within siblings: delta ±1, or toFront/toBack.</summary>
        public bool MoveDocumentObject(int index, int delta, bool toFront = false, bool toBack = false)
        {
            var block = ObjectAt(index);
            if (block is null) return false;
            var (coll, list) = SiblingSnapshot(block);
            var current = list.IndexOf(block);
            if (current < 0) return false;
            var target = toFront ? list.Count - 1
                       : toBack ? 0
                       : Math.Clamp(current + delta, 0, list.Count - 1);
            if (target == current) return false;
            list.Remove(block);
            list.Insert(target, block);
            WriteSiblings(coll, list);
            return true;
        }

        /// <summary>Open the Selection Pane (document object list).</summary>
        public void ShowSelectionPane()
        {
            var pane = new Windows.SelectionPaneWindow(this)
            {
                Owner = Window.GetWindow(this),
            };
            pane.Show();
        }

        // ---------- Select Objects mode (Select menu → Select Objects) ----------

        private bool _objectSelectMode;
        private readonly List<BlockUIContainer> _selectedObjects = new();
        private Point _objectDragStart;
        private bool _objectDragging;
        private System.Windows.Shapes.Rectangle? _objectDragRect;

        /// <summary>True while the Select Objects modal mode is active.</summary>
        public bool IsObjectSelectMode => _objectSelectMode;

        /// <summary>
        /// Enter/leave Select Objects mode: an overlay captures mouse input so
        /// clicks and drag-rectangles select document objects (images, code
        /// blocks, trees) instead of placing the caret. Esc or calling with
        /// false exits. Delete removes the selected objects.
        /// </summary>
        public void SetObjectSelectMode(bool on)
        {
            if (_objectSelectMode == on) return;
            _objectSelectMode = on;
            if (!on)
            {
                _selectedObjects.Clear();
                ObjectSelectCanvas.Children.Clear();
            }
            ObjectSelectOverlay.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on)
            {
                ObjectSelectOverlay.Focus();
                StatusText.Text = "Select Objects: click or drag a rectangle. Esc to exit.";
            }
            else
            {
                StatusText.Text = $"Words: {WordCount}";
            }
        }

        /// <summary>Screen-space bounds of an object block, in overlay coordinates.</summary>
        private Rect? ObjectRect(BlockUIContainer b)
        {
            if (b.Child is not FrameworkElement el || el.ActualWidth <= 0 || el.ActualHeight <= 0)
                return null;
            try
            {
                var tl = el.TranslatePoint(new Point(0, 0), ObjectSelectCanvas);
                return new Rect(tl, new Size(el.ActualWidth, el.ActualHeight));
            }
            catch
            {
                return null;
            }
        }

        private void RedrawObjectSelection()
        {
            ObjectSelectCanvas.Children.Clear();
            var pen = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD7));
            var fill = new SolidColorBrush(Color.FromArgb(0x10, 0x00, 0x78, 0xD7));
            foreach (var b in _selectedObjects)
            {
                if (ObjectRect(b) is not { } r) continue;
                var rect = new System.Windows.Shapes.Rectangle
                {
                    Width = r.Width,
                    Height = r.Height,
                    Stroke = pen,
                    StrokeThickness = 2,
                    Fill = fill,
                    IsHitTestVisible = false,
                };
                Canvas.SetLeft(rect, r.Left);
                Canvas.SetTop(rect, r.Top);
                ObjectSelectCanvas.Children.Add(rect);
            }
        }

        private void ObjectSelect_Down(object sender, MouseButtonEventArgs e)
        {
            ObjectSelectOverlay.Focus();
            _objectDragStart = e.GetPosition(ObjectSelectCanvas);
            _objectDragging = false;
            _objectDragRect = new System.Windows.Shapes.Rectangle
            {
                Stroke = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD7)),
                StrokeThickness = 1,
                Fill = new SolidColorBrush(Color.FromArgb(0x18, 0x00, 0x78, 0xD7)),
                IsHitTestVisible = false,
            };
            ObjectSelectCanvas.Children.Add(_objectDragRect);
            ObjectSelectOverlay.CaptureMouse();
        }

        private void ObjectSelect_Move(object sender, MouseEventArgs e)
        {
            if (_objectDragRect is null) return;
            var p = e.GetPosition(ObjectSelectCanvas);
            var x = Math.Min(p.X, _objectDragStart.X);
            var y = Math.Min(p.Y, _objectDragStart.Y);
            var w = Math.Abs(p.X - _objectDragStart.X);
            var h = Math.Abs(p.Y - _objectDragStart.Y);
            if (w + h > 4) _objectDragging = true;
            Canvas.SetLeft(_objectDragRect, x);
            Canvas.SetTop(_objectDragRect, y);
            _objectDragRect.Width = w;
            _objectDragRect.Height = h;
        }

        private void ObjectSelect_Up(object sender, MouseButtonEventArgs e)
        {
            ObjectSelectOverlay.ReleaseMouseCapture();
            var end = e.GetPosition(ObjectSelectCanvas);
            var dragged = _objectDragging;
            _objectDragging = false;
            if (_objectDragRect is not null)
            {
                ObjectSelectCanvas.Children.Remove(_objectDragRect);
                _objectDragRect = null;
            }
            _selectedObjects.Clear();
            if (!dragged)
            {
                var hit = DocumentObjects().LastOrDefault(b =>
                    ObjectRect(b) is { } r && r.Contains(end));
                if (hit is not null) _selectedObjects.Add(hit);
            }
            else
            {
                var rect = new Rect(
                    Math.Min(end.X, _objectDragStart.X), Math.Min(end.Y, _objectDragStart.Y),
                    Math.Abs(end.X - _objectDragStart.X), Math.Abs(end.Y - _objectDragStart.Y));
                foreach (var b in DocumentObjects())
                    if (ObjectRect(b) is { } r && r.IntersectsWith(rect))
                        _selectedObjects.Add(b);
            }
            RedrawObjectSelection();
        }

        private void ObjectSelect_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                SetObjectSelectMode(false);
                e.Handled = true;
            }
            else if ((e.Key == Key.Delete || e.Key == Key.Back) && _selectedObjects.Count > 0)
            {
                foreach (var b in _selectedObjects.ToList())
                {
                    var (coll, list) = SiblingSnapshot(b);
                    if (list.Remove(b)) WriteSiblings(coll, list);
                }
                _selectedObjects.Clear();
                RedrawObjectSelection();
                NoteStructureChanged();
                SyncToolbar();
                e.Handled = true;
            }
        }

        /// <summary>Delete a bookmark record.</summary>
        public bool DeleteBookmark(string name)
        {
            var removed = _bookmarks.RemoveAll(b => b.Name == name) > 0;
            if (removed) { NoteStructureChanged(); SyncToolbar(); }
            return removed;
        }

        /// <summary>Remove the document header or footer text.</summary>
        public void RemoveHeaderFooter(bool header)
        {
            if (header)
            {
                Metadata.Header = Metadata.HeaderEven = Metadata.HeaderFirst = null;
            }
            else
            {
                Metadata.Footer = Metadata.FooterEven = Metadata.FooterFirst = null;
            }
            NoteStructureChanged();
        }

        /// <summary>Convert the selected text to a table (tab/comma delimited).</summary>
        public bool ConvertSelectionToTable()
        {
            var sel = Document.Selection;
            if (sel.IsEmpty) return false;
            var lines = sel.Text.Replace("\r\n", "\n").Replace('\r', '\n')
                .Split('\n');
            while (lines.Length > 0 && string.IsNullOrWhiteSpace(lines[^1]))
                lines = lines[..^1];
            if (lines.Length == 0) return false;

            var useTabs = lines.Any(l => l.Contains('\t'));
            var useCommas = !useTabs && lines.Any(l => l.Contains(','));
            string[] Split(string l) => useTabs ? l.Split('\t')
                : useCommas ? l.Split(',')
                : new[] { l };

            var cells = lines.Select(Split).ToArray();
            var cols = cells.Max(r => r.Length);

            var group = new TableRowGroup();
            foreach (var rowCells in cells)
            {
                var row = new TableRow();
                for (var c = 0; c < cols; c++)
                {
                    var text = c < rowCells.Length ? rowCells[c].Trim() : "";
                    var cell = NewTableCell();
                    cell.Blocks.Clear();
                    cell.Blocks.Add(new Paragraph(new Run(text)));
                    row.Cells.Add(cell);
                }
                group.Rows.Add(row);
            }
            var table = new Table { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0.5) };
            table.RowGroups.Add(group);

            Document.Cut(); // remove the source text (lands on clipboard, as in Word)
            var caretParagraph = Document.CaretPosition.Paragraph;
            var blocks = caretParagraph is null ? null : ParentBlocksOf(caretParagraph);
            if (blocks is null) Document.Document.Blocks.Add(table);
            else if (caretParagraph is not null) blocks.InsertBefore(caretParagraph, table);
            else blocks.Add(table);
            NoteStructureChanged();
            SyncToolbar();
            return true;
        }

        // ---------- Tables ----------

        /// <summary>Insert a rows×cols table before the caret's paragraph.</summary>
        public void InsertTable(int rows, int cols)
        {
            rows = Math.Clamp(rows, 1, 50);
            cols = Math.Clamp(cols, 1, 12);

            var group = new TableRowGroup();
            Paragraph? firstCellParagraph = null;
            for (var r = 0; r < rows; r++)
            {
                var row = new TableRow();
                for (var c = 0; c < cols; c++)
                {
                    var cell = NewTableCell();
                    row.Cells.Add(cell);
                    firstCellParagraph ??= cell.Blocks.OfType<Paragraph>().FirstOrDefault();
                }
                group.Rows.Add(row);
            }
            var table = new Table { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0.5) };
            table.RowGroups.Add(group);

            var caretParagraph = Document.CaretPosition.Paragraph;
            var blocks = caretParagraph is null ? null : ParentBlocksOf(caretParagraph);
            if (blocks is null)
            {
                Document.Document.Blocks.Add(table);
            }
            else if (caretParagraph is not null)
            {
                blocks.InsertBefore(caretParagraph, table);
            }

            if (firstCellParagraph is not null)
                Document.CaretPosition = firstCellParagraph.ContentStart;
            NoteStructureChanged();
            SyncToolbar();
        }

        /// <summary>Mark dirty and schedule repagination after a structural (non-text) edit.</summary>
        private void NoteStructureChanged()
        {
            SetDirty(true);
            if (!_suspendDirty) { RenumberCaptions(); ScheduleTofRefresh(); }
            if (CommentList.Count > 0) RefreshCommentHighlights();
            _pageTimer.Stop();
            _pageTimer.Start();
        }

        private static TableCell NewTableCell()
        {
            var cell = new TableCell
            {
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(0.5),
            };
            cell.Blocks.Add(new Paragraph());
            return cell;
        }

        private (Table Table, TableRowGroup Group, TableRow Row, TableCell Cell, int RowIndex, int ColIndex)? TableContextAtCaret()
        {
            var cell = Document.CaretPosition.Paragraph?.Parent as TableCell;
            var row = cell?.Parent as TableRow;
            var group = row?.Parent as TableRowGroup;
            var table = group?.Parent as Table;
            if (cell is null || row is null || group is null || table is null) return null;
            return (table, group, row, cell, group.Rows.IndexOf(row), row.Cells.IndexOf(cell));
        }

        /// <summary>Insert a table row above or below the caret row.</summary>
        public bool InsertTableRow(bool below)
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return false;
            var (_, group, row, _, rowIndex, _) = ctx.Value;
            var newRow = new TableRow();
            for (var i = 0; i < row.Cells.Count; i++)
                newRow.Cells.Add(NewTableCell());
            group.Rows.Insert(below ? rowIndex + 1 : rowIndex, newRow);
            NoteStructureChanged();
            return true;
        }

        /// <summary>Insert a table column left or right of the caret column.</summary>
        public bool InsertTableColumn(bool right)
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return false;
            var (_, _, _, _, _, colIndex) = ctx.Value;
            foreach (TableRow row in ctx.Value.Group.Rows)
                row.Cells.Insert(Math.Min(right ? colIndex + 1 : colIndex, row.Cells.Count), NewTableCell());
            NoteStructureChanged();
            return true;
        }

        /// <summary>Delete the caret's table row.</summary>
        public bool DeleteTableRow()
        {
            var ctx = TableContextAtCaret();
            if (ctx is null || ctx.Value.Group.Rows.Count <= 1) return false;
            ctx.Value.Group.Rows.RemoveAt(ctx.Value.RowIndex);
            NoteStructureChanged();
            return true;
        }

        /// <summary>Delete the caret's table column.</summary>
        public bool DeleteTableColumn()
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return false;
            var (_, _, _, _, _, colIndex) = ctx.Value;
            foreach (TableRow row in ctx.Value.Group.Rows)
                if (row.Cells.Count > 1)
                    row.Cells.RemoveAt(Math.Min(colIndex, row.Cells.Count - 1));
            NoteStructureChanged();
            return true;
        }

        /// <summary>Delete the table containing the caret.</summary>
        public bool DeleteTable()
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return false;
            if (ParentBlocksOf(ctx.Value.Table) is { } blocks)
                blocks.Remove(ctx.Value.Table);
            else
                return false;
            NoteStructureChanged();
            return true;
        }

        /// <summary>
        /// Merge the caret cell with its right neighbour (or the cell below
        /// when there is none). Content of the absorbed cell is appended.
        /// </summary>
        public bool MergeCells()
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return false;
            var (_, group, row, cell, rowIndex, colIndex) = ctx.Value;

            if (colIndex + 1 < row.Cells.Count)
            {
                var next = row.Cells[colIndex + 1];
                if (cell.RowSpan == 1 && next.RowSpan == 1)
                {
                    cell.ColumnSpan += next.ColumnSpan;
                    MoveCellContent(next, cell);
                    row.Cells.RemoveAt(colIndex + 1);
                    NoteStructureChanged();
                    return true;
                }
            }

            if (rowIndex + 1 < group.Rows.Count && colIndex < group.Rows[rowIndex + 1].Cells.Count)
            {
                var belowRow = group.Rows[rowIndex + 1];
                var below = belowRow.Cells[colIndex];
                if (below.RowSpan == 1 && below.ColumnSpan == cell.ColumnSpan)
                {
                    cell.RowSpan += 1;
                    MoveCellContent(below, cell);
                    belowRow.Cells.RemoveAt(colIndex);
                    NoteStructureChanged();
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Split a merged cell back into a ColumnSpan × RowSpan grid of
        /// single cells. Content stays in the top-left cell.
        /// </summary>
        public bool SplitCells()
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return false;
            var (_, group, _, cell, rowIndex, colIndex) = ctx.Value;
            var cs = cell.ColumnSpan;
            var rs = cell.RowSpan;
            if (cs <= 1 && rs <= 1) return false;
            if (rowIndex + rs > group.Rows.Count) return false;

            // Lower rows lack the merged region's cells — pad any that are
            // too short to reach colIndex, then insert cs cells there.
            for (var r = 1; r < rs; r++)
            {
                var target = group.Rows[rowIndex + r];
                while (target.Cells.Count < colIndex)
                    target.Cells.Add(NewTableCell());
                for (var c = 0; c < cs; c++)
                    target.Cells.Insert(colIndex + c, NewTableCell());
            }
            var firstRow = group.Rows[rowIndex];
            for (var c = 1; c < cs; c++)
                firstRow.Cells.Insert(colIndex + c, NewTableCell());

            cell.ColumnSpan = 1;
            cell.RowSpan = 1;
            NoteStructureChanged();
            return true;
        }

        /// <summary>Move all blocks from one cell into another (replacing a lone empty paragraph).</summary>
        private static void MoveCellContent(TableCell from, TableCell to)
        {
            var existing = to.Blocks.ToList();
            if (existing.Count == 1 && existing[0] is Paragraph p && DocumentCopier.TextLength(p) == 0)
                to.Blocks.Remove(existing[0]);
            foreach (var b in from.Blocks.ToList())
            {
                from.Blocks.Remove(b);
                to.Blocks.Add(b);
            }
        }

        // ---------- Context menu ----------

        private void Document_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var inTable = TableContextAtCaret() is not null;
            foreach (var item in DocContextMenu.Items)
            {
                if (item is Separator sep)
                {
                    if (sep.Tag as string == "table") sep.Visibility = inTable ? Visibility.Visible : Visibility.Collapsed;
                }
                else if (item is MenuItem mi && mi.Tag as string == "table")
                {
                    mi.IsEnabled = inTable;
                }
            }
        }

        private void CtxCut_Click(object sender, RoutedEventArgs e) => Document.Cut();
        private void CtxCopy_Click(object sender, RoutedEventArgs e) => Document.Copy();
        private void CtxPaste_Click(object sender, RoutedEventArgs e) => Document.Paste();
        private void CtxInsRowAbove_Click(object sender, RoutedEventArgs e) => InsertTableRow(below: false);
        private void CtxInsRowBelow_Click(object sender, RoutedEventArgs e) => InsertTableRow(below: true);
        private void CtxInsColLeft_Click(object sender, RoutedEventArgs e) => InsertTableColumn(right: false);
        private void CtxInsColRight_Click(object sender, RoutedEventArgs e) => InsertTableColumn(right: true);
        private void CtxDelRow_Click(object sender, RoutedEventArgs e) => DeleteTableRow();
        private void CtxDelCol_Click(object sender, RoutedEventArgs e) => DeleteTableColumn();
        private void CtxDelTable_Click(object sender, RoutedEventArgs e) => DeleteTable();
        private void CtxMergeCells_Click(object sender, RoutedEventArgs e) => MergeCells();
        private void CtxSplitCells_Click(object sender, RoutedEventArgs e) => SplitCells();

        /// <summary>Pick a background colour for the cell containing the caret.</summary>
        private void CtxCellShading_Click(object sender, RoutedEventArgs e)
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return;
            var current = ctx.Value.Cell.Background as SolidColorBrush;
            var initial = current is { Color.A: > 0 }
                ? $"#{current.Color.R:X2}{current.Color.G:X2}{current.Color.B:X2}"
                : null;
            var dlg = new ColourPickerWindow(initial) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true && dlg.ResultHex is { } hex)
                SetCellShading(hex);
        }

        /// <summary>Remove the caret cell's background colour.</summary>
        private void CtxClearCellShading_Click(object sender, RoutedEventArgs e) => SetCellShading(null);

        /// <summary>
        /// Set (or clear, when <paramref name="hex"/> is null) the background of
        /// the table cell containing the caret. v1 applies to the caret cell
        /// only — FlowDocument tables have no multi-cell selection.
        /// </summary>
        public bool SetCellShading(string? hex)
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return false;
            if (hex is null)
            {
                ctx.Value.Cell.Background = null;
            }
            else
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                brush.Freeze();
                ctx.Value.Cell.Background = brush;
            }
            NoteStructureChanged();
            SyncToolbar();
            return true;
        }

        /// <summary>Edit the caret table's alt text / decorative flag (object metadata).</summary>
        private void CtxTableAltText_Click(object sender, RoutedEventArgs e)
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return;
            var table = ctx.Value.Table;
            var dlg = new Windows.AltTextWindow(
                EditorTags.GetObjectAltText(table),
                EditorTags.GetObjectDecorative(table))
            { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() != true) return;
            EditorTags.SetObjectAltText(table,
                dlg.Decorative || dlg.AltText.Length == 0 ? null : dlg.AltText);
            EditorTags.SetObjectDecorative(table, dlg.Decorative);
            EditorTags.EnsureObjectId(table);
            SetDirty(true);
        }

        /// <summary>Insert an auto-numbered "Table N:" caption after the caret table.</summary>
        private void CtxTableCaption_Click(object sender, RoutedEventArgs e)
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return;
            var count = BlockTree.AllParagraphs(Document.Document)
                .Count(p => EditorTags.GetStyleKey(p) == "StyleCaption"
                    && CaptionPattern.Match(PlainCaptionText(p)) is { Success: true } m
                    && m.Groups["label"].Value.Equals("Table", StringComparison.OrdinalIgnoreCase));
            var caption = InsertCaptionAfter(ctx.Value.Table, "Table", count + 1);
            NoteStructureChanged(); // triggers RenumberCaptions for exact sequence
            var pos = caption.ContentEnd.GetPositionAtOffset(-1);
            Document.CaretPosition = pos ?? caption.ContentEnd;
            Document.Focus();
            SetDirty(true);
        }

        /// <summary>Anchor a review comment to the caret table (object comment).</summary>
        private void CtxTableComment_Click(object sender, RoutedEventArgs e)
        {
            var ctx = TableContextAtCaret();
            if (ctx is null) return;
            var dlg = new Windows.TextInputWindow("Comment on table", "Comment:", "")
            { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() == true && dlg.Value.Length > 0)
                AddObjectComment(ctx.Value.Table, dlg.Value);
        }

        // ---------- Footnotes / endnotes ----------

        /// <summary>
        /// Insert a footnote (or endnote) at the caret: a superscript marker
        /// plus a numbered note paragraph at the end of the document.
        /// </summary>
        public void InsertFootnote(bool endnote = false)
        {
            var id = FootnoteService.NextId(Document.Document);
            var number = FootnoteService.Collect(Document.Document).Count + 1;

            var marker = new Run { Text = number.ToString() };
            marker.SetValue(Inline.BaselineAlignmentProperty, BaselineAlignment.Superscript);
            EditorTags.SetFootnoteId(marker, id);
            InsertInlineAtCaret(marker);

            var notePara = new Paragraph { Margin = new Thickness(24, 2, 0, 2), FontSize = 10 };
            EditorTags.SetStyleKey(notePara, endnote ? FootnoteService.EndnoteStyleKey : FootnoteService.FootnoteStyleKey);
            EditorTags.SetFootnoteId(notePara, id);
            notePara.Inlines.Add(new Run($"{number}. "));
            notePara.Inlines.Add(new Run());
            Document.Document.Blocks.Add(notePara);
            SetDirty(true);
        }

        /// <summary>Delete the footnote whose marker or note contains the caret.</summary>
        public bool DeleteFootnoteAtCaret()
        {
            var caretParagraph = Document.CaretPosition.Paragraph;
            int id;
            Paragraph? noteToRemove = null;

            if (caretParagraph is not null && FootnoteService.IsNoteParagraph(caretParagraph))
            {
                id = EditorTags.GetFootnoteId(caretParagraph);
                noteToRemove = caretParagraph;
            }
            else if (Document.CaretPosition.Parent is Run markerRun
                     && EditorTags.GetFootnoteId(markerRun) != 0)
            {
                id = EditorTags.GetFootnoteId(markerRun);
            }
            else
            {
                return false;
            }

            if (noteToRemove is not null && ParentBlocksOf(noteToRemove) is { } noteBlocks)
                noteBlocks.Remove(noteToRemove);

            foreach (var run in DocumentTextMap.EnumerateRuns(Document.Document)
                         .Where(r => EditorTags.GetFootnoteId(r) == id)
                         .ToList())
            {
                switch (run.Parent)
                {
                    case Paragraph p: p.Inlines.Remove(run); break;
                    case Span span: span.Inlines.Remove(run); break;
                }
            }
            foreach (var p in BlockTree.AllParagraphs(Document.Document)
                         .Where(p => EditorTags.GetFootnoteId(p) == id)
                         .ToList())
            {
                if (ParentBlocksOf(p) is { } blocks) blocks.Remove(p);
            }

            FootnoteService.Renumber(Document.Document);
            SetDirty(true);
            return true;
        }

        /// <summary>Renumber all footnote markers and note prefixes.</summary>
        public void RenumberFootnotes()
        {
            FootnoteService.Renumber(Document.Document);
            SetDirty(true);
        }

        /// <summary>Toggle all notes between footnote and endnote style.</summary>
        public void ConvertNotes()
        {
            FootnoteService.ConvertAll(Document.Document);
            SetDirty(true);
        }

        // ---------- References: note navigation ----------

        /// <summary>Jump the caret to the next/previous footnote or endnote marker.</summary>
        public bool GotoNote(bool endnote, bool forward)
        {
            var notes = FootnoteService.Collect(Document.Document);
            var endnoteIds = BlockTree.AllParagraphs(Document.Document)
                .Where(p => EditorTags.GetStyleKey(p) == FootnoteService.EndnoteStyleKey)
                .Select(p => EditorTags.GetFootnoteId(p))
                .ToHashSet();
            var markers = notes
                .Where(f => f.Marker is not null && endnoteIds.Contains(f.Id) == endnote)
                .Select(f => f.Marker!)
                .ToList();
            if (markers.Count == 0) return false;

            var caret = Document.CaretPosition;
            Run? target = null;
            if (forward)
                target = markers.FirstOrDefault(m => m.ContentStart.CompareTo(caret) > 0) ?? markers[0];
            else
                target = markers.LastOrDefault(m => m.ContentStart.CompareTo(caret) < 0) ?? markers[^1];
            Document.CaretPosition = target.ContentEnd;
            target.BringIntoView();
            return true;
        }

        /// <summary>Toggle the caret between a note marker and its note paragraph.</summary>
        public bool ShowNotes()
        {
            var caretPara = Document.CaretPosition.Paragraph;
            if (caretPara is not null && FootnoteService.IsNoteParagraph(caretPara))
            {
                var id = EditorTags.GetFootnoteId(caretPara);
                var marker = DocumentTextMap.EnumerateRuns(Document.Document)
                    .FirstOrDefault(r => EditorTags.GetFootnoteId(r) == id);
                if (marker is null) return false;
                Document.CaretPosition = marker.ContentEnd;
                marker.BringIntoView();
                return true;
            }
            var note = BlockTree.AllParagraphs(Document.Document)
                .FirstOrDefault(FootnoteService.IsNoteParagraph);
            if (note is null) return false;
            Document.CaretPosition = note.ContentStart;
            note.BringIntoView();
            return true;
        }

        // ---------- References: table of contents ----------

        /// <summary>
        /// Insert a table of contents. kind: "contents" | "toc" | "manual".
        /// Entries come from Heading styles plus paragraphs tagged with a TOC
        /// level (Add Text). Page numbers come from the pagination engine.
        /// </summary>
        public int InsertToc(string kind)
        {
            var title = kind == "contents" ? "Contents"
                : kind == "manual" ? "Table of Contents" : "Table of Contents";
            var blocks = BuildTocBlocks(title, kind == "manual");
            if (blocks.Count <= 1 && kind != "manual") return 0;
            InsertBlocksAtCaret(blocks);
            return blocks.Count - 1;
        }

        private List<Block> BuildTocBlocks(string title, bool manual)
        {
            var pageMap = BuildPageMap();
            var entries = new List<(int Level, string Text, Paragraph Para)>();
            foreach (var p in BlockTree.AllParagraphs(Document.Document))
            {
                var text = PlainText(p).Trim();
                if (text.Length == 0) continue;
                var hLevel = StyleKeys.HeadingLevel(EditorTags.GetStyleKey(p));
                var tLevel = EditorTags.GetTocLevel(p);
                if (hLevel > 0) entries.Add((Math.Min(hLevel, 3), text, p));
                else if (tLevel > 0) entries.Add((Math.Min(tLevel, 3), text, p));
            }

            var titlePara = new Paragraph(new Run(title) { FontSize = 20, FontWeight = FontWeights.Bold });
            EditorTags.SetTocEntry(titlePara, 2);
            var blocks = new List<Block> { titlePara };
            if (manual)
            {
                var hint = new Paragraph(new Run("(Type your table of contents entries here.)") { FontStyle = FontStyles.Italic, Foreground = Brushes.Gray });
                EditorTags.SetTocEntry(hint, 1);
                blocks.Add(hint);
                return blocks;
            }
            var contentWidth = TocContentWidth();
            foreach (var (level, text, para) in entries)
            {
                var page = pageMap.TryGetValue(para, out var pg) ? pg.ToString() : "";
                var entry = new Paragraph
                {
                    Margin = new Thickness((level - 1) * 24, 2, 0, 2),
                };
                EditorTags.SetTocEntry(entry, 1);
                AddLeaderPage(entry, text, page, (level - 1) * 24, contentWidth);
                blocks.Add(entry);
            }
            return blocks;
        }

        /// <summary>Content width in DIPs for leader estimates.</summary>
        private double TocContentWidth() =>
            (Document.Document.PageWidth > 0 ? Document.Document.PageWidth : 816)
            - Document.Document.PagePadding.Left - Document.Document.PagePadding.Right;

        /// <summary>Append entry text, a dot leader, and the page number.</summary>
        private static void AddLeaderPage(Paragraph entry, string text, string page, int indent, double contentWidth)
        {
            entry.Inlines.Add(new Run(text));
            var used = (text.Length + page.Length + 2) * 7.0;
            var dots = Math.Max(3, (int)((contentWidth - indent - used) / 3.5));
            entry.Inlines.Add(new Run(new string('·', dots) + " " + page)
            {
                Foreground = Brushes.Gray,
            });
        }

        private Dictionary<Paragraph, int> BuildPageMap()
        {
            var map = new Dictionary<Paragraph, int>();
            var pages = PaginationEngine.Paginate(Document.Document, Metadata.Header, Metadata.Footer, Metadata);
            // Map each sheet (SheetId) to its 1-based page number; column-pages
            // share a sheet so a paragraph reports the sheet it lands on.
            var sheetNumbers = new Dictionary<int, int>();
            var next = 0;
            foreach (var p in pages)
                if (!sheetNumbers.ContainsKey(p.SheetId)) sheetNumbers[p.SheetId] = ++next;
            for (var i = 0; i < pages.Count; i++)
            foreach (var line in pages[i].Lines)
                map.TryAdd(line.Paragraph, sheetNumbers[pages[i].SheetId]);
            return map;
        }

        private void InsertBlocksAtCaret(List<Block> blocks)
        {
            var caretParagraph = Document.CaretPosition.Paragraph;
            var parent = caretParagraph is null ? null : ParentBlocksOf(caretParagraph);
            if (parent is null)
            {
                foreach (var b in blocks) Document.Document.Blocks.Add(b);
            }
            else
            {
                foreach (var b in blocks) parent.InsertBefore(caretParagraph!, b);
            }
        }

        /// <summary>All paragraphs tagged as TOC/TOF entries or titles, in order.</summary>
        private static List<Paragraph> TaggedParagraphs(FlowDocument doc, params int[] kinds) =>
            BlockTree.AllParagraphs(doc)
                .Where(p => kinds.Contains(EditorTags.GetTocEntry(p)))
                .ToList();

        /// <summary>Rebuild the table of contents in place. False when none exists.</summary>
        public bool UpdateToc()
        {
            var existing = TaggedParagraphs(Document.Document, 1, 2);
            if (existing.Count == 0) return false;
            var anchor = TocAnchor(existing);
            RemoveTagged(1, 2);
            var blocks = BuildTocBlocks("Contents", false);
            InsertBlocksAfter(anchor, blocks);
            SetDirty(true);
            return true;
        }

        /// <summary>Delete the table of contents block.</summary>
        public bool RemoveToc()
        {
            if (TaggedParagraphs(Document.Document, 1, 2).Count == 0) return false;
            var anchor = TocAnchor(TaggedParagraphs(Document.Document, 1, 2));
            RemoveTagged(1, 2);
            NoteStructureChanged();
            SetDirty(true);
            return true;
        }

        /// <summary>Block preceding the TOC region (null = start of its collection).</summary>
        private static Block? TocAnchor(List<Paragraph> tocParas)
        {
            var first = tocParas[0];
            var col = ParentBlocksOf(first);
            if (col is null) return null;
            Block? prev = null;
            foreach (var b in col)
            {
                if (ReferenceEquals(b, first)) return prev;
                prev = b;
            }
            return prev;
        }

        private void RemoveTagged(params int[] kinds)
        {
            foreach (var p in TaggedParagraphs(Document.Document, kinds)
                         .GroupBy(ParentBlocksOf).Where(g => g.Key is not null))
            {
                foreach (var para in p.ToList())
                    p.Key!.Remove(para);
            }
        }

        /// <summary>Insert blocks after <paramref name="anchor"/> (or at collection start when null).</summary>
        private void InsertBlocksAfter(Block? anchor, List<Block> blocks)
        {
            var col = anchor is null ? null : ParentBlocksOf(anchor);
            if (anchor is not null && col is null) col = Document.Document.Blocks;
            if (col is null)
            {
                foreach (var b in blocks) Document.Document.Blocks.Add(b);
                return;
            }
            if (anchor is null)
            {
                // Insert at start of this collection: before its first block.
                var first = col.FirstOrDefault();
                foreach (var b in blocks)
                    if (first is not null) col.InsertBefore(first, b); else col.Add(b);
                return;
            }
            Block? next = null;
            var found = false;
            foreach (var b in col)
            {
                if (found) { next = b; break; }
                if (ReferenceEquals(b, anchor)) found = true;
            }
            foreach (var b in blocks)
                if (next is not null) col.InsertBefore(next, b); else col.Add(b);
        }

        /// <summary>Set the caret paragraph's TOC inclusion level (0 = exclude, 1–3).</summary>
        public void SetParagraphTocLevel(int level)
        {
            foreach (var p in SelectedParagraphs())
                EditorTags.SetTocLevel(p, level);
            SchedulePageMerge();
            NoteStructureChanged();
            SetDirty(true);
        }

        // ---------- Paragraph dialog (Word-style) ----------

        /// <summary>Snapshot of one paragraph's dialog-editable formatting (for Cancel).</summary>
        public sealed class ParaFormatState
        {
            public Paragraph Para = null!;
            public Thickness Margin;
            public double TextIndent;
            public double LineHeight;
            public int LineHeightRule;
            public TextAlignment Alignment;
            public int TocLevel;
            public bool WidowOrphan, KeepWithNext, KeepLinesTogether;
            public bool PageBreakBefore, SuppressLineNumbers, NoHyphenate;
            public bool MirrorIndents, ContextualSpacing;
            public List<TabStop>? TabStops;
        }

        /// <summary>
        /// Snapshot the selected paragraphs' formatting so a dialog Cancel can
        /// restore it exactly (including NaN "auto" margins).
        /// </summary>
        public List<ParaFormatState> CaptureParagraphFormatState() =>
            SelectedParagraphs().Select(p => new ParaFormatState
            {
                Para = p,
                Margin = p.Margin,
                TextIndent = p.TextIndent,
                LineHeight = p.LineHeight,
                LineHeightRule = EditorTags.GetLineHeightRule(p),
                Alignment = p.TextAlignment,
                TocLevel = EditorTags.GetTocLevel(p),
                WidowOrphan = EditorTags.GetWidowOrphan(p),
                KeepWithNext = EditorTags.GetKeepWithNext(p),
                KeepLinesTogether = EditorTags.GetKeepLinesTogether(p),
                PageBreakBefore = EditorTags.GetPageBreakBefore(p),
                SuppressLineNumbers = EditorTags.GetSuppressLineNumbers(p),
                NoHyphenate = EditorTags.GetNoHyphenate(p),
                MirrorIndents = EditorTags.GetMirrorIndents(p),
                ContextualSpacing = EditorTags.GetContextualSpacing(p),
                TabStops = EditorTags.GetTabStops(p)?.Select(t => t.Clone()).ToList(),
            }).ToList();

        /// <summary>Restore a snapshot taken by <see cref="CaptureParagraphFormatState"/>.</summary>
        public void RestoreParagraphFormatState(List<ParaFormatState> states)
        {
            var changed = false;
            foreach (var s in states)
            {
                var p = s.Para;
                changed |= !p.Margin.Equals(s.Margin);
                changed |= p.TextIndent != s.TextIndent || double.IsNaN(p.TextIndent) != double.IsNaN(s.TextIndent);
                changed |= p.LineHeight != s.LineHeight || double.IsNaN(p.LineHeight) != double.IsNaN(s.LineHeight);
                changed |= p.TextAlignment != s.Alignment;
                changed |= EditorTags.GetLineHeightRule(p) != s.LineHeightRule;
                changed |= EditorTags.GetTocLevel(p) != s.TocLevel;
                changed |= EditorTags.GetWidowOrphan(p) != s.WidowOrphan;
                changed |= EditorTags.GetKeepWithNext(p) != s.KeepWithNext;
                changed |= EditorTags.GetKeepLinesTogether(p) != s.KeepLinesTogether;
                changed |= EditorTags.GetPageBreakBefore(p) != s.PageBreakBefore;
                changed |= EditorTags.GetSuppressLineNumbers(p) != s.SuppressLineNumbers;
                changed |= EditorTags.GetNoHyphenate(p) != s.NoHyphenate;
                changed |= EditorTags.GetMirrorIndents(p) != s.MirrorIndents;
                changed |= EditorTags.GetContextualSpacing(p) != s.ContextualSpacing;
                changed |= !TabStopsEqual(EditorTags.GetTabStops(p), s.TabStops);

                p.Margin = s.Margin;
                p.TextIndent = s.TextIndent;
                p.LineHeight = s.LineHeight;
                p.TextAlignment = s.Alignment;
                EditorTags.SetLineHeightRule(p, s.LineHeightRule);
                EditorTags.SetTocLevel(p, s.TocLevel);
                EditorTags.SetWidowOrphan(p, s.WidowOrphan);
                EditorTags.SetKeepWithNext(p, s.KeepWithNext);
                EditorTags.SetKeepLinesTogether(p, s.KeepLinesTogether);
                EditorTags.SetPageBreakBefore(p, s.PageBreakBefore);
                EditorTags.SetSuppressLineNumbers(p, s.SuppressLineNumbers);
                EditorTags.SetNoHyphenate(p, s.NoHyphenate);
                EditorTags.SetMirrorIndents(p, s.MirrorIndents);
                EditorTags.SetContextualSpacing(p, s.ContextualSpacing);
                EditorTags.SetTabStops(p, s.TabStops?.Select(t => t.Clone()));
            }
            if (changed)
            {
                NoteStructureChanged();
                SetDirty(true);
                SyncToolbar();
            }
        }

        private static bool TabStopsEqual(IReadOnlyList<TabStop>? a, List<TabStop>? b)
        {
            if (a is null || b is null) return a is null == b is null;
            return a.Count == b.Count && a.SequenceEqual(b);
        }

        /// <summary>All paragraph-format properties exposed by the Paragraph dialog.</summary>
        public sealed class ParagraphFormat
        {
            public TextAlignment Alignment { get; set; } = TextAlignment.Left;
            public int OutlineLevel { get; set; }          // 0 = body text, 1–3 = TOC level
            public double IndentLeft { get; set; }         // DIPs
            public double IndentRight { get; set; }        // DIPs
            public int SpecialIndent { get; set; }         // 0 = none, 1 = first line, 2 = hanging
            public double SpecialIndentBy { get; set; }    // DIPs
            public double SpaceBefore { get; set; }        // DIPs, NaN = auto (style)
            public double SpaceAfter { get; set; }         // DIPs, NaN = auto (style)
            public double LineSpacing { get; set; }        // multiplier (1.0, 1.5, 2.0 ...)
            public int LineSpacingRule { get; set; }       // 0 = multiple, 1 = atLeast, 2 = exact
            public double LineSpacingAt { get; set; }      // DIPs for atLeast/exact
            public bool WidowOrphan { get; set; } = true;
            public bool KeepWithNext { get; set; }
            public bool KeepLinesTogether { get; set; }
            public bool PageBreakBefore { get; set; }
            public bool SuppressLineNumbers { get; set; }
            public bool NoHyphenate { get; set; }
            public bool MirrorIndents { get; set; }
            public bool ContextualSpacing { get; set; }
        }

        /// <summary>The first selected paragraph (null when nothing is selected).</summary>
        public Paragraph? FirstSelectedParagraph => SelectedParagraphs().FirstOrDefault();

        /// <summary>Tab stops of the first selected paragraph (null = none/custom defaults).</summary>
        public IReadOnlyList<TabStop>? GetTabStops() =>
            FirstSelectedParagraph is { } p ? EditorTags.GetTabStops(p) : null;

        /// <summary>Apply tab stops to all selected paragraphs (null/empty clears them).</summary>
        public void SetTabStops(IEnumerable<TabStop>? stops)
        {
            var list = stops?.Where(t => t.Position > 0).OrderBy(t => t.Position).ToList();
            var paras = SelectedParagraphs();
            foreach (var p in paras)
                EditorTags.SetTabStops(p, list is { Count: > 0 } ? list : null);
            // Word applies stops retroactively — re-expand any \t chars the
            // paragraphs already contain so they land on the new stops.
            if (list is { Count: > 0 })
            {
                var rtb = Keyboard.FocusedElement as RichTextBox ?? ActiveEditor;
                foreach (var p in paras) ExpandTabCharsIn(p, rtb);
            }
            SchedulePageMerge();
            NoteStructureChanged();
            SetDirty(true);
            SyncToolbar();
        }

        /// <summary>Read the paragraph format of the first selected paragraph (for dialog init).</summary>
        public ParagraphFormat GetParagraphFormat()
        {
            var f = new ParagraphFormat();
            var p = SelectedParagraphs().FirstOrDefault();
            if (p is null) return f;
            f.Alignment = p.TextAlignment;
            f.OutlineLevel = Math.Clamp(EditorTags.GetTocLevel(p), 0, 9);
            var m = EffectiveMargin(p);
            f.IndentLeft = m.Left;
            f.IndentRight = m.Right;
            f.SpecialIndent = p.TextIndent > 0 ? 1 : p.TextIndent < 0 ? 2 : 0;
            f.SpecialIndentBy = double.IsNaN(p.TextIndent) ? 0 : Math.Abs(p.TextIndent);
            f.SpaceBefore = double.IsNaN(p.Margin.Top) ? double.NaN : m.Top;
            f.SpaceAfter = double.IsNaN(p.Margin.Bottom) ? double.NaN : m.Bottom;
            // Recover spacing multiplier: LineHeight / (fontSize * lineSpacing).
            var size = p.FontSize;
            var lineSpacingFactor = p.FontFamily?.LineSpacing ?? 1.2;
            f.LineSpacing = p.LineHeight > 0 && size > 0 ? p.LineHeight / (size * lineSpacingFactor) : 1.0;
            f.LineSpacingRule = EditorTags.GetLineHeightRule(p);
            // Fall back to the single line height so the dialog's At least /
            // Exactly box always has a sensible prefill (Word does the same).
            f.LineSpacingAt = p.LineHeight > 0 ? p.LineHeight : size * lineSpacingFactor;
            f.WidowOrphan = EditorTags.GetWidowOrphan(p);
            f.KeepWithNext = EditorTags.GetKeepWithNext(p);
            f.KeepLinesTogether = EditorTags.GetKeepLinesTogether(p);
            f.PageBreakBefore = EditorTags.GetPageBreakBefore(p);
            f.SuppressLineNumbers = EditorTags.GetSuppressLineNumbers(p);
            f.NoHyphenate = EditorTags.GetNoHyphenate(p);
            f.MirrorIndents = EditorTags.GetMirrorIndents(p);
            f.ContextualSpacing = EditorTags.GetContextualSpacing(p);
            return f;
        }

        /// <summary>Character-format state read by the Font dialog on open.</summary>
        public sealed class FontState
        {
            public string? Family { get; set; }
            public double Size { get; set; }              // WPF font-size units (same as ribbon)
            public bool Bold { get; set; }
            public bool Italic { get; set; }
            public bool Underline { get; set; }
            public bool Strikethrough { get; set; }
            public bool Subscript { get; set; }
            public bool Superscript { get; set; }
            public bool SmallCaps { get; set; }
            public string? ColorHex { get; set; }         // "#RRGGBB"; null = automatic/theme
            public string? UnderlineStyleKey { get; set; } // Single/Thick/Dotted/…; null = none
            public bool Ligatures { get; set; }
            public bool Contextual { get; set; }
            public bool SlashedZero { get; set; }
            public bool Historical { get; set; }
            public bool Fractions { get; set; }
        }

        /// <summary>Read the current character format of the selection (for dialog init).</summary>
        public FontState GetFontState()
        {
            var sel = ActiveSelection;
            var s = new FontState();

            if (GetValue(sel, TextElement.FontFamilyProperty) is FontFamily fam)
                s.Family = fam.Source;
            if (GetValue(sel, TextElement.FontSizeProperty) is double size)
                s.Size = size;
            if (GetValue(sel, TextElement.FontWeightProperty) is FontWeight w)
                s.Bold = w.ToOpenTypeWeight() >= FontWeights.Bold.ToOpenTypeWeight();
            if (GetValue(sel, TextElement.FontStyleProperty) is FontStyle st)
                s.Italic = st == FontStyles.Italic || st == FontStyles.Oblique;
            if (GetValue(sel, Inline.BaselineAlignmentProperty) is BaselineAlignment bl)
            {
                s.Subscript = bl == BaselineAlignment.Subscript;
                s.Superscript = bl == BaselineAlignment.Superscript;
            }
            if (GetValue(sel, Typography.CapitalsProperty) is FontCapitals caps)
                s.SmallCaps = caps is FontCapitals.AllSmallCaps or FontCapitals.SmallCaps;
            if (GetValue(sel, TextElement.ForegroundProperty) is SolidColorBrush fg)
            {
                var c = fg.Color;
                s.ColorHex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            }

            s.Underline = HasDecoration(sel, TextDecorationLocation.Underline);
            s.Strikethrough = HasDecoration(sel, TextDecorationLocation.Strikethrough);
            if (s.Underline && sel.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection decs)
            {
                foreach (var d in decs)
                {
                    if (d.Location != TextDecorationLocation.Underline || d.Pen is not { } pen) continue;
                    var dash = pen.DashStyle;
                    s.UnderlineStyleKey =
                        pen.Thickness > 1.5 ? "Thick" :
                        dash.Equals(DashStyles.Dot) ? "Dotted" :
                        dash.Equals(DashStyles.Dash) ? "Dashed" :
                        dash.Equals(DashStyles.DashDot) ? "DashDot" :
                        dash.Equals(DashStyles.DashDotDot) ? "DashDotDot" : "Single";
                    break;
                }
            }
            s.Ligatures = GetValue(sel, Typography.StandardLigaturesProperty) is true;
            s.Contextual = GetValue(sel, Typography.ContextualAlternatesProperty) is true;
            s.SlashedZero = GetValue(sel, Typography.SlashedZeroProperty) is true;
            s.Historical = GetValue(sel, Typography.HistoricalFormsProperty) is true;
            s.Fractions = GetValue(sel, Typography.FractionProperty) is FontFraction.Slashed;
            return s;
        }

        /// <summary>
        /// Word's "Set as Default" for fonts: store the family/size as the
        /// defaults for new documents (AppSettings + template body font).
        /// </summary>
        public void SaveFontDefaults(AppSettings settings, string family, double size)
        {
            Metadata.BodyFont = family;
            Metadata.DefaultFontSize = size;
            settings.DefaultBodyFont = family;
            settings.DefaultFontSize = size;
            settings.Save();
            RefreshThemeStyles(markDirty: false);
        }

        /// <summary>Apply a full paragraph format to all selected paragraphs.</summary>
        public void ApplyParagraphFormat(ParagraphFormat f)
        {
            const double dipPerPoint = 96.0 / 72.0;
            foreach (var p in SelectedParagraphs())
            {
                p.TextAlignment = f.Alignment;
                EditorTags.SetTocLevel(p, f.OutlineLevel);

                p.Margin = new Thickness(
                    f.IndentLeft,
                    double.IsNaN(f.SpaceBefore) ? double.NaN : f.SpaceBefore,
                    f.IndentRight,
                    double.IsNaN(f.SpaceAfter) ? double.NaN : f.SpaceAfter);

                // Special indent via native TextIndent: positive = first line,
                // negative = hanging (pulls the first line back from the margin).
                p.TextIndent = f.SpecialIndent switch
                {
                    1 => f.SpecialIndentBy,
                    2 => -f.SpecialIndentBy,
                    _ => 0,
                };

                if (f.LineSpacingRule == 0)
                {
                    var size = p.FontSize;
                    var factor = p.FontFamily?.LineSpacing ?? 1.2;
                    // Non-positive factor falls back to single line height.
                    p.LineHeight = size * factor * (f.LineSpacing > 0 ? f.LineSpacing : 1.0);
                }
                else
                {
                    // Empty/invalid value falls back to single line height.
                    p.LineHeight = f.LineSpacingAt > 0
                        ? f.LineSpacingAt
                        : Math.Max(1, p.FontSize * (p.FontFamily?.LineSpacing ?? 1.2));
                }
                EditorTags.SetLineHeightRule(p, f.LineSpacingRule);

                EditorTags.SetWidowOrphan(p, f.WidowOrphan);
                EditorTags.SetKeepWithNext(p, f.KeepWithNext);
                EditorTags.SetKeepLinesTogether(p, f.KeepLinesTogether);
                EditorTags.SetPageBreakBefore(p, f.PageBreakBefore);
                EditorTags.SetSuppressLineNumbers(p, f.SuppressLineNumbers);
                EditorTags.SetNoHyphenate(p, f.NoHyphenate);
                EditorTags.SetMirrorIndents(p, f.MirrorIndents);
                EditorTags.SetContextualSpacing(p, f.ContextualSpacing);
                if (f.NoHyphenate)
                    StripSoftHyphensIn(p);
            }
            SchedulePageMerge();
            NoteStructureChanged();
            SetDirty(true);
            SyncToolbar();
        }

        private static void StripSoftHyphensIn(Paragraph p)
        {
            var stack = new Stack<Inline>(p.Inlines);
            while (stack.Count > 0)
            {
                var inline = stack.Pop();
                if (inline is Run r && r.Text.Contains('­'))
                    r.Text = HyphenationService.StripSoftHyphens(r.Text);
                if (inline is Span s)
                    foreach (var c in s.Inlines) stack.Push(c);
            }
        }

        // ---------- References: citations & bibliography ----------

        public IReadOnlyList<SourceRecord> GetSources() =>
            Metadata.Sources ?? (IReadOnlyList<SourceRecord>)Array.Empty<SourceRecord>();

        /// <summary>Insert a live citation field for the source with the given tag.</summary>
        public void InsertCitation(string tag)
        {
            var sources = Metadata.Sources;
            if (sources is null) return;
            var style = Metadata.BibliographyStyle ?? "APA";
            var index = sources.FindIndex(s => s.Tag == tag) + 1;
            var src = sources.FirstOrDefault(s => s.Tag == tag);
            if (src is null) return;
            var run = new Run(CitationService.FormatCitation(src, style, Math.Max(1, index)));
            EditorTags.SetFieldKind(run, "cite");
            EditorTags.SetFieldArg(run, tag);
            InsertInlineAtCaret(run);
            SetDirty(true);
        }

        /// <summary>Insert a placeholder citation tag.</summary>
        public void InsertPlaceholderCitation()
        {
            var n = (Metadata.Sources?.Count ?? 0) + 1;
            InsertTextAtCaret($"(Placeholder{n})");
        }

        public string BibliographyStyle
        {
            get => Metadata.BibliographyStyle ?? "APA";
            set { Metadata.BibliographyStyle = value; RefreshReferenceFields(); SetDirty(true); }
        }

        /// <summary>
        /// Insert a formatted bibliography. kind: "bibliography" | "references" |
        /// "workscited" | "plain" (no heading).
        /// </summary>
        public int InsertBibliography(string kind)
        {
            var sources = Metadata.Sources;
            if (sources is null || sources.Count == 0) return 0;
            var style = Metadata.BibliographyStyle ?? "APA";
            var blocks = new List<Block>();
            if (kind != "plain")
            {
                blocks.Add(new Paragraph(new Run(CitationService.BibliographyHeading(kind))
                {
                    FontSize = 16, FontWeight = FontWeights.Bold,
                }));
            }
            foreach (var s in sources)
            {
                var entry = new Paragraph(new Run(CitationService.FormatBibliographyEntry(s, style)))
                {
                    Margin = new Thickness(36, 2, 0, 2),
                };
                EditorTags.SetFieldKind(entry, "bibentry");
                EditorTags.SetFieldArg(entry, s.Tag);
                blocks.Add(entry);
            }
            InsertBlocksAtCaret(blocks);
            return sources.Count;
        }

        /// <summary>
        /// Re-render every live reference field (citations + bibliography
        /// entries) from the current sources and citation style. Called after
        /// load, style changes, and source edits.
        /// </summary>
        public void RefreshReferenceFields()
        {
            var sources = Metadata.Sources;
            var style = Metadata.BibliographyStyle ?? "APA";
            var changed = false;
            foreach (var p in BlockTree.AllParagraphs(Document.Document))
            {
                // Bibliography entry paragraphs carry the field on the paragraph.
                if (EditorTags.GetFieldKind(p) == "bibentry")
                {
                    var tag = EditorTags.GetFieldArg(p);
                    var src = sources?.FirstOrDefault(s => s.Tag == tag);
                    var text = src is null ? "[unknown source]"
                        : CitationService.FormatBibliographyEntry(src, style);
                    // Only auto-rewrite untouched generated entries (single run).
                    if (p.Inlines.Count == 1 && p.Inlines.FirstInline is Run r && r.Text != text)
                    {
                        r.Text = text;
                        changed = true;
                    }
                    continue;
                }
                Dictionary<string, Paragraph>? idMap = null;
                foreach (var run in DocumentTextMap.EnumerateRuns(p.Inlines))
                {
                    var kind = EditorTags.GetFieldKind(run);
                    if (kind is null) continue;
                    var arg = EditorTags.GetFieldArg(run);
                    string? text = null;
                    if (kind == "cite" && sources is not null)
                    {
                        var src = sources.FirstOrDefault(s => s.Tag == arg);
                        if (src is not null)
                        {
                            var index = sources.FindIndex(s => s.Tag == arg) + 1;
                            text = CitationService.FormatCitation(src, style, Math.Max(1, index));
                        }
                    }
                    else if (kind == "xref")
                    {
                        idMap ??= BlockTree.AllParagraphs(Document.Document)
                            .Where(x => EditorTags.GetObjectId(x) is not null)
                            .GroupBy(x => EditorTags.GetObjectId(x)!)
                            .ToDictionary(g => g.Key, g => g.First());
                        text = idMap.TryGetValue(arg ?? "", out var target)
                            ? CaptionDisplayForParagraph(target) ?? "[missing reference]"
                            : "[missing reference]";
                    }
                    if (text is not null && run.Text != text) { run.Text = text; changed = true; }
                }
            }
            if (changed) SetDirty(true);
        }

        // ---------- References: captions & table of figures ----------

        private static readonly Regex CaptionPattern = new(@"^(?<label>.+?)\s+(?<num>\d+)\s*[:.]", RegexOptions.Compiled);

        private static string PlainCaptionText(Paragraph p) => PlainText(p).Trim();

        /// <summary>
        /// Insert an auto-numbered caption paragraph after the caret paragraph.
        /// label: "Figure" | "Table" | "Equation" | custom.
        /// </summary>
        public void InsertCaption(string label)
        {
            var count = BlockTree.AllParagraphs(Document.Document)
                .Count(p => EditorTags.GetStyleKey(p) == "StyleCaption"
                    && CaptionPattern.Match(PlainCaptionText(p)) is { Success: true } m
                    && m.Groups["label"].Value.Equals(label, StringComparison.OrdinalIgnoreCase));
            var para = new Paragraph();
            EditorTags.SetStyleKey(para, "StyleCaption");
            EditorTags.EnsureObjectId(para); // stable id for live cross-references
            if (_builtInStyles.TryGetValue("StyleCaption", out var capStyle)) para.Style = capStyle;
            para.Inlines.Add(new Run($"{label} {count + 1}: "));
            para.Inlines.Add(new Run());

            var caretPara = Document.CaretPosition.Paragraph;
            if (caretPara is null) { Document.Document.Blocks.Add(para); return; }
            var col = ParentBlocksOf(caretPara) ?? Document.Document.Blocks;
            Block? next = null; var found = false;
            foreach (var b in col)
            {
                if (found) { next = b; break; }
                if (ReferenceEquals(b, caretPara)) found = true;
            }
            if (next is not null) col.InsertBefore(next, para); else col.Add(para);
            // Caption stays with the paragraph it follows (page-break binding).
            EditorTags.SetKeepWithNext(caretPara, true);

            // Place caret just after the caption text.
            var pos = para.ContentEnd.GetPositionAtOffset(-1);
            Document.CaretPosition = pos ?? para.ContentEnd;
            NoteStructureChanged();
            SetDirty(true);
        }

        /// <summary>
        /// Renumber every caption paragraph ("Label N:") sequentially per label
        /// in document order — the caption equivalent of Word's SEQ fields.
        /// Runs on structure changes; writes only where numbers are wrong.
        /// </summary>
        private void RenumberCaptions()
        {
            var counters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var fixes = new List<(Paragraph Para, int Start, int End, string Text)>();
            foreach (var p in BlockTree.AllParagraphs(Document.Document))
            {
                if (EditorTags.GetStyleKey(p) != "StyleCaption") continue;
                var raw = PlainText(p);
                var lead = raw.Length - raw.TrimStart().Length;
                var m = CaptionPattern.Match(raw.Trim());
                if (!m.Success) continue;
                var label = m.Groups["label"].Value;
                var expected = counters.TryGetValue(label, out var n) ? n + 1 : 1;
                counters[label] = expected;
                var actual = int.TryParse(m.Groups["num"].Value, out var an) ? an : -1;
                if (actual == expected) continue;
                var numStart = lead + m.Groups["num"].Index;
                fixes.Add((p, numStart, numStart + m.Groups["num"].Length, expected.ToString()));
            }
            foreach (var (para, s, e, text) in fixes)
                ReplaceTextRange(para, s, e, text);
            // Caption numbers feed live xref fields — refresh them too.
            if (fixes.Count > 0) RefreshReferenceFields();
        }

        /// <summary>Insert a numbered caption paragraph just after the given block/paragraph.</summary>
        private Paragraph InsertCaptionAfter(Block anchor, string label, int number)
        {
            var para = new Paragraph();
            EditorTags.SetStyleKey(para, "StyleCaption");
            EditorTags.EnsureObjectId(para); // stable id for live cross-references
            if (_builtInStyles.TryGetValue("StyleCaption", out var capStyle)) para.Style = capStyle;
            para.Inlines.Add(new Run($"{label} {number}: "));
            para.Inlines.Add(new Run());

            var (coll, list) = SiblingSnapshot(anchor);
            var idx = list.IndexOf(anchor);
            if (idx >= 0) list.Insert(idx + 1, para); else list.Add(para);
            WriteSiblings(coll, list);
            return para;
        }

        /// <summary>Insert a caption anchored to an image unit (main document only).</summary>
        private void InsertCaptionForImage(RichTextBox rtb, (object Unit, bool IsBlock, Paragraph? Para) unit, string label)
        {
            var count = BlockTree.AllParagraphs(Document.Document)
                .Count(p => EditorTags.GetStyleKey(p) == "StyleCaption"
                    && CaptionPattern.Match(PlainCaptionText(p)) is { Success: true } m
                    && m.Groups["label"].Value.Equals(label, StringComparison.OrdinalIgnoreCase));
            Paragraph caption;
            if (unit.IsBlock && unit.Unit is BlockUIContainer buc)
                caption = InsertCaptionAfter(buc, label, count + 1);
            else if (!unit.IsBlock && unit.Para is { } ip)
                caption = InsertCaptionAfter(ip, label, count + 1);
            else return;

            // Bind the caption to its object: an inline image's host paragraph
            // keeps with the caption paragraph so they never split across a
            // page break in paged view. (Block-level objects have no WPF
            // keep-with-previous mechanism — positional adjacency is all we get.)
            if (!unit.IsBlock && unit.Para is not null)
                EditorTags.SetKeepWithNext(unit.Para, true);

            NoteStructureChanged(); // triggers RenumberCaptions for exact sequence
            var pos = caption.ContentEnd.GetPositionAtOffset(-1);
            Document.CaretPosition = pos ?? caption.ContentEnd;
            Document.Focus();
        }

        /// <summary>Insert a table of figures for the given caption label.</summary>
        public int InsertTableOfFigures(string label)
        {
            var pageMap = BuildPageMap();
            var captions = BlockTree.AllParagraphs(Document.Document)
                .Select(p => (Para: p, Match: CaptionPattern.Match(PlainCaptionText(p))))
                .Where(x => x.Match.Success
                    && x.Match.Groups["label"].Value.Equals(label, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (captions.Count == 0) return 0;

            var tofTitle = new Paragraph(new Run($"Table of {label}s") { FontSize = 16, FontWeight = FontWeights.Bold });
            EditorTags.SetTocEntry(tofTitle, 4);
            var blocks = new List<Block> { tofTitle };
            foreach (var (para, match) in captions)
            {
                var entry = new Paragraph { Margin = new Thickness(0, 2, 0, 2) };
                EditorTags.SetTocEntry(entry, 3);
                var text = PlainCaptionText(para);
                var page = pageMap.TryGetValue(para, out var pg) ? pg.ToString() : "";
                AddLeaderPage(entry, text, page, 0, TocContentWidth());
                blocks.Add(entry);
            }
            InsertBlocksAtCaret(blocks);
            return captions.Count;
        }

        /// <summary>Rebuild every table of figures in place (one per title region).</summary>
        public bool UpdateTableOfFigures() => UpdateAllTablesOfFigures() > 0;

        /// <summary>
        /// Rebuild each TOF region (tag-4 title + its tag-3 entries) from the
        /// current captions. Returns the number of TOFs rebuilt.
        /// </summary>
        private int UpdateAllTablesOfFigures()
        {
            // Group tagged paragraphs into TOF regions: a tag-4 title opens a
            // region; following tag-3 paragraphs are its entries.
            var regions = new List<(Paragraph Title, List<Paragraph> Entries)>();
            Paragraph? title = null;
            var entries = new List<Paragraph>();
            foreach (var p in TaggedParagraphs(Document.Document, 3, 4))
            {
                var lvl = EditorTags.GetTocEntry(p);
                if (lvl == 4)
                {
                    if (title is not null) regions.Add((title, entries));
                    title = p;
                    entries = new List<Paragraph>();
                }
                else if (title is not null)
                {
                    entries.Add(p);
                }
            }
            if (title is not null) regions.Add((title, entries));
            if (regions.Count == 0) return 0;

            var pageMap = BuildPageMap();
            var captions = BlockTree.AllParagraphs(Document.Document)
                .Select(p => (Para: p, Match: CaptionPattern.Match(PlainCaptionText(p))))
                .Where(x => x.Match.Success)
                .ToList();

            var rebuilt = 0;
            foreach (var (tofTitle, regionEntries) in regions)
            {
                var label = PlainCaptionText(tofTitle).Replace("Table of ", "").TrimEnd('s');
                var groupParas = new List<Paragraph> { tofTitle };
                groupParas.AddRange(regionEntries);

                var anchor = TocAnchor(groupParas);
                foreach (var gp in groupParas)
                    if (ParentBlocksOf(gp) is { } col) col.Remove(gp);

                var newTitle = new Paragraph(new Run($"Table of {label}s") { FontSize = 16, FontWeight = FontWeights.Bold });
                EditorTags.SetTocEntry(newTitle, 4);
                var blocks = new List<Block> { newTitle };
                foreach (var (para, match) in captions)
                {
                    if (!match.Groups["label"].Value.Equals(label, StringComparison.OrdinalIgnoreCase)) continue;
                    var entry = new Paragraph { Margin = new Thickness(0, 2, 0, 2) };
                    EditorTags.SetTocEntry(entry, 3);
                    var page = pageMap.TryGetValue(para, out var pg) ? pg.ToString() : "";
                    AddLeaderPage(entry, PlainCaptionText(para), page, 0, TocContentWidth());
                    blocks.Add(entry);
                }
                InsertBlocksAfter(anchor, blocks);
                rebuilt++;
            }
            if (rebuilt > 0) SetDirty(true);
            return rebuilt;
        }

        private DispatcherTimer? _tofTimer;

        /// <summary>Debounced auto-refresh of tables of figures after edits.</summary>
        private void ScheduleTofRefresh()
        {
            if (_suspendDirty || _tofTimer is not null) return;
            if (TaggedParagraphs(Document.Document, 3, 4).Count == 0) return;
            _tofTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            _tofTimer.Tick += (_, _) =>
            {
                _tofTimer?.Stop();
                _tofTimer = null;
                try { UpdateAllTablesOfFigures(); } catch { }
            };
            _tofTimer.Start();
        }

        /// <summary>A selectable cross-reference target (heading, caption, bookmark).</summary>
        public sealed record CrossRefTarget(string Display, string Kind, string Key);

        /// <summary>Candidate cross-reference targets: headings, captions, bookmarks.</summary>
        public List<CrossRefTarget> GetCrossReferenceTargets()
        {
            var items = new List<CrossRefTarget>();
            foreach (var p in BlockTree.AllParagraphs(Document.Document))
            {
                var level = StyleKeys.HeadingLevel(EditorTags.GetStyleKey(p));
                var text = PlainText(p).Trim();
                if (level > 0 && text.Length > 0)
                    items.Add(new CrossRefTarget(text, "heading", text));
                else if (EditorTags.GetStyleKey(p) == "StyleCaption"
                         && CaptionPattern.Match(text) is { Success: true } m)
                {
                    var id = EditorTags.EnsureObjectId(p);
                    items.Add(new CrossRefTarget(
                        $"{m.Groups["label"].Value} {m.Groups["num"].Value}", "caption", id));
                }
            }
            foreach (var b in _bookmarks.Select(b => b.Name).Distinct())
                items.Add(new CrossRefTarget($"Bookmark: {b}", "bookmark", b));
            return items;
        }

        /// <summary>Candidate cross-reference insert texts: headings, bookmarks, captions.</summary>
        public List<string> GetCrossReferenceItems() =>
            GetCrossReferenceTargets().Select(t => t.Display).ToList();

        /// <summary>
        /// Insert a cross-reference. Caption targets become live xref fields
        /// that track renumbering; headings/bookmarks insert plain text.
        /// </summary>
        public void InsertCrossReference(CrossRefTarget target)
        {
            if (target.Kind == "caption")
            {
                var run = new Run(CaptionDisplayFor(target.Key) ?? "[missing reference]");
                EditorTags.SetFieldKind(run, "xref");
                EditorTags.SetFieldArg(run, target.Key);
                InsertInlineAtCaret(run);
                SetDirty(true);
                return;
            }
            InsertTextAtCaret(target.Display);
        }

        /// <summary>"Figure 3"-style display text for a caption's object id.</summary>
        private string? CaptionDisplayFor(string objectId)
        {
            foreach (var p in BlockTree.AllParagraphs(Document.Document))
            {
                if (EditorTags.GetObjectId(p) != objectId) continue;
                return CaptionDisplayForParagraph(p);
            }
            return null;
        }

        private static string? CaptionDisplayForParagraph(Paragraph p)
        {
            var m = CaptionPattern.Match(PlainCaptionText(p));
            return m.Success ? $"{m.Groups["label"].Value} {m.Groups["num"].Value}" : null;
        }

        // ---------- References: index ----------

        /// <summary>Mark the current selection as an index entry (term = selected text).</summary>
        public bool MarkIndexEntry()
        {
            var sel = Document.Selection;
            if (sel.IsEmpty) return false;
            var text = new TextRange(sel.Start, sel.End).Text.Trim();
            if (text.Length == 0) return false;
            var para = sel.Start.Paragraph;
            if (para is null) return false;
            var ordinal = BlockTree.AllParagraphs(Document.Document).ToList().IndexOf(para);
            if (ordinal < 0) return false;
            var offset = para.ContentStart.GetOffsetToPosition(sel.Start);
            if (offset < 0) return false;
            Metadata.IndexEntries ??= new List<IndexEntryRecord>();
            if (!Metadata.IndexEntries.Any(e =>
                    e.Term.Equals(text, StringComparison.OrdinalIgnoreCase)
                    && e.ParagraphIndex == ordinal && e.Offset == offset))
                Metadata.IndexEntries.Add(new IndexEntryRecord
                {
                    Term = text, ParagraphIndex = ordinal, Offset = offset,
                });
            SetDirty(true);
            return true;
        }

        /// <summary>Compile the index alphabetically with page numbers, at the caret.</summary>
        public int InsertIndex()
        {
            var entries = Metadata.IndexEntries;
            if (entries is null || entries.Count == 0) return 0;
            var paragraphs = BlockTree.AllParagraphs(Document.Document).ToList();
            var pageMap = BuildPageMap();

            var blocks = new List<Block>
            {
                new Paragraph(new Run("Index") { FontSize = 16, FontWeight = FontWeights.Bold }),
            };
            foreach (var group in entries
                         .Where(e => e.ParagraphIndex >= 0 && e.ParagraphIndex < paragraphs.Count)
                         .GroupBy(e => e.Term, StringComparer.OrdinalIgnoreCase)
                         .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                var pages = group
                    .Select(e => pageMap.TryGetValue(paragraphs[e.ParagraphIndex], out var pg) ? pg : 0)
                    .Where(pg => pg > 0).Distinct().OrderBy(p => p).ToList();
                var entry = new Paragraph { Margin = new Thickness(0, 3, 0, 3) };
                var pagesText = string.Join(", ", pages);
                AddLeaderPage(entry, group.Key, pagesText, 0, TocContentWidth());
                blocks.Add(entry);
            }
            InsertBlocksAtCaret(blocks);
            return entries.Count;
        }

        // ---------- Hyphenation ----------

        /// <summary>
        /// Toggle automatic hyphenation: inserts/removes U+00AD soft hyphens
        /// at Liang-pattern break points inside every word of the document.
        /// Returns the number of words modified.
        /// </summary>
        public int ApplyHyphenation(bool on)
        {
            var changed = 0;
            foreach (var para in BlockTree.AllParagraphs(Document.Document))
            {
                var paraNoHyphenate = EditorTags.GetNoHyphenate(para);
                foreach (var run in DocumentTextMap.EnumerateRuns(para.Inlines).ToList())
                {
                    var text = run.Text;
                    if (string.IsNullOrEmpty(text)) continue;
                    string updated;
                    if (on && !paraNoHyphenate)
                    {
                        updated = HyphenateText(text);
                        if (updated == text) continue;
                    }
                    else
                    {
                        updated = HyphenationService.StripSoftHyphens(text);
                        if (updated == text) continue;
                    }
                    run.Text = updated;
                    changed++;
                }
            }
            if (changed > 0) { SetDirty(true); SyncToolbar(); }
            return changed;
        }

        /// <summary>Insert soft hyphens into every alphabetic token of a run's text.</summary>
        private static string HyphenateText(string text)
        {
            // Strip existing soft hyphens first so re-runs are idempotent.
            text = HyphenationService.StripSoftHyphens(text);
            var sb = new StringBuilder(text.Length + 16);
            var word = new StringBuilder();
            void Flush()
            {
                if (word.Length == 0) return;
                sb.Append(HyphenationService.WithSoftHyphens(word.ToString()));
                word.Clear();
            }
            foreach (var ch in text)
            {
                if (char.IsLetter(ch)) word.Append(ch);
                else { Flush(); sb.Append(ch); }
            }
            Flush();
            return sb.ToString();
        }

        /// <summary>Preview hyphenation of a single word (for the Points dialog).</summary>
        public static string HyphenatePreview(string word) => HyphenationService.HyphenatedPreview(word);

        /// <summary>The word at the caret (letters only), or null.</summary>
        public string? WordAtCaret()
        {
            var para = Document.CaretPosition.Paragraph;
            if (para is null) return null;
            var runs = DocumentTextMap.EnumerateRuns(para.Inlines).ToList();
            // build paragraph text + caret offset
            var sb = new StringBuilder();
            var offsets = new List<(int Start, int Len)>();
            foreach (var r in runs) { offsets.Add((sb.Length, r.Text.Length)); sb.Append(r.Text); }
            var caretOff = para.ContentStart.GetOffsetToPosition(
                Document.CaretPosition.GetInsertionPosition(LogicalDirection.Forward));
            if (caretOff < 0) return null;
            var text = sb.ToString();
            var i = Math.Min(caretOff, text.Length);
            var start = i; while (start > 0 && char.IsLetter(text[start - 1])) start--;
            var end = i; while (end < text.Length && char.IsLetter(text[end])) end++;
            return start < end ? text[start..end] : null;
        }

        // ---------- Table of Authorities ----------

        /// <summary>Mark the selection (or word at caret) as a legal citation.</summary>
        public bool MarkAuthorityCitation(string category, string longForm, string? shortForm = null)
        {
            var sel = Document.Selection;
            string cite;
            int paraIndex, offset;
            var paragraphs = BlockTree.AllParagraphs(Document.Document).ToList();
            if (!sel.IsEmpty)
            {
                cite = new TextRange(sel.Start, sel.End).Text.Trim();
                var para = sel.Start.Paragraph;
                paraIndex = paragraphs.IndexOf(para);
                offset = para is null ? 0 : para.ContentStart.GetOffsetToPosition(sel.Start);
            }
            else
            {
                cite = WordAtCaret() ?? "";
                if (cite.Length == 0) return false;
                var para = Document.CaretPosition.Paragraph;
                paraIndex = paragraphs.IndexOf(para);
                offset = para is null ? 0 : para.ContentStart.GetOffsetToPosition(Document.CaretPosition);
            }
            if (paraIndex < 0 || cite.Length == 0) return false;

            Metadata.Authorities ??= new List<AuthorityRecord>();
            Metadata.Authorities.Add(new AuthorityRecord
            {
                Category = category,
                LongForm = longForm,
                ShortForm = shortForm ?? longForm,
                Citation = cite,
                ParagraphIndex = paraIndex,
                Offset = offset,
            });
            SetDirty(true);
            return true;
        }

        /// <summary>Compile the Table of Authorities at the caret.</summary>
        public int InsertTableOfAuthorities()
        {
            var entries = Metadata.Authorities;
            if (entries is null || entries.Count == 0) return 0;
            var pageMap = BuildPageMap();
            var paragraphs = BlockTree.AllParagraphs(Document.Document).ToList();

            var blocks = new List<Block>
            {
                new Paragraph(new Run("Table of Authorities") { FontSize = 16, FontWeight = FontWeights.Bold }),
            };
            foreach (var cat in entries.Select(e => e.Category).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c))
            {
                blocks.Add(new Paragraph(new Run(cat) { FontWeight = FontWeights.Bold })
                {
                    Margin = new Thickness(0, 8, 0, 2),
                });
                foreach (var e in entries.Where(x => x.Category.Equals(cat, StringComparison.OrdinalIgnoreCase))
                             .OrderBy(x => x.LongForm, StringComparer.OrdinalIgnoreCase))
                {
                    var para = new Paragraph { Margin = new Thickness(0, 2, 0, 2) };
                    var pg = e.ParagraphIndex >= 0 && e.ParagraphIndex < paragraphs.Count
                        && pageMap.TryGetValue(paragraphs[e.ParagraphIndex], out var p) ? p : 0;
                    AddLeaderPage(para, e.LongForm, pg > 0 ? pg.ToString() : "", 0, TocContentWidth());
                    blocks.Add(para);
                }
            }
            InsertBlocksAtCaret(blocks);
            return entries.Count;
        }

        // ---------- Caret paragraph tracking (scroll sync) ----------

        /// <summary>Raised when the caret moves to a different paragraph.</summary>
        public event EventHandler<int>? CaretParagraphChanged;

        private int _lastCaretPara = -1;

        private void NotifyCaretParagraph()
        {
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            var idx = Document.CaretPosition.Paragraph is { } p ? paras.IndexOf(p) : -1;
            if (idx == _lastCaretPara) return;
            _lastCaretPara = idx;
            CaretParagraphChanged?.Invoke(this, idx);
        }

        /// <summary>Index of the paragraph containing the caret.</summary>
        public int CaretParagraphIndex
        {
            get
            {
                var paras = BlockTree.AllParagraphs(Document.Document).ToList();
                return Document.CaretPosition.Paragraph is { } p ? paras.IndexOf(p) : -1;
            }
        }

        /// <summary>Move the caret into the nth paragraph and scroll it into view.</summary>
        public void ScrollToParagraph(int index)
        {
            var paras = BlockTree.AllParagraphs(Document.Document).ToList();
            if (index < 0 || index >= paras.Count) return;
            Document.CaretPosition = paras[index].ContentStart;
            paras[index].BringIntoView();
        }

        // ---------- Effects on WordArt / images ----------

        /// <summary>
        /// Apply an effect (none|shadow|glow|reflection) to the WordArt TextBlock
        /// or Image hosted in the InlineUIContainer at the caret.
        /// </summary>
        public bool ApplyCaretEffect(string kind)
        {
            var el = CaretInlineElement();
            if (el is null) return false;

            // unwrap Border/Grid wrappers used by controls — find TextBlock or Image
            FrameworkElement? target = el;
            if (el is Decorator d && d.Child is FrameworkElement dc) target = dc;
            if (target is Panel pan && pan.Children.Count > 0 && pan.Children[0] is FrameworkElement first)
                target = first;
            if (target is not TextBlock && target is not Image) return false;

            target.Effect = kind switch
            {
                "shadow" => new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.Black, Opacity = 0.45, BlurRadius = 7, ShadowDepth = 3,
                    Direction = 315,
                },
                "glow" => new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.Gold, Opacity = 0.9, BlurRadius = 12, ShadowDepth = 0,
                },
                "reflection" => new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.SlateGray, Opacity = 0.3, BlurRadius = 10, ShadowDepth = 0,
                },
                _ => null,
            };
            SetDirty(true);
            return true;
        }

        // ---------- Arrange: image position / wrap / align ----------

        /// <summary>The InlineUIContainer holding an Image at the caret's paragraph.</summary>
        private (Paragraph Para, InlineUIContainer Container, Image Image)? CaretImage()
        {
            var para = Document.CaretPosition.Paragraph;
            if (para is null) return null;
            var caretOff = para.ContentStart.GetOffsetToPosition(
                Document.CaretPosition.GetInsertionPosition(LogicalDirection.Forward));
            foreach (Inline inline in para.Inlines)
            {
                if (inline is not InlineUIContainer c) continue;
                var img = FindDescendant<Image>(c.Child as DependencyObject);
                if (img is null) continue;
                var start = para.ContentStart.GetOffsetToPosition(inline.ContentStart);
                var end = para.ContentStart.GetOffsetToPosition(inline.ContentEnd);
                if (start >= 0 && caretOff >= start && caretOff <= end)
                    return (para, c, img);
            }
            return null;
        }

        private static T? FindDescendant<T>(DependencyObject? d) where T : DependencyObject
        {
            if (d is null) return null;
            if (d is T t) return t;
            // text elements (Paragraph, Run…) aren't visuals — GetChildrenCount throws
            if (d is not Visual) return null;
            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var r = FindDescendant<T>(System.Windows.Media.VisualTreeHelper.GetChild(d, i));
                if (r is not null) return r;
            }
            return null;
        }

        private static FrameworkElement? VisualChild(FrameworkElement? el) =>
            el switch
            {
                Decorator dec => dec.Child as FrameworkElement,
                Panel p when p.Children.Count > 0 => p.Children[0] as FrameworkElement,
                ContentControl cc => cc.Content as FrameworkElement,
                _ => null,
            };

        /// <summary>
        /// Ensure the caret image lives in its own block-level paragraph.
        /// Splits the host paragraph when the image shares it with text.
        /// Returns the BlockUIContainer, or null when no image is at the caret.
        /// </summary>
        public BlockUIContainer? EnsureImageOwnBlock()
        {
            var found = CaretImage();
            if (found is not { } f) return null;
            var (para, container, image) = f;

            // already alone in its paragraph and paragraph is top-level?
            var onlyInline = para.Inlines.All(i => i == container || (i is Run r && string.IsNullOrWhiteSpace(r.Text)));
            var (coll, list) = SiblingSnapshot(para);
            var idx = list.IndexOf(para);

            if (idx < 0) return null;
            if (onlyInline)
            {
                var block = new BlockUIContainer(MakeImageBlock(image));
                list[idx] = block;
                WriteSiblings(coll, list);
                NoteStructureChanged();
                return block;
            }

            // split: text before stays, image becomes own block, rest in new para
            var after = new Paragraph { Margin = para.Margin };
            var seen = false;
            foreach (Inline inline in para.Inlines.ToList())
            {
                if (inline == container) { seen = true; continue; }
                if (seen) { para.Inlines.Remove(inline); after.Inlines.Add(inline); }
            }
            para.Inlines.Remove(container);
            var block2 = new BlockUIContainer(MakeImageBlock(image));
            list.InsertRange(idx + 1, new Block[] { block2, after });
            WriteSiblings(coll, list);
            NoteStructureChanged();
            return block2;
        }

        /// <summary>The BlockCollection containing a block (top-level or inside a cell/section).</summary>
        private BlockCollection SiblingBlocks(Block block) => block.Parent switch
        {
            TableCell tc => tc.Blocks,
            Section s => s.Blocks,
            _ => Document.Document.Blocks,
        };

        /// <summary>Materialize the sibling collection as a List for index-based edits.</summary>
        private (BlockCollection Coll, List<Block> List) SiblingSnapshot(Block block)
        {
            var coll = SiblingBlocks(block);
            return (coll, coll.Cast<Block>().ToList());
        }

        /// <summary>Write a manipulated sibling list back into its collection.</summary>
        private static void WriteSiblings(BlockCollection coll, List<Block> list)
        {
            ((System.Collections.IList)coll).Clear();
            foreach (var b in list) coll.Add(b);
        }

        /// <summary>Border-wrapped image honoring horizontal alignment, for block use.</summary>
        private static FrameworkElement MakeImageBlock(Image image, HorizontalAlignment align = HorizontalAlignment.Left)
        {
            image.HorizontalAlignment = align;
            return new Border
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Child = image,
            };
        }

        /// <summary>Align the caret image (requires/produces block layout).</summary>
        public bool AlignCaretImage(string align)
        {
            var block = EnsureImageOwnBlock();
            if (block is null) return false;
            var border = block.Child as Border;
            var img = border?.Child as Image ?? FindDescendant<Image>(block.Child as DependencyObject);
            if (img is null) return false;
            img.HorizontalAlignment = align switch
            {
                "center" => HorizontalAlignment.Center,
                "right" => HorizontalAlignment.Right,
                _ => HorizontalAlignment.Left,
            };
            NoteStructureChanged();
            return true;
        }

        /// <summary>
        /// Position: "inline" unwraps a block image back into the flow;
        /// "topbottom" ensures the image sits alone in its own paragraph.
        /// </summary>
        public bool SetImagePosition(string mode)
        {
            var found = CaretImage();
            if (found is null)
            {
                // maybe caret is inside a BlockUIContainer image already — check blocks
                var para = Document.CaretPosition.Paragraph;
                if (para is null) return false;
            }
            if (mode == "inline") return UnwrapImageBlock();
            return EnsureImageOwnBlock() is not null;
        }

        /// <summary>Convert a lone BlockUIContainer image back to an inline image.</summary>
        private bool UnwrapImageBlock()
        {
            var para = Document.CaretPosition.Paragraph;
            if (para is null) return false;
            var (coll, list) = SiblingSnapshot(para);
            // find a BlockUIContainer holding an image
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] is not BlockUIContainer buc) continue;
                var img = FindDescendant<Image>(buc.Child as DependencyObject);
                if (img is null) continue;
                var newPara = new Paragraph(new InlineUIContainer(img));
                list[i] = newPara;
                WriteSiblings(coll, list);
                NoteStructureChanged();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Wrap Text: "inline" leaves flow; "topbottom" own paragraph;
        /// "left"/"right" wraps in a borderless 2-column table (image cell +
        /// text cell holding the following paragraphs).
        /// </summary>
        public bool SetImageWrap(string mode)
        {
            if (mode == "inline") return SetImagePosition("inline");
            if (mode == "topbottom") return EnsureImageOwnBlock() is not null;
            if (mode is not ("left" or "right")) return false;

            var block = EnsureImageOwnBlock();
            if (block is null) return false;
            var (coll, list) = SiblingSnapshot(block);
            var idx = list.IndexOf(block);
            if (idx < 0) return false;

            // gather following Paragraph siblings into the text cell
            var textCell = new TableCell { BorderThickness = new Thickness(0) };
            var j = idx + 1;
            var moved = new List<Block>();
            while (j < list.Count && list[j] is Paragraph)
            {
                moved.Add(list[j]);
                j++;
            }
            foreach (var p in moved) { textCell.Blocks.Add(p); list.Remove(p); }

            var imgCell = new TableCell { BorderThickness = new Thickness(0) };
            imgCell.Blocks.Add(block);

            var row = new TableRow();
            if (mode == "left") { row.Cells.Add(imgCell); row.Cells.Add(textCell); }
            else { row.Cells.Add(textCell); row.Cells.Add(imgCell); }

            var imgW = 240.0;
            var img = FindDescendant<Image>(block.Child as DependencyObject);
            if (img?.Source is BitmapSource bs && !double.IsNaN(bs.Width) && bs.Width > 0)
                imgW = Math.Min(bs.Width, 480);

            var table = new Table
            {
                CellSpacing = 0,
                BorderThickness = new Thickness(0),
            };
            table.Columns.Add(new TableColumn { Width = new GridLength(imgW) });
            table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
            var group = new TableRowGroup();
            group.Rows.Add(row);
            table.RowGroups.Add(group);

            list[idx] = table;
            WriteSiblings(coll, list);
            NoteStructureChanged();
            return true;
        }

        /// <summary>The FrameworkElement inside the InlineUIContainer at the caret.</summary>
        private FrameworkElement? CaretInlineElement()
        {
            var para = Document.CaretPosition.Paragraph;
            if (para is null) return null;
            var caretOff = para.ContentStart.GetOffsetToPosition(
                Document.CaretPosition.GetInsertionPosition(LogicalDirection.Forward));
            foreach (Inline inline in para.Inlines)
            {
                if (inline is not InlineUIContainer c) continue;
                var start = para.ContentStart.GetOffsetToPosition(inline.ContentStart);
                var end = para.ContentStart.GetOffsetToPosition(inline.ContentEnd);
                if (start >= 0 && caretOff >= start && caretOff <= end)
                    return c.Child as FrameworkElement;
            }
            return null;
        }

        // ---------- Paragraph styles ----------

        /// <summary>Built-in paragraph styles (Normal through Caption).</summary>
        public static readonly (string Name, string Key)[] BuiltInStyles =
        {
            ("Normal", "StyleNormal"),
            ("No Spacing", "StyleNoSpacing"),
            ("Title", "StyleTitle"),
            ("Subtitle", "StyleSubtitle"),
            ("Heading 1", "StyleHeading1"),
            ("Heading 2", "StyleHeading2"),
            ("Heading 3", "StyleHeading3"),
            ("Heading 4", "StyleHeading4"),
            ("Heading 5", "StyleHeading5"),
            ("Heading 6", "StyleHeading6"),
            ("Heading 7", "StyleHeading7"),
            ("Heading 8", "StyleHeading8"),
            ("Heading 9", "StyleHeading9"),
            ("Quote", "StyleQuote"),
            ("Intense Quote", "StyleIntenseQuote"),
            ("Caption", "StyleCaption"),
        };

        /// <summary>Built-in styles shown in the Recommended gallery section by default.</summary>
        private static readonly HashSet<string> RecommendedBuiltInKeys = new(StringComparer.Ordinal)
        {
            "StyleNormal", "StyleNoSpacing", "StyleHeading1", "StyleHeading2",
            "StyleHeading3", "StyleTitle", "StyleSubtitle", "StyleQuote",
            "StyleIntenseQuote",
        };

        /// <summary>All selectable paragraph styles: built-ins plus session custom styles.</summary>
        public IReadOnlyList<(string Name, string Key)> GetParagraphStyles()
        {
            var defs = Metadata.StyleDefinitions;
            var builtIns = BuiltInStyles.Select(b =>
            {
                var d = defs?.FirstOrDefault(x => x.Key == b.Key && !string.IsNullOrEmpty(x.Name));
                return (Name: d?.Name ?? b.Name, Key: b.Key);
            });
            var defCustoms = defs?
                .Where(d => !string.IsNullOrEmpty(d.Key) && !string.IsNullOrEmpty(d.Name)
                            && d.StyleType is not ("Character" or "Table")
                            && !BuiltInStyles.Any(b => b.Key == d.Key))
                .Select(d => (d.Name, d.Key))
                ?? Enumerable.Empty<(string Name, string Key)>();
            return builtIns.Concat(defCustoms)
                .Concat(_customStyles.Where(r => r.StyleType is not ("Character" or "Table"))
                    .Select(r => (r.Name, r.Key))).ToList();
        }

        // ---------- Table of contents & custom styles ----------

        private static string PlainText(Paragraph paragraph) =>
            string.Concat(DocumentTextMap.EnumerateRuns(paragraph.Inlines).Select(r => r.Text));

        /// <summary>
        /// Insert a table of contents (heading text only — page numbers require
        /// the paginated view) at the caret. Returns the number of entries.
        /// </summary>
        public int InsertToc()
        {
            var headings = BlockTree.AllParagraphs(Document.Document)
                .Select(p => (Para: p, Level: StyleKeys.HeadingLevel(EditorTags.GetStyleKey(p)), Text: PlainText(p).Trim()))
                .Where(x => x.Level > 0 && x.Text.Length > 0)
                .ToList();
            if (headings.Count == 0) return 0;

            var blocks = new List<Block>
            {
                new Paragraph(new Run("Contents") { FontSize = 20, FontWeight = FontWeights.Bold }),
            };
            foreach (var h in headings)
            {
                var level = h.Level - 1;
                var para = new Paragraph(new Run(h.Text));
                para.Margin = new Thickness(level * 24, 2, 0, 2);
                blocks.Add(para);
            }

            var caretParagraph = Document.CaretPosition.Paragraph;
            var parent = caretParagraph is null ? null : ParentBlocksOf(caretParagraph);
            if (parent is null)
            {
                foreach (var b in blocks) Document.Document.Blocks.Add(b);
            }
            else
            {
                foreach (var b in blocks) parent.InsertBefore(caretParagraph!, b);
            }
            return headings.Count;
        }

        /// <summary>
        /// Create a new paragraph style from the current selection's formatting
        /// and apply it. Returns false on empty selection.
        /// Custom styles live for the session (not persisted across restarts).
        /// </summary>
        public bool SaveSelectionAsStyle()
        {
            var sel = Document.Selection;
            if (sel.IsEmpty) return false;

            var dialog = new TextInputWindow("New Style", "Style name:", "My Style")
            {
                Owner = Window.GetWindow(this),
            };
            if (dialog.ShowDialog() != true) return false;
            var name = dialog.Value;

            var key = $"Custom{++_customStyleCounter}";
            var style = new Style(typeof(Paragraph));
            foreach (var prop in new[]
            {
                TextElement.FontFamilyProperty,
                TextElement.FontSizeProperty,
                TextElement.FontWeightProperty,
                TextElement.FontStyleProperty,
                Paragraph.TextAlignmentProperty,
            })
            {
                var value = sel.GetPropertyValue(prop);
                if (!ReferenceEquals(value, DependencyProperty.UnsetValue) && value is not null)
                    style.Setters.Add(new Setter(prop, value));
            }

            Resources.Add(key, style);
            _customStyles.Add(BuildStyleRecord(name, key, sel));
            ParagraphStylesChanged?.Invoke(this, EventArgs.Empty);
            ApplyParagraphStyle(key);
            return true;
        }

        /// <summary>Snapshot the selection's formatting into a persistable style record.</summary>
        private static TemplateStyleRecord BuildStyleRecord(string name, string key, TextSelection sel)
        {
            var family = sel.GetPropertyValue(TextElement.FontFamilyProperty) as FontFamily;
            var size = sel.GetPropertyValue(TextElement.FontSizeProperty) as double?;
            var weight = sel.GetPropertyValue(TextElement.FontWeightProperty) as FontWeight?;
            var fontStyle = sel.GetPropertyValue(TextElement.FontStyleProperty) as FontStyle?;
            var align = sel.GetPropertyValue(Paragraph.TextAlignmentProperty) as TextAlignment?;
            var fg = sel.GetPropertyValue(TextElement.ForegroundProperty) as Brush;
            var margin = sel.GetPropertyValue(Block.MarginProperty) as Thickness?;

            return new TemplateStyleRecord
            {
                Name = name,
                Key = key,
                FontFamily = family?.Source,
                FontSize = size,
                Bold = weight is { } w ? w.ToOpenTypeWeight() >= 600 : null,
                Italic = fontStyle == FontStyles.Italic ? true : null,
                Alignment = align?.ToString(),
                Color = ThemeService.ToHex(fg),
                MarginTop = margin is { } m ? ValidDim(m.Top) : null,
                MarginBottom = margin is { } m2 ? ValidDim(m2.Bottom) : null,
                MarginLeft = margin is { } m3 ? ValidDim(m3.Left) : null,
                MarginRight = margin is { } m4 ? ValidDim(m4.Right) : null,
            };
        }

        private static double? ValidDim(double v) =>
            double.IsNaN(v) ? null : v;

        /// <summary>Recreate custom styles saved in .wforge metadata after a load.</summary>
        private void RestoreCustomStyles(DocumentMetadata metadata)
        {
            if (metadata.CustomStyles is not { Count: > 0 } records) return;

            var ruleBrush = ThemeService.ParseColor(metadata.AccentColor) ?? Brushes.Gray;
            foreach (var r in records)
            {
                var style = ThemeService.BuildStyleFromRecord(r, ruleBrush);

                if (!Resources.Contains(r.Key))
                    Resources.Add(r.Key, style);
                if (!_customStyles.Any(c => c.Key == r.Key))
                    _customStyles.Add(r);
                if (r.Key.StartsWith("Custom", StringComparison.Ordinal) &&
                    int.TryParse(r.Key["Custom".Length..], out var n))
                    _customStyleCounter = Math.Max(_customStyleCounter, n);
            }
            ParagraphStylesChanged?.Invoke(this, EventArgs.Empty);
        }

        // ---------- Style management: hierarchy, summaries, pane ----------

        /// <summary>Parent style key used when a record doesn't specify BasedOn.</summary>
        private static string? DefaultParentFor(string key) =>
            key == "StyleNormal" ? null : "StyleNormal";

        /// <summary>
        /// Default "style for following paragraph" — Word returns to Normal
        /// after headings, titles and quotes. Other styles continue themselves.
        /// </summary>
        private static string? DefaultFollowingFor(string key) =>
            key.StartsWith("StyleHeading", StringComparison.Ordinal) ||
            key is "StyleTitle" or "StyleSubtitle" or "StyleQuote" or "StyleIntenseQuote"
                ? "StyleNormal" : null;

        /// <summary>Explicit style record: user custom first, then template definition.</summary>
        private TemplateStyleRecord? FindExplicitStyleRecord(string key) =>
            _customStyles.FirstOrDefault(c => c.Key == key)
            ?? Metadata.StyleDefinitions?.FirstOrDefault(d => d.Key == key);

        /// <summary>Cloned explicit record for editing; null when the style has none.</summary>
        public TemplateStyleRecord? GetStyleDefinitionForEdit(string key) =>
            FindExplicitStyleRecord(key) is { } r ? CloneStyleRecord(r) : null;

        /// <summary>Display name for a style key (explicit record, then built-in table).</summary>
        private string StyleDisplayName(string key)
        {
            if (FindExplicitStyleRecord(key) is { Name.Length: > 0 } r) return r.Name;
            foreach (var b in BuiltInStyles)
                if (b.Key == key) return b.Name;
            return key;
        }

        /// <summary>
        /// Resolve a style key to its effective record: based-on parent chain,
        /// then the theme-generated base, then the explicit record on top.
        /// Null fields inherit; cycles are broken by the resolving set.
        /// </summary>
        private TemplateStyleRecord? EffectiveStyleRecord(string key)
        {
            if (_effectiveCache.TryGetValue(key, out var cached)) return cached;
            var rec = BuildEffectiveStyleRecord(key, FindExplicitStyleRecord(key));
            if (rec is not null) _effectiveCache[key] = rec;
            return rec;
        }

        /// <summary>
        /// Effective record with a draft explicit record overlaid — used by the
        /// style dialog for live preview without touching the document.
        /// </summary>
        public TemplateStyleRecord? PreviewStyleRecord(string key, TemplateStyleRecord draft) =>
            BuildEffectiveStyleRecord(key, draft);

        private TemplateStyleRecord? BuildEffectiveStyleRecord(string key, TemplateStyleRecord? explicitRec)
        {
            if (!_styleResolving.Add(key)) return null;
            try
            {
                var themeBase = _themeStyles.TryGetValue(key, out var ts)
                    ? ThemeService.CaptureStyle(key, StyleDisplayName(key), ts)
                    : null;
                var parentKey = explicitRec?.BasedOn ?? DefaultParentFor(key);
                var parentEff = parentKey is not null && parentKey != key
                    ? EffectiveStyleRecord(parentKey)
                    : null;

                var merged = new TemplateStyleRecord { Key = key };
                OverlayStyleRecord(merged, parentEff);
                OverlayStyleRecord(merged, themeBase);
                OverlayStyleRecord(merged, explicitRec);
                merged.Name = explicitRec?.Name is { Length: > 0 } n ? n
                    : themeBase?.Name is { Length: > 0 } tn ? tn
                    : StyleDisplayName(key);
                merged.BasedOn = explicitRec?.BasedOn;
                merged.Shortcut = explicitRec?.Shortcut;
                // FollowingStyle: null = built-in default, "" = explicitly the
                // same style, otherwise the named next style.
                merged.FollowingStyle = explicitRec?.FollowingStyle switch
                {
                    { Length: > 0 } f => f,
                    "" => null,
                    _ => DefaultFollowingFor(key),
                };
                merged.Hidden = explicitRec?.Hidden == true;
                return merged;
            }
            finally
            {
                _styleResolving.Remove(key);
            }
        }

        /// <summary>Copy every specified field from src onto dst (src wins).</summary>
        private static void OverlayStyleRecord(TemplateStyleRecord dst, TemplateStyleRecord? src)
        {
            if (src is null) return;
            if (src.FontFamily is not null) dst.FontFamily = src.FontFamily;
            if (src.FontSize is { } fs) dst.FontSize = fs;
            if (src.Bold is { } b) dst.Bold = b;
            if (src.Italic is { } i) dst.Italic = i;
            if (src.Alignment is not null) dst.Alignment = src.Alignment;
            if (src.Color is not null) dst.Color = src.Color;
            if (src.MarginLeft is { } ml) dst.MarginLeft = ml;
            if (src.MarginTop is { } mt) dst.MarginTop = mt;
            if (src.MarginRight is { } mr) dst.MarginRight = mr;
            if (src.MarginBottom is { } mb) dst.MarginBottom = mb;
            if (src.TextIndent is { } ti) dst.TextIndent = ti;
            if (src.LineHeight is { } lh) dst.LineHeight = lh;
            if (src.LineHeightRule is not null) dst.LineHeightRule = src.LineHeightRule;
            if (src.RuleBelow is { } rb) dst.RuleBelow = rb;
            if (src.Underline is not null) dst.Underline = src.Underline;
            if (src.Strikethrough is { } st) dst.Strikethrough = st;
            if (src.Baseline is not null) dst.Baseline = src.Baseline;
            if (src.TabStops is { } ts) dst.TabStops = ts.Select(t => t.Clone()).ToList();
            if (src.Language is not null) dst.Language = src.Language;
            if (src.Numbering is not null) dst.Numbering = src.Numbering;
            // Break flags merge additively (a child can add, not remove); WidowOrphan
            // is the exception since its record default is "on".
            dst.WidowOrphan &= src.WidowOrphan;
            dst.KeepWithNext |= src.KeepWithNext;
            dst.KeepLinesTogether |= src.KeepLinesTogether;
            dst.PageBreakBefore |= src.PageBreakBefore;
            dst.SuppressLineNumbers |= src.SuppressLineNumbers;
            dst.NoHyphenate |= src.NoHyphenate;
            dst.MirrorIndents |= src.MirrorIndents;
            dst.ContextualSpacing |= src.ContextualSpacing;
        }

        /// <summary>Flat, effective view of one style for UI (pane, gallery, inspector).</summary>
        public sealed class StyleSummary
        {
            public string Key { get; set; } = "";
            public string Name { get; set; } = "";
            public bool IsCustom { get; set; }
            public bool IsInGallery { get; set; }
            public int UsageCount { get; set; }
            public string? BasedOnKey { get; set; }
            public string? FollowingKey { get; set; }
            public string? FontFamily { get; set; }
            public double? FontSize { get; set; }
            public bool Bold { get; set; }
            public bool Italic { get; set; }
            public string? Color { get; set; }
            public string? Alignment { get; set; }
            public double? SpaceBefore { get; set; }
            public double? SpaceAfter { get; set; }
            public double? IndentLeft { get; set; }
            public bool Hidden { get; set; }
            /// <summary>"Paragraph" or "Character".</summary>
            public string Type { get; set; } = "Paragraph";
            /// <summary>"BuiltIn", "Document" (template-defined) or "Custom" (session).</summary>
            public string Origin { get; set; } = "Custom";
            /// <summary>Shown in the Recommended section of the expanded gallery.</summary>
            public bool Recommended { get; set; }
            /// <summary>Position in the gallery (lower = earlier).</summary>
            public int GalleryOrder { get; set; }
        }

        /// <summary>All selectable styles with their effective formatting.</summary>
        /// <summary>Origin bucket for gallery grouping: built-in, template document, or session custom.</summary>
        private string StyleOriginFor(string key)
        {
            if (BuiltInStyles.Any(b => b.Key == key)) return "BuiltIn";
            if (Metadata.StyleDefinitions?.Any(d => d.Key == key) == true) return "Document";
            return "Custom";
        }

        /// <summary>Gallery position: explicit record order, else built-in index, else after built-ins.</summary>
        private int StyleGalleryOrderFor(string key)
        {
            if (FindExplicitStyleRecord(key)?.GalleryOrder is { } go) return go;
            var idx = Array.FindIndex(BuiltInStyles, b => b.Key == key);
            return idx >= 0 ? idx : 1000;
        }

        private bool StyleRecommendedFor(string key) =>
            FindExplicitStyleRecord(key)?.Recommended == true || RecommendedBuiltInKeys.Contains(key);

        public List<StyleSummary> GetStyleSummaries()
        {
            var usage = BlockTree.AllParagraphs(Document.Document)
                .Select(p => EditorTags.GetStyleKey(p))
                .Where(k => k is not null)
                .GroupBy(k => k!)
                .ToDictionary(g => g.Key, g => g.Count());

            var list = new List<StyleSummary>();
            foreach (var (_, key) in GetParagraphStyles())
            {
                var rec = EffectiveStyleRecord(key);
                list.Add(new StyleSummary
                {
                    Key = key,
                    Name = rec?.Name ?? StyleDisplayName(key),
                    IsCustom = !BuiltInStyles.Any(b => b.Key == key),
                    IsInGallery = IsStyleInGallery(key),
                    UsageCount = usage.GetValueOrDefault(key),
                    BasedOnKey = rec?.BasedOn,
                    FollowingKey = rec?.FollowingStyle,
                    FontFamily = rec?.FontFamily,
                    FontSize = rec?.FontSize,
                    Bold = rec?.Bold == true,
                    Italic = rec?.Italic == true,
                    Color = rec?.Color,
                    Alignment = rec?.Alignment,
                    SpaceBefore = rec?.MarginTop,
                    SpaceAfter = rec?.MarginBottom,
                    IndentLeft = rec?.MarginLeft,
                    Hidden = rec?.Hidden == true,
                    Type = FindExplicitStyleRecord(key)?.StyleType == "List"
                        ? "List" : "Paragraph",
                    Origin = StyleOriginFor(key),
                    Recommended = StyleRecommendedFor(key),
                    GalleryOrder = StyleGalleryOrderFor(key),
                });
            }

            // Character styles: usage is counted on tagged runs.
            var charUsage = BlockTree.AllParagraphs(Document.Document)
                .SelectMany(p => DocumentTextMap.EnumerateRuns(p.Inlines))
                .Select(r => EditorTags.GetCharacterStyleKey(r))
                .Where(k => k is not null)
                .GroupBy(k => k!)
                .ToDictionary(g => g.Key, g => g.Count());
            foreach (var key in GetCharacterStyleKeys())
            {
                var rec = EffectiveStyleRecord(key);
                list.Add(new StyleSummary
                {
                    Key = key,
                    Name = rec?.Name ?? StyleDisplayName(key),
                    IsCustom = true,
                    IsInGallery = IsStyleInGallery(key),
                    UsageCount = charUsage.GetValueOrDefault(key),
                    BasedOnKey = rec?.BasedOn,
                    FontFamily = rec?.FontFamily,
                    FontSize = rec?.FontSize,
                    Bold = rec?.Bold == true,
                    Italic = rec?.Italic == true,
                    Color = rec?.Color,
                    Hidden = rec?.Hidden == true,
                    Type = "Character",
                    Origin = StyleOriginFor(key),
                    Recommended = StyleRecommendedFor(key),
                    GalleryOrder = StyleGalleryOrderFor(key),
                });
            }

            // Table styles: usage is counted on tagged tables.
            var tableUsage = BlockTree.FlowTables(Document.Document)
                .Select(t => EditorTags.GetTableStyleKey(t))
                .Where(k => k is not null)
                .GroupBy(k => k!)
                .ToDictionary(g => g.Key, g => g.Count());
            foreach (var key in GetTableStyleKeys())
            {
                var rec = EffectiveStyleRecord(key);
                list.Add(new StyleSummary
                {
                    Key = key,
                    Name = rec?.Name ?? StyleDisplayName(key),
                    IsCustom = true,
                    IsInGallery = IsStyleInGallery(key),
                    UsageCount = tableUsage.GetValueOrDefault(key),
                    BasedOnKey = rec?.BasedOn,
                    FontFamily = rec?.FontFamily,
                    FontSize = rec?.FontSize,
                    Bold = rec?.Bold == true,
                    Italic = rec?.Italic == true,
                    Color = rec?.Color,
                    Hidden = rec?.Hidden == true,
                    Type = "Table",
                    Origin = StyleOriginFor(key),
                    Recommended = StyleRecommendedFor(key),
                    GalleryOrder = StyleGalleryOrderFor(key),
                });
            }
            return list;
        }

        /// <summary>Gallery membership: any style can be pinned/unpinned (session-scoped).</summary>
        public bool IsStyleInGallery(string key) => !_galleryUnpinned.Contains(key);

        /// <summary>Pin/unpin a style to the ribbon gallery.</summary>
        public void SetStyleInGallery(string key, bool on)
        {
            if (on) _galleryUnpinned.Remove(key); else _galleryUnpinned.Add(key);
            GalleryStylesChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Raised when gallery membership changes (for ribbon repopulation).</summary>
        public event EventHandler? GalleryStylesChanged;

        /// <summary>Rebuild styles after a record change and notify listeners.</summary>
        private void RebuildStyles()
        {
            _effectiveCache.Clear();
            RefreshThemeStyles(markDirty: true);
            ParagraphStylesChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Create a new custom style from a record (New Style dialog).
        /// Returns the assigned key.
        /// </summary>
        public string CreateStyleDefinition(TemplateStyleRecord record)
        {
            var key = $"Custom{++_customStyleCounter}";
            record.Key = key;
            if (string.IsNullOrWhiteSpace(record.Name)) record.Name = "Custom Style";
            record.BasedOn ??= "StyleNormal";
            _customStyles.Add(record);
            var ruleBrush = ThemeService.ParseColor(Metadata.AccentColor) ?? Brushes.Gray;
            if (EffectiveStyleRecord(key) is { } eff)
                Resources[key] = ThemeService.BuildStyleFromRecord(eff, ruleBrush);
            RebuildStyles();
            return key;
        }

        /// <summary>
        /// Update an existing style definition (Modify Style dialog, rename,
        /// update-to-match). Built-in keys store an override record.
        /// </summary>
        public void UpdateStyleDefinition(TemplateStyleRecord record)
        {
            var key = record.Key;
            if (_customStyles.RemoveAll(c => c.Key == key) > 0)
            {
                _customStyles.Add(record);
            }
            else
            {
                Metadata.StyleDefinitions ??= new List<TemplateStyleRecord>();
                Metadata.StyleDefinitions.RemoveAll(d => d.Key == key);
                Metadata.StyleDefinitions.Add(record);
            }
            RebuildStyles();
        }

        /// <summary>Hide/show a style in the gallery and styles pane.</summary>
        public void SetStyleHidden(string key, bool hidden)
        {
            var rec = FindExplicitStyleRecord(key) is { } e
                ? CloneStyleRecord(e)
                : new TemplateStyleRecord { Key = key, BasedOn = DefaultParentFor(key) };
            rec.Hidden = hidden;
            UpdateStyleDefinition(rec);
        }

        /// <summary>Delete a style; paragraphs using it fall back to its base.</summary>
        public bool DeleteStyle(string key)
        {
            var removed = FindExplicitStyleRecord(key);
            var isBuiltIn = BuiltInStyles.Any(b => b.Key == key);
            if (removed is null && isBuiltIn) return false;   // untouched built-in
            if (removed is null) return false;
            var wasCharacter = removed.StyleType == "Character";
            var wasTable = removed.StyleType == "Table";

            var fallback = removed.BasedOn ?? "StyleNormal";
            _customStyles.RemoveAll(c => c.Key == key);
            Metadata.StyleDefinitions?.RemoveAll(d => d.Key == key);
            Resources.Remove(key);

            if (wasCharacter)
            {
                // Untag runs that used the deleted character style.
                foreach (var run in BlockTree.AllParagraphs(Document.Document)
                             .SelectMany(p => DocumentTextMap.EnumerateRuns(p.Inlines)))
                    if (EditorTags.GetCharacterStyleKey(run) == key)
                        EditorTags.SetCharacterStyleKey(run, null);
            }
            else if (wasTable)
            {
                foreach (var t in BlockTree.FlowTables(Document.Document))
                    if (EditorTags.GetTableStyleKey(t) == key)
                        EditorTags.SetTableStyleKey(t, null);
            }
            else
            {
                foreach (var para in BlockTree.AllParagraphs(Document.Document)
                             .Where(p => EditorTags.GetStyleKey(p) == key))
                {
                    EditorTags.SetStyleKey(para, fallback);
                    if (_builtInStyles.TryGetValue(fallback, out var fs)) para.Style = fs;
                }
            }
            RebuildStyles();
            return true;
        }

        /// <summary>Rename a style (creates an override record for built-ins).</summary>
        public void RenameStyle(string key, string newName)
        {
            if (FindExplicitStyleRecord(key) is { } existing)
            {
                var copy = CloneStyleRecord(existing);
                copy.Name = newName;
                UpdateStyleDefinition(copy);
            }
            else
            {
                UpdateStyleDefinition(new TemplateStyleRecord
                {
                    Key = key, Name = newName, BasedOn = DefaultParentFor(key),
                });
            }
        }

        /// <summary>
        /// Update a style's definition to match the current selection's
        /// formatting (Word's "Update Style to Match Selection").
        /// </summary>
        public bool UpdateStyleToMatchSelection(string key)
        {
            var para = SelectedParagraphs().FirstOrDefault()
                ?? Document.CaretPosition.Paragraph;
            if (para is null) return false;

            var existing = FindExplicitStyleRecord(key);
            var rec = existing is null
                ? new TemplateStyleRecord { Key = key }
                : CloneStyleRecord(existing);
            rec.Name = rec.Name.Length > 0 ? rec.Name : StyleDisplayName(key);
            rec.BasedOn ??= DefaultParentFor(key);

            rec.FontFamily = (para.GetValue(TextElement.FontFamilyProperty) as FontFamily)?.Source;
            rec.FontSize = para.GetValue(TextElement.FontSizeProperty) as double?;
            rec.Bold = para.GetValue(TextElement.FontWeightProperty) is FontWeight w
                ? w.ToOpenTypeWeight() >= 600 : null;
            rec.Italic = para.GetValue(TextElement.FontStyleProperty) is FontStyle fs
                ? fs == FontStyles.Italic : null;
            rec.Color = ThemeService.ToHex(para.GetValue(TextElement.ForegroundProperty) as Brush);
            rec.Alignment = (para.GetValue(Paragraph.TextAlignmentProperty) as TextAlignment?)
                ?.ToString();
            if (para.GetValue(Block.MarginProperty) is Thickness m)
            {
                rec.MarginTop = ValidDim(m.Top); rec.MarginBottom = ValidDim(m.Bottom);
                rec.MarginLeft = ValidDim(m.Left); rec.MarginRight = ValidDim(m.Right);
            }
            if (para.GetValue(Paragraph.TextIndentProperty) is double ti && !double.IsNaN(ti))
                rec.TextIndent = ti;
            if (para.GetValue(Paragraph.LineHeightProperty) is double lh && !double.IsNaN(lh))
            {
                rec.LineHeight = lh;
                rec.LineHeightRule = para.GetValue(EditorTags.LineHeightRuleProperty) switch
                {
                    1 => "atLeast", 2 => "exact", _ => "multiple",
                };
            }
            // Decorations/baseline may live on runs rather than the paragraph.
            object? InlineValue(DependencyProperty dp)
            {
                var v = para.GetValue(dp);
                if (v is not null) return v;
                foreach (var run in para.Inlines)
                {
                    if (run is Run r && r.GetValue(dp) is { } rv) return rv;
                    if (run is Span s && s.GetValue(dp) is { } sv) return sv;
                }
                return null;
            }
            if (InlineValue(Inline.TextDecorationsProperty) is TextDecorationCollection tdc)
            {
                rec.Underline = ThemeService.UnderlineKeyOf(tdc) ?? "None";
                rec.Strikethrough =
                    tdc.Any(d => d.Location == TextDecorationLocation.Strikethrough);
            }
            else
            {
                rec.Underline = "None";
                rec.Strikethrough = false;
            }
            rec.Baseline = InlineValue(Inline.BaselineAlignmentProperty) is BaselineAlignment ba
                ? ba.ToString() : null;
            if (EditorTags.GetTabStops(para) is { Count: > 0 } stops)
                rec.TabStops = stops.Select(t => t.Clone()).ToList();
            if (para.GetValue(FrameworkElement.LanguageProperty)
                    is System.Windows.Markup.XmlLanguage lang)
                rec.Language = lang.IetfLanguageTag;
            rec.Numbering = BlockTree.ParentList(para)?.MarkerStyle.ToString() ?? "None";

            if (IsCharacterStyle(key) || IsTableStyle(key))
            {
                // Character/table styles carry no paragraph-level formatting.
                rec.Alignment = null;
                rec.MarginTop = rec.MarginBottom = rec.MarginLeft = rec.MarginRight = null;
                rec.TextIndent = null; rec.LineHeight = null; rec.LineHeightRule = null;
                rec.RuleBelow = null; rec.TabStops = null; rec.Language = null;
                rec.Numbering = null; rec.FollowingStyle = null;
            }

            UpdateStyleDefinition(rec);
            return true;
        }

        // ---------- Styles pane ----------

        /// <summary>Open the Manage Styles dialog (gallery/hidden/import/export admin).</summary>
        private void StylesManage_Click(object sender, RoutedEventArgs e) =>
            OpenManageStyles();

        /// <summary>Open the Manage Styles dialog.</summary>
        public void OpenManageStyles()
        {
            var dlg = new Windows.ManageStylesWindow(this)
            {
                Owner = Window.GetWindow(this),
            };
            dlg.ShowDialog();
            RefreshStylesPane();
        }

        /// <summary>
        /// Effective record snapshot for style export: resolved formatting plus
        /// the explicit record's identity fields (type, based-on, following,
        /// shortcut, hidden).
        /// </summary>
        public TemplateStyleRecord? GetStyleRecordSnapshot(string key)
        {
            var rec = EffectiveStyleRecord(key);
            if (rec is null) return null;
            var snap = CloneStyleRecord(rec);
            if (FindExplicitStyleRecord(key) is { } expl)
            {
                snap.StyleType = expl.StyleType;
                snap.FollowingStyle = expl.FollowingStyle;
                snap.Shortcut = expl.Shortcut;
                snap.Hidden = expl.Hidden;
            }
            return snap;
        }

        /// <summary>
        /// Import style records (e.g. from a .json export): existing keys get an
        /// override definition, new keys become custom styles. Returns count.
        /// </summary>
        public int ImportStyleRecords(IReadOnlyList<TemplateStyleRecord> records)
        {
            var n = 0;
            foreach (var r in records)
            {
                if (string.IsNullOrWhiteSpace(r.Name)) continue;
                if (BuiltInStyles.Any(b => b.Key == r.Key) ||
                    FindExplicitStyleRecord(r.Key) is not null)
                {
                    UpdateStyleDefinition(CloneStyleRecord(r));
                }
                else
                {
                    // Keep the imported key when free so BasedOn references
                    // between imported styles stay intact.
                    var rec = CloneStyleRecord(r);
                    if (rec.Key.Length == 0 ||
                        _customStyles.Any(c => c.Key == rec.Key) ||
                        Metadata.StyleDefinitions?.Any(d => d.Key == rec.Key) == true)
                        rec.Key = $"Custom{++_customStyleCounter}";
                    _customStyles.Add(rec);
                    RebuildStyles();
                }
                n++;
            }
            return n;
        }

        /// <summary>Show/hide the styles task pane (docked right of the editor).</summary>
        public void SetStylesPaneVisible(bool on)
        {
            StylesPane.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on) RefreshStylesPane();
        }

        public void ToggleStylesPane() =>
            SetStylesPaneVisible(StylesPane.Visibility != Visibility.Visible);

        public bool IsStylesPaneVisible => StylesPane.Visibility == Visibility.Visible;

        private string _styleFilter = "all";
        private string _styleSearch = "";
        private string _styleSort = "name";
        private bool _showStylePreviews = true;
        private bool _inspectorVisible;
        /// <summary>False until InitializeComponent finishes — pane change events
        /// (IsSelected/IsChecked in XAML) fire during load, before StylesList exists.</summary>
        private bool _paneReady;

        /// <summary>Rebuild the styles pane list from current style summaries.</summary>
        private void RefreshStylesPane()
        {
            if (!_paneReady) return;
            StylesList.Items.Clear();
            var query = _styleSearch.Trim();
            var styles = GetStyleSummaries();
            styles = _styleSort switch
            {
                "nameDesc" => styles.OrderByDescending(s => s.Name,
                    StringComparer.CurrentCultureIgnoreCase).ToList(),
                "usage" => styles.OrderByDescending(s => s.UsageCount)
                    .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
                _ => styles.OrderBy(s => s.Name,
                    StringComparer.CurrentCultureIgnoreCase).ToList(),
            };
            foreach (var s in styles)
            {
                // "hidden" filter lists only hidden styles; other filters skip them.
                if (_styleFilter == "hidden" ? !s.Hidden : s.Hidden) continue;
                if (_styleFilter == "custom" && !s.IsCustom) continue;
                if (_styleFilter == "recommended" && s.IsCustom) continue;
                if (_styleFilter == "inuse" && s.UsageCount == 0) continue;
                if (_styleFilter == "character" && s.Type != "Character") continue;
                if (_styleFilter == "list" && s.Type != "List") continue;
                if (_styleFilter == "table" && s.Type != "Table") continue;
                if (query.Length > 0 &&
                    s.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                StylesList.Items.Add(BuildStyleListItem(s));
            }
            RefreshInspector();
            RefreshActiveStyleHighlight();
        }

        private ListBoxItem BuildStyleListItem(StyleSummary s)
        {
            var panel = new StackPanel { Margin = new Thickness(8, 5, 8, 5) };
            if (_showStylePreviews)
            {
                var preview = new TextBlock
                {
                    Text = s.Name,
                    FontSize = s.FontSize ?? 13,
                    FontWeight = s.Bold ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = s.Italic ? FontStyles.Italic : FontStyles.Normal,
                    FontFamily = s.FontFamily is { Length: > 0 } ff ? FontManager.FontFamilyFor(ff) : null,
                    Foreground = ThemeService.ParseColor(s.Color) ?? Brushes.Black,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
                if (s.Alignment == "Center") preview.TextAlignment = TextAlignment.Center;
                else if (s.Alignment == "Right") preview.TextAlignment = TextAlignment.Right;
                panel.Children.Add(preview);
            }
            else
            {
                panel.Children.Add(new TextBlock
                {
                    Text = s.Name, FontSize = 12,
                    FontWeight = s.IsCustom ? FontWeights.Normal : FontWeights.SemiBold,
                });
            }
            var item = new ListBoxItem
            {
                Content = panel,
                Tag = s.Key,
                ToolTip = $"{s.Name}\nBased on: {StyleDisplayName(s.BasedOnKey ?? "StyleNormal")}" +
                          (s.FollowingKey is { Length: > 0 } fk
                              ? $"\nNext style: {StyleDisplayName(fk)}" : "") +
                          $"\nUsed {s.UsageCount}×" +
                          (s.Type != "Paragraph" ? $"\n({s.Type} style)" : "") +
                          (s.IsCustom ? "\n(Custom style)" : "") +
                          (s.Hidden ? "\n(Hidden)" : ""),
            };
            return item;
        }

        private void StylesPane_Closed(object sender, RoutedEventArgs e) =>
            SetStylesPaneVisible(false);

        private void StyleFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (StyleFilterBox.SelectedItem is ComboBoxItem { Tag: string tag })
                _styleFilter = tag;
            RefreshStylesPane();
        }

        private void StyleSort_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (StyleSortBox.SelectedItem is ComboBoxItem { Tag: string tag })
                _styleSort = tag;
            RefreshStylesPane();
        }

        private void StyleSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            _styleSearch = StyleSearchBox.Text;
            RefreshStylesPane();
        }

        private void StylesList_Apply_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedStyleKey is { } key) SetStyle(key);
        }

        private void StylesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Single click selects only — applying happens on double-click or
            // the Apply button (spec: pane list selects, doesn't apply).
            if (StylesList.SelectedItem is ListBoxItem { Tag: string key })
            {
                StylesGalleryMenuItem.Header = IsStyleInGallery(key)
                    ? "Remove from Gallery" : "Add to Gallery";
                StylesGalleryMenuItem.IsEnabled = true;
                StylesHideMenuItem.Header =
                    GetStyleSummaries().FirstOrDefault(s => s.Key == key)?.Hidden == true
                        ? "Unhide Style" : "Hide Style";
            }
            RefreshActiveStyleHighlight();
        }

        private void StylesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (SelectedStyleKey is { } key) SetStyle(key);
        }

        /// <summary>
        /// Style keys currently in effect at the caret/selection: the
        /// paragraph's style, the character style on the run under the caret,
        /// and any table style on an enclosing table.
        /// </summary>
        private HashSet<string> ActiveStyleKeys()
        {
            var keys = new HashSet<string>();
            var sel = ActiveSelection;
            var para = BlockTree.AllParagraphs(ActiveDocument)
                .FirstOrDefault(p => p.ContentStart.CompareTo(sel.Start) <= 0 &&
                                     p.ContentEnd.CompareTo(sel.Start) >= 0);
            if (para is null) return keys;
            if (EditorTags.GetStyleKey(para) is { } pk) keys.Add(pk);
            var run = DocumentTextMap.EnumerateRuns(para.Inlines)
                .FirstOrDefault(r => r.ContentStart.CompareTo(sel.Start) <= 0 &&
                                     r.ContentEnd.CompareTo(sel.Start) >= 0)
                ?? DocumentTextMap.EnumerateRuns(para.Inlines).FirstOrDefault();
            if (run is not null && EditorTags.GetCharacterStyleKey(run) is { } ck)
                keys.Add(ck);
            foreach (var t in TablesTouchingSelection())
                if (EditorTags.GetTableStyleKey(t) is { } tk) keys.Add(tk);
            return keys;
        }

        /// <summary>Style keys currently in effect at the caret/selection.</summary>
        public IReadOnlySet<string> GetActiveStyleKeys() => ActiveStyleKeys();

        // ---------- Style gallery live preview ----------

        private sealed class StylePreviewState
        {
            public readonly List<(Paragraph Para, Style? Style, string? Key)> Items = new();
        }

        private StylePreviewState? _stylePreview;

        /// <summary>
        /// Temporarily apply a paragraph style to the current selection/caret
        /// paragraph for gallery hover preview. The previous style reference and
        /// tag are snapshotted so <see cref="EndStylePreview"/> restores them
        /// exactly; direct formatting is untouched because only the style
        /// reference is swapped. Numbering is intentionally not applied.
        /// </summary>
        public void BeginStylePreview(string key)
        {
            if (!_showStylePreviews) return;
            EndStylePreview();
            if (IsCharacterStyle(key) || IsTableStyle(key)) return;
            var style = _builtInStyles.TryGetValue(key, out var s) ? s : FindResource(key) as Style;
            if (style is null) return;

            var sel = ActiveSelection;
            var paragraphs = BlockTree.AllParagraphs(ActiveDocument)
                .Where(p => p.ContentStart.CompareTo(sel.End) <= 0 &&
                            p.ContentEnd.CompareTo(sel.Start) >= 0)
                .ToList();
            if (paragraphs.Count == 0)
            {
                var caretPara = (Keyboard.FocusedElement as RichTextBox)?.CaretPosition?.Paragraph
                                ?? Document.CaretPosition.Paragraph;
                if (caretPara is not null &&
                    BlockTree.AllParagraphs(ActiveDocument).Contains(caretPara))
                    paragraphs.Add(caretPara);
            }
            if (paragraphs.Count == 0) return;

            var snap = new StylePreviewState();
            _suspendDirty = true;
            try
            {
                foreach (var p in paragraphs)
                {
                    snap.Items.Add((p, p.Style, EditorTags.GetStyleKey(p)));
                    p.Style = style;
                    EditorTags.SetStyleKey(p, key);
                }
            }
            finally
            {
                _suspendDirty = false;
            }
            _stylePreview = snap;
            SyncToolbar();
        }

        /// <summary>Restore the snapshot taken by <see cref="BeginStylePreview"/>.</summary>
        public void EndStylePreview()
        {
            if (_stylePreview is not { } snap) return;
            _stylePreview = null;
            var alive = new HashSet<Paragraph>(BlockTree.AllParagraphs(ActiveDocument));
            _suspendDirty = true;
            try
            {
                foreach (var (para, style, key) in snap.Items)
                {
                    if (!alive.Contains(para)) continue;
                    if (style is not null) para.Style = style;
                    else para.ClearValue(Paragraph.StyleProperty);
                    EditorTags.SetStyleKey(para, key);
                }
            }
            finally
            {
                _suspendDirty = false;
            }
            SyncToolbar();
        }

        /// <summary>Highlight pane items whose style is active at the caret.</summary>
        private void RefreshActiveStyleHighlight()
        {
            if (!_paneReady || StylesPane.Visibility != Visibility.Visible) return;
            var active = ActiveStyleKeys();
            var highlight = new SolidColorBrush(Color.FromArgb(0x2E, 0x00, 0x78, 0xD7));
            foreach (var item in StylesList.Items.OfType<ListBoxItem>())
            {
                var isActive = item.Tag is string k && active.Contains(k);
                item.Background = isActive ? highlight : Brushes.Transparent;
            }
        }

        private string? SelectedStyleKey =>
            StylesList.SelectedItem is ListBoxItem { Tag: string k } ? k : null;

        private void StylesNew_Click(object sender, RoutedEventArgs e) =>
            OpenStyleDialog(null);

        private void StylesModify_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedStyleKey is { } key) OpenStyleDialog(key);
        }

        /// <summary>Open the New Style dialog.</summary>
        public void NewStyle() => OpenStyleDialog(null);

        /// <summary>Open the Modify Style dialog for a style key.</summary>
        public void ModifyStyle(string key) => OpenStyleDialog(key);

        /// <summary>Prompt for a new name and rename the style (gallery/pane shared).</summary>
        public void PromptRenameStyle(string key)
        {
            var dlg = new TextInputWindow("Rename Style", "Style name:", StyleDisplayName(key))
            {
                Owner = Window.GetWindow(this),
            };
            if (dlg.ShowDialog() == true && dlg.Value.Trim().Length > 0)
            {
                RenameStyle(key, dlg.Value.Trim());
                RefreshStylesPane();
            }
        }

        private void OpenStyleDialog(string? key)
        {
            var dlg = new Windows.StyleDialogWindow(this, key)
            {
                Owner = Window.GetWindow(this),
            };
            dlg.ShowDialog();
            RefreshStylesPane();
        }

        private void StylesDelete_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedStyleKey is { } key && DeleteStyle(key))
                RefreshStylesPane();
        }

        private void StylesUpdateMatch_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedStyleKey is { } key && UpdateStyleToMatchSelection(key))
                RefreshStylesPane();
        }

        private void StylesRename_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedStyleKey is not { } key) return;
            var dlg = new TextInputWindow("Rename Style", "Style name:", StyleDisplayName(key))
            {
                Owner = Window.GetWindow(this),
            };
            if (dlg.ShowDialog() == true && dlg.Value.Trim().Length > 0)
            {
                RenameStyle(key, dlg.Value.Trim());
                RefreshStylesPane();
            }
        }

        private void StylesGalleryPin_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedStyleKey is not { } key) return;
            SetStyleInGallery(key, !IsStyleInGallery(key));
            RefreshStylesPane();
        }

        private void StylesHide_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedStyleKey is not { } key) return;
            var hidden = GetStyleSummaries()
                .FirstOrDefault(s => s.Key == key)?.Hidden == true;
            SetStyleHidden(key, !hidden);
            RefreshStylesPane();
        }

        private void StylePreviewToggle_Click(object sender, RoutedEventArgs e)
        {
            SetLivePreview(StylePreviewToggle.IsChecked == true);
            RefreshStylesPane();
        }

        /// <summary>Options → General → Enable live preview (style hover previews).</summary>
        public void SetLivePreview(bool on)
        {
            _showStylePreviews = on;
            if (StylePreviewToggle.IsChecked != on) StylePreviewToggle.IsChecked = on;
            if (!on) EndStylePreview();
        }

        private void StyleInspectorToggle_Click(object sender, RoutedEventArgs e)
        {
            _inspectorVisible = StyleInspectorToggle.IsChecked == true;
            InspectorPanel.Visibility = _inspectorVisible ? Visibility.Visible : Visibility.Collapsed;
            if (_inspectorVisible) RefreshInspector();
        }

        /// <summary>Refresh inspector rows for the caret/first selected paragraph.</summary>
        private void RefreshInspector()
        {
            InspectorList.Items.Clear();
            if (!_inspectorVisible) return;
            foreach (var (prop, styleVal, directVal) in GetStyleInspector())
            {
                InspectorList.Items.Add(new TextBlock
                {
                    Text = $"{prop,-16} {styleVal,-22} {directVal}",
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11,
                    Margin = new Thickness(8, 1, 8, 1),
                });
            }
        }

        /// <summary>
        /// Style inspector rows: (property, style value, direct formatting) for
        /// the caret paragraph — used to diagnose formatting conflicts.
        /// </summary>
        public List<(string Prop, string StyleValue, string DirectValue)> GetStyleInspector()
        {
            var para = SelectedParagraphs().FirstOrDefault()
                ?? Document.CaretPosition.Paragraph;
            var rows = new List<(string, string, string)>();
            if (para is null) return rows;

            var key = EditorTags.GetStyleKey(para);
            var rec = key is not null ? EffectiveStyleRecord(key) : null;
            rows.Add(("Paragraph style", rec?.Name ?? "(none)", "—"));
            var charKey = ActiveSelection.GetPropertyValue(
                EditorTags.CharacterStyleKeyProperty) as string;
            rows.Add(("Character style",
                charKey is { Length: > 0 } ck ? StyleDisplayName(ck) : "(none)", "—"));
            rows.Add(("Based on", rec?.BasedOn is { } b ? StyleDisplayName(b) : "(default)", "—"));

            object? DirectValue(DependencyProperty dp)
            {
                var local = para.ReadLocalValue(dp);
                if (!ReferenceEquals(local, DependencyProperty.UnsetValue)) return local;
                // Character-level direct formatting lives on runs, not the paragraph.
                foreach (var run in para.Inlines)
                {
                    if (run is Run r)
                    {
                        var rv = r.ReadLocalValue(dp);
                        if (!ReferenceEquals(rv, DependencyProperty.UnsetValue)) return rv;
                    }
                    else if (run is Span s)
                    {
                        var sv = s.ReadLocalValue(dp);
                        if (!ReferenceEquals(sv, DependencyProperty.UnsetValue)) return sv;
                    }
                }
                return DependencyProperty.UnsetValue;
            }

            void Row(string prop, string styleVal, DependencyProperty dp, Func<object?, string> fmt)
            {
                var direct = DirectValue(dp);
                rows.Add((prop, styleVal,
                    ReferenceEquals(direct, DependencyProperty.UnsetValue) ? "(style)" : fmt(direct)));
            }

            Row("Font", rec?.FontFamily ?? "—",
                TextElement.FontFamilyProperty, v => v is FontFamily f ? f.Source : "—");
            Row("Size", rec?.FontSize?.ToString("0.#") ?? "—",
                TextElement.FontSizeProperty, v => v is double d ? d.ToString("0.#") : "—");
            Row("Bold", rec?.Bold == true ? "on" : "off",
                TextElement.FontWeightProperty,
                v => v is FontWeight w && w.ToOpenTypeWeight() >= 600 ? "on" : "off");
            Row("Italic", rec?.Italic == true ? "on" : "off",
                TextElement.FontStyleProperty,
                v => v is FontStyle fs && fs == FontStyles.Italic ? "on" : "off");
            Row("Colour", rec?.Color ?? "automatic",
                TextElement.ForegroundProperty, v => ThemeService.ToHex(v as Brush) ?? "—");
            Row("Alignment", rec?.Alignment ?? "—",
                Paragraph.TextAlignmentProperty, v => v?.ToString() ?? "—");
            Row("Space before", rec?.MarginTop?.ToString("0.#") ?? "auto",
                Block.MarginProperty,
                v => v is Thickness m ? m.Top.ToString("0.#") : "—");
            Row("Space after", rec?.MarginBottom?.ToString("0.#") ?? "auto",
                Block.MarginProperty,
                v => v is Thickness m ? m.Bottom.ToString("0.#") : "—");
            Row("Left indent", rec?.MarginLeft?.ToString("0.#") ?? "0",
                Block.MarginProperty,
                v => v is Thickness m ? m.Left.ToString("0.#") : "—");
            rows.Add(("Numbering", rec?.Numbering ?? "—",
                BlockTree.ParentList(para)?.MarkerStyle.ToString() ?? "(none)"));
            return rows;
        }

        // ---------- Right-click suggestions ----------

        private void Document_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var rtb = sender as RichTextBox ?? Document;

            // Image under the cursor → the unified image menu (all editors).
            _hitImg = null;
            _hitRtb = null;
            try
            {
                VisualTreeHelper.HitTest(this, null, _hitImageFilter,
                    new PointHitTestParameters(e.GetPosition(this)));
            }
            catch { }
            if (_hitImg?.Source is not null)
            {
                ShowImageContextMenu(_hitRtb ?? rtb, _hitImg);
                e.Handled = true;
                return;
            }

            // Code block / directory tree under the cursor → object menu.
            _hitObject = null;
            _hitObjectRtb = null;
            try
            {
                VisualTreeHelper.HitTest(this, null, _hitObjectFilter,
                    new PointHitTestParameters(e.GetPosition(this)));
            }
            catch { }
            if (_hitObject is not null)
            {
                ShowObjectContextMenu(_hitObjectRtb ?? rtb, _hitObject);
                e.Handled = true;
                return;
            }

            if (!ReferenceEquals(rtb, Document)) return;

            var point = e.GetPosition(Document);
            var pointer = Document.GetPositionFromPoint(point, true);
            if (pointer is null) return;

            var run = pointer.Parent as Run;
            if (run is null || run.Text.Length == 0) return;

            var local = run.ContentStart.GetOffsetToPosition(pointer);
            if (local < 0 || local > run.Text.Length) return;

            var (start, end, word) = WordBoundsAt(run.Text, local);
            if (word.Length == 0) return;

            var map = DocumentTextMap.Build(Document.Document);
            var globalOffset = map.OffsetOf(run, start);

            var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
            var added = false;

            var misspelled = word.Length >= 2
                && !word.Any(char.IsDigit)
                && !word.All(c => !char.IsLetter(c) || char.IsUpper(c))
                && !IsKnownWord(word);

            if (misspelled)
            {
                var suggestions = SpellCheckService.Instance.Suggest(word);
                foreach (var suggestion in suggestions.Take(8))
                {
                    var replacement = suggestion;
                    menu.Items.Add(ActionItem(replacement, () => ReplaceWord(run, start, end, replacement)));
                }
                if (suggestions.Count == 0)
                    menu.Items.Add(new MenuItem { Header = "(no suggestions)", IsEnabled = false });

                menu.Items.Add(new Separator());
                menu.Items.Add(ActionItem("Add to dictionary", () => { SpellCheckService.Instance.AddToDictionary(word); RecheckWord(word); }));
                menu.Items.Add(ActionItem("Ignore", () => { SpellCheckService.Instance.Ignore(word); RecheckWord(word); }));
                added = true;
            }

            var issue = FindGrammarIssueAt(map, globalOffset);

            if (issue is not null)
            {
                if (added) menu.Items.Add(new Separator());
                menu.Items.Add(new MenuItem { Header = issue.Message ?? "Grammar suggestion", IsEnabled = false });
                foreach (var replacement in issue.Replacements.Take(6))
                {
                    var repl = replacement;
                    menu.Items.Add(ActionItem($"Replace with \"{repl}\"", () =>
                    {
                        var range = map.RangeForOffset(issue.Offset, issue.Length);
                        if (range is not null) range.Text = repl;
                    }));
                }
                added = true;
            }

            if (!added) return;
            e.Handled = true;
            menu.IsOpen = true;
        }

        // ---------- Image context menu ----------

        /// <summary>
        /// Unified right-click menu for images: edit commands, size presets,
        /// and (main document, inline images only) Arrange submenus. Arrange
        /// restructures blocks, which page-slice merges can't round-trip.
        /// </summary>
        private void ShowImageContextMenu(RichTextBox rtb, Image img)
        {
            var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
            var isDoc = ReferenceEquals(rtb, Document);
            var unit = ImageUnitFor(img, rtb.Document);

            void SelectUnit()
            {
                if (unit is { IsBlock: false, Unit: InlineUIContainer c })
                    try { rtb.Selection.Select(c.ContentStart, c.ContentEnd); } catch { }
            }

            menu.Items.Add(ActionItem("Cut", () =>
            {
                if (unit is { IsBlock: true })
                {
                    // block units aren't text-selectable — stash pixels, then remove
                    if (img.Source is BitmapSource bmp) ClipboardWrites.SetImage(bmp);
                    DeleteImageUnit(rtb, unit.Value);
                }
                else { SelectUnit(); rtb.Cut(); }
            }));
            menu.Items.Add(ActionItem("Copy", () =>
            {
                if (unit is { IsBlock: true })
                {
                    if (img.Source is BitmapSource bmp) ClipboardWrites.SetImage(bmp);
                }
                else { SelectUnit(); rtb.Copy(); }
            }));
            menu.Items.Add(ActionItem("Paste", () => rtb.Paste()));
            var canDelete = unit is { IsBlock: false } || isDoc;
            if (canDelete && unit is not null)
                menu.Items.Add(ActionItem("Delete", () => DeleteImageUnit(rtb, unit.Value)));

            if (unit is { } u)
            {
                var container = (DependencyObject)u.Unit;
                menu.Items.Add(ActionItem("Alt Text…", () =>
                {
                    var dlg = new Windows.AltTextWindow(
                        EditorTags.GetObjectAltText(container),
                        EditorTags.GetObjectDecorative(container))
                    { Owner = Window.GetWindow(this) };
                    if (dlg.ShowDialog() == true)
                    {
                        EditorTags.SetObjectAltText(container,
                            dlg.Decorative || dlg.AltText.Length == 0 ? null : dlg.AltText);
                        EditorTags.SetObjectDecorative(container, dlg.Decorative);
                        EditorTags.EnsureObjectId(container);
                        if (isDoc) SetDirty(true); else NoteSliceImageEdit(rtb);
                    }
                }));
            }

            if (isDoc && unit is { } capUnit)
            {
                var captionMenu = new MenuItem { Header = "Caption" };
                foreach (var label in new[] { "Figure", "Table", "Equation" })
                {
                    var lbl = label;
                    captionMenu.Items.Add(ActionItem(lbl, () =>
                        InsertCaptionForImage(rtb, capUnit, lbl)));
                }
                menu.Items.Add(captionMenu);

                menu.Items.Add(ActionItem("Comment", () =>
                {
                    var dlg = new Windows.TextInputWindow("Comment on image", "Comment:", "")
                    { Owner = Window.GetWindow(this) };
                    if (dlg.ShowDialog() == true && dlg.Value.Length > 0)
                        AddObjectComment((DependencyObject)capUnit.Unit, dlg.Value);
                }));
            }
            menu.Items.Add(new Separator());

            if (img.Source is BitmapSource { PixelWidth: > 0 } bs)
            {
                void SizeItem(string header, double? factor)
                {
                    var item = new MenuItem { Header = header };
                    item.Click += (_, _) =>
                    {
                        img.Width = factor is null ? double.NaN : bs.PixelWidth * factor.Value;
                        img.Height = double.NaN;   // let aspect drive the height
                        if (isDoc) SetDirty(true); else NoteSliceImageEdit(rtb);
                    };
                    menu.Items.Add(item);
                }
                SizeItem($"Original size ({bs.PixelWidth} px)", null);
                SizeItem("75% width", 0.75);
                SizeItem("50% width", 0.5);
                SizeItem("25% width", 0.25);
                menu.Items.Add(new Separator());
            }

            if (isDoc && unit is { IsBlock: false, Unit: InlineUIContainer c, Para: not null })
            {
                MenuItem Arrange(string header, string kind, string arg)
                {
                    var item = new MenuItem { Header = header };
                    item.Click += (_, _) =>
                    {
                        // select the object so the caret-based arrange ops find it
                        try { rtb.Selection.Select(c.ContentStart, c.ContentEnd); } catch { }
                        switch (kind)
                        {
                            case "pos": SetImagePosition(arg); break;
                            case "wrap": SetImageWrap(arg); break;
                            case "align": AlignCaretImage(arg); break;
                        }
                    };
                    return item;
                }

                var pos = new MenuItem { Header = "Position" };
                pos.Items.Add(Arrange("In Line with Text", "pos", "inline"));
                pos.Items.Add(Arrange("Top and Bottom", "pos", "topbottom"));
                menu.Items.Add(pos);

                var wrap = new MenuItem { Header = "Wrap Text" };
                wrap.Items.Add(Arrange("In Line with Text", "wrap", "inline"));
                wrap.Items.Add(Arrange("Left", "wrap", "left"));
                wrap.Items.Add(Arrange("Right", "wrap", "right"));
                menu.Items.Add(wrap);

                var align = new MenuItem { Header = "Align" };
                align.Items.Add(Arrange("Left", "align", "left"));
                align.Items.Add(Arrange("Center", "align", "center"));
                align.Items.Add(Arrange("Right", "align", "right"));
                menu.Items.Add(align);
            }
            else if (isDoc && unit is { IsBlock: true })
            {
                // block images: direct alignment on the Image element
                var align = new MenuItem { Header = "Align" };
                foreach (var (header, value) in new[]
                {
                    ("Left", HorizontalAlignment.Left),
                    ("Center", HorizontalAlignment.Center),
                    ("Right", HorizontalAlignment.Right),
                })
                {
                    var item = new MenuItem { Header = header };
                    item.Click += (_, _) =>
                    {
                        img.HorizontalAlignment = value;
                        NoteStructureChanged();
                    };
                    align.Items.Add(item);
                }
                menu.Items.Add(align);
            }

            menu.IsOpen = true;
        }

        /// <summary>
        /// Context menu for annotatable block objects that aren't images —
        /// code blocks and directory trees. Metadata lives on the wrapping
        /// BlockUIContainer (same convention as images).
        /// </summary>
        private void ShowObjectContextMenu(RichTextBox rtb, DependencyObject element)
        {
            var container = FindAncestor<BlockUIContainer>(element)
                ?? AllBlockUIContainers(rtb.Document.Blocks)
                    .FirstOrDefault(b => ReferenceEquals(b.Child, element));
            if (container is null) return;

            var isDoc = ReferenceEquals(rtb, Document);
            var menu = new ContextMenu { Placement = PlacementMode.MousePoint };

            menu.Items.Add(ActionItem("Alt Text…", () =>
            {
                var dlg = new Windows.AltTextWindow(
                    EditorTags.GetObjectAltText(container),
                    EditorTags.GetObjectDecorative(container))
                { Owner = Window.GetWindow(this) };
                if (dlg.ShowDialog() != true) return;
                EditorTags.SetObjectAltText(container,
                    dlg.Decorative || dlg.AltText.Length == 0 ? null : dlg.AltText);
                EditorTags.SetObjectDecorative(container, dlg.Decorative);
                EditorTags.EnsureObjectId(container);
                if (isDoc) SetDirty(true); else NoteSliceImageEdit(rtb);
            }));

            if (isDoc)
            {
                var kind = container.Child is CodeBlockControl ? "code block" : "object";
                menu.Items.Add(ActionItem("Comment", () =>
                {
                    var dlg = new Windows.TextInputWindow($"Comment on {kind}", "Comment:", "")
                    { Owner = Window.GetWindow(this) };
                    if (dlg.ShowDialog() == true && dlg.Value.Length > 0)
                        AddObjectComment(container, dlg.Value);
                }));
            }

            menu.IsOpen = true;
        }

        /// <summary>Remove an image's container from its document.</summary>
        private void DeleteImageUnit(RichTextBox rtb, (object Unit, bool IsBlock, Paragraph? Para) unit)
        {
            if (unit.IsBlock && unit.Unit is BlockUIContainer buc)
            {
                var (coll, list) = SiblingSnapshot(buc);
                if (!list.Remove(buc)) return;
                WriteSiblings(coll, list);
            }
            else if (!unit.IsBlock && unit.Unit is InlineUIContainer c && unit.Para is not null)
            {
                unit.Para.Inlines.Remove(c);
            }
            else return;

            if (ReferenceEquals(rtb, Document)) NoteStructureChanged();
            else NoteSliceImageEdit(rtb);
        }

        private List<GrammarIssue>? _grammarIssues;

        private static MenuItem ActionItem(string header, Action action)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            return item;
        }

        private GrammarIssue? FindGrammarIssueAt(DocumentTextMap map, int globalOffset)
        {
            if (_grammarIssues is null || globalOffset < 0) return null;
            return _grammarIssues.FirstOrDefault(i =>
                globalOffset >= i.Offset && globalOffset < i.Offset + Math.Max(i.Length, 1));
        }

        private static (int Start, int End, string Word) WordBoundsAt(string text, int index)
        {
            static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c is '\'' or '’' or '-' or '‐';
            var start = index;
            var end = index;
            while (start > 0 && IsWordChar(text[start - 1])) start--;
            while (end < text.Length && IsWordChar(text[end])) end++;
            return (start, end, text[start..end]);
        }

        private void ReplaceWord(Run run, int start, int end, string replacement)
        {
            var s = run.ContentStart.GetPositionAtOffset(start);
            var e2 = run.ContentStart.GetPositionAtOffset(end);
            if (s is null || e2 is null) return;
            new TextRange(s, e2).Text = replacement;
        }

        private void RecheckWord(string word)
        {
            _knownWords.Remove(word);
            _unknownWords.Remove(word);
            _proofTimer.Stop();
            _proofTimer.Start();
        }
    }
}
