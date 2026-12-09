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
        /// <summary>Spell-check dictionary language code, e.g. "en-US" or "en-GB".</summary>
        public string SpellCheckLanguage { get; set; } = "en-US";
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

        /// <summary>Insert soft hyphens at Liang-algorithm break points throughout the document.</summary>
        public bool AutoHyphenation { get; set; }

        /// <summary>Keep all open windows scrolled to the same paragraph.</summary>
        public bool SyncScrolling { get; set; }

        /// <summary>Named block authors (Developer > Block Authors).</summary>
        public List<string> Authors { get; set; } = new();
        /// <summary>Author stamped on new comments/tracked changes.</summary>
        public string DefaultAuthor { get; set; } = "";
        /// <summary>Character names counted by Review → Writing Analysis.</summary>
        public List<string> CharacterNames { get; set; } = new();
        /// <summary>Developer > Legacy Tools: shaded form fields.</summary>
        public bool FormFieldShading { get; set; }

        /// <summary>Most recently applied font families, newest first (Font box).</summary>
        public List<string> RecentFonts { get; set; } = new();

        /// <summary>Most recently opened/saved .wforge/.docx files, newest first.</summary>
        public List<string> RecentFiles { get; set; } = new();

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
        /// <summary>Last time the GitHub releases feed was polled (update notify baseline).</summary>
        public DateTimeOffset? LastUpdateCheckUtc { get; set; }
        public bool EnableLivePreview { get; set; } = true;
        public bool ShowMiniToolbarOnSelection { get; set; } = true;

        // ---- Display ----
        public bool ShowWhiteSpaceBetweenPages { get; set; } = true;
        public bool ShowBackgroundColors { get; set; } = true;
        public bool ShowImagePlaceholders { get; set; }
        public bool ShowParagraphMarks { get; set; }
        public bool ShowTabs { get; set; }
        public bool ShowSpaces { get; set; }
        /// <summary>in | cm | mm | pt</summary>
        public string MeasurementUnit { get; set; } = "in";
        public bool HardwareAcceleration { get; set; } = true;

        // ---- Proofing ----
        public bool HideSpellingErrors { get; set; }
        public bool CheckGrammarAsYouType { get; set; } = true;
        public bool ContextualGrammar { get; set; }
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
        public string ProofingLanguage { get; set; } = "en-US";
        public bool MultilingualProofing { get; set; }

        // ---- Advanced: editing ----
        public bool ReplaceSelectionWhenTyping { get; set; } = true;
        public bool DragAndDropEditing { get; set; } = true;
        public bool AutomaticWordSelection { get; set; } = true;
        public bool SmartCutAndPaste { get; set; } = true;
        public bool SmartCursoring { get; set; } = true;

        // ---- Advanced: cut/copy/paste ----
        /// <summary>keep-source | merge | keep-text</summary>
        public string DefaultPasteOption { get; set; } = "keep-source";
        public bool OfficeClipboardBehavior { get; set; } = true;

        // ---- Advanced: document display ----
        public bool ShowFieldCodes { get; set; }
        public bool ShowBookmarks { get; set; }
        public bool ShowTextBoundaries { get; set; }
        public bool ShowLayoutGuides { get; set; } = true;

        // ---- Advanced: print ----
        public bool PrintBackgroundColors { get; set; }
        public bool PrintDrawingObjects { get; set; } = true;
        public bool PrintComments { get; set; } = true;
        public bool PrintMarkup { get; set; }

        // ---- Customize Ribbon ----
        public List<string> HiddenRibbonTabs { get; set; } = new();

        // ---- Trust Center ----
        /// <summary>disable-all | notify | signed-only | enable-all</summary>
        public string MacroSecurityLevel { get; set; } = "notify";
        /// <summary>Allow VB macros (.vbmacro / VB editor) to execute. Default on so the
        /// built-in macro feature works; untick to block all VB execution.</summary>
        public bool TrustVbaProjectAccess { get; set; } = true;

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

}
