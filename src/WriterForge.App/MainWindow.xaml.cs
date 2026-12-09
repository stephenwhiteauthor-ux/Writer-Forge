using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Controls.Ribbon;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;
using WriterForge.Editor.Windows;

namespace WriterForge.App;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : RibbonWindow
{
    public static readonly RoutedUICommand NewDocumentCommand = new(nameof(NewDocumentCommand), nameof(NewDocumentCommand), typeof(MainWindow));
    public static readonly RoutedUICommand OpenDocumentCommand = new(nameof(OpenDocumentCommand), nameof(OpenDocumentCommand), typeof(MainWindow));
    public static readonly RoutedUICommand SaveDocumentCommand = new(nameof(SaveDocumentCommand), nameof(SaveDocumentCommand), typeof(MainWindow));
    public static readonly RoutedUICommand SaveDocumentAsCommand = new(nameof(SaveDocumentAsCommand), nameof(SaveDocumentAsCommand), typeof(MainWindow));
    public static readonly RoutedUICommand FindCommand = new(nameof(FindCommand), nameof(FindCommand), typeof(MainWindow));
    public static readonly RoutedUICommand ReplaceCommand = new(nameof(ReplaceCommand), nameof(ReplaceCommand), typeof(MainWindow));
    public static readonly RoutedUICommand GoToCommand = new(nameof(GoToCommand), nameof(GoToCommand), typeof(MainWindow));

    private string? _filePath;
    private AppSettings _settings = AppSettings.Load();
    private readonly DispatcherTimer _autosaveTimer;

    public MainWindow()
    {
        InitializeComponent();
        Editor.DirtyChanged += (_, _) => UpdateTitle();
        Editor.ToolbarStateChanged += (_, s) => ApplyEditorState(s);
        Editor.ParagraphStylesChanged += (_, _) => PopulateStyleBox();
        Editor.GalleryStylesChanged += (_, _) => PopulateStyleBox();
        WireStyleGallery(StyleStrip);
        WireStyleGallery(ExpandedGalleryHost);
        StyleStrip.ExpandRequested += OpenStyleGalleryPopup;
        ExpandedGalleryHost.NewStyleRequested += () => Editor.NewStyle();
        ExpandedGalleryHost.ClearFormattingRequested += () => Editor.ClearFormatting();
        ExpandedGalleryHost.ApplyStylesRequested += OpenApplyStylesDialog;
        ExpandedGalleryHost.ManageStylesRequested += () => Editor.OpenManageStyles();
        ExpandedGalleryHost.PickedAndClose += () => StyleGalleryPopup.IsOpen = false;
        StyleStrip.GalleryStateProvider = key => Editor.IsStyleInGallery(key);
        ExpandedGalleryHost.GalleryStateProvider = key => Editor.IsStyleInGallery(key);
        Editor.CaretParagraphChanged += (_, _) =>
        {
            StyleStrip.SetActiveKeys(Editor.GetActiveStyleKeys());
            ExpandedGalleryHost.SetActiveKeys(Editor.GetActiveStyleKeys());
        };
        Editor.OutlineViewChanged += on => { if (!on) OutlineToggle.IsChecked = false; };
        ContentControlService.FormFieldShading = _settings.FormFieldShading;
        _syncScrolling = _settings.SyncScrolling;
        WireSyncScroll();
        PopulateStyleBox();
        PopulateSnippetMenu();
        BuildDesignMenus();
        BuildLayoutMenus();
        BuildReferencesMenus();
        PopulateClipboardMenu();
        PopulateQuickPartsMenu();
        InitFontBox();
        OfficeClipboard.Changed += PopulateClipboardMenu;
        UpdateTitle();

        _autosaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _autosaveTimer.Tick += Autosave_Tick;
        ApplySettings();

        // The ribbon renders a default (empty) application-menu button; File is
        // a real tab now, so suppress it.
        MainRibbon.ApplicationMenu = null;

        // Open maximized on the File backstage (Word-style): fullscreen file
        // picker first, then the normal windowed editor on Home — unless the
        // user disabled the start screen or asked for a fresh document.
        Loaded += (_, _) =>
        {
            WindowState = WindowState.Maximized;
            _backstageArmed = true;
            if (_settings.ShowStartScreen && !_settings.OpenNewDocumentAtStartup)
                MainRibbon.SelectedItem = FileTab;
            else if (_settings.OpenNewDocumentAtStartup)
                Editor.NewDocument(null);
            _ = CheckForAppUpdatesAsync();
        };
        PreviewKeyDown += Window_PreviewKeyDown;
        PreviewMouseMove += Window_PreviewMouseMove;
        Activated += (_, _) => PopulateSwitchWindows();
    }

    // ---------- Backstage (File tab) ----------

    private bool _backstageArmed;

    private void MainRibbon_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_backstageArmed || FileTab is null) return;
        if (FileTab.IsSelected) OpenBackstage();
    }

    private void OpenBackstage()
    {
        RefreshBackstageInfo();
        PopulateRecentFiles();
        BackstagePanel.Visibility = Visibility.Visible;
    }

    private void CloseBackstage()
    {
        if (BackstagePanel.Visibility != Visibility.Visible) return;
        BackstagePanel.Visibility = Visibility.Collapsed;
        MainRibbon.SelectedItem = HomeTab;
    }

    private void BackstageHome_Click(object sender, RoutedEventArgs e) => CloseBackstage();

    private void FileTab_Click(object sender, RoutedEventArgs e) => OpenBackstage();

    private void RefreshBackstageInfo()
    {
        BsFileName.Text = _filePath is null ? "Untitled" : Path.GetFileName(_filePath);
        BsFilePath.Text = _filePath ?? "Not saved yet";
        BsStats.Text = $"Words: {Editor.WordCount}    {(Editor.IsDirty ? "Unsaved changes" : "All changes saved")}";
    }

    // ---------- Backstage: recent files ----------

    private const int MaxRecentFiles = 10;

    /// <summary>Rebuild the Recent Files list in the backstage nav.</summary>
    private void PopulateRecentFiles()
    {
        RecentFilesPanel.Children.Clear();
        if (_settings.RecentFiles.Count == 0)
        {
            RecentFilesPanel.Children.Add(new TextBlock
            {
                Text = "(no recent files)",
                Foreground = System.Windows.Media.Brushes.Gray,
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 4),
            });
            return;
        }
        foreach (var path in _settings.RecentFiles)
        {
            var exists = File.Exists(path);
            var button = new Button
            {
                Content = Path.GetFileName(path),
                ToolTip = exists ? path : $"{path}\n(file no longer exists)",
                Tag = path,
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 1, 0, 0),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                IsEnabled = exists,
            };
            button.Click += RecentFile_Click;
            RecentFilesPanel.Children.Add(button);
        }
    }

    private void RecentFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path } || !File.Exists(path)) return;
        if (!ConfirmDiscard()) return;
        try
        {
            Editor.LoadDocument(path);
            _filePath = path;
            RecordRecentFile(path);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open the file:\n{ex.Message}", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        CloseBackstage();
        UpdateTitle();
    }

    /// <summary>Add a .wforge/.docx path to the MRU (newest first, capped).</summary>
    private void RecordRecentFile(string path)
    {
        var ext = Path.GetExtension(path);
        if (!ext.Equals(".wforge", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".docx", StringComparison.OrdinalIgnoreCase))
            return;
        _settings.RecentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        _settings.RecentFiles.Insert(0, path);
        if (_settings.RecentFiles.Count > MaxRecentFiles)
            _settings.RecentFiles.RemoveRange(MaxRecentFiles, _settings.RecentFiles.Count - MaxRecentFiles);
        _settings.Save();
    }

    /// <summary>Backstage: edit Title/Author document metadata.</summary>
    private void DocumentProperties_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new DocumentPropertiesWindow(Editor.Metadata) { Owner = this };
        if (dialog.ShowDialog() == true)
            Editor.SetDocumentProperties(dialog.NewTitle, dialog.NewAuthor);
        RefreshBackstageInfo();
    }

    // ---------- Ribbon: state sync ----------

    private bool _syncingRibbon;

    private void PopulateStyleBox()
    {
        _syncingRibbon = true;
        try
        {
            // Populate the style gallery strip and expanded gallery.
            var summaries = Editor.GetStyleSummaries();
            StyleStrip.SetStyles(summaries);
            StyleStrip.SetActiveKeys(Editor.GetActiveStyleKeys());
            ExpandedGalleryHost.SetStyles(summaries);
            ExpandedGalleryHost.SetActiveKeys(Editor.GetActiveStyleKeys());
        }
        finally
        {
            _syncingRibbon = false;
        }
    }

    private void StylesLauncher_Click(object sender, RoutedEventArgs e) =>
        Editor.ToggleStylesPane();

    /// <summary>Shared wiring for the ribbon gallery strip and expanded popup:
    /// apply/preview plus the full style-management command set.</summary>
    private void WireStyleGallery(IStyleGalleryCommands g)
    {
        g.StylePicked += key => { Editor.SetStyle(key); Editor.EndStylePreview(); };
        g.ModifyRequested += key => Editor.ModifyStyle(key);
        g.UpdateMatchRequested += key =>
        {
            if (Editor.UpdateStyleToMatchSelection(key)) PopulateStyleBox();
        };
        g.RenameRequested += key => { Editor.PromptRenameStyle(key); PopulateStyleBox(); };
        g.DeleteRequested += key =>
        {
            if (Editor.DeleteStyle(key)) PopulateStyleBox();
        };
        g.ToggleGalleryRequested += key =>
        {
            Editor.SetStyleInGallery(key, !Editor.IsStyleInGallery(key));
            PopulateStyleBox();
        };
        g.PreviewEnterRequested += key => Editor.BeginStylePreview(key);
        g.PreviewLeaveRequested += () => Editor.EndStylePreview();
    }

    /// <summary>Expand Gallery: refresh the popup tiles and show it under the strip.</summary>
    private void OpenStyleGalleryPopup()
    {
        var summaries = Editor.GetStyleSummaries();
        ExpandedGalleryHost.SetStyles(summaries);
        ExpandedGalleryHost.SetActiveKeys(Editor.GetActiveStyleKeys());
        StyleGalleryPopup.IsOpen = true;
    }

    private void OpenApplyStylesDialog()
    {
        var dlg = new WriterForge.Editor.Windows.ApplyStylesWindow(Editor)
        {
            Owner = this,
        };
        dlg.ShowDialog();
    }

    private void ApplyEditorState(EditorToolbarState s)
    {
        _syncingRibbon = true;
        try
        {
            UndoBtn.IsEnabled = s.CanUndo;
            RedoBtn.IsEnabled = s.CanRedo;
            BoldToggle.IsChecked = s.Bold;
            ItalicToggle.IsChecked = s.Italic;
            UnderlineToggle.IsChecked = s.Underline;
            StrikeToggle.IsChecked = s.Strikethrough;
            SubToggle.IsChecked = s.Subscript;
            SupToggle.IsChecked = s.Superscript;
            AlignLeftToggle.IsChecked = s.Alignment == TextAlignment.Left;
            AlignCenterToggle.IsChecked = s.Alignment == TextAlignment.Center;
            AlignRightToggle.IsChecked = s.Alignment == TextAlignment.Right;
            AlignJustifyToggle.IsChecked = s.Alignment == TextAlignment.Justify;
            _ = s.Bullets; _ = s.Numbers; // list state shown via editor markers
            SelectComboItem(FontBox, s.FontFamily);
            SelectComboItem(SizeBox, s.FontSize?.ToString("0.##", CultureInfo.InvariantCulture));
            TableTab.Visibility = s.InTable ? Visibility.Visible : Visibility.Collapsed;
            BandedRowsToggle.IsChecked = s.TableBanded == true;
            MarksToggle.IsChecked = s.ShowMarks;
            TrackChangesToggle.IsChecked = s.TrackingChanges;
        }
        finally
        {
            _syncingRibbon = false;
        }
    }

    private static void SelectComboItem(ComboBox box, string? value)
    {
        var matched = false;
        foreach (var item in box.Items)
        {
            var itemText = item switch
            {
                string s => s,
                ComboBoxItem cbi => cbi.Tag as string ?? cbi.Content as string,
                _ => item?.ToString(),
            };
            if (item is ComboBoxItem cb)
                cb.IsSelected = string.Equals(itemText, value, StringComparison.OrdinalIgnoreCase);
            else if (item is string)
            {
                if (string.Equals(itemText, value, StringComparison.OrdinalIgnoreCase))
                {
                    box.SelectedItem = item;
                    matched = true;
                }
            }
            if (string.Equals(itemText, value, StringComparison.OrdinalIgnoreCase)) matched = true;
        }
        // The font list may be filtered or lack the exact family — still show it.
        if (!matched && value is not null && box.IsEditable)
            box.Text = value;
    }

    // ---------- Ribbon: Home tab commands ----------

    private void RibbonUndo_Click(object sender, RoutedEventArgs e) => Editor.Undo();
    private void RibbonRedo_Click(object sender, RoutedEventArgs e) => Editor.Redo();
    private void Bold_Click(object sender, RoutedEventArgs e) => Editor.ToggleBold();
    private void Italic_Click(object sender, RoutedEventArgs e) => Editor.ToggleItalic();
    private void Underline_Click(object sender, RoutedEventArgs e) => Editor.ToggleUnderline();
    private void Strike_Click(object sender, RoutedEventArgs e) => Editor.ToggleStrikethrough();
    private void Sub_Click(object sender, RoutedEventArgs e) => Editor.ToggleSubscript();
    private void Sup_Click(object sender, RoutedEventArgs e) => Editor.ToggleSuperscript();
    private void AlignLeft_Click(object sender, RoutedEventArgs e) => Editor.SetAlignment(TextAlignment.Left);
    private void AlignCenter_Click(object sender, RoutedEventArgs e) => Editor.SetAlignment(TextAlignment.Center);
    private void AlignRight_Click(object sender, RoutedEventArgs e) => Editor.SetAlignment(TextAlignment.Right);
    private void AlignJustify_Click(object sender, RoutedEventArgs e) => Editor.SetAlignment(TextAlignment.Justify);
    private void MarksToggle_Click(object sender, RoutedEventArgs e)
    {
        Editor.SetShowMarks(MarksToggle.IsChecked == true);
        _settings.ShowParagraphMarks = MarksToggle.IsChecked == true;
        _settings.Save();
    }

    private void WordArtPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item && item.Tag is string preset)
        {
            var dlg = new TextInputWindow("WordArt", "Text:", "Your text here") { Owner = this };
            if (dlg.ShowDialog() == true) Editor.InsertWordArt(dlg.Value, preset);
        }
    }

    private void WordArtCustom_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new WordArtWindow { Owner = this };
        if (dlg.ShowDialog() == true)
            Editor.InsertCustomWordArt(dlg.ArtText, dlg.Size, dlg.Color, dlg.Shadow, dlg.Italic);
    }

    private void DropCap_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item)
        {
            if (item.Tag as string == "remove") Editor.RemoveDropCap();
            else Editor.ApplyDropCap();
        }
    }

    private void SignatureLine_Click(object sender, RoutedEventArgs e) => Editor.InsertSignatureLine();

    // ---------- Batch 3: clipboard, quick parts, comments, track changes, draw table ----------

    private void PopulateClipboardMenu()
    {
        ClipboardRecentMenu.Items.Clear();
        if (OfficeClipboard.Items.Count == 0)
        {
            ClipboardRecentMenu.Items.Add(new MenuItem { Header = "(empty — copy something first)", IsEnabled = false });
            return;
        }
        for (var i = 0; i < OfficeClipboard.Items.Count; i++)
        {
            var index = i;
            ClipboardRecentMenu.Items.Add(new MenuItem
            {
                Header = OfficeClipboard.Items[i].Preview,
                ToolTip = $"Paste item {i + 1} from Office Clipboard",
                Tag = index,
            });
        }
        // Rebuild click handlers (MenuItem has no per-item Click in object initializer above).
        foreach (MenuItem mi in ClipboardRecentMenu.Items)
            if (mi.Tag is int idx) mi.Click += ClipboardItem_Click;
    }

    private void ClipboardItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is int index)
            Editor.PasteClipboardItem(index);
    }

    private void PopulateQuickPartsMenu()
    {
        // Keep the first item (Save Selection...); rebuild the rest.
        while (QuickPartsMenu.Items.Count > 1) QuickPartsMenu.Items.RemoveAt(1);
        foreach (var part in _settings.QuickParts)
        {
            var mi = new MenuItem { Header = part.Name, ToolTip = part.Text.Length > 80 ? part.Text[..80] + "…" : part.Text };
            mi.Click += (_, _) => Editor.InsertTextAtCaret(part.Text);
            QuickPartsMenu.Items.Add(mi);
        }
        if (_settings.QuickParts.Count == 0)
            QuickPartsMenu.Items.Add(new MenuItem { Header = "(no saved parts)", IsEnabled = false });
    }

    private void SaveQuickPart_Click(object sender, RoutedEventArgs e)
    {
        if (!Editor.HasSelection)
        {
            MessageBox.Show("Select the text to save as a Quick Part first.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new TextInputWindow("Save to Quick Part Gallery", "Name:", "New Quick Part") { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Value.Length == 0) return;
        var text = Editor.GetSelectionPlainText();
        var existing = _settings.QuickParts.FindIndex(p => p.Name == dlg.Value);
        if (existing >= 0) _settings.QuickParts[existing].Text = text;
        else _settings.QuickParts.Add(new QuickPart { Name = dlg.Value, Text = text });
        _settings.Save();
        PopulateQuickPartsMenu();
    }

    private void DrawTable_Click(object sender, RoutedEventArgs e) => Editor.BeginDrawTable();

    private void ContinueNumbering_Click(object sender, RoutedEventArgs e) => Editor.ContinueNumbering();
    private void RestartNumbering_Click(object sender, RoutedEventArgs e) => Editor.RestartNumbering();

    private void SetNumberingValue_Click(object sender, RoutedEventArgs e)
    {
        var current = Editor.ListStartIndexAtCaret();
        var dlg = new TextInputWindow("Set Numbering Value", "Start at:", current.ToString()) { Owner = this };
        if (dlg.ShowDialog() == true && int.TryParse(dlg.Value, out var value) && value >= 0)
            Editor.SetListStartIndex(value);
    }

    private void TrackChangesToggle_Click(object sender, RoutedEventArgs e)
    {
        Editor.SetTrackChanges(TrackChangesToggle.IsChecked == true);
    }

    private void AcceptChanges_Click(object sender, RoutedEventArgs e) => Editor.AcceptAllChanges();

    private void RejectChanges_Click(object sender, RoutedEventArgs e)
    {
        if (Editor.IsTrackingChanges &&
            MessageBox.Show("Restore the document to the state when Track Changes was enabled?",
                "Reject All Changes", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            Editor.RejectAllChanges();
    }

    private void NewComment_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new TextInputWindow("New Comment", "Comment:", "") { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Value.Length > 0)
            Editor.AddComment(dlg.Value,
                _settings.DefaultAuthor.Length > 0 ? _settings.DefaultAuthor : null);
    }

    private void DeleteComment_Click(object sender, RoutedEventArgs e) => Editor.RemoveCommentAtCaret();
    private void PrevComment_Click(object sender, RoutedEventArgs e) => Editor.NavigateComment(false);
    private void NextComment_Click(object sender, RoutedEventArgs e) => Editor.NavigateComment(true);

    private void ShowComments_Click(object sender, RoutedEventArgs e)
    {
        var summary = Editor.CommentsSummary();
        MessageBox.Show(summary, "Comments", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void SpellingPane_Click(object sender, RoutedEventArgs e) => Editor.OpenReviewPane("spelling");
    private void GrammarPane_Click(object sender, RoutedEventArgs e) => Editor.OpenReviewPane("grammar");
    private void CommentsPane_Click(object sender, RoutedEventArgs e) => Editor.OpenReviewPane("comments");

    private void ExportComments_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export comment log",
            Filter = "Text file (*.txt)|*.txt",
            FileName = "comments.txt",
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, Editor.ExportCommentsLog());
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not export the comment log:\n{ex.Message}", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    private void TrackPane_Click(object sender, RoutedEventArgs e) => Editor.OpenReviewPane("track");
    private void Accessibility_Click(object sender, RoutedEventArgs e) => Editor.OpenReviewPane("access");
    private void ReadAloud_Click(object sender, RoutedEventArgs e) => Editor.ToggleReadAloud();
    private void MarkupToggle_Click(object sender, RoutedEventArgs e) =>
        Editor.SetTrackMarkupVisible(MarkupToggle.IsChecked == true);

    private void Compare_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Compare with document",
            Filter = "Documents (*.wforge;*.docx;*.rtf;*.txt;*.md)|*.wforge;*.docx;*.rtf;*.txt;*.md|WriterForge (*.wforge)|*.wforge|Word (*.docx)|*.docx|Markdown (*.md)|*.md",
        };
        if (dlg.ShowDialog(this) == true) Editor.CompareDocument(dlg.FileName);
    }
    private void ListStyle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && Enum.TryParse<TextMarkerStyle>(tag, out var style))
            Editor.SetListStyle(style);
    }
    private void ListLevelUp_Click(object sender, RoutedEventArgs e) => Editor.IncreaseListLevel();
    private void ListLevelDown_Click(object sender, RoutedEventArgs e) => Editor.DecreaseListLevel();
    private void IndentRight_Click(object sender, RoutedEventArgs e) => Editor.Indent(24);
    private void IndentLeft_Click(object sender, RoutedEventArgs e) => Editor.Indent(-24);

    private void ParagraphLauncher_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ParagraphDialogWindow(Editor) { Owner = this };
        dlg.ShowDialog();
    }

    private void FontLauncher_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new FontDialogWindow(Editor, _settings) { Owner = this };
        dlg.ShowDialog();
    }

    private void MoreUnderlines_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new FontDialogWindow(Editor, _settings) { Owner = this };
        dlg.ShowDialog();
    }

    /// <summary>Text-effects menu: toggle an OpenType feature on the selection.</summary>
    private void TextEffect_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string key }) return;
        var st = Editor.GetFontState();
        switch (key)
        {
            case "SmallCaps": Editor.SetSmallCaps(!st.SmallCaps); break;
            case "Ligatures": Editor.SetTypographyFeature("Ligatures", !st.Ligatures); break;
            case "Contextual": Editor.SetTypographyFeature("Contextual", !st.Contextual); break;
            case "SlashedZero": Editor.SetTypographyFeature("SlashedZero", !st.SlashedZero); break;
            case "Historical": Editor.SetTypographyFeature("Historical", !st.Historical); break;
            case "Fractions": Editor.SetTypographyFeature("Fractions", !st.Fractions); break;
        }
    }

    private void ClearFormatting_Click(object sender, RoutedEventArgs e) => Editor.ClearFormatting();
    private void FontColor_Click(object sender, RoutedEventArgs e) => Editor.ShowFontColorMenu(FontColorBtn);
    private void Highlight_Click(object sender, RoutedEventArgs e) => Editor.ShowHighlightMenu(HighlightBtn);

    private void ClipboardLauncher_Click(object sender, RoutedEventArgs e) =>
        Editor.ToggleClipboardPane();

    // ---------- Clipboard ----------
    private void PasteMain_Click(object sender, RoutedEventArgs e) => Editor.PasteKeepFormatting();
    private void PasteKeepFormatting_Click(object sender, RoutedEventArgs e) => Editor.PasteKeepFormatting();
    private void PasteKeepText_Click(object sender, RoutedEventArgs e) => Editor.PasteKeepText();
    private void PainterOnce_Click(object sender, RoutedEventArgs e) => Editor.FormatPainter(false);

    private void PainterLocked_Click(object sender, RoutedEventArgs e) => Editor.FormatPainter(true);

    // ---------- Font extras ----------
    private void Case_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && Enum.TryParse<EditorControl.TextCase>(tag, out var mode))
            Editor.ChangeTextCase(mode);
    }
    private void SizeUp_Click(object sender, RoutedEventArgs e) => Editor.AdjustFontSize(true);
    private void SizeDown_Click(object sender, RoutedEventArgs e) => Editor.AdjustFontSize(false);
    private void UnderlineStyle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag })
            Editor.SetUnderlineStyle(tag);
    }
    private void UnderlineColor_Click(object sender, RoutedEventArgs e) =>
        Editor.ShowUnderlineColorMenu(UnderlineMenuButton);

    // ---------- Paragraph extras ----------
    private void SortAsc_Click(object sender, RoutedEventArgs e) => Editor.SortParagraphs(true);
    private void SortDesc_Click(object sender, RoutedEventArgs e) => Editor.SortParagraphs(false);
    private void BorderPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag })
            Editor.SetParagraphBorder(tag);
    }
    private void SelectAll_Click(object sender, RoutedEventArgs e) => Editor.SelectAllText();

    private void GoTo_Click(object sender, RoutedEventArgs e) => Editor.ShowGoTo();

    private void SelectionPane_Click(object sender, RoutedEventArgs e) => Editor.ShowSelectionPane();

    /// <summary>Select → Select Objects: toggle the object-selection mode.</summary>
    private void SelectObjects_Click(object sender, RoutedEventArgs e) =>
        Editor.SetObjectSelectMode(!Editor.IsObjectSelectMode);

    private void AdvancedFind_Click(object sender, RoutedEventArgs e) => Editor.ShowFindReplace();

    // ---------- Font family box (system fonts + recents + type-to-filter) ----------

    private List<string> _allFonts = new();
    private bool _rebuildingFonts;

    private void InitFontBox()
    {
        RefreshFontList();
        RebuildFontItems("");
        // The editable part of an editable ComboBox is a TextBox named
        // PART_EditableTextBox once the template is applied.
        FontBox.Loaded += (_, _) =>
        {
            if (FontBox.Template?.FindName("PART_EditableTextBox", FontBox) is TextBox tb)
                tb.TextChanged += FontFilter_TextChanged;
        };
    }

    /// <summary>Rescan installed fonts (Options → Fonts → AutoUpdateFonts).</summary>
    private void RefreshFontList()
    {
        _allFonts = Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .Where(FontManager.IsFontEnabled)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void RebuildFontItems(string filter)
    {
        IEnumerable<string> items;
        if (string.IsNullOrWhiteSpace(filter))
        {
            var recents = _settings.RecentFonts
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(6)
                .ToList();
            items = recents.Concat(_allFonts.Where(f => !recents.Contains(f, StringComparer.OrdinalIgnoreCase)));
        }
        else
        {
            items = _settings.RecentFonts
                .Concat(_allFonts)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(f => f.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .Take(50);
        }
        _rebuildingFonts = true;
        try { FontBox.ItemsSource = items.ToList(); }
        finally { _rebuildingFonts = false; }
    }

    private void FontFilter_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncingRibbon || _rebuildingFonts) return;
        // Only filter while the dropdown text is being edited, not when the
        // selection is being synced from the editor state.
        if (FontBox.IsDropDownOpen || FontBox.IsKeyboardFocusWithin)
            RebuildFontItems(FontBox.Text ?? "");
    }

    private void RecordRecentFont(string name)
    {
        _settings.RecentFonts.RemoveAll(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase));
        _settings.RecentFonts.Insert(0, name);
        if (_settings.RecentFonts.Count > 6) _settings.RecentFonts.RemoveRange(6, _settings.RecentFonts.Count - 6);
        _settings.Save();
    }

    private void FontBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingRibbon || _rebuildingFonts || Editor is null) return;
        if (FontBox.SelectedItem is string name)
        {
            Editor.SetFontFamily(name);
            RecordRecentFont(name);
        }
    }

    private void FontBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_syncingRibbon || Editor is null) return;
        if (!string.IsNullOrWhiteSpace(FontBox.Text))
        {
            Editor.SetFontFamily(FontBox.Text.Trim());
            RecordRecentFont(FontBox.Text.Trim());
        }
    }

    private void SizeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingRibbon || Editor is null) return;
        if (SizeBox.SelectedItem is ComboBoxItem { Tag: string text } &&
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var size))
            Editor.SetFontSize(size);
    }

    private void SizeBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_syncingRibbon || Editor is null) return;
        if (double.TryParse(SizeBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var size) &&
            size is >= 1 and <= 1638)
            Editor.SetFontSize(size);
    }

    private void SpacingBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingRibbon || Editor is null) return;
        if (SpacingBox.SelectedItem is ComboBoxItem { Tag: string tag })
            Editor.SetLineSpacing(tag);
    }

    /// <summary>Commit a Layout-tab numeric box (indent/spacing, points) on Enter or focus loss.</summary>
    private void LayoutValue_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box) CommitLayoutValue(box);
    }

    private void LayoutValue_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box) CommitLayoutValue(box);
    }

    private void CommitLayoutValue(TextBox box)
    {
        if (Editor is null) return;
        var text = box.Text.Trim();
        switch (box.Name)
        {
            case "IndentLeftBox": Editor.SetIndentLeft(text); break;
            case "IndentRightBox": Editor.SetIndentRight(text); break;
            case "BeforeBox": Editor.SetSpaceBefore(text); break;
            case "AfterBox": Editor.SetSpaceAfter(text); break;
        }
    }

    // ---------- Title / dirty state ----------

    private void UpdateTitle()
    {
        // Stamp the source identity used by Office Clipboard entries.
        Editor.ClipboardSourceName = _filePath is null ? "Untitled" : Path.GetFileName(_filePath);
        Editor.ClipboardSourcePath = _filePath;
        if (_filePath is null)
        {
            Title = Editor.IsDirty ? "WriterForge *" : "WriterForge";
        }
        else
        {
            Title = $"{Path.GetFileName(_filePath)}{(Editor.IsDirty ? "*" : "")} — WriterForge";
        }
        RefreshBackstageInfo();
    }

    private bool ConfirmDiscard()
    {
        if (!Editor.IsDirty) return true;
        var result = MessageBox.Show(
            "Save changes to the current document?",
            "WriterForge",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);
        return result switch
        {
            MessageBoxResult.Yes => SaveWithDialog(),
            MessageBoxResult.No => true,
            _ => false,
        };
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!ConfirmDiscard())
        {
            e.Cancel = true;
            return;
        }
        base.OnClosing(e);
    }

    // ---------- File commands ----------

    private void NewDocument_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        // Ctrl+N / default New: built-in template plus the user's saved
        // design defaults (Design → Set as Default).
        if (!ConfirmDiscard()) return;
        Editor.NewDocument();
        Editor.ApplyDefaultDesign(_settings);
        _filePath = null;
        CloseBackstage();
        UpdateTitle();
    }

    /// <summary>Backstage New: pick a template first (Word's New backstage).</summary>
    private void NewFromTemplate_Click(object sender, RoutedEventArgs e)
    {
        var picker = new TemplatePickerWindow { Owner = this };
        if (picker.ShowDialog() != true || picker.SelectedPath is null) return;
        var pkg = TemplateService.TryLoad(picker.SelectedPath);
        if (pkg is null)
        {
            MessageBox.Show("Could not load that template.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        if (!ConfirmDiscard()) return;
        Editor.NewDocument(pkg);
        _filePath = null;
        CloseBackstage();
        UpdateTitle();
    }

    /// <summary>Backstage Save as Template: capture the document as a .forgedotm.</summary>
    private void About_Click(object sender, RoutedEventArgs e)
    {
        new AboutWindow { Owner = this }.ShowDialog();
    }

    private void SaveAsTemplate_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save as Template",
            Filter = "WriterForge template (*.forgedotm)|*.forgedotm",
            FileName = "My Template.forgedotm",
            InitialDirectory = TemplateService.TemplatesDir,
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var name = Path.GetFileNameWithoutExtension(dialog.FileName);
            var pkg = Editor.ExportTemplatePackage(name);
            pkg.Save(dialog.FileName);
            Editor.TemplatePath = dialog.FileName;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not save the template:\n{ex.Message}", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void VersionHistory_Click(object sender, RoutedEventArgs e)
    {
        if (_filePath is null ||
            !_filePath.EndsWith(".wforge", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show("Version history is available for saved .wforge documents.",
                "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new VersionHistoryWindow(_filePath) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.SelectedEntry is null) return;

        var bytes = WriterForge.Editor.Documents.WforgePackage.GetVersion(_filePath, dialog.SelectedEntry);
        if (bytes is null)
        {
            MessageBox.Show("That version could not be read.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (dialog.SelectedAction == VersionHistoryWindow.ActionRestore)
        {
            if (MessageBox.Show(
                    "Restore this version over the current file? The current file is backed up first.",
                    "Version History", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            try
            {
                BackupExisting(_filePath);
                File.WriteAllBytes(_filePath, bytes);
                Editor.LoadDocument(_filePath);
                CloseBackstage();
                UpdateTitle();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not restore the version:\n{ex.Message}", "WriterForge",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            return;
        }

        // Open copy: write the snapshot beside the document and load it.
        try
        {
            var stamp = Path.GetFileNameWithoutExtension(dialog.SelectedEntry);
            var dir = Path.GetDirectoryName(_filePath)!;
            var baseName = Path.GetFileNameWithoutExtension(_filePath);
            var copyPath = Path.Combine(dir, $"{baseName} (version {stamp}).wforge");
            File.WriteAllBytes(copyPath, bytes);
            Editor.LoadDocument(copyPath);
            _filePath = copyPath;
            RecordRecentFile(copyPath);
            CloseBackstage();
            UpdateTitle();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open the version copy:\n{ex.Message}", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenDocument_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (!ConfirmDiscard()) return;

        var dialog = new OpenFileDialog
        {
            Title = "Open Document",
            Filter = "WriterForge document (*.wforge)|*.wforge|Word document (*.docx)|*.docx|Rich Text (*.rtf)|*.rtf|Plain Text (*.txt)|*.txt|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            Editor.LoadDocument(dialog.FileName);
            _filePath = dialog.FileName;
            RecordRecentFile(dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open the file:\n{ex.Message}", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        CloseBackstage();
        UpdateTitle();
    }

    private void SaveDocument_Executed(object sender, ExecutedRoutedEventArgs e) => SaveDocument();

    private void SaveDocumentAs_Executed(object sender, ExecutedRoutedEventArgs e) => SaveWithDialog();

    private void SaveDocument()
    {
        if (_filePath is null)
        {
            SaveWithDialog();
            return;
        }
        try
        {
            if (_settings.BackupCopies) BackupExisting(_filePath);
            Editor.SaveDocument(_filePath);
            WritingStatsService.RecordSave(_filePath, Editor.WordCount);
            RecordRecentFile(_filePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not save the file:\n{ex.Message}", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        UpdateTitle();
    }

    private static void BackupExisting(string path)
    {
        if (!File.Exists(path)) return;
        File.Copy(path, path + ".bak", overwrite: true);
    }

    private void Autosave_Tick(object? sender, EventArgs e)
    {
        if (_filePath is null || !Editor.IsDirty) return;
        if (!_settings.EnableAutosave || !_settings.SaveRecoveryInformation) return;
        try
        {
            Editor.SaveDocument(_filePath);
            WritingStatsService.RecordSave(_filePath, Editor.WordCount);
            WriteRecoveryCopy();
            UpdateTitle();
        }
        catch
        {
            // Autosave failures are silent — the next tick will retry.
        }
    }

    /// <summary>
    /// Options → General → Check for updates: poll the GitHub releases feed and
    /// notify once when a release newer than the last check appears.
    /// </summary>
    private async Task CheckForAppUpdatesAsync()
    {
        if (!_settings.CheckForUpdates) return;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("WriterForge");
            var json = await http.GetStringAsync(
                "https://api.github.com/repos/stephenwhiteauthor-ux/Writer-Forge/releases/latest");
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var tag = doc.RootElement.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
            var published = doc.RootElement.TryGetProperty("published_at", out var p) &&
                p.TryGetDateTimeOffset(out var dto) ? dto : (DateTimeOffset?)null;
            var last = _settings.LastUpdateCheckUtc;
            _settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
            _settings.Save();
            if (tag is not null && published is not null && last is not null && published > last)
                MessageBox.Show($"WriterForge {tag} is available.\n\nYou are running an older build — download it from the project page.",
                    "Update available", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch { /* offline or rate-limited — update checks are best-effort */ }
    }

    /// <summary>Optional extra autorecover copy in the user-chosen folder.</summary>
    private void WriteRecoveryCopy()
    {
        var dir = _settings.RecoveryLocation;
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;
        try
        {
            var name = Path.GetFileNameWithoutExtension(_filePath);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Copy(_filePath, Path.Combine(dir, $"{name} - recovery {stamp}.wforge"), overwrite: true);
        }
        catch { /* recovery copy is best-effort */ }
    }

    private void ExportPdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export as PDF",
            Filter = "PDF document (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            FileName = _filePath is null ? "Untitled.pdf" : Path.GetFileNameWithoutExtension(_filePath) + ".pdf",
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            Editor.ExportPdf(dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not export the PDF:\n{ex.Message}", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExportTaggedPdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export as Tagged PDF (accessible)",
            Filter = "PDF document (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            FileName = _filePath is null ? "Untitled-tagged.pdf" : Path.GetFileNameWithoutExtension(_filePath) + "-tagged.pdf",
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            Editor.ExportTaggedPdf(dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not export the tagged PDF:\n{ex.Message}", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExportMarkdown_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export as Markdown",
            Filter = "Markdown (*.md)|*.md",
            DefaultExt = ".md",
            AddExtension = true,
            FileName = _filePath is null ? "Untitled.md" : Path.GetFileNameWithoutExtension(_filePath) + ".md",
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, Editor.ExportMarkdown());
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not export the file:\n{ex.Message}", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private bool SaveWithDialog()
    {
        // Options → Save: default format + location.
        var (defExt, defFilter) = _settings.DefaultSaveFormat?.ToLowerInvariant() switch
        {
            "docx" => (".docx", "Word document (*.docx)|*.docx"),
            "rtf" => (".rtf", "Rich Text (*.rtf)|*.rtf"),
            "txt" => (".txt", "Plain Text (*.txt)|*.txt"),
            "md" or "markdown" => (".md", "Markdown (*.md)|*.md"),
            _ => (".wforge", "WriterForge document (*.wforge)|*.wforge"),
        };
        var dialog = new SaveFileDialog
        {
            Title = "Save Document",
            Filter = "WriterForge document (*.wforge)|*.wforge|Word document (*.docx)|*.docx|Markdown (*.md)|*.md|Rich Text (*.rtf)|*.rtf|Plain Text (*.txt)|*.txt",
            DefaultExt = defExt,
            AddExtension = true,
            FileName = _filePath is null ? "Untitled" + defExt : Path.GetFileName(_filePath),
        };
        if (!string.IsNullOrWhiteSpace(_settings.DefaultSaveLocation) &&
            Directory.Exists(_settings.DefaultSaveLocation))
            dialog.InitialDirectory = _settings.DefaultSaveLocation;
        if (dialog.ShowDialog(this) != true) return false;

        try
        {
            Editor.SaveDocument(dialog.FileName);
            _filePath = dialog.FileName;
            WritingStatsService.RecordSave(_filePath, Editor.WordCount);
            RecordRecentFile(dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not save the file:\n{ex.Message}", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        UpdateTitle();
        return true;
    }

    // ---------- Insert ----------

    // ---------- Table grid picker ----------

    private const int PickerCols = 10;
    private const int PickerRows = 8;
    private int _pickRows;
    private int _pickCols;

    // ---------- Insert tab ----------
    private void CoverPage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string kind })
            Editor.InsertCoverPage(kind);
    }
    private void BlankPage_Click(object sender, RoutedEventArgs e) => Editor.InsertBlankPage();
    private void PageBreak_Click(object sender, RoutedEventArgs e) => Editor.InsertPageBreak();
    private void TablePicker_Click(object sender, RoutedEventArgs e)
    {
        BuildTablePicker();
        TablePickerPopup.IsOpen = true;
    }
    private void InsertTableDialog_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new InsertTableWindow { Owner = this };
        if (dlg.ShowDialog() == true)
            Editor.InsertTable(dlg.Rows, dlg.Columns);
    }
    private void ConvertTable_Click(object sender, RoutedEventArgs e) => Editor.ConvertSelectionToTable();
    private void Hyperlink_Click(object sender, RoutedEventArgs e)
    {
        var urlDlg = new TextInputWindow("Insert Hyperlink", "Address (e.g. https://example.com):") { Owner = this };
        if (urlDlg.ShowDialog() != true) return;
        var textDlg = new TextInputWindow("Insert Hyperlink", "Text to display (leave empty for the address):", urlDlg.Value)
        { Owner = this };
        textDlg.ShowDialog();
        Editor.InsertHyperlink(urlDlg.Value, textDlg.Value);
    }
    private void Bookmark_Click(object sender, RoutedEventArgs e) =>
        new BookmarkWindow(Editor) { Owner = this }.ShowDialog();
    private void EditHeader_Click(object sender, RoutedEventArgs e)
    {
        PrintLayoutToggle.IsChecked = true;
        MessageBox.Show(this, "Click the header text at the top of any page to edit it.",
            "Header", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    private void EditFooter_Click(object sender, RoutedEventArgs e)
    {
        PrintLayoutToggle.IsChecked = true;
        MessageBox.Show(this, "Click the footer text at the bottom of any page to edit it (the page-number part stays automatic).",
            "Footer", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    private void HeaderOptions_Click(object sender, RoutedEventArgs e) =>
        ShowHeaderFooterDialog(isHeader: true);

    private void FooterOptions_Click(object sender, RoutedEventArgs e) =>
        ShowHeaderFooterDialog(isHeader: false);

    private void ShowHeaderFooterDialog(bool isHeader)
    {
        PrintLayoutToggle.IsChecked = true;
        var dialog = new HeaderFooterWindow(isHeader, Editor.Metadata) { Owner = this };
        if (dialog.ShowDialog() == true)
            Editor.HeaderFooterChanged();
    }

    private void RemoveHeader_Click(object sender, RoutedEventArgs e) => Editor.RemoveHeaderFooter(true);
    private void RemoveFooter_Click(object sender, RoutedEventArgs e) => Editor.RemoveHeaderFooter(false);
    private void DateTime_Click(object sender, RoutedEventArgs e)
    {
        var fmt = sender is MenuItem { Tag: string t } ? t : "D";
        Editor.InsertTextAtCaret(DateTime.Now.ToString(fmt));
    }
    private void TextFromFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Text files (*.txt;*.md;*.csv)|*.txt;*.md;*.csv|All files (*.*)|*.*",
            Title = "Insert Text from File",
        };
        if (dlg.ShowDialog(this) != true) return;
        try { Editor.InsertTextAtCaret(File.ReadAllText(dlg.FileName)); }
        catch { /* unreadable file */ }
    }
    private void Symbol_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SymbolPickerWindow { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Selected is { } sym)
            Editor.InsertTextAtCaret(sym);
    }

    // ---------- Design tab ----------

    private static MenuItem DesignItem(object header, object? tag, RoutedEventHandler? handler, bool enabled = true)
    {
        var item = new MenuItem { Header = header, Tag = tag, IsEnabled = enabled };
        if (handler is not null) item.Click += handler;
        return item;
    }

    private void BuildDesignMenus()
    {
        ThemesMenu.Items.Clear();
        foreach (var t in ThemeService.Themes)
            ThemesMenu.Items.Add(DesignItem($"{t.Name}   ({t.HeadingFont} / {t.BodyFont})", t.Name, ThemeMenuItem_Click));
        ThemesMenu.Items.Add(new Separator());
        ThemesMenu.Items.Add(DesignItem("Reset to Theme from Template", null, null, false));
        ThemesMenu.Items.Add(DesignItem("Browse for Themes...", null, null, false));
        ThemesMenu.Items.Add(DesignItem("Save Current Theme...", null, null, false));

        StyleSetMenu.Items.Clear();
        foreach (var s in ThemeService.StyleSets)
            StyleSetMenu.Items.Add(DesignItem(s, s, StyleSetMenuItem_Click));
        StyleSetMenu.Items.Add(new Separator());
        StyleSetMenu.Items.Add(DesignItem("Reset to Default Style Set", "Basic (Simple)", StyleSetMenuItem_Click));
        StyleSetMenu.Items.Add(DesignItem("Save as a New Style Set...", null, null, false));

        ColorsMenu.Items.Clear();
        foreach (var p in ThemeService.Palettes)
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(new System.Windows.Shapes.Rectangle
            {
                Width = 12, Height = 12, Margin = new Thickness(0, 0, 6, 0),
                Fill = ThemeService.ParseColor(p.Accent) ?? Brushes.Gray,
                VerticalAlignment = VerticalAlignment.Center,
            });
            header.Children.Add(new TextBlock { Text = p.Name, VerticalAlignment = VerticalAlignment.Center });
            ColorsMenu.Items.Add(DesignItem(header, p.Accent, PaletteMenuItem_Click));
        }
        ColorsMenu.Items.Add(new Separator());
        ColorsMenu.Items.Add(DesignItem("Customize Colors...", null, null, false));

        FontsMenu.Items.Clear();
        foreach (var f in ThemeService.FontPairs)
            FontsMenu.Items.Add(DesignItem($"{f.Heading}  /  {f.Body}", f, FontPairMenuItem_Click));
        FontsMenu.Items.Add(new Separator());
        FontsMenu.Items.Add(DesignItem("Customize Fonts...", null, null, false));

        SpacingMenu.Items.Clear();
        foreach (var s in ThemeService.SpacingPresets)
            SpacingMenu.Items.Add(DesignItem(s.Name, s.Name, SpacingMenuItem_Click));
        SpacingMenu.Items.Add(new Separator());
        SpacingMenu.Items.Add(DesignItem("Custom Paragraph Spacing...", null, null, false));

        WatermarkMenu.Items.Clear();
        foreach (var w in ThemeService.WatermarkPresets)
            WatermarkMenu.Items.Add(DesignItem(w, w, WatermarkPreset_Click));
        WatermarkMenu.Items.Add(new Separator());
        WatermarkMenu.Items.Add(DesignItem("Custom Watermark...", null, WatermarkCustom_Click));
        WatermarkMenu.Items.Add(DesignItem("Remove Watermark", null, WatermarkRemove_Click));

        PageColorMenu.Items.Clear();
        PageColorMenu.Items.Add(DesignItem("No Color", "#FFFFFF", PageColorMenuItem_Click));
        PageColorMenu.Items.Add(new Separator());
        var pageColors = new (string Name, string Hex)[]
        {
            ("White", "#FFFFFF"), ("Light Gray", "#F2F2F2"), ("Gray", "#D9D9D9"),
            ("Navy", "#1F3864"), ("Blue", "#2E75B6"), ("Teal", "#0E6655"),
            ("Green", "#375623"), ("Olive", "#BF8F00"), ("Orange", "#C55A11"),
            ("Red", "#C00000"), ("Maroon", "#9E1B32"), ("Purple", "#7030A0"),
            ("Cream", "#FFF2CC"), ("Yellow", "#FFEB9C"),
        };
        foreach (var (name, hex) in pageColors)
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(new System.Windows.Shapes.Rectangle
            {
                Width = 12, Height = 12, Margin = new Thickness(0, 0, 6, 0),
                Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),
                Stroke = Brushes.LightGray, StrokeThickness = 0.5,
                VerticalAlignment = VerticalAlignment.Center,
            });
            header.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            PageColorMenu.Items.Add(DesignItem(header, hex, PageColorMenuItem_Click));
        }
        PageColorMenu.Items.Add(new Separator());
        PageColorMenu.Items.Add(DesignItem("Custom Color...", null, PageColorCustom_Click));

        PageBorderMenu.Items.Clear();
        var borders = new (string Name, string Spec)[]
        {
            ("None", ""),
            ("Box — black 1 pt", "#000000|1|single"),
            ("Box — black 3 pt", "#000000|3|single"),
            ("Box — blue double", "#2E75B6|2.5|double"),
            ("Box — gray dashed", "#7F7F7F|1|dashed"),
            ("Box — red", "#C00000|1.5|single"),
        };
        foreach (var (name, spec) in borders)
            PageBorderMenu.Items.Add(DesignItem(name, spec, PageBorderMenuItem_Click));
        PageBorderMenu.Items.Add(new Separator());
        PageBorderMenu.Items.Add(DesignItem("Custom Border...", null, PageBorderCustom_Click));
    }

    private void ThemeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is string name) Editor.ApplyTheme(name);
    }
    private void StyleSetMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is string name) Editor.ApplyStyleSet(name);
    }
    private void PaletteMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is string hex) Editor.SetAccentColor(hex);
    }
    private void FontPairMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is ThemeService.FontPairSpec f) Editor.SetThemeFonts(f.Heading, f.Body);
    }
    private void SpacingMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is string name) Editor.ApplySpacingPreset(name);
    }
    private void WatermarkPreset_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is string text) Editor.SetWatermark(text);
    }
    private void WatermarkCustom_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new WatermarkWindow { Owner = this };
        if (dlg.ShowDialog() == true)
            Editor.SetWatermark(dlg.Text, dlg.Font, dlg.Size, dlg.Color, dlg.Diagonal);
    }
    private void WatermarkRemove_Click(object sender, RoutedEventArgs e) => Editor.SetWatermark(null);
    private void PageColorMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var hex = ((MenuItem)sender).Tag as string;
        Editor.SetPageColor(hex is "#FFFFFF" ? null : hex);
    }
    private void PageColorCustom_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new TextInputWindow("Page Color", "Enter a hex color (e.g. #FFF2CC):") { Owner = this };
        if (dlg.ShowDialog() == true) Editor.SetPageColor(dlg.Value);
    }
    private void PageBorderMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var spec = ((MenuItem)sender).Tag as string ?? "";
        if (spec.Length == 0) { Editor.SetPageBorder(null); return; }
        var parts = spec.Split('|');
        var w = parts.Length > 1 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var pw) ? pw : 1;
        Editor.SetPageBorder(parts[0], w, parts.Length > 2 ? parts[2] : "single");
    }
    private void PageBorderCustom_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new TextInputWindow("Page Border",
            "Spec: #RRGGBB width_pt style — style: single | double | dashed (e.g. #2E75B6 2 double)",
            "#000000 1 single") { Owner = this };
        if (dlg.ShowDialog() != true) return;
        var parts = dlg.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;
        var color = parts[0];
        var width = parts.Length > 1 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var w) ? w : 1;
        var style = parts.Length > 2 ? parts[2] : "single";
        Editor.SetPageBorder(color, width, style);
    }
    private void SetDesignDefault_Click(object sender, RoutedEventArgs e)
    {
        Editor.SaveDesignAsDefault(_settings);
        MessageBox.Show(this, "This design will be used for new documents.", "Default design saved",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---------- Layout tab ----------

    private void BuildLayoutMenus()
    {
        MarginMenu.Items.Clear();
        foreach (var m in EditorControl.MarginPresets)
            MarginMenu.Items.Add(DesignItem($"{m.Name}   ({m.T:0.##}\" T/B, {m.L:0.##}\" L/R)", m.Name, MarginMenuItem_Click));
        MarginMenu.Items.Add(new Separator());
        MarginMenu.Items.Add(DesignItem("Custom Margins...", null, null, false));

        OrientationMenu.Items.Clear();
        OrientationMenu.Items.Add(DesignItem("Portrait", "portrait", OrientationMenuItem_Click));
        OrientationMenu.Items.Add(DesignItem("Landscape", "landscape", OrientationMenuItem_Click));

        SizeMenu.Items.Clear();
        foreach (var p in EditorControl.PageSizePresets)
            SizeMenu.Items.Add(DesignItem(p.Label, p.Key, SizeMenuItem_Click));
        SizeMenu.Items.Add(new Separator());
        SizeMenu.Items.Add(DesignItem("More Paper Sizes...", null, null, false));

        BreaksMenu.Items.Clear();
        BreaksMenu.Items.Add(DesignItem("Page", null, BreaksPage_Click));
        BreaksMenu.Items.Add(new Separator());
        BreaksMenu.Items.Add(DesignItem("Column", null, null, false));
        BreaksMenu.Items.Add(DesignItem("Text Wrapping", null, null, false));
        BreaksMenu.Items.Add(new Separator());
        BreaksMenu.Items.Add(DesignItem("Next Page (section)", "nextPage", SectionBreak_Click));
        BreaksMenu.Items.Add(DesignItem("Continuous (section)", "continuous", SectionBreak_Click));
        BreaksMenu.Items.Add(DesignItem("Even Page (section)", "evenPage", SectionBreak_Click));
        BreaksMenu.Items.Add(DesignItem("Odd Page (section)", "oddPage", SectionBreak_Click));

        ColumnsMenu.Items.Clear();
        ColumnsMenu.Items.Add(DesignItem("One", 1, ColumnsMenuItem_Click));
        ColumnsMenu.Items.Add(DesignItem("Two", 2, ColumnsMenuItem_Click));
        ColumnsMenu.Items.Add(DesignItem("Three", 3, ColumnsMenuItem_Click));
        ColumnsMenu.Items.Add(DesignItem("Four", 4, ColumnsMenuItem_Click));
        ColumnsMenu.Items.Add(new Separator());
        ColumnsMenu.Items.Add(DesignItem("Line between columns", "rule", ColumnsRule_Click));
        ColumnsMenu.Items.Add(DesignItem("More Columns...", null, ColumnsMore_Click));
    }

    private void ColumnsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: int n }) Editor.SetColumns(n);
    }

    private void ColumnsRule_Click(object sender, RoutedEventArgs e)
    {
        var (count, rule) = Editor.GetColumnsState();
        Editor.SetColumns(Math.Max(1, count), rule: !rule);
    }

    private void ColumnsMore_Click(object sender, RoutedEventArgs e)
    {
        var (count, rule) = Editor.GetColumnsState();
        var dlg = new ColumnsWindow(count, rule) { Owner = this };
        if (dlg.ShowDialog() == true)
            Editor.SetColumns(dlg.ColumnCount, dlg.DrawRule);
    }

    private void SectionBreak_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string type }) Editor.InsertSectionBreak(type);
    }

    private void MarginMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is string name) Editor.ApplyMarginPreset(name);
    }
    private void OrientationMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is string o) Editor.SetOrientation(o == "landscape");
    }
    private void SizeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is string key) Editor.SetPageSizePreset(key);
    }
    private void BreaksPage_Click(object sender, RoutedEventArgs e) => Editor.InsertPageBreak();

    private void LineNumbers_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item)
            Editor.SetLineNumbering(item.Tag as string);
    }

    private void PageNumber_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item && item.Tag is string pos)
            Editor.SetPageNumber(pos, Editor.Metadata.PageNumberFormat ?? "decimal");
    }

    private void PageNumberFormat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item && item.Tag is string fmt)
            Editor.SetPageNumber(Editor.Metadata.PageNumberPosition, fmt);
    }

    private void PageNumberRemove_Click(object sender, RoutedEventArgs e)
    {
        Editor.SetPageNumber(null);
    }

    private void DifferentOddEven_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item)
            Editor.SetHeaderFooterVariants(item.IsChecked, Editor.Metadata.DifferentFirstPage);
    }

    private void DifferentFirstPage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item)
            Editor.SetHeaderFooterVariants(Editor.Metadata.DifferentOddEven, item.IsChecked);
    }

    private void InsertTableButton_Click(object sender, RoutedEventArgs e)
    {
        BuildTablePicker();
        TablePickerPopup.IsOpen = true;
    }

    private void BuildTablePicker()
    {
        PickerGrid.Children.Clear();
        _pickRows = 0;
        _pickCols = 0;
        for (var r = 1; r <= PickerRows; r++)
        for (var c = 1; c <= PickerCols; c++)
        {
            var cell = new Button
            {
                Width = 20,
                Height = 20,
                Margin = new Thickness(1),
                Padding = new Thickness(0),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xBB, 0xBB, 0xBB)),
                BorderThickness = new Thickness(0.5),
                Background = Brushes.White,
                Tag = (r, c),
                Cursor = Cursors.Hand,
            };
            cell.MouseEnter += PickerCell_Enter;
            cell.Click += PickerCell_Click;
            PickerGrid.Children.Add(cell);
        }
        PickerLabel.Text = "Insert Table";
    }

    private static bool TryGetCell(Button b, out int rows, out int cols)
    {
        rows = cols = 0;
        if (b.Tag is ValueTuple<int, int> t)
        {
            rows = t.Item1;
            cols = t.Item2;
            return true;
        }
        return false;
    }

    private void PickerCell_Enter(object sender, MouseEventArgs e)
    {
        if (sender is Button b && TryGetCell(b, out var r, out var c))
        {
            _pickRows = r;
            _pickCols = c;
        }
        PickerLabel.Text = $"{_pickRows} × {_pickCols} Table";
        foreach (var child in PickerGrid.Children)
        {
            if (child is Button cb && TryGetCell(cb, out var cr, out var cc))
            {
                var on = cr <= _pickRows && cc <= _pickCols;
                cb.Background = on
                    ? new SolidColorBrush(Color.FromRgb(0x2B, 0x6C, 0xB0))
                    : Brushes.White;
                cb.BorderBrush = on ? Brushes.Transparent : new SolidColorBrush(Color.FromRgb(0xBB, 0xBB, 0xBB));
            }
        }
    }

    private void PickerCell_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && TryGetCell(b, out var r, out var c))
            Editor.InsertTable(r, c);
        TablePickerPopup.IsOpen = false;
    }

    private void InsertImage_Click(object sender, RoutedEventArgs e) => Editor.PromptInsertImage();

    private void TableOp(bool ok)
    {
        if (!ok)
            MessageBox.Show("Place the caret inside a table first.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void InsertRowBelow_Click(object sender, RoutedEventArgs e) => TableOp(Editor.InsertTableRow(below: true));
    private void InsertRowAbove_Click(object sender, RoutedEventArgs e) => TableOp(Editor.InsertTableRow(below: false));
    private void InsertColRight_Click(object sender, RoutedEventArgs e) => TableOp(Editor.InsertTableColumn(right: true));
    private void InsertColLeft_Click(object sender, RoutedEventArgs e) => TableOp(Editor.InsertTableColumn(right: false));
    private void DeleteRow_Click(object sender, RoutedEventArgs e) => TableOp(Editor.DeleteTableRow());
    private void DeleteColumn_Click(object sender, RoutedEventArgs e) => TableOp(Editor.DeleteTableColumn());
    private void DeleteTable_Click(object sender, RoutedEventArgs e) => TableOp(Editor.DeleteTable());
    private void MergeCells_Click(object sender, RoutedEventArgs e) => TableOp(Editor.MergeCells());
    private void BandedRows_Click(object sender, RoutedEventArgs e)
    {
        var on = Editor.ToggleTableBanding();
        _syncingRibbon = true;
        try { BandedRowsToggle.IsChecked = on; } finally { _syncingRibbon = false; }
    }
    private void SplitCells_Click(object sender, RoutedEventArgs e) => TableOp(Editor.SplitCells());

    private void InsertToc_Click(object sender, RoutedEventArgs e)
    {
        var kind = (sender as MenuItem)?.Tag as string ?? "toc";
        var count = Editor.InsertToc(kind);
        if (count == 0 && kind != "manual")
            MessageBox.Show("No headings found. Apply Heading 1–3 styles first.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---------- Find / Replace ----------

    /// <summary>Find main button: open the navigation pane focused on search.</summary>
    private void FindMain_Click(object sender, RoutedEventArgs e) => Editor.ShowNavigationPane();

    private void Find_Executed(object sender, ExecutedRoutedEventArgs e) => Editor.ShowNavigationPane();

    private void Replace_Executed(object sender, ExecutedRoutedEventArgs e) => Editor.ShowFindReplace();

    private void GoTo_Executed(object sender, ExecutedRoutedEventArgs e) => GoTo_Click(sender, e);

    // ---------- Tools ----------

    private void Statistics_Click(object sender, RoutedEventArgs e) => Editor.ShowStatistics();

    private void MacroRecorder_Click(object sender, RoutedEventArgs e)
    {
        new MacroRecorderWindow(Editor) { Owner = this }.ShowDialog();
    }

    private void Analysis_Click(object sender, RoutedEventArgs e)
    {
        new WritingAnalysisWindow(Editor, _settings) { Owner = this }.ShowDialog();
    }

    private void Progress_Click(object sender, RoutedEventArgs e)
    {
        new ProjectStatsWindow { Owner = this }.ShowDialog();
    }

    private void PageCount_Click(object sender, RoutedEventArgs e) =>
        MessageBox.Show(Editor.GetPaginationDebug(), "Pagination", MessageBoxButton.OK, MessageBoxImage.Information);

    private void DraftToggle_Click(object sender, RoutedEventArgs e)
    {
        if (DraftToggle.IsChecked != true) return;
        PrintLayoutToggle.IsChecked = false;
        ReadModeToggle.IsChecked = false;
        OutlineToggle.IsChecked = false;
        WebLayoutToggle.IsChecked = false;
        MainRibbon.Visibility = Visibility.Visible;
        Editor.SetPageView(false);
        Editor.SetOutlineView(false);
        Editor.SetWebLayout(false);
    }

    private void PrintLayoutToggle_Click(object sender, RoutedEventArgs e)
    {
        var on = PrintLayoutToggle.IsChecked == true;
        if (on)
        {
            DraftToggle.IsChecked = false;
            OutlineToggle.IsChecked = false;
            WebLayoutToggle.IsChecked = false;
            Editor.SetOutlineView(false);
            Editor.SetWebLayout(false);
        }
        Editor.SetPageView(on);
        if (!on && ReadModeToggle.IsChecked == true)
        {
            ReadModeToggle.IsChecked = false;
            MainRibbon.Visibility = Visibility.Visible;
        }
    }

    private void ReadModeToggle_Click(object sender, RoutedEventArgs e)
    {
        var on = ReadModeToggle.IsChecked == true;
        MainRibbon.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (on)
        {
            DraftToggle.IsChecked = false;
            OutlineToggle.IsChecked = false;
            WebLayoutToggle.IsChecked = false;
            Editor.SetOutlineView(false);
            Editor.SetWebLayout(false);
        }
        Editor.SetPageView(on);
        PrintLayoutToggle.IsChecked = on;
    }

    private void OutlineToggle_Click(object sender, RoutedEventArgs e)
    {
        var on = OutlineToggle.IsChecked == true;
        if (on)
        {
            DraftToggle.IsChecked = false;
            PrintLayoutToggle.IsChecked = false;
            ReadModeToggle.IsChecked = false;
            WebLayoutToggle.IsChecked = false;
            MainRibbon.Visibility = Visibility.Visible;
            Editor.SetPageView(false);
            Editor.SetWebLayout(false);
        }
        Editor.SetOutlineView(on);
    }

    private void NavPaneToggle_Click(object sender, RoutedEventArgs e) =>
        Editor.SetNavigationPane(NavCheck.IsChecked == true);

    private void RulerToggle_Click(object sender, RoutedEventArgs e) =>
        Editor.SetRuler(RulerCheck.IsChecked == true);

    private void GridlinesToggle_Click(object sender, RoutedEventArgs e) =>
        Editor.SetGridlines(GridCheck.IsChecked == true);

    // ---------- View tab: web layout, immersive, page movement, zoom, window ----------

    private void WebLayoutToggle_Click(object sender, RoutedEventArgs e)
    {
        var on = WebLayoutToggle.IsChecked == true;
        if (on)
        {
            DraftToggle.IsChecked = false;
            PrintLayoutToggle.IsChecked = false;
            ReadModeToggle.IsChecked = false;
            OutlineToggle.IsChecked = false;
            Editor.SetPageView(false);
            Editor.SetOutlineView(false);
        }
        Editor.SetWebLayout(on);
    }

    private void ImmersiveReader_Click(object sender, RoutedEventArgs e)
    {
        if (Editor.DocumentSurface.Document is { } doc)
            new ImmersiveReaderWindow(doc) { Owner = this }.Show();
    }

    private void VerticalToggle_Click(object sender, RoutedEventArgs e)
    {
        if (VerticalToggle.IsChecked == true) SideToggle.IsChecked = false;
        Editor.SetSidewaysPaging(false);
    }

    private void SideToggle_Click(object sender, RoutedEventArgs e)
    {
        var on = SideToggle.IsChecked == true;
        if (on) VerticalToggle.IsChecked = false;
        Editor.SetSidewaysPaging(on);
    }

    private void ZoomPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } &&
            double.TryParse(tag, System.Globalization.NumberStyles.Float,
                CultureInfo.InvariantCulture, out var z))
            Editor.SetZoom(z);
    }

    private void ZoomFit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string mode }) Editor.ZoomToFit(mode);
    }

    private void ZoomCustom_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ZoomWindow(Editor.Zoom) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            if (dlg.FitMode is { } mode) Editor.ZoomToFit(mode);
            else Editor.SetZoom(dlg.Percent);
        }
    }

    private void Zoom100_Click(object sender, RoutedEventArgs e) => Editor.SetZoom(1.0);
    private void OnePage_Click(object sender, RoutedEventArgs e) => Editor.ZoomToFit("onePage");
    private void TwoPages_Click(object sender, RoutedEventArgs e) => Editor.ZoomToFit("twoPages");
    private void PageWidth_Click(object sender, RoutedEventArgs e) => Editor.ZoomToFit("pageWidth");

    // ---------- Focus mode ----------

    private bool _focusMode;
    private DispatcherTimer? _focusPeekTimer;

    private void FocusToggle_Click(object sender, RoutedEventArgs e) =>
        SetFocusMode(FocusToggle.IsChecked == true);

    private void SetFocusMode(bool on)
    {
        _focusMode = on;
        FocusToggle.IsChecked = on;
        MainRibbon.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        Editor.SetFocusMode(on);
        Background = on
            ? new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B))
            : SystemColors.WindowBrush;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _focusMode)
        {
            SetFocusMode(false);
            e.Handled = true;
        }
        // Ctrl+\ (formula-bar toggle) was retired with the old math engine.
    }

    private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_focusMode) return;
        if (e.GetPosition(this).Y < 6)
        {
            // Peek: reveal the ribbon briefly while the pointer hugs the top edge.
            MainRibbon.Visibility = Visibility.Visible;
            _focusPeekTimer?.Stop();
            _focusPeekTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
            _focusPeekTimer.Tick -= FocusPeekTimer_Tick;
            _focusPeekTimer.Tick += FocusPeekTimer_Tick;
            _focusPeekTimer.Start();
        }
    }

    private void FocusPeekTimer_Tick(object? sender, EventArgs e)
    {
        _focusPeekTimer?.Stop();
        if (_focusMode) MainRibbon.Visibility = Visibility.Collapsed;
    }

    // ---------- Window group ----------

    public void LoadInitialDocument(string? path)
    {
        _filePath = path;
        if (path is not null && File.Exists(path)) Editor.LoadDocument(path);
        UpdateTitle();
    }

    private void NewWindow_Click(object sender, RoutedEventArgs e)
    {
        var w = new MainWindow();
        w.LoadInitialDocument(_filePath);
        w.Show();
    }

    private void ArrangeAll_Click(object sender, RoutedEventArgs e)
    {
        var windows = Application.Current.Windows.OfType<MainWindow>().ToList();
        var offset = 0;
        foreach (var w in windows)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = 40 + offset;
            w.Top = 40 + offset;
            w.Width = Math.Max(640, (SystemParameters.WorkArea.Width - 120) / Math.Max(1, windows.Count) - offset);
            w.Height = SystemParameters.WorkArea.Height - 120;
            offset += 28;
        }
    }

    private void PopulateSwitchWindows()
    {
        SwitchWindowsMenu.Items.Clear();
        var windows = Application.Current.Windows.OfType<MainWindow>().ToList();
        foreach (var w in windows)
        {
            var item = new MenuItem
            {
                Header = $"{w.Title.Replace(" — WriterForge", "")}   {(ReferenceEquals(w, this) ? "✓" : "")}",
                Tag = w,
            };
            item.Click += (_, _) => { w.Activate(); };
            SwitchWindowsMenu.Items.Add(item);
        }
    }

    private void InsertFootnote_Click(object sender, RoutedEventArgs e) => Editor.InsertFootnote();
    private void InsertEndnote_Click(object sender, RoutedEventArgs e) => Editor.InsertFootnote(endnote: true);

    private void DeleteNote_Click(object sender, RoutedEventArgs e)
    {
        if (!Editor.DeleteFootnoteAtCaret())
            MessageBox.Show("Place the caret on a footnote marker or inside a note.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ConvertNotes_Click(object sender, RoutedEventArgs e) => Editor.ConvertNotes();
    private void RenumberNotes_Click(object sender, RoutedEventArgs e) => Editor.RenumberFootnotes();

    // ---------- References tab ----------

    private void BuildReferencesMenus()
    {
        TocMenu.Items.Clear();
        TocMenu.Items.Add(DesignItem("Automatic Table 1 (Contents)", "contents", InsertToc_Click));
        TocMenu.Items.Add(DesignItem("Automatic Table 2 (Table of Contents)", "toc", InsertToc_Click));
        TocMenu.Items.Add(DesignItem("Manual Table", "manual", InsertToc_Click));
        TocMenu.Items.Add(new Separator());
        TocMenu.Items.Add(DesignItem("Custom Table of Contents...", null, null, false));
        TocMenu.Items.Add(DesignItem("Remove Table of Contents", null, RemoveToc_Click));
        TocMenu.Items.Add(DesignItem("Save Selection to TOC Gallery...", null, null, false));

        CitationMenu.Items.Clear();
        var sources = Editor.GetSources();
        if (sources.Count == 0)
        {
            CitationMenu.Items.Add(DesignItem("(no sources — use Manage Sources)", null, null, false));
        }
        else
        {
            foreach (var s in sources)
                CitationMenu.Items.Add(DesignItem($"{s.Author} ({s.Year ?? "n.d."}) — {s.Title}", s.Tag, CitationMenuItem_Click));
        }
        CitationMenu.Items.Add(new Separator());
        CitationMenu.Items.Add(DesignItem("Add New Source...", null, ManageSources_Click));
        CitationMenu.Items.Add(DesignItem("Add New Placeholder...", null, PlaceholderCitation_Click));

        BibStyleMenu.Items.Clear();
        foreach (var style in CitationService.Styles)
            BibStyleMenu.Items.Add(DesignItem(style, style, BibStyleMenuItem_Click));

        BibliographyMenu.Items.Clear();
        BibliographyMenu.Items.Add(DesignItem("Bibliography", "bibliography", BibliographyMenuItem_Click));
        BibliographyMenu.Items.Add(DesignItem("References", "references", BibliographyMenuItem_Click));
        BibliographyMenu.Items.Add(DesignItem("Works Cited", "workscited", BibliographyMenuItem_Click));
        BibliographyMenu.Items.Add(new Separator());
        BibliographyMenu.Items.Add(DesignItem("Insert Bibliography (no heading)", "plain", BibliographyMenuItem_Click));
    }

    private void TocLevel0_Click(object sender, RoutedEventArgs e) => Editor.SetParagraphTocLevel(0);
    private void TocLevel1_Click(object sender, RoutedEventArgs e) => Editor.SetParagraphTocLevel(1);
    private void TocLevel2_Click(object sender, RoutedEventArgs e) => Editor.SetParagraphTocLevel(2);
    private void TocLevel3_Click(object sender, RoutedEventArgs e) => Editor.SetParagraphTocLevel(3);

    private void UpdateToc_Click(object sender, RoutedEventArgs e)
    {
        if (!Editor.UpdateToc())
            MessageBox.Show("No table of contents found. Insert one first.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    private void RemoveToc_Click(object sender, RoutedEventArgs e) => Editor.RemoveToc();

    private void NextFootnote_Click(object sender, RoutedEventArgs e) => Editor.GotoNote(endnote: false, forward: true);
    private void PrevFootnote_Click(object sender, RoutedEventArgs e) => Editor.GotoNote(endnote: false, forward: false);
    private void NextEndnote_Click(object sender, RoutedEventArgs e) => Editor.GotoNote(endnote: true, forward: true);
    private void PrevEndnote_Click(object sender, RoutedEventArgs e) => Editor.GotoNote(endnote: true, forward: false);
    private void ShowNotes_Click(object sender, RoutedEventArgs e) => Editor.ShowNotes();

    private void CitationMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is string tag) Editor.InsertCitation(tag);
    }
    private void PlaceholderCitation_Click(object sender, RoutedEventArgs e) => Editor.InsertPlaceholderCitation();

    private void ManageSources_Click(object sender, RoutedEventArgs e)
    {
        Editor.Metadata.Sources ??= new List<WriterForge.Editor.Documents.SourceRecord>();
        new SourcesWindow(Editor.Metadata.Sources) { Owner = this }.ShowDialog();
        Editor.RefreshReferenceFields();
        BuildReferencesMenus();
    }

    private void BibStyleMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).Tag is string style) Editor.BibliographyStyle = style;
    }
    private void BibliographyMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var kind = ((MenuItem)sender).Tag as string ?? "bibliography";
        var count = Editor.InsertBibliography(kind);
        if (count == 0)
            MessageBox.Show("No sources. Use Manage Sources to add some first.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void CaptionFigure_Click(object sender, RoutedEventArgs e) => Editor.InsertCaption("Figure");
    private void CaptionTable_Click(object sender, RoutedEventArgs e) => Editor.InsertCaption("Table");
    private void CaptionEquation_Click(object sender, RoutedEventArgs e) => Editor.InsertCaption("Equation");
    private void CaptionCustom_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new TextInputWindow("Caption", "Label (e.g. Figure, Map, Chart):") { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Value.Length > 0) Editor.InsertCaption(dlg.Value);
    }
    private void TofFigures_Click(object sender, RoutedEventArgs e) => ShowTofResult(Editor.InsertTableOfFigures("Figure"));
    private void TofTables_Click(object sender, RoutedEventArgs e) => ShowTofResult(Editor.InsertTableOfFigures("Table"));
    private void TofEquations_Click(object sender, RoutedEventArgs e) => ShowTofResult(Editor.InsertTableOfFigures("Equation"));
    private void ShowTofResult(int count)
    {
        if (count == 0)
            MessageBox.Show("No captions with that label found.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    private void UpdateTof_Click(object sender, RoutedEventArgs e)
    {
        if (!Editor.UpdateTableOfFigures())
            MessageBox.Show("No table of figures found. Insert one first.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    private void CrossRef_Click(object sender, RoutedEventArgs e)
    {
        var targets = Editor.GetCrossReferenceTargets();
        if (targets.Count == 0)
        {
            MessageBox.Show("No headings, captions, or bookmarks to reference.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new CrossReferenceWindow(targets.Select(t => t.Display)) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.SelectedIndex >= 0)
            Editor.InsertCrossReference(targets[dlg.SelectedIndex]);
    }
    private void MarkIndex_Click(object sender, RoutedEventArgs e)
    {
        if (!Editor.MarkIndexEntry())
            MessageBox.Show("Select the term to index first.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    private void InsertIndex_Click(object sender, RoutedEventArgs e)
    {
        var count = Editor.InsertIndex();
        if (count == 0)
            MessageBox.Show("No index entries. Select a term and use Mark Entry first.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void SaveStyle_Click(object sender, RoutedEventArgs e)
    {
        if (!Editor.SaveSelectionAsStyle())
            MessageBox.Show("Select some formatted text first.", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ReportTypographyResult(string name, int changes)
    {
        MessageBox.Show(
            changes == 0 ? $"{name}: no changes needed." : $"{name}: {changes} change{(changes == 1 ? "" : "s")} made.",
            "WriterForge",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    // ---------- Settings ----------

    private void ApplySettings()
    {
        GrammarCheckService.BaseAddress = string.IsNullOrWhiteSpace(_settings.LanguageToolUrl)
            ? GrammarCheckService.PublicApi
            : _settings.LanguageToolUrl.Trim().TrimEnd('/');
        Editor.ApplyProofingSettings(_settings.SpellCheckEnabled, _settings.GrammarCheckEnabled,
            _settings.HideSpellingErrors, _settings.CheckGrammarAsYouType);
        Editor.SetShowMarks(_settings.ShowParagraphMarks);
        Editor.SetMarkKinds(_settings.ShowSpaces, _settings.ShowTabs);
        Editor.ApplyViewSettings(_settings);
        Editor.ApplyAutoCorrectSettings(_settings);
        Editor.ApplyEditingSettings(_settings);
        Editor.SetMeasurementUnit(_settings.MeasurementUnit);
        Editor.SetLivePreview(_settings.EnableLivePreview);
        ToolTipService.SetIsEnabled(this, _settings.ShowScreenTips);
        // Options → Fonts → AutoUpdateFonts: pick up newly installed fonts
        // and disabled-font changes without restarting.
        if (_settings.AutoUpdateFonts)
        {
            RefreshFontList();
            RebuildFontItems(FontBox.Text ?? "");
        }
        SpellCheckService.Instance.SetLanguage(_settings.SpellCheckLanguage);
        SpellCheckService.Instance.Multilingual = _settings.MultilingualProofing;
        SpellCheckService.Instance.SetCustomDictionaries(_settings.CustomDictionaries);
        GrammarCheckService.Language = string.IsNullOrWhiteSpace(_settings.ProofingLanguage)
            ? _settings.SpellCheckLanguage
            : _settings.ProofingLanguage;
        GrammarCheckService.Contextual = _settings.ContextualGrammar;
        // Options → Customize Ribbon → hidden tabs.
        foreach (var tab in MainRibbon.Items.OfType<RibbonTab>())
        {
            // TableTab is contextual (shown only for tables) — leave it alone.
            if (tab.Name == "TableTab") continue;
            var hidden = tab.Header is string h &&
                _settings.HiddenRibbonTabs.Contains(h, StringComparer.OrdinalIgnoreCase);
            tab.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
        }
        // Map Options values onto existing consumers.
        _settings.MacrosEnabled = _settings.MacroSecurityLevel != "disable-all";
        if (!string.IsNullOrWhiteSpace(_settings.UserName)) _settings.DefaultAuthor = _settings.UserName;

        _autosaveTimer.Interval = TimeSpan.FromSeconds(
            Math.Clamp(_settings.AutosaveIntervalSeconds, 5, 3600));
        var autosaveOn = _settings.EnableAutosave && _settings.SaveRecoveryInformation;
        if (autosaveOn && !_autosaveTimer.IsEnabled) _autosaveTimer.Start();
        else if (!autosaveOn && _autosaveTimer.IsEnabled) _autosaveTimer.Stop();
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => OpenOptions();

    private void Options_Click(object sender, RoutedEventArgs e) => OpenOptions();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenOptions()
    {
        var dialog = new OptionsWindow(CloneSettings(_settings), s =>
        {
            _settings = s;
            _settings.Save();
            ApplySettings();
        }) { Owner = this };
        dialog.ShowDialog();
    }

    private static AppSettings CloneSettings(AppSettings s) =>
        System.Text.Json.JsonSerializer.Deserialize<AppSettings>(
            System.Text.Json.JsonSerializer.Serialize(s)) ?? new AppSettings();

    private void SmartQuotes_Click(object sender, RoutedEventArgs e) => RecordTool("SmartQuotes", "Smart quotes", () => Editor.SmartQuotes());
    private void Ellipsis_Click(object sender, RoutedEventArgs e) => RecordTool("Ellipsis", "Ellipsis normalisation", () => Editor.NormalizeEllipsis());
    private void Whitespace_Click(object sender, RoutedEventArgs e) => RecordTool("Whitespace", "Whitespace cleanup", () => Editor.CleanWhitespace());
    private void EmptyParagraphs_Click(object sender, RoutedEventArgs e) => RecordTool("EmptyParagraphs", "Empty paragraph removal", () => Editor.RemoveEmptyParagraphs());
    private void AllTypography_Click(object sender, RoutedEventArgs e) => RecordTool("TypographyAll", "Typography cleanup", () => Editor.RunAllTypography());

    private void RecordTool(string name, string label, Func<int> tool)
    {
        var changes = tool();
        if (MacroRecorder.IsRecording) MacroRecorder.Record(name);
        ReportTypographyResult(label, changes);
    }

    private void Print_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        var printable = ComposeForPrint(showOptions: true);
        if (printable is null) return;
        var paginator = ((System.Windows.Documents.IDocumentPaginatorSource)printable).DocumentPaginator;
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() == true)
        {
            try
            {
                dialog.PrintDocument(paginator, _filePath ?? "Untitled");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not print:\n{ex.Message}", "WriterForge", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void PrintPreview_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        var printable = ComposeForPrint(showOptions: true);
        if (printable is null) return;
        new PrintPreviewWindow(printable) { Owner = this }.ShowDialog();
    }

    /// <summary>Compose the print document, honoring the print-range dialog and Options print settings.</summary>
    private FixedDocument? ComposeForPrint(bool showOptions)
    {
        var flowDocument = Editor.DocumentSurface.Document;
        if (flowDocument is null) return null;

        var info = PrintableDocument.GetPrintInfo(flowDocument, Editor.Metadata);
        IReadOnlySet<int>? sheetIds = null;
        if (showOptions)
        {
            var selection = Editor.DocumentSurface.Selection;
            var options = new PrintOptionsWindow(info.SheetCount, !selection.IsEmpty) { Owner = this };
            if (options.ShowDialog() != true) return null;
            sheetIds = options.Range switch
            {
                PrintOptionsWindow.PrintRange.All => null,
                PrintOptionsWindow.PrintRange.CurrentPage => SheetSet(info.SheetAtParagraph(PointerParagraph(selection.Start))),
                PrintOptionsWindow.PrintRange.Selection => info.SheetsForParagraphs(
                    PointerParagraph(selection.Start), PointerParagraph(selection.End)),
                PrintOptionsWindow.PrintRange.Pages => PagesToSheets(options.FromPage, options.ToPage, info.SheetCount),
                _ => null,
            };
            if (sheetIds is { Count: 0 })
            {
                MessageBox.Show("The selected content is not on a printable page.",
                    "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
                return null;
            }
        }
        return PrintableDocument.Compose(info, Editor.Metadata, _settings, sheetIds);
    }

    private static Paragraph? PointerParagraph(TextPointer pointer)
    {
        for (DependencyObject? node = pointer.Parent; node is not null;)
        {
            if (node is Paragraph p) return p;
            node = node switch
            {
                TextElement te => te.Parent as DependencyObject,
                FrameworkContentElement fce => fce.Parent,
                _ => null,
            };
        }
        return null;
    }

    private static HashSet<int> SheetSet(int sheetId) =>
        sheetId < 0 ? new HashSet<int>() : new HashSet<int> { sheetId };

    private static HashSet<int> PagesToSheets(int from, int to, int sheetCount)
    {
        var ids = new HashSet<int>();
        for (var page = Math.Max(1, from); page <= Math.Min(to, sheetCount); page++)
            ids.Add(page - 1);
        return ids;
    }

    private void PageSetup_Click(object sender, RoutedEventArgs e)
    {
        var flowDoc = Editor.DocumentSurface.Document;
        var pageW = Editor.Metadata.PageWidth is > 0 ? Editor.Metadata.PageWidth.Value
            : flowDoc.PageWidth > 0 ? flowDoc.PageWidth : 816;
        var pageH = Editor.Metadata.PageHeight is > 0 ? Editor.Metadata.PageHeight.Value
            : flowDoc.PageHeight > 0 ? flowDoc.PageHeight : 1056;
        var dialog = new PageSetupWindow(
            Editor.Metadata.Header, Editor.Metadata.Footer,
            Editor.Metadata.VerticalAlignment, Editor.Metadata.Gutter,
            new Size(pageW, pageH)) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        Editor.ApplyPageSetup(dialog.PageSize, dialog.Margins, dialog.Header, dialog.Footer);
        Editor.SetGutter(dialog.Gutter);
        Editor.SetVerticalAlignment(dialog.Valign);
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    // ---------- Edit commands ----------

    private void EditCommand_CanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = true;
    }

    private void Undo_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        Editor.DocumentSurface.Focus();
        if (Editor.DocumentSurface.CanUndo) Editor.DocumentSurface.Undo();
    }

    private void Redo_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        Editor.DocumentSurface.Focus();
        if (Editor.DocumentSurface.CanRedo) Editor.DocumentSurface.Redo();
    }

    private void Cut_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        Editor.DocumentSurface.Focus();
        Editor.DocumentSurface.Cut();
    }

    private void Copy_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        Editor.DocumentSurface.Focus();
        Editor.DocumentSurface.Copy();
    }

    private void Paste_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        Editor.DocumentSurface.Focus();
        Editor.DocumentSurface.Paste();
    }

    private void SelectAll_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        Editor.DocumentSurface.Focus();
        Editor.DocumentSurface.SelectAll();
    }

    // ---------- Developer tab ----------

    private bool MacrosAllowed()
    {
        switch (_settings.MacroSecurityLevel)
        {
            case "disable-all":
                MessageBox.Show(this, "Macros are disabled by Macro Security (Options → Trust Center).",
                    "Macros disabled", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            case "notify":
            case "signed-only":
                // No signature store exists yet — both levels confirm before running.
                return MessageBox.Show(this,
                    "Allow macros to run? (Options → Trust Center → Macro Security)",
                    "Macro Security", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
            default:
                return true;
        }
    }

    private void MacroSecurity_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem)
        {
            _settings.MacroSecurityLevel = menuItem.IsChecked == true ? "enable-all" : "disable-all";
            _settings.MacrosEnabled = _settings.MacroSecurityLevel != "disable-all";
            _settings.Save();
        }
    }

    private void Macros_Click(object sender, RoutedEventArgs e)
    {
        if (!MacrosAllowed()) return;
        new MacrosWindow(Editor) { Owner = this }.ShowDialog();
    }

    private void MacroEditor_Click(object sender, RoutedEventArgs e)
    {
        if (!MacrosAllowed()) return;
        new VbEditorWindow(Editor) { Owner = this }.ShowDialog();
    }

    private void RecordMacro_Click(object sender, RoutedEventArgs e)
    {
        if (!MacrosAllowed()) return;
        new MacroRecorderWindow(Editor) { Owner = this }.ShowDialog();
        PauseMacroToggle.IsChecked = false;
    }

    private void PauseMacro_Click(object sender, RoutedEventArgs e)
    {
        var on = PauseMacroToggle.IsChecked == true;
        MacroRecorder.SetPaused(on);
        RecordMacroBtn.IsEnabled = !on;
    }

    private void CcRichText_Click(object sender, RoutedEventArgs e) => Editor.InsertContentControl(ControlKind.RichText);
    private void CcPlainText_Click(object sender, RoutedEventArgs e) => Editor.InsertContentControl(ControlKind.PlainText);
    private void CcPicture_Click(object sender, RoutedEventArgs e) => Editor.InsertContentControl(ControlKind.Picture);
    private void CcCheckBox_Click(object sender, RoutedEventArgs e) => Editor.InsertContentControl(ControlKind.CheckBox);
    private void CcComboBox_Click(object sender, RoutedEventArgs e) => Editor.InsertContentControl(ControlKind.ComboBox);
    private void CcDropDown_Click(object sender, RoutedEventArgs e) => Editor.InsertContentControl(ControlKind.DropDown);
    private void CcDatePicker_Click(object sender, RoutedEventArgs e) => Editor.InsertContentControl(ControlKind.DatePicker);

    private void MergeField_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new WriterForge.Editor.Windows.TextInputWindow(
            "Insert Merge Field",
            "Data-source column name (must match a CSV header):",
            "FirstName") { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Value.Length == 0) return;
        Editor.InsertMergeField(dlg.Value);
    }

    private void MailMerge_Click(object sender, RoutedEventArgs e)
    {
        new WriterForge.Editor.Windows.MailMergeWindow(
            Editor.DocumentSurface.Document, Editor.Metadata) { Owner = this }.ShowDialog();
    }

    private void DesignMode_Click(object sender, RoutedEventArgs e)
    {
        Editor.SetDesignMode(DesignModeToggle.IsChecked == true);
    }

    private void CcProperties_Click(object sender, RoutedEventArgs e)
    {
        var root = Editor.ContentControlAtCaret();
        var props = root is null ? null : ControlProps.Get(root);
        if (root is null || props is null)
        {
            MessageBox.Show(this, "Place the cursor inside a content control first.",
                "Content Control Properties", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        new ContentControlPropertiesWindow(root, props) { Owner = this }.ShowDialog();
        Editor.MarkDirty();
    }

    private void RestrictEditing_Click(object sender, RoutedEventArgs e)
    {
        var on = RestrictToggle.IsChecked == true;
        Editor.FormProtection = on;
        Editor.DocumentSurface.Focus();
    }

    private void DocumentTemplate_Click(object sender, RoutedEventArgs e)
    {
        new TemplateWindow(Editor) { Owner = this }.ShowDialog();
    }

    private void Addins_Click(object sender, RoutedEventArgs e)
    {
        new AddinsWindow(Editor) { Owner = this }.ShowDialog();
    }

    // ---------- research / effects / TOA / hyphenation ----------

    private void SearchWeb_Click(object sender, RoutedEventArgs e)
    {
        var q = Editor.GetSelectionPlainText().Trim();
        string? text = q.Length > 0 ? q : null;
        if (text is null)
        {
            var dlg = new WriterForge.Editor.Windows.TextInputWindow("Web Search", "Search for:") { Owner = this };
            if (dlg.ShowDialog() == true) text = dlg.Value;
        }
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://www.google.com/search?q=" + Uri.EscapeDataString(text),
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not open the browser: " + ex.Message, "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SearchWebPrompt_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new WriterForge.Editor.Windows.TextInputWindow("Web Search", "Search for:") { Owner = this };
        if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.Value)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://www.google.com/search?q=" + Uri.EscapeDataString(dlg.Value),
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not open the browser: " + ex.Message, "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Thesaurus_Click(object sender, RoutedEventArgs e)
    {
        var sel = Editor.GetSelectionPlainText().Trim();
        var word = sel.Length > 0 ? sel : Editor.WordAtCaret() ?? "";
        if (word.Length == 0)
        {
            MessageBox.Show("Place the caret on a word or select text first.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var win = new WriterForge.Editor.Windows.ThesaurusWindow(word, Editor.ReplaceSelectionText)
        {
            Owner = this,
        };
        win.ShowDialog();
        Editor.Focus();
    }

    private void Effect_Click(object sender, RoutedEventArgs e)
    {
        var tag = (sender as MenuItem)?.Tag as string ?? "none";
        if (!Editor.ApplyCaretEffect(tag))
            MessageBox.Show("Place the caret on a WordArt or picture first.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void MarkCitation_Click(object sender, RoutedEventArgs e)
    {
        var marked = Editor.GetSelectionPlainText().Trim();
        var win = new WriterForge.Editor.Windows.MarkCitationWindow(marked) { Owner = this };
        if (win.ShowDialog() == true)
        {
            if (!Editor.MarkAuthorityCitation(win.ResultCategory, win.ResultLongForm, win.ResultShortForm))
                MessageBox.Show("Could not mark the citation — select text or place the caret on a word.",
                    "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void InsertTOA_Click(object sender, RoutedEventArgs e)
    {
        var n = Editor.InsertTableOfAuthorities();
        if (n == 0)
            MessageBox.Show("No citations marked. Use Mark Citation first.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void HyphenationAuto_Click(object sender, RoutedEventArgs e)
    {
        var on = (sender as MenuItem)?.IsChecked == true;
        var n = Editor.ApplyHyphenation(on);
        _settings.AutoHyphenation = on;
        _settings.Save();
        if (n > 0)
            MessageBox.Show($"Hyphenation {(on ? "enabled" : "disabled")} — {n} text runs updated.",
                "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void HyphenationPoints_Click(object sender, RoutedEventArgs e)
    {
        var word = Editor.WordAtCaret();        if (string.IsNullOrEmpty(word))
        {
            MessageBox.Show("Place the caret on a word first.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var preview = EditorControl.HyphenatePreview(word);
        MessageBox.Show($"{word}\n\n{preview}", "Hyphenation points", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---------- Help tab: task panes ----------

    private void ShowHelpPane(UserControl pane)
    {
        HelpPaneHost.Content = pane;
        HelpTaskPane.Visibility = Visibility.Visible;
    }

    private void HelpPaneClose_Click(object sender, RoutedEventArgs e) =>
        HelpTaskPane.Visibility = Visibility.Collapsed;

    private void ContactSupport_Click(object sender, RoutedEventArgs e) =>
        ShowHelpPane(new ContactSupportPane(() => Editor.WordCount, () => _filePath));

    private void Feedback_Click(object sender, RoutedEventArgs e) =>
        ShowHelpPane(new FeedbackPane(() => Editor.WordCount, () => _filePath, CaptureScreenshot));

    private void ShowTraining_Click(object sender, RoutedEventArgs e) =>
        ShowHelpPane(new TrainingPane());

    /// <summary>Render the window to a PNG for feedback attachments.</summary>
    private string? CaptureScreenshot()
    {
        try
        {
            var dir = FeedbackService.FeedbackRoot;
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"shot-{DateTime.Now:HHmmss}.png");
            var rtb = new RenderTargetBitmap(
                Math.Max(1, (int)ActualWidth), Math.Max(1, (int)ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            rtb.Render(this);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(path);
            enc.Save(fs);
            return path;
        }
        catch { return null; }
    }

    // ---------- Developer tab: gallery, repeating section, groups, legacy, XML, authors ----------

    private void Gallery_Click(object sender, RoutedEventArgs e)
    {
        var win = new WriterForge.Editor.Windows.GalleryPickerWindow(payload =>
        {
            if (payload.StartsWith("control:") &&
                Enum.TryParse<ControlKind>(payload[8..], true, out var kind))
            {
                Editor.InsertContentControl(kind);
                return true;
            }
            if (payload == "section")
            {
                RepeatingSection_Click(sender, e);
                return false; // keep open? no — section prompts; treat as handled
            }
            if (payload.StartsWith("snippet:"))
            {
                var name = payload[8..];
                var snippet = Editor.GetSnippets().FirstOrDefault(s => s.Name == name);
                if (snippet is not null) { Editor.InsertSnippet(snippet.Content); return true; }
            }
            return false;
        }, Editor.GetSnippets()) { Owner = this };
        win.ShowDialog();
        Editor.Focus();
    }

    private void RepeatingSection_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new TextInputWindow("Repeating Section",
            "Column names, separated by commas:", "Name, Role, Notes") { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Value.Trim().Length == 0) return;
        var fields = dlg.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Editor.InsertRepeatingSection(fields, rows: 3);
    }

    private void Group_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new TextInputWindow("Group Content Control",
            "Group name (controls sharing a name are protected together):", "") { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Value.Trim().Length == 0) return;
        if (!Editor.GroupCaretControl(dlg.Value))
            MessageBox.Show("Place the caret inside a content control first.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Ungroup_Click(object sender, RoutedEventArgs e)
    {
        if (!Editor.UngroupCaretControl())
            MessageBox.Show("The content control at the caret is not in a group.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void LegacyTextField_Click(object sender, RoutedEventArgs e) => Editor.InsertContentControl(ControlKind.PlainText);
    private void LegacyCheckBox_Click(object sender, RoutedEventArgs e) => Editor.InsertContentControl(ControlKind.CheckBox);
    private void LegacyDropDown_Click(object sender, RoutedEventArgs e) => Editor.InsertContentControl(ControlKind.DropDown);

    private void FormFieldShading_Click(object sender, RoutedEventArgs e)
    {
        var on = (sender as MenuItem)?.IsChecked == true;
        ContentControlService.FormFieldShading = on;
        _settings.FormFieldShading = on;
        _settings.Save();
    }

    private void XmlMapping_Click(object sender, RoutedEventArgs e)
    {
        new WriterForge.Editor.Windows.XmlMappingWindow(Editor) { Owner = this }.ShowDialog();
        Editor.MarkDirty();
    }

    private void Authors_Click(object sender, RoutedEventArgs e)
    {
        var authors = Editor.Comments.Select(c => c.Author).ToList();
        new WriterForge.Editor.Windows.AuthorsWindow(_settings, authors) { Owner = this }.ShowDialog();
    }

    private void MacroSettings_Click(object sender, RoutedEventArgs e)
    {
        OpenOptions();
    }

    // ---------- Arrange: images ----------

    private void ImagePosition_Click(object sender, RoutedEventArgs e)
    {
        var tag = (sender as MenuItem)?.Tag as string ?? "inline";
        if (!Editor.SetImagePosition(tag))
            MessageBox.Show("Place the caret on an image first.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ImageWrap_Click(object sender, RoutedEventArgs e)
    {
        var tag = (sender as MenuItem)?.Tag as string ?? "inline";
        if (!Editor.SetImageWrap(tag))
            MessageBox.Show("Place the caret on an image first.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ImageAlign_Click(object sender, RoutedEventArgs e)
    {
        var tag = (sender as MenuItem)?.Tag as string ?? "left";
        if (!Editor.AlignCaretImage(tag))
            MessageBox.Show("Place the caret on an image first.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---------- View: windows ----------

    private void Split_Click(object sender, RoutedEventArgs e) => SideBySide_Click(sender, e);

    private void SideBySide_Click(object sender, RoutedEventArgs e)
    {
        var w = new MainWindow();
        w.LoadInitialDocument(_filePath);
        w.Show();
        // tile the two most-recent windows side by side
        var wins = Application.Current.Windows.OfType<MainWindow>().ToList();
        if (wins.Count >= 2)
        {
            var a = wins[^2]; var b = wins[^1];
            var half = (SystemParameters.WorkArea.Width - 20) / 2;
            foreach (var (win, left) in new[] { (a, 10.0), (b, 10 + half) })
            {
                win.WindowStartupLocation = WindowStartupLocation.Manual;
                win.Left = left; win.Top = 10;
                win.Width = half; win.Height = SystemParameters.WorkArea.Height - 20;
            }
        }
        w.Activate();
    }

    private bool _syncScrolling;
    private bool _syncScrollSuspended;

    private void SyncScroll_Click(object sender, RoutedEventArgs e)
    {
        _syncScrolling = (sender as MenuItem)?.IsChecked == true;
        _settings.SyncScrolling = _syncScrolling;
        _settings.Save();
        WireSyncScroll();
    }

    private void WireSyncScroll()
    {
        // each window syncs its caret paragraph to all others when enabled
        Editor.CaretParagraphChanged -= OnCaretPara;
        if (_syncScrolling) Editor.CaretParagraphChanged += OnCaretPara;
    }

    private void OnCaretPara(object? sender, int paraIndex)
    {
        if (!_syncScrolling || _syncScrollSuspended || paraIndex < 0) return;
        foreach (var w in Application.Current.Windows.OfType<MainWindow>())
        {
            if (ReferenceEquals(w, this) || !w._syncScrolling) continue;
            w._syncScrollSuspended = true;
            try { w.Editor.ScrollToParagraph(paraIndex); }
            finally { w._syncScrollSuspended = false; }
        }
    }

    private void ResetWindowPos_Click(object sender, RoutedEventArgs e)
    {
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = WindowState.Normal;
    }

    private void TruthTable_Click(object sender, RoutedEventArgs e)
    {
        new TruthTableWindow(Editor) { Owner = this }.ShowDialog();
    }

    // ---------- spec ribbon additions ----------

    // ---------------- Coding tab ----------------

    private void PopulateSnippetMenu()
    {
        if (SnippetMenuRoot is null) return;
        SnippetMenuRoot.Items.Clear();
        var snippets = Editor.GetSnippets();
        if (snippets.Count == 0)
        {
            SnippetMenuRoot.Items.Add(new MenuItem { Header = "(no snippets)", IsEnabled = false });
            return;
        }
        foreach (var s in snippets)
        {
            var item = new MenuItem { Header = s.Name, Tag = s.Name };
            item.Click += SnippetInsert_Click;
            SnippetMenuRoot.Items.Add(item);
        }
    }

    private void SnippetInsert_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string name }) return;
        var snippet = Editor.GetSnippets().FirstOrDefault(s => s.Name == name);
        if (snippet is not null) Editor.InsertSnippet(snippet.Content);
    }

    private void SnippetSave_Click(object sender, RoutedEventArgs e)
    {
        var sel = Editor.DocumentSurface.Selection.Text;
        if (string.IsNullOrWhiteSpace(sel)) return;
        var firstLine = sel.Split('\n')[0].Trim();
        var name = "Snippet: " + (firstLine.Length > 30 ? firstLine[..30] + "…" : firstLine);
        Editor.SaveSelectionAsSnippet(name);
        PopulateSnippetMenu();
    }

    private void CodeNewBlank_Click(object sender, RoutedEventArgs e)
        => Editor.InsertCodeBlock(CodeBlockKind.Code);

    private void CodeNewTerminal_Click(object sender, RoutedEventArgs e)
        => Editor.InsertCodeBlock(CodeBlockKind.Terminal);

    private void CodeNewDiff_Click(object sender, RoutedEventArgs e)
        => Editor.InsertCodeBlock(CodeBlockKind.Diff);

    private void CodeImportFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Import source file",
            Filter = "Source files|*.cs;*.py;*.cpp;*.c;*.h;*.js;*.ts;*.rs;*.go;*.java;*.sql;*.html;*.css;*.json;*.yaml;*.yml;*.ps1;*.sh;*.xml;*.txt|All files|*.*",
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var text = File.ReadAllText(dlg.FileName);
            var code = Editor.InsertCodeBlock(CodeBlockKind.Code, text);
            var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
            code.LanguageId = ext switch
            {
                ".cs" => "csharp", ".py" => "python", ".cpp" or ".cc" or ".cxx" or ".hpp" => "cpp",
                ".c" or ".h" => "c", ".js" => "javascript", ".ts" => "typescript",
                ".rs" => "rust", ".go" => "go", ".java" => "java", ".sql" => "sql",
                ".html" or ".htm" => "html", ".css" => "css", ".json" => "json",
                ".yaml" or ".yml" => "yaml", ".ps1" => "powershell", ".sh" or ".bash" => "bash",
                ".xml" => "xml", _ => "text",
            };
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not read file:\n{ex.Message}", "Import", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CodeLanguage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string lang }) Editor.SetActiveCodeLanguage(lang);
    }

    private void CodeTheme_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string theme }) Editor.SetActiveCodeTheme(theme);
    }

    private void CodeSmartGuard_Click(object sender, RoutedEventArgs e)
        => Editor.SetActiveCodeIndent(4);

    private void CodeCheck_Click(object sender, RoutedEventArgs e)
        => Editor.OpenReviewPane("code");

    private void InlineCode_Click(object sender, RoutedEventArgs e) => Editor.ToggleInlineCode();
    private void Keycap_Click(object sender, RoutedEventArgs e) => Editor.InsertKeycaps();

    private void TreeNewBlank_Click(object sender, RoutedEventArgs e)
        => Editor.InsertDirectoryTree();

    private void TreeImportFolder_Click(object sender, RoutedEventArgs e)
    {
        var win = new WriterForge.Editor.Windows.FolderPickerWindow { Owner = this };
        if (win.ShowDialog() == true && win.SelectedPath is { } path)
            Editor.InsertImportedTree(path);
    }

    private void TreeLinkFolder_Click(object sender, RoutedEventArgs e)
    {
        var win = new WriterForge.Editor.Windows.FolderPickerWindow { Owner = this };
        if (win.ShowDialog() == true && win.SelectedPath is { } path)
        {
            if (!Editor.TreeLinkFolder(path))
                MessageBox.Show("Click inside a directory tree first.", "WriterForge",
                    MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void TreeRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (!Editor.TreeRefresh())
            MessageBox.Show("The active tree has no linked source folder (or it no longer exists).",
                "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void TreeParseText_Click(object sender, RoutedEventArgs e)
    {
        var win = new WriterForge.Editor.Windows.TreePasteWindow { Owner = this };
        if (win.ShowDialog() == true && win.ResultText is { } text)
            Editor.InsertParsedTree(text);
    }

    private void TreeIndent_Click(object sender, RoutedEventArgs e) => Editor.TreeIndent();
    private void TreeOutdent_Click(object sender, RoutedEventArgs e) => Editor.TreeOutdent();
    private void TreeAddFolder_Click(object sender, RoutedEventArgs e) => Editor.TreeAddFolder();
    private void TreeAddFile_Click(object sender, RoutedEventArgs e) => Editor.TreeAddFile();
    private void TreeDelete_Click(object sender, RoutedEventArgs e) => Editor.TreeDelete();
    private void TreeMoveUp_Click(object sender, RoutedEventArgs e) => Editor.TreeMoveUp();
    private void TreeMoveDown_Click(object sender, RoutedEventArgs e) => Editor.TreeMoveDown();
    private void TreeSort_Click(object sender, RoutedEventArgs e) => Editor.TreeSort();

    private void TreeStyle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string style }) Editor.SetTreeStyle(style);
    }

    private void TreeComment_Click(object sender, RoutedEventArgs e) => Editor.EditActiveTreeComment();
    private void CodeElide_Click(object sender, RoutedEventArgs e) => Editor.ElideActiveCodeLines();
    private void KeepTogether_Click(object sender, RoutedEventArgs e) => Editor.ToggleActiveBlockKeepTogether();

    private void CodeGuide80_Click(object sender, RoutedEventArgs e)
        => Editor.SetActiveCodeGuide(80, true);

    private void CodeAutoFit_Click(object sender, RoutedEventArgs e) => Editor.ToggleActiveCodeAutoFit();

    private void CodeHighlight_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string t } && int.TryParse(t, out var k))
            Editor.HighlightActiveCodeLines(k);
    }

    private void CodeCallout_Click(object sender, RoutedEventArgs e) => Editor.AddCalloutToActiveCode();

    private void CodeCaptionAbove_Click(object sender, RoutedEventArgs e) => Editor.InsertActiveCodeCaption(false);
    private void CodeCaptionBelow_Click(object sender, RoutedEventArgs e) => Editor.SetActiveCodeCaptionBelow(true);

    private void CodeCaptionLabel_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string label }) Editor.SetCaptionLabel(label);
    }

    private void CodeLineNumbers_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string t }) Editor.SetActiveCodeLineNumbers(t == "on");
    }

    private void CodeWrap_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string t }) Editor.SetActiveCodeWordWrap(t == "on");
    }

    private void CodeCopyAs_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string format }) return;
        if (format == "tree" && Editor.ActiveTreeText is { } treeText)
            ClipboardWrites.SetText(treeText);
        else
            Editor.CopyActiveCodeAs(format);
    }
}
