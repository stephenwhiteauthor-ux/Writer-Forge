using System.IO;
using System.Windows.Documents;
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

        /// <summary>
        /// Effective font library folder (setting override or default).
        /// </summary>
        public static string FontDirectory(string? configuredPath = null)
        {
            var dir = string.IsNullOrWhiteSpace(configuredPath)
                ? Path.Combine(AppDataDir, DefaultFolderName)
                : configuredPath.Trim();
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        // Resolved once and cached — AppSettings.Load() does file IO, too
        // expensive per FontFamilyFor call. OptionsWindow calls Invalidate()
        // when font settings change.
        private static string? _libraryDir;
        private static readonly Dictionary<string, FontFamily> _familyCache = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Library folder from current settings (cached).</summary>
        public static string EffectiveDirectory()
        {
            if (_libraryDir is null)
            {
                string? path = null;
                try { path = AppSettings.Load().FontLibraryPath; } catch { }
                _libraryDir = FontDirectory(path);
            }
            return _libraryDir;
        }

        /// <summary>Drop cached dir + families — call after font settings change.</summary>
        public static void Invalidate()
        {
            _libraryDir = null;
            _familyCache.Clear();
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
            var dir = configuredPath is null ? EffectiveDirectory() : FontDirectory(configuredPath);
            try
            {
                var uri = new Uri(dir + Path.DirectorySeparatorChar);
                return Fonts.GetFontFamilies(uri)
                    .Select(f => PlainName(f.Source))
                    .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch { return new List<string>(); }
        }

        /// <summary>All usable family names: installed system fonts + library fonts, minus disabled.</summary>
        public static List<string> AllFontNames()
        {
            return Fonts.SystemFontFamilies
                .Select(f => f.Source)
                .Concat(GetFontFamilies())
                .Where(IsFontEnabled)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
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
        /// back to a system family of the same name. Results are memoized —
        /// family resolution scans the folder, too expensive per call.
        /// </summary>
        public static FontFamily FontFamilyFor(string familyName, string? configuredPath = null)
        {
            var dir = configuredPath is null ? EffectiveDirectory() : FontDirectory(configuredPath);
            var key = dir + "|" + familyName;
            if (_familyCache.TryGetValue(key, out var cached)) return cached;
            var family = CreateFamily(familyName, dir);
            _familyCache[key] = family;
            return family;
        }

        /// <summary>Normalise a font-family source ("./#Name", "#Name") to the plain name.</summary>
        public static string PlainName(string? source)
        {
            if (string.IsNullOrEmpty(source)) return "";
            var hash = source.LastIndexOf('#');
            return hash >= 0 ? source[(hash + 1)..] : source;
        }

        private static FontFamily CreateFamily(string familyName, string dir)
        {
            var wanted = PlainName(familyName);
            try
            {
                var uri = new Uri(dir + Path.DirectorySeparatorChar);
                var families = Fonts.GetFontFamilies(uri);
                // GetFontFamilies sources look like "./#FamilyName".
                if (families.Any(f => PlainName(f.Source).Equals(wanted, StringComparison.OrdinalIgnoreCase)))
                    // Plain name (no "./#") keeps FontFamily.Source clean for
                    // persistence and RTF round-trips.
                    return new FontFamily(uri, wanted);
            }
            catch { }
            return new FontFamily(familyName);
        }

        /// <summary>
        /// Re-resolve every font in the document through the library so fonts
        /// added after a document was saved still render. Call after load.
        /// </summary>
        public static void RebindDocumentFonts(System.Windows.Documents.FlowDocument document)
        {
            foreach (var inline in BlockTree.AllInlines(document))
            {
                if (inline is TextElement te && te.FontFamily?.Source is { Length: > 0 } src)
                    te.FontFamily = FontFamilyFor(src);
            }
            var paragraphs = BlockTree.AllParagraphs(document).Concat(
                BlockTree.FlowTables(document).SelectMany(BlockTree.CellParagraphs));
            foreach (var para in paragraphs)
            {
                if (para.FontFamily?.Source is { Length: > 0 } src)
                    para.FontFamily = FontFamilyFor(src);
            }
        }
    }
}
