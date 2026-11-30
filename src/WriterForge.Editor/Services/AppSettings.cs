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
}
