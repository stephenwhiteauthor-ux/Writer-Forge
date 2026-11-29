using System;
using System.Collections.Generic;
using TextMateSharp.Grammars;
using TextMateSharp.Model;
using TextMateSharp.Themes;
using Registry = TextMateSharp.Registry.Registry;
using RegistryOptionsClass = TextMateSharp.Grammars.RegistryOptions;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// TextMateSharp-backed syntax highlighting shared by all code blocks.
    /// VS Code .tmLanguage grammars cover far more languages than AvalonEdit's
    /// built-in .xshd set; colors come from the same theme rules VS Code uses.
    /// </summary>
    internal static class TextMateHighlighting
    {
        private static readonly object Gate = new();
        private static RegistryOptionsClass? _locator;
        private static Registry? _registry;
        private static readonly Dictionary<string, Theme?> _themes = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, IGrammar?> _grammars = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Map the app's five code themes onto TextMate theme presets.</summary>
        private static ThemeName MapTheme(string key) => key switch
        {
            "solarized" => ThemeName.SolarizedLight,
            "dark" => ThemeName.Dark,
            "editorial" => ThemeName.QuietLight,
            "grayscale" => ThemeName.HighContrastLight,
            _ => ThemeName.Light,
        };

        private static void Ensure()
        {
            if (_locator is not null) return;
            _locator = new RegistryOptionsClass(ThemeName.Light);
            _registry = new Registry(_locator);
        }

        public static Theme? GetTheme(string themeKey)
        {
            Ensure();
            lock (Gate)
            {
                if (_themes.TryGetValue(themeKey, out var cached)) return cached;
                Theme? t = null;
                try
                {
                    var raw = _locator!.LoadTheme(MapTheme(themeKey));
                    t = Theme.CreateFromRawTheme(raw, _locator);
                }
                catch { }
                _themes[themeKey] = t;
                return t;
            }
        }

        private static readonly Dictionary<string, string> ExtForLang = new(StringComparer.OrdinalIgnoreCase)
        {
            ["csharp"] = ".cs", ["c"] = ".c", ["cpp"] = ".cpp", ["python"] = ".py",
            ["javascript"] = ".js", ["typescript"] = ".ts", ["rust"] = ".rs",
            ["java"] = ".java",
            ["go"] = ".go", ["sql"] = ".sql", ["html"] = ".html", ["css"] = ".css",
            ["json"] = ".json", ["yaml"] = ".yaml", ["powershell"] = ".ps1",
            ["bash"] = ".sh", ["shell"] = ".sh", ["xml"] = ".xml", ["markdown"] = ".md",
        };

        public static IGrammar? GetGrammar(string languageId)
        {
            if (string.IsNullOrWhiteSpace(languageId) || languageId is "text" or "plaintext" or "plain") return null;
            Ensure();
            lock (Gate)
            {
                if (_grammars.TryGetValue(languageId, out var cached)) return cached;
                IGrammar? g = null;
                try
                {
                    var scope = _locator!.GetScopeByLanguageId(languageId);
                    if (string.IsNullOrEmpty(scope) && ExtForLang.TryGetValue(languageId, out var ext))
                        scope = _locator.GetScopeByExtension(ext);
                    if (!string.IsNullOrEmpty(scope))
                        g = _registry!.LoadGrammar(scope);
                }
                catch { }
                _grammars[languageId] = g;
                return g;
            }
        }

        /// <summary>
        /// Tokenize all lines, threading the rule stack so multi-line comments
        /// and strings highlight correctly. Returns per-line (start, length, "#rrggbb") spans.
        /// </summary>
        public static List<List<(int Start, int Length, string Color)>>? Tokenize(
            IGrammar grammar, Theme theme, IReadOnlyList<string> lines)
        {
            try
            {
                IStateStack? state = null;
                var result = new List<List<(int, int, string)>>(lines.Count);
                foreach (var line in lines)
                {
                    var lt = state is null
                        ? grammar.TokenizeLine(line)
                        : grammar.TokenizeLine(line, state, TimeSpan.FromMilliseconds(250));
                    state = lt.RuleStack;
                    var spans = new List<(int, int, string)>();
                    foreach (var tok in lt.Tokens)
                    {
                        var len = tok.EndIndex - tok.StartIndex;
                        if (len <= 0 || tok.StartIndex < 0) continue;
                        var color = ResolveColor(theme, tok.Scopes);
                        if (color is not null) spans.Add((tok.StartIndex, len, color));
                    }
                    result.Add(spans);
                }
                return result;
            }
            catch { return null; }
        }

        private static string? ResolveColor(Theme theme, IList<string> scopes)
        {
            try
            {
                var rules = theme.Match(scopes);
                for (var i = rules.Count - 1; i >= 0; i--)
                {
                    var f = rules[i].foreground;
                    if (f != 0)
                    {
                        var c = theme.GetColor(f);
                        if (!string.IsNullOrEmpty(c)) return c;
                    }
                }
            }
            catch { }
            return null;
        }
    }
}
