using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// File → Options. Ten-category settings window per the Options spec,
    /// plus the user font library manager. Edits a private copy of
    /// <see cref="AppSettings"/>; OK/Apply commit it via the callback.
    /// </summary>
    public partial class OptionsWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Action<AppSettings>? _onApply;
        private FileSystemWatcher? _fontWatcher;

        /// <summary>All ribbon tab names (must match MainWindow.xaml order).</summary>
        private static readonly string[] RibbonTabs =
        {
            "Home", "Insert", "Design", "Layout", "References", "Review",
            "View", "Developer", "Mathematics", "Coding", "Help",
        };

        /// <summary>Commands offered on the QAT picker.</summary>
        private static readonly (string Key, string Label)[] QatCatalog =
        {
            ("save", "Save"), ("open", "Open"), ("new", "New"),
            ("undo", "Undo"), ("redo", "Redo"), ("print", "Print"),
            ("find", "Find"), ("replace", "Replace"), ("paste", "Paste"),
            ("cut", "Cut"), ("copy", "Copy"), ("bold", "Bold"),
            ("italic", "Italic"), ("underline", "Underline"),
            ("spell", "Spelling"), ("stats", "Word Count"),
            ("equation", "Insert Equation"), ("picture", "Insert Picture"),
            ("table", "Insert Table"), ("link", "Insert Link"),
            ("comment", "New Comment"), ("track", "Track Changes"),
            ("pdf", "Export as PDF"), ("template", "Save as Template"),
        };

        public OptionsWindow(AppSettings settings, Action<AppSettings>? onApply = null)
        {
            InitializeComponent();
            _settings = Clone(settings);
            _onApply = onApply;
            LoadAll();
            NavList.SelectedIndex = 0;
        }

        private static AppSettings Clone(AppSettings s) =>
            JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s)) ?? new AppSettings();

        // ==================== load ====================

        private void LoadAll()
        {
            var s = _settings;

            SelectByTag(UiThemeBox, s.UiTheme); SelectByTag(ColorSchemeBox, s.ColorScheme);
            ScreenTipsBox.IsChecked = s.ShowScreenTips;
            UserNameBox.Text = s.UserName; InitialsBox.Text = s.Initials;
            StartScreenBox.IsChecked = s.ShowStartScreen;
            NewDocAtStartupBox.IsChecked = s.OpenNewDocumentAtStartup;
            CheckUpdatesBox.IsChecked = s.CheckForUpdates;
            LivePreviewBox.IsChecked = s.EnableLivePreview;
            MiniToolbarBox.IsChecked = s.ShowMiniToolbarOnSelection;

            WhiteSpaceBox.IsChecked = s.ShowWhiteSpaceBetweenPages;
            BgColorsBox.IsChecked = s.ShowBackgroundColors;
            ImagePlaceholdersBox.IsChecked = s.ShowImagePlaceholders;
            ParaMarksBox.IsChecked = s.ShowParagraphMarks;
            TabsMarkBox.IsChecked = s.ShowTabs;
            SpacesMarkBox.IsChecked = s.ShowSpaces;
            HiddenTextBox.IsChecked = s.ShowHiddenText;
            ObjectAnchorsBox.IsChecked = s.ShowObjectAnchors;
            UnitIn.IsChecked = s.MeasurementUnit == "in";
            UnitCm.IsChecked = s.MeasurementUnit == "cm";
            UnitMm.IsChecked = s.MeasurementUnit == "mm";
            UnitPt.IsChecked = s.MeasurementUnit == "pt";
            HwAccelBox.IsChecked = s.HardwareAcceleration;

            SpellCheckBox.IsChecked = s.SpellCheckEnabled;
            HideSpellingBox.IsChecked = s.HideSpellingErrors;
            PopulateSpellLanguages(s.SpellCheckLanguage);
            GrammarCheckBox.IsChecked = s.GrammarCheckEnabled;
            ContextualGrammarBox.IsChecked = s.ContextualGrammar;
            SelectByTag(WritingStyleBox, s.WritingStyle);
            LanguageToolBox.Text = s.LanguageToolUrl;
            DictList.ItemsSource = s.CustomDictionaries.ToList();

            AutoCorrectGrid.ItemsSource = s.AutoCorrectEntries;
            AcCapFirstBox.IsChecked = s.AutoCorrectCapitalizeFirst;
            AcTwoCapsBox.IsChecked = s.AutoCorrectTwoInitialCapitals;
            AcQuotesBox.IsChecked = s.AutoCorrectReplaceQuotes;
            AcOrdinalsBox.IsChecked = s.AutoCorrectOrdinalNumbers;
            if (s.AutoCorrectEntries.Count == 0) SeedAutoCorrect();

            SelectByTag(DefaultFormatBox, s.DefaultSaveFormat);
            AutosaveBox.IsChecked = s.EnableAutosave;
            AutosaveIntervalBox.Text = s.AutosaveIntervalSeconds.ToString();
            RecoveryInfoBox.IsChecked = s.SaveRecoveryInformation;
            RecoveryLocationBox.Text = s.RecoveryLocation;
            DefaultSaveLocationBox.Text = s.DefaultSaveLocation;
            BackupCopiesBox.IsChecked = s.BackupCopies;
            VersionRecoveryBox.IsChecked = s.VersionRecovery;

            SelectByTag(DisplayLanguageBox, s.DisplayLanguage);
            SelectByTag(AuthoringLanguageBox, s.AuthoringLanguage);
            SelectByTag(ProofingLanguageBox, s.ProofingLanguage);
            MultilingualBox.IsChecked = s.MultilingualProofing;

            ReplaceSelectionBox.IsChecked = s.ReplaceSelectionWhenTyping;
            DragDropBox.IsChecked = s.DragAndDropEditing;
            WordSelectBox.IsChecked = s.AutomaticWordSelection;
            SmartCutPasteBox.IsChecked = s.SmartCutAndPaste;
            CursorWidthBox.Text = s.CursorWidth.ToString();
            SmartCursoringBox.IsChecked = s.SmartCursoring;
            SelectByTag(PasteDefaultBox, s.DefaultPasteOption);
            OfficeClipboardBox.IsChecked = s.OfficeClipboardBehavior;
            ImageDpiBox.Text = s.DefaultImageResolutionDpi.ToString();
            ImageMaxMbBox.Text = s.MaxImageSizeMb.ToString();
            CompressImagesBox.IsChecked = s.CompressImages;
            PreserveImagesBox.IsChecked = s.PreserveOriginalImages;
            DiscardCroppedBox.IsChecked = s.DiscardCroppedData;
            FieldCodesBox.IsChecked = s.ShowFieldCodes;
            ShowBookmarksBox.IsChecked = s.ShowBookmarks;
            TextBoundariesBox.IsChecked = s.ShowTextBoundaries;
            CropMarksBox.IsChecked = s.ShowCropMarks;
            LayoutGuidesBox.IsChecked = s.ShowLayoutGuides;
            PrintBgBox.IsChecked = s.PrintBackgroundColors;
            PrintHiddenBox.IsChecked = s.PrintHiddenText;
            PrintFieldsBox.IsChecked = s.PrintFieldCodes;
            PrintObjectsBox.IsChecked = s.PrintDrawingObjects;
            PrintCommentsBox.IsChecked = s.PrintComments;
            PrintMarkupBox.IsChecked = s.PrintMarkup;
            SelectByTag(CompatModeBox, s.CompatibilityMode);

            FontPathBox.Text = FontManager.FontDirectory(s.FontLibraryPath);
            AutoUpdateFontsBox.IsChecked = s.AutoUpdateFonts;
            LoadFontList();
            StartFontWatcher();

            foreach (var tab in RibbonTabs)
            {
                var cb = new CheckBox
                {
                    Content = tab,
                    IsChecked = !s.HiddenRibbonTabs.Contains(tab, StringComparer.OrdinalIgnoreCase),
                    Margin = new Thickness(0, 2, 0, 2),
                    Tag = tab,
                };
                RibbonTabPanel.Children.Add(cb);
            }

            QatAbove.IsChecked = s.QatPosition != "below";
            QatBelow.IsChecked = s.QatPosition == "below";
            QatAvailableBox.ItemsSource = QatCatalog
                .Where(c => !s.QuickAccessCommands.Any(q => q.Name == c.Key))
                .Select(c => new QatCommand { Name = c.Key, Label = c.Label })
                .ToList();
            QatList.ItemsSource = s.QuickAccessCommands;

            AddInGrid.ItemsSource = s.AddIns;

            SelectByTag(MacroSecurityBox, s.MacroSecurityLevel);
            VbaAccessBox.IsChecked = s.TrustVbaProjectAccess;
        }

        private void SeedAutoCorrect()
        {
            foreach (var (t, r) in new (string, string)[]
            {
                ("teh", "the"), ("adn", "and"), (" recieve", "receive"),
                ("seperate", "separate"), ("occured", "occurred"), ("wierd", "weird"),
            })
                _settings.AutoCorrectEntries.Add(new AutoCorrectEntry { Trigger = t.Trim(), Replacement = r });
            AutoCorrectGrid.Items.Refresh();
        }

        // ==================== commit ====================

        private void Commit()
        {
            var s = _settings;

            s.UiTheme = TagOf(UiThemeBox); s.ColorScheme = TagOf(ColorSchemeBox);
            s.ShowScreenTips = ScreenTipsBox.IsChecked == true;
            s.UserName = UserNameBox.Text.Trim(); s.Initials = InitialsBox.Text.Trim();
            s.ShowStartScreen = StartScreenBox.IsChecked == true;
            s.OpenNewDocumentAtStartup = NewDocAtStartupBox.IsChecked == true;
            s.CheckForUpdates = CheckUpdatesBox.IsChecked == true;
            s.EnableLivePreview = LivePreviewBox.IsChecked == true;
            s.ShowMiniToolbarOnSelection = MiniToolbarBox.IsChecked == true;

            s.ShowWhiteSpaceBetweenPages = WhiteSpaceBox.IsChecked == true;
            s.ShowBackgroundColors = BgColorsBox.IsChecked == true;
            s.ShowImagePlaceholders = ImagePlaceholdersBox.IsChecked == true;
            s.ShowParagraphMarks = ParaMarksBox.IsChecked == true;
            s.ShowTabs = TabsMarkBox.IsChecked == true;
            s.ShowSpaces = SpacesMarkBox.IsChecked == true;
            s.ShowHiddenText = HiddenTextBox.IsChecked == true;
            s.ShowObjectAnchors = ObjectAnchorsBox.IsChecked == true;
            s.MeasurementUnit = UnitCm.IsChecked == true ? "cm" : UnitMm.IsChecked == true ? "mm" : UnitPt.IsChecked == true ? "pt" : "in";
            s.HardwareAcceleration = HwAccelBox.IsChecked == true;

            s.SpellCheckEnabled = SpellCheckBox.IsChecked == true;
            s.HideSpellingErrors = HideSpellingBox.IsChecked == true;
            s.SpellCheckLanguage = TagOf(SpellLangBox) is { Length: > 0 } lang ? lang : "en-US";
            s.GrammarCheckEnabled = GrammarCheckBox.IsChecked == true;
            s.ContextualGrammar = ContextualGrammarBox.IsChecked == true;
            s.WritingStyle = TagOf(WritingStyleBox);
            s.LanguageToolUrl = LanguageToolBox.Text.Trim();
            s.CustomDictionaries = DictList.Items.Cast<string>().ToList();

            s.AutoCorrectCapitalizeFirst = AcCapFirstBox.IsChecked == true;
            s.AutoCorrectTwoInitialCapitals = AcTwoCapsBox.IsChecked == true;
            s.AutoCorrectReplaceQuotes = AcQuotesBox.IsChecked == true;
            s.AutoCorrectOrdinalNumbers = AcOrdinalsBox.IsChecked == true;

            s.DefaultSaveFormat = TagOf(DefaultFormatBox);
            s.EnableAutosave = AutosaveBox.IsChecked == true;
            s.AutosaveIntervalSeconds = int.TryParse(AutosaveIntervalBox.Text, out var ai) ? Math.Clamp(ai, 5, 3600) : 30;
            s.SaveRecoveryInformation = RecoveryInfoBox.IsChecked == true;
            s.RecoveryLocation = RecoveryLocationBox.Text.Trim();
            s.DefaultSaveLocation = DefaultSaveLocationBox.Text.Trim();
            s.BackupCopies = BackupCopiesBox.IsChecked == true;
            s.VersionRecovery = VersionRecoveryBox.IsChecked == true;

            s.DisplayLanguage = TagOf(DisplayLanguageBox);
            s.AuthoringLanguage = TagOf(AuthoringLanguageBox);
            s.ProofingLanguage = TagOf(ProofingLanguageBox);
            s.MultilingualProofing = MultilingualBox.IsChecked == true;

            s.ReplaceSelectionWhenTyping = ReplaceSelectionBox.IsChecked == true;
            s.DragAndDropEditing = DragDropBox.IsChecked == true;
            s.AutomaticWordSelection = WordSelectBox.IsChecked == true;
            s.SmartCutAndPaste = SmartCutPasteBox.IsChecked == true;
            s.CursorWidth = int.TryParse(CursorWidthBox.Text, out var cw) ? Math.Clamp(cw, 1, 8) : 2;
            s.SmartCursoring = SmartCursoringBox.IsChecked == true;
            s.DefaultPasteOption = TagOf(PasteDefaultBox);
            s.OfficeClipboardBehavior = OfficeClipboardBox.IsChecked == true;
            s.DefaultImageResolutionDpi = int.TryParse(ImageDpiBox.Text, out var dpi) ? Math.Clamp(dpi, 72, 1200) : 300;
            s.MaxImageSizeMb = int.TryParse(ImageMaxMbBox.Text, out var mb) ? Math.Clamp(mb, 1, 500) : 10;
            s.CompressImages = CompressImagesBox.IsChecked == true;
            s.PreserveOriginalImages = PreserveImagesBox.IsChecked == true;
            s.DiscardCroppedData = DiscardCroppedBox.IsChecked == true;
            s.ShowFieldCodes = FieldCodesBox.IsChecked == true;
            s.ShowBookmarks = ShowBookmarksBox.IsChecked == true;
            s.ShowTextBoundaries = TextBoundariesBox.IsChecked == true;
            s.ShowCropMarks = CropMarksBox.IsChecked == true;
            s.ShowLayoutGuides = LayoutGuidesBox.IsChecked == true;
            s.PrintBackgroundColors = PrintBgBox.IsChecked == true;
            s.PrintHiddenText = PrintHiddenBox.IsChecked == true;
            s.PrintFieldCodes = PrintFieldsBox.IsChecked == true;
            s.PrintDrawingObjects = PrintObjectsBox.IsChecked == true;
            s.PrintComments = PrintCommentsBox.IsChecked == true;
            s.PrintMarkup = PrintMarkupBox.IsChecked == true;
            s.CompatibilityMode = TagOf(CompatModeBox);

            s.FontLibraryPath = FontManager.FontDirectory(FontPathBox.Text);
            s.AutoUpdateFonts = AutoUpdateFontsBox.IsChecked == true;
            s.DisabledFonts = FontList.Items.Cast<FontItem>()
                .Where(f => !f.Enabled)
                .Select(f => Path.GetFileName(f.Path))
                .ToList();

            s.HiddenRibbonTabs = RibbonTabPanel.Children.OfType<CheckBox>()
                .Where(cb => cb.IsChecked != true && cb.Tag is string)
                .Select(cb => (string)cb.Tag!).ToList();
            s.QuickAccessCommands = QatList.Items.Cast<QatCommand>().ToList();
            s.QatPosition = QatBelow.IsChecked == true ? "below" : "above";

            s.MacroSecurityLevel = TagOf(MacroSecurityBox);
            s.TrustVbaProjectAccess = VbaAccessBox.IsChecked == true;
        }

        // ==================== buttons ====================

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            Commit();
            _onApply?.Invoke(_settings);
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            Commit();
            _onApply?.Invoke(_settings);
        }

        // ==================== nav / search ====================

        private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var tag = (NavList.SelectedItem as ListBoxItem)?.Tag as string ?? "General";
            foreach (var name in new[] { "General", "Display", "Proofing", "AutoCorrect", "Save", "Language", "Advanced", "Fonts", "Ribbon", "Qat", "AddIns", "Trust" })
            {
                var page = FindName($"Page{name}") as UIElement;
                if (page != null) page.Visibility = name == tag ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            // Simple filter: hide nav items whose label doesn't contain the text.
            var q = SearchBox.Text.Trim();
            foreach (var item in NavList.Items.OfType<ListBoxItem>())
            {
                var label = item.Content as string ?? "";
                item.Visibility = q.Length == 0 || label.Contains(q, StringComparison.OrdinalIgnoreCase)
                    ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void GotoAutoCorrect_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in NavList.Items.OfType<ListBoxItem>())
                if (item.Tag as string == "AutoCorrect") { NavList.SelectedItem = item; break; }
        }

        // ==================== helpers ====================

        private static void SelectByTag(ComboBox box, string tag)
        {
            foreach (ComboBoxItem item in box.Items)
                if ((item.Tag as string) == tag) { box.SelectedItem = item; return; }
            if (box.Items.Count > 0) box.SelectedIndex = 0;
        }

        private static string TagOf(ComboBox box) =>
            (box.SelectedItem as ComboBoxItem)?.Tag as string ?? "";

        /// <summary>Fill the dictionary combo with every Hunspell pair on disk.</summary>
        private void PopulateSpellLanguages(string current)
        {
            SpellLangBox.Items.Clear();
            foreach (var code in SpellCheckService.Instance.AvailableLanguages)
                SpellLangBox.Items.Add(new ComboBoxItem { Content = LanguageDisplayName(code), Tag = code });
            SelectByTag(SpellLangBox, current);
            SpellLangBox.IsEnabled = SpellLangBox.Items.Count > 0;
        }

        private static string LanguageDisplayName(string code) => code.ToUpperInvariant() switch
        {
            "EN-US" => "English (US)",
            "EN-GB" => "English (UK)",
            "EN-AU" => "English (Australia)",
            "EN-CA" => "English (Canada)",
            "EN-ZA" => "English (South Africa)",
            _ => code,
        };

        private static void BrowseFolder(TextBox target)
        {
            var dlg = new OpenFolderDialog { Title = "Select folder" };
            if (dlg.ShowDialog() == true) target.Text = dlg.FolderName;
        }

        // ==================== proofing ====================

        private void DictAdd_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Add custom dictionary",
                Filter = "Dictionary files|*.dic;*.aff|All files|*.*",
                Multiselect = true,
            };
            if (dlg.ShowDialog(this) != true) return;
            var list = DictList.Items.Cast<string>().ToList();
            foreach (var f in dlg.FileNames)
                if (!list.Contains(f, StringComparer.OrdinalIgnoreCase)) list.Add(f);
            DictList.ItemsSource = list;
        }

        private void DictRemove_Click(object sender, RoutedEventArgs e)
        {
            if (DictList.SelectedItem is string s)
            {
                var list = DictList.Items.Cast<string>().ToList();
                list.Remove(s);
                DictList.ItemsSource = list;
            }
        }

        private async void TestLanguageTool_Click(object sender, RoutedEventArgs e)
        {
            var url = LanguageToolBox.Text.Trim();
            var previous = GrammarCheckService.BaseAddress;
            if (url.Length > 0) GrammarCheckService.BaseAddress = url;
            TestStatus.Text = "Testing…";
            IsEnabled = false;
            try
            {
                var (ok, error) = await GrammarCheckService.PingAsync();
                TestStatus.Text = ok ? "Connection OK" : $"Failed: {error}";
            }
            finally
            {
                GrammarCheckService.BaseAddress = previous;
                IsEnabled = true;
            }
        }

        // ==================== autocorrect ====================

        private void AcAdd_Click(object sender, RoutedEventArgs e) => EditAutoCorrect(null);
        private void AcEdit_Click(object sender, RoutedEventArgs e)
        {
            if (AutoCorrectGrid.SelectedItem is AutoCorrectEntry entry) EditAutoCorrect(entry);
        }

        private void EditAutoCorrect(AutoCorrectEntry? existing)
        {
            var win = new TextInputWindow(
                existing == null ? "Add AutoCorrect entry" : "Edit AutoCorrect entry",
                "Trigger (e.g. teh):", existing?.Trigger ?? "") { Owner = this };
            if (win.ShowDialog() != true) return;
            var trigger = win.Value?.Trim() ?? "";
            if (trigger.Length == 0) return;

            var win2 = new TextInputWindow("With:", "", existing?.Replacement ?? "") { Owner = this };
            if (win2.ShowDialog() != true) return;

            if (existing != null)
            {
                existing.Trigger = trigger;
                existing.Replacement = win2.Value ?? "";
            }
            else
            {
                _settings.AutoCorrectEntries.Add(new AutoCorrectEntry { Trigger = trigger, Replacement = win2.Value ?? "" });
            }
            AutoCorrectGrid.Items.Refresh();
        }

        private void AcDelete_Click(object sender, RoutedEventArgs e)
        {
            if (AutoCorrectGrid.SelectedItem is AutoCorrectEntry entry)
            {
                _settings.AutoCorrectEntries.Remove(entry);
                AutoCorrectGrid.Items.Refresh();
            }
        }

        private void AcImport_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "AutoCorrect list|*.json;*.txt|All files|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var text = File.ReadAllText(dlg.FileName);
                if (dlg.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    var entries = JsonSerializer.Deserialize<List<AutoCorrectEntry>>(text);
                    if (entries != null)
                        foreach (var en in entries)
                            if (!string.IsNullOrWhiteSpace(en.Trigger))
                                _settings.AutoCorrectEntries.Add(en);
                }
                else
                {
                    foreach (var line in text.Split('\n'))
                    {
                        var parts = line.Split('\t');
                        if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[0]))
                            _settings.AutoCorrectEntries.Add(new AutoCorrectEntry { Trigger = parts[0].Trim(), Replacement = parts[1].Trim() });
                    }
                }
                AutoCorrectGrid.Items.Refresh();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not import:\n{ex.Message}", "AutoCorrect", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void AcExport_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "AutoCorrect list|*.json", FileName = "autocorrect.json" };
            if (dlg.ShowDialog(this) != true) return;
            File.WriteAllText(dlg.FileName,
                JsonSerializer.Serialize(_settings.AutoCorrectEntries, new JsonSerializerOptions { WriteIndented = true }));
        }

        // ==================== save ====================

        private void BrowseRecovery_Click(object sender, RoutedEventArgs e) => BrowseFolder(RecoveryLocationBox);
        private void BrowseSaveLocation_Click(object sender, RoutedEventArgs e) => BrowseFolder(DefaultSaveLocationBox);

        // ==================== language ====================

        private void ImportLanguagePack_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Import language pack (.dic)",
                Filter = "Dictionary files|*.dic|All files|*.*",
                Multiselect = true,
            };
            if (dlg.ShowDialog(this) != true) return;
            var list = DictList.Items.Cast<string>().ToList();
            foreach (var f in dlg.FileNames)
                if (!list.Contains(f, StringComparer.OrdinalIgnoreCase)) list.Add(f);
            DictList.ItemsSource = list;
            MessageBox.Show(this, "Dictionary added to your custom dictionaries.", "Language", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ==================== fonts ====================

        private void LoadFontList()
        {
            var dir = FontManager.FontDirectory(_settings.FontLibraryPath);
            var files = FontManager.GetFontFiles(dir);
            var disabled = _settings.DisabledFonts;
            FontList.ItemsSource = files.Select(f => new FontItem
            {
                Path = f,
                Name = Path.GetFileNameWithoutExtension(f),
                Enabled = !disabled.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase),
            }).ToList();
            FontCountText.Text = $"{files.Count} font file(s) in {dir}";
        }

        private void StartFontWatcher()
        {
            if (!(_settings.AutoUpdateFonts)) return;
            var dir = FontManager.FontDirectory(_settings.FontLibraryPath);
            try
            {
                _fontWatcher = new FileSystemWatcher(dir, "*")
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
                    EnableRaisingEvents = true,
                };
                _fontWatcher.Created += (_, _) => Dispatcher.Invoke(LoadFontList);
                _fontWatcher.Deleted += (_, _) => Dispatcher.Invoke(LoadFontList);
                _fontWatcher.Renamed += (_, _) => Dispatcher.Invoke(LoadFontList);
            }
            catch { }
        }

        private void BrowseFontFolder_Click(object sender, RoutedEventArgs e) => BrowseFolder(FontPathBox);

        private void RefreshFonts_Click(object sender, RoutedEventArgs e) => LoadFontList();

        private void AddFonts_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Add fonts to library",
                Filter = "Font files|*.ttf;*.otf;*.ttc|All files|*.*",
                Multiselect = true,
            };
            if (dlg.ShowDialog(this) != true) return;
            var added = FontManager.AddFonts(dlg.FileNames, FontPathBox.Text);
            LoadFontList();
            MessageBox.Show(this, $"{added} font(s) added.", "Fonts", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void RemoveFont_Click(object sender, RoutedEventArgs e)
        {
            if (FontList.SelectedItem is not FontItem item) return;
            var name = Path.GetFileName(item.Path);
            if (FontManager.RemoveFont(item.Path, FontPathBox.Text))
            {
                _settings.DisabledFonts.RemoveAll(d => d.Equals(name, StringComparison.OrdinalIgnoreCase));
                LoadFontList();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _fontWatcher?.Dispose();
            base.OnClosed(e);
        }

        // ==================== ribbon / QAT ====================

        private void RibbonImport_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Ribbon layout|*.json" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var layout = JsonSerializer.Deserialize<RibbonLayout>(File.ReadAllText(dlg.FileName));
                if (layout?.HiddenTabs == null) return;
                _settings.HiddenRibbonTabs = layout.HiddenTabs;
                RefreshRibbonTabPanel();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not import layout:\n{ex.Message}", "Ribbon", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void RibbonExport_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "Ribbon layout|*.json", FileName = "ribbon-layout.json" };
            if (dlg.ShowDialog(this) != true) return;
            var hidden = RibbonTabPanel.Children.OfType<CheckBox>()
                .Where(cb => cb.IsChecked != true && cb.Tag is string)
                .Select(cb => (string)cb.Tag!).ToList();
            File.WriteAllText(dlg.FileName,
                JsonSerializer.Serialize(new RibbonLayout { HiddenTabs = hidden }, new JsonSerializerOptions { WriteIndented = true }));
        }

        private void RibbonDefaults_Click(object sender, RoutedEventArgs e)
        {
            _settings.HiddenRibbonTabs.Clear();
            RefreshRibbonTabPanel();
        }

        private void RefreshRibbonTabPanel()
        {
            RibbonTabPanel.Children.Clear();
            foreach (var tab in RibbonTabs)
            {
                RibbonTabPanel.Children.Add(new CheckBox
                {
                    Content = tab,
                    IsChecked = !_settings.HiddenRibbonTabs.Contains(tab, StringComparer.OrdinalIgnoreCase),
                    Margin = new Thickness(0, 2, 0, 2),
                    Tag = tab,
                });
            }
        }

        private sealed class RibbonLayout
        {
            public List<string> HiddenTabs { get; set; } = new();
        }

        // ==================== QAT ====================

        private void QatAdd_Click(object sender, RoutedEventArgs e)
        {
            if (QatAvailableBox.SelectedItem is not QatCommand cmd) return;
            _settings.QuickAccessCommands.Add(cmd);
            RefreshQat();
        }

        private void QatRemove_Click(object sender, RoutedEventArgs e)
        {
            if (QatList.SelectedItem is QatCommand cmd)
            {
                _settings.QuickAccessCommands.Remove(cmd);
                RefreshQat();
            }
        }

        private void QatUp_Click(object sender, RoutedEventArgs e) => QatMove(-1);
        private void QatDown_Click(object sender, RoutedEventArgs e) => QatMove(1);

        private void QatMove(int delta)
        {
            var list = _settings.QuickAccessCommands;
            var idx = QatList.SelectedIndex;
            var to = idx + delta;
            if (idx < 0 || to < 0 || to >= list.Count) return;
            (list[idx], list[to]) = (list[to], list[idx]);
            RefreshQat();
            QatList.SelectedIndex = to;
        }

        private void RefreshQat()
        {
            QatList.ItemsSource = null;
            QatList.ItemsSource = _settings.QuickAccessCommands;
            QatAvailableBox.ItemsSource = QatCatalog
                .Where(c => !_settings.QuickAccessCommands.Any(q => q.Name == c.Key))
                .Select(c => new QatCommand { Name = c.Key, Label = c.Label })
                .ToList();
        }

        // ==================== add-ins ====================

        private void AddInEnable_Click(object sender, RoutedEventArgs e)
        {
            if (AddInGrid.SelectedItem is AddInInfo a) { a.Enabled = true; AddInGrid.Items.Refresh(); }
        }

        private void AddInDisable_Click(object sender, RoutedEventArgs e)
        {
            if (AddInGrid.SelectedItem is AddInInfo a) { a.Enabled = false; AddInGrid.Items.Refresh(); }
        }

        private void AddInRemove_Click(object sender, RoutedEventArgs e)
        {
            if (AddInGrid.SelectedItem is AddInInfo a)
            {
                _settings.AddIns.Remove(a);
                AddInGrid.Items.Refresh();
            }
        }

        private void AddInRefresh_Click(object sender, RoutedEventArgs e)
        {
            // No plugin loader yet — rescan is a no-op placeholder.
            AddInGrid.Items.Refresh();
        }

        // ==================== trust center ====================

        private void TrustCenterSettings_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(this,
                "Additional Trust Center settings (document protection, privacy options) are not yet implemented.",
                "Trust Center", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ==================== misc ====================

        private sealed class FontItem
        {
            public string Path { get; set; } = "";
            public string Name { get; set; } = "";
            public bool Enabled { get; set; } = true;
            public override string ToString() => Name;
        }
    }
}
