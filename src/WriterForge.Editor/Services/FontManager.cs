using System.IO;
using System.Windows.Media;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// User font library. Fonts live in a dedicated folder (default
    /// %LOCALAPPDATA%\WriterForge\Fonts) as .ttf/.otf/.ttc files. WPF can render
    /// them by constructing a FontFamily against the folder URI — no system
    /// installation required. A FileSystemWatcher provides automatic refresh;
    /// Refresh() is the manual equivalent.
    /// </summary>
    public sealed class FontManager
    {
        public const string DefaultFolderName = "Fonts";

        private static string AppDataDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WriterForge");

        /// <summary>Effective font library folder (setting override or default).</summary>
        public static string FontDirectory(string? configuredPath = null)
        {
            var dir = string.IsNullOrWhiteSpace(configuredPath)
                ? Path.Combine(AppDataDir, DefaultFolderName)
                : configuredPath.Trim();
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        public static IEnumerable<string> FontFileExtensions => new[] { ".ttf", ".otf", ".ttc" };

        /// <summary>All font files currently in the library folder (recursive).</summary>
        public static List<string> GetFontFiles(string? configuredPath = null)
        {
            var dir = FontDirectory(configuredPath);
            try
            {
                return Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
                    .Where(f => FontFileExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch { return new List<string>(); }
        }

        /// <summary>Options → Fonts: user-disabled families are hidden from pickers.</summary>
        public static bool IsFontEnabled(string familyName)
        {
            try
            {
                return !AppSettings.Load().DisabledFonts.Contains(familyName, StringComparer.OrdinalIgnoreCase);
            }
            catch { return true; }
        }

        /// <summary>Family names resolvable from the library folder.</summary>
        public static List<string> GetFontFamilies(string? configuredPath = null)
        {
            var dir = FontDirectory(configuredPath);
            try
            {
                var uri = new Uri(dir + Path.DirectorySeparatorChar);
                return Fonts.GetFontFamilies(uri)
                    .Select(f => f.Source)
                    .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch { return new List<string>(); }
        }

        /// <summary>Copy font files into the library. Returns count added.</summary>
        public static int AddFonts(IEnumerable<string> sourcePaths, string? configuredPath = null)
        {
            var dir = FontDirectory(configuredPath);
            var added = 0;
            foreach (var src in sourcePaths)
            {
                try
                {
                    if (!File.Exists(src)) continue;
                    if (!FontFileExtensions.Contains(Path.GetExtension(src), StringComparer.OrdinalIgnoreCase)) continue;
                    var dest = Path.Combine(dir, Path.GetFileName(src));
                    File.Copy(src, dest, overwrite: true);
                    added++;
                }
                catch { }
            }
            return added;
        }

        /// <summary>Remove a font file by path or file name.</summary>
        public static bool RemoveFont(string fileNameOrPath, string? configuredPath = null)
        {
            var dir = FontDirectory(configuredPath);
            var candidates = new[]
            {
                fileNameOrPath,
                Path.Combine(dir, fileNameOrPath),
                Path.Combine(dir, Path.GetFileName(fileNameOrPath)),
            };
            foreach (var p in candidates.Distinct())
            {
                try
                {
                    if (File.Exists(p)) { File.Delete(p); return true; }
                }
                catch { }
            }
            return false;
        }

        /// <summary>
        /// Build a FontFamily that resolves against the library folder, falling
        /// back to a system family of the same name.
        /// </summary>
        public static FontFamily FontFamilyFor(string familyName, string? configuredPath = null)
        {
            var dir = FontDirectory(configuredPath);
            try
            {
                var uri = new Uri(dir + Path.DirectorySeparatorChar);
                var families = Fonts.GetFontFamilies(uri);
                if (families.Any(f => f.Source.Equals(familyName, StringComparison.OrdinalIgnoreCase)))
                    return new FontFamily(uri, $"./#{familyName}");
            }
            catch { }
            return new FontFamily(familyName);
        }
    }
}
