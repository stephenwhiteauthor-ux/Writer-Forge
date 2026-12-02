using System.IO;
using System.Text.Json;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Per-user application settings, persisted as JSON under
    /// %APPDATA%\WriterForge\settings.json.
    /// </summary>
    public sealed class AppSettings
    {
        /// <summary>LanguageTool server base URL (…/v2). Empty = public API.</summary>
        public string LanguageToolUrl { get; set; } = "";

        public bool SpellCheckEnabled { get; set; } = true;
        public bool GrammarCheckEnabled { get; set; } = true;

        // Design defaults for new documents (set via Design → Set as Default).
        public string? DefaultThemeName { get; set; }
        public string? DefaultHeadingFont { get; set; }
        public string? DefaultBodyFont { get; set; }
        public double? DefaultFontSize { get; set; }
        public string? DefaultAccentColor { get; set; }
        public string? DefaultStyleSet { get; set; }
        public string? DefaultSpacing { get; set; }

        /// <summary>Saved Quick Parts (AutoText) snippets, app-wide.</summary>
        public List<QuickPart> QuickParts { get; set; } = new();

        /// <summary>Macro Security: allow running/recording macros (Developer tab).</summary>
        public bool MacrosEnabled { get; set; } = true;

        /// <summary>Saved equation gallery (LaTeX snippets), app-wide.</summary>
        public List<string> SavedEquations { get; set; } = new();

        // Equation preferences (Mathematics > Preferences).
        /// <summary>unicode | ascii | latex | visual</summary>
        public string DefaultMathSyntax { get; set; } = "unicode";
        public bool MathAutoConvert { get; set; } = true;
        public double MathFontSize { get; set; } = 18;
        public string MathFontFamily { get; set; } = "Cambria Math";

        /// <summary>Default equation number format: "(n)", "[n]", "(n.n)", "(A.n)".</summary>
        public string MathNumberStyle { get; set; } = "(n)";

        /// <summary>Insert soft hyphens at Liang-algorithm break points throughout the document.</summary>
        public bool AutoHyphenation { get; set; }

        /// <summary>Keep all open windows scrolled to the same paragraph.</summary>
        public bool SyncScrolling { get; set; }

        /// <summary>Named block authors (Developer > Block Authors).</summary>
        public List<string> Authors { get; set; } = new();
        /// <summary>Author stamped on new comments/tracked changes.</summary>
        public string DefaultAuthor { get; set; } = "";
        /// <summary>Developer > Legacy Tools: shaded form fields.</summary>
        public bool FormFieldShading { get; set; }

        /// <summary>Most recently applied font families, newest first (Font box).</summary>
        public List<string> RecentFonts { get; set; } = new();

        // ==================== Options window ====================

        // ---- General ----
        /// <summary>office | dark | light | system</summary>
        public string UiTheme { get; set; } = "system";
        public string ColorScheme { get; set; } = "blue";
        public bool ShowScreenTips { get; set; } = true;
        public string UserName { get; set; } = "";
        public string Initials { get; set; } = "";
        public bool ShowStartScreen { get; set; } = true;
        public bool OpenNewDocumentAtStartup { get; set; }
        public bool CheckForUpdates { get; set; } = true;
        public bool EnableLivePreview { get; set; } = true;
        public bool ShowMiniToolbarOnSelection { get; set; } = true;

        // ---- Display ----
        public bool ShowWhiteSpaceBetweenPages { get; set; } = true;
        public bool ShowBackgroundColors { get; set; } = true;
        public bool ShowImagePlaceholders { get; set; }
        public bool ShowParagraphMarks { get; set; }
        public bool ShowTabs { get; set; }
        public bool ShowSpaces { get; set; }
        public bool ShowHiddenText { get; set; }
        public bool ShowObjectAnchors { get; set; }
        /// <summary>in | cm | mm | pt</summary>
        public string MeasurementUnit { get; set; } = "in";
        public bool HardwareAcceleration { get; set; } = true;

        // ---- Proofing ----
        public bool HideSpellingErrors { get; set; }
        public bool CheckGrammarAsYouType { get; set; } = true;
        public bool ContextualGrammar { get; set; }
        /// <summary>formal | casual | technical</summary>
        public string WritingStyle { get; set; } = "formal";
        public List<string> CustomDictionaries { get; set; } = new();

        /// <summary>AutoCorrect "replace as you type" entries (trigger → replacement).</summary>
        public List<AutoCorrectEntry> AutoCorrectEntries { get; set; } = new();
        public bool AutoCorrectCapitalizeFirst { get; set; } = true;
        public bool AutoCorrectTwoInitialCapitals { get; set; }
        public bool AutoCorrectReplaceQuotes { get; set; } = true;
        public bool AutoCorrectOrdinalNumbers { get; set; } = true;

        // ---- Save ----
        /// <summary>Default export format: docx | odt | rtf | txt | html</summary>
        public string DefaultSaveFormat { get; set; } = "docx";
        public bool EnableAutosave { get; set; } = true;
        public int AutosaveIntervalSeconds { get; set; } = 30;
        public bool SaveRecoveryInformation { get; set; } = true;
        public string RecoveryLocation { get; set; } = "";
        public string DefaultSaveLocation { get; set; } = "";
        public bool BackupCopies { get; set; } = true;
        public bool VersionRecovery { get; set; } = true;

        // ---- Language ----
        public string DisplayLanguage { get; set; } = "";
        public string AuthoringLanguage { get; set; } = "en-US";
        public string ProofingLanguage { get; set; } = "en-US";
        public bool MultilingualProofing { get; set; }

        // ---- Advanced: editing ----
        public bool ReplaceSelectionWhenTyping { get; set; } = true;
        public bool DragAndDropEditing { get; set; } = true;
        public bool AutomaticWordSelection { get; set; } = true;
        public bool SmartCutAndPaste { get; set; } = true;
        public int CursorWidth { get; set; } = 2;
        public bool SmartCursoring { get; set; } = true;

        // ---- Advanced: cut/copy/paste ----
        /// <summary>keep-source | merge | keep-text</summary>
        public string DefaultPasteOption { get; set; } = "keep-source";
        public bool OfficeClipboardBehavior { get; set; } = true;

        // ---- Advanced: images ----
        public int DefaultImageResolutionDpi { get; set; } = 300;
        public bool CompressImages { get; set; } = true;
        public int MaxImageSizeMb { get; set; } = 10;
        public bool PreserveOriginalImages { get; set; }
        public bool DiscardCroppedData { get; set; }

        // ---- Advanced: document display ----
        public bool ShowFieldCodes { get; set; }
        public bool ShowBookmarks { get; set; }
        public bool ShowTextBoundaries { get; set; }
        public bool ShowCropMarks { get; set; }
        public bool ShowLayoutGuides { get; set; } = true;

        // ---- Advanced: print ----
        public bool PrintBackgroundColors { get; set; }
        public bool PrintHiddenText { get; set; }
        public bool PrintFieldCodes { get; set; }
        public bool PrintDrawingObjects { get; set; } = true;
        public bool PrintComments { get; set; } = true;
        public bool PrintMarkup { get; set; }

        // ---- Advanced: compatibility ----
        /// <summary>current | word2016 | word2013 | word2010 | odf</summary>
        public string CompatibilityMode { get; set; } = "current";

        // ---- Customize Ribbon / QAT ----
        public List<string> HiddenRibbonTabs { get; set; } = new();
        public List<QatCommand> QuickAccessCommands { get; set; } = new();
        /// <summary>above | below</summary>
        public string QatPosition { get; set; } = "above";

        // ---- Add-Ins ----
        public List<AddInInfo> AddIns { get; set; } = new();

        // ---- Trust Center ----
        /// <summary>disable-all | notify | signed-only | enable-all</summary>
        public string MacroSecurityLevel { get; set; } = "notify";
        public bool TrustVbaProjectAccess { get; set; }

        // ---- Fonts (user font library) ----
        /// <summary>Folder scanned for user-installed fonts.</summary>
        public string FontLibraryPath { get; set; } = "";
        public bool AutoUpdateFonts { get; set; } = true;
        public List<string> DisabledFonts { get; set; } = new();

        private static string SettingsDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WriterForge");

        private static string SettingsPath => Path.Combine(SettingsDirectory, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                }
            }
            catch
            {
                // Corrupt settings fall back to defaults.
            }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                // Settings persistence failure is non-fatal.
            }
        }
    }

    /// <summary>A named reusable text snippet (Word's Quick Parts / AutoText).</summary>
    public sealed class QuickPart
    {
        public string Name { get; set; } = "";
        public string Text { get; set; } = "";
    }

    /// <summary>AutoCorrect "replace as you type" rule.</summary>
    public sealed class AutoCorrectEntry
    {
        public string Trigger { get; set; } = "";
        public string Replacement { get; set; } = "";
    }

    /// <summary>A command pinned to the Quick Access Toolbar.</summary>
    public sealed class QatCommand
    {
        public string Name { get; set; } = "";
        public string Label { get; set; } = "";
    }

    /// <summary>A registered add-in entry (no plugin system yet — stored for the Add-Ins page).</summary>
    public sealed class AddInInfo
    {
        public string Name { get; set; } = "";
        public string Vendor { get; set; } = "";
        public string Version { get; set; } = "";
        public bool Enabled { get; set; } = true;
    }
}
