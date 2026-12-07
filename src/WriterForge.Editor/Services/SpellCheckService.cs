using System.IO;
using WeCantSpell.Hunspell;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Hunspell-based spell checker. Loads every xx_YY.aff/.dic pair found
    /// under Dictionaries/ (or Global/Dictionaries/) in the application base
    /// directory and lets the user switch between them.
    /// </summary>
    public sealed class SpellCheckService
    {
        private static SpellCheckService? _instance;
        private static readonly object SyncRoot = new();

        public static SpellCheckService Instance
        {
            get
            {
                lock (SyncRoot)
                {
                    return _instance ??= new SpellCheckService();
                }
            }
        }

        private readonly Dictionary<string, WordList?> _lists = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _sessionIgnored = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _userDictionary = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _customWords = new(StringComparer.OrdinalIgnoreCase);
        private readonly string _userDictionaryPath;
        private string _language = "";

        /// <summary>Language codes with a usable dictionary pair on disk ("en-US", "en-GB"…).</summary>
        public IReadOnlyList<string> AvailableLanguages { get; } = Array.Empty<string>();

        /// <summary>The active dictionary language code.</summary>
        public string CurrentLanguage => _language;

        /// <summary>
        /// Options → Language → Multilingual proofing: a word counts as correct
        /// when ANY installed dictionary accepts it (Word's behaviour).
        /// </summary>
        public bool Multilingual { get; set; }

        public bool IsAvailable => Active is not null;

        private SpellCheckService()
        {
            _userDictionaryPath = Path.Combine(AppContext.BaseDirectory, "Dictionaries", "spell_whitelist.txt");
            LoadUserDictionary();

            var dictDir = FindDictionaryDirectory();
            if (dictDir is null) return;

            var langs = Directory.GetFiles(dictDir, "*.aff")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(b => File.Exists(Path.Combine(dictDir, b + ".dic")))
                .Select(b => b.Replace('_', '-'))
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToList();
            AvailableLanguages = langs;
            _language = langs.FirstOrDefault(l => l.Equals("en-US", StringComparison.OrdinalIgnoreCase))
                        ?? langs.FirstOrDefault() ?? "";
        }

        /// <summary>Switch the active dictionary. Returns false for unknown codes.</summary>
        public bool SetLanguage(string language)
        {
            if (!AvailableLanguages.Contains(language, StringComparer.OrdinalIgnoreCase)) return false;
            _language = language;
            return true;
        }

        private WordList? Active
        {
            get
            {
                if (_language.Length == 0) return null;
                if (!_lists.TryGetValue(_language, out var list))
                    _lists[_language] = list = Load(_language);
                return list;
            }
        }

        private WordList? Load(string language)
        {
            var dictDir = FindDictionaryDirectory();
            if (dictDir is null) return null;
            var fileBase = language.Replace('-', '_');
            var aff = Path.Combine(dictDir, fileBase + ".aff");
            var dic = Path.Combine(dictDir, fileBase + ".dic");
            if (!File.Exists(aff) || !File.Exists(dic)) return null;
            try { return WordList.CreateFromFiles(dic, aff); }
            catch { return null; }
        }

        private static string? FindDictionaryDirectory()
        {
            var baseDir = AppContext.BaseDirectory;
            foreach (var candidate in new[]
            {
                Path.Combine(baseDir, "Dictionaries"),
                Path.Combine(baseDir, "Global", "Dictionaries"),
            })
            {
                if (Directory.Exists(candidate) &&
                    Directory.GetFiles(candidate, "*.aff")
                        .Any(a => File.Exists(Path.Combine(candidate,
                            Path.GetFileNameWithoutExtension(a) + ".dic"))))
                {
                    return candidate;
                }
            }
            return null;
        }

        private void LoadUserDictionary()
        {
            try
            {
                if (!File.Exists(_userDictionaryPath)) return;
                foreach (var line in File.ReadAllLines(_userDictionaryPath))
                {
                    var word = line.Trim();
                    if (word.Length > 0) _userDictionary.Add(word);
                }
            }
            catch
            {
                // A missing/unreadable user dictionary shouldn't break spell checking.
            }
        }

        /// <summary>
        /// Options → Proofing → Custom dictionaries: extra word-list files
        /// (one word per line) treated as always-correct.
        /// </summary>
        public void SetCustomDictionaries(IEnumerable<string> paths)
        {
            _customWords.Clear();
            foreach (var path in paths ?? Enumerable.Empty<string>())
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    foreach (var line in File.ReadLines(path))
                    {
                        var w = line.Trim();
                        if (w.Length > 0) _customWords.Add(w);
                    }
                }
                catch { /* unreadable list — skip */ }
            }
        }

        /// <summary>True when the word should NOT be flagged.</summary>
        public bool Check(string word)
        {
            if (_sessionIgnored.Contains(word) || _userDictionary.Contains(word) || _customWords.Contains(word)) return true;
            var hunspell = Active;
            if (hunspell is null) return false;
            try
            {
                if (hunspell.Check(word)) return true;
                if (!Multilingual) return false;
                foreach (var lang in AvailableLanguages)
                {
                    if (lang.Equals(_language, StringComparison.OrdinalIgnoreCase)) continue;
                    var other = Load(lang);
                    if (other is not null && other.Check(word)) return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        public List<string> Suggest(string word)
        {
            var suggestions = new List<string>();
            var hunspell = Active;
            if (hunspell is null) return suggestions;
            try
            {
                var results = hunspell.Suggest(word);
                if (results is not null) suggestions.AddRange(results);
            }
            catch
            {
                // Suggestion failures are non-fatal.
            }
            return suggestions;
        }

        /// <summary>Ignore a word for the rest of the session.</summary>
        public void Ignore(string word) => _sessionIgnored.Add(word);

        /// <summary>Add a word to the persistent user dictionary.</summary>
        public void AddToDictionary(string word)
        {
            if (string.IsNullOrWhiteSpace(word)) return;
            _userDictionary.Add(word);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_userDictionaryPath)!);
                File.AppendAllText(_userDictionaryPath, word + Environment.NewLine);
            }
            catch
            {
                // Persistence failure is non-fatal; the word stays ignored this session.
            }
        }
    }
}
