using System.IO;
using System.Reflection;
using System.Text;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// English (US) hyphenation via Liang's algorithm — the same method TeX
    /// uses. Loads the embedded hyph-en-us.pat.txt pattern set plus the
    /// hyph-en-us.hyp.txt exception list (TeX hyphenation patterns,
    /// public domain / LPPL). Returns break offsets into a word; U+00AD
    /// soft hyphens inserted at those points are honored by WPF as
    /// discretionary line-break opportunities.
    /// </summary>
    public static class HyphenationService
    {
        private const int MinLeft = 2, MinRight = 3;
        private const string PatResource = "WriterForge.Editor.Services.hyph-en-us.pat.txt";
        private const string HypResource = "WriterForge.Editor.Services.hyph-en-us.hyp.txt";

        private sealed class Pat
        {
            public required string Letters;
            public required byte[] Digits; // len = Letters.Length + 1
        }

        private static readonly Lazy<(List<Pat> Patterns, Dictionary<string, HashSet<int>> Exceptions)> Data =
            new(Load, isThreadSafe: true);

        /// <summary>
        /// Hyphenation break offsets for a word — offset i means a break is
        /// allowed before word[i] (i.e. after i characters).
        /// </summary>
        public static List<int> Hyphenate(string word)
        {
            var result = new List<int>();
            var w = word.Trim().ToLowerInvariant();
            if (w.Length < MinLeft + MinRight + 1 || !w.All(char.IsLetter)) return result;

            var (patterns, exceptions) = Data.Value;
            if (exceptions.TryGetValue(w, out var ex))
            {
                result.AddRange(ex);
                return result;
            }

            // Liang: pad with dots — ".word."
            var ext = "." + w + ".";
            var levels = new byte[ext.Length + 1];

            foreach (var p in patterns)
            {
                var letters = p.Letters;
                var start = 0;
                while (start + letters.Length <= ext.Length)
                {
                    var idx = ext.IndexOf(letters, start, StringComparison.Ordinal);
                    if (idx < 0) break;
                    var digits = p.Digits;
                    for (var k = 0; k < digits.Length; k++)
                    {
                        var pos = idx + k;
                        if (pos < levels.Length && digits[k] > levels[pos])
                            levels[pos] = digits[k];
                    }
                    start = idx + 1;
                }
            }

            // break before ext[i] is allowed when levels[i] is odd.
            // ext[0]='.', word chars at ext[1..w.Length] → word offset = i-1.
            for (var i = MinLeft + 1; i <= ext.Length - MinRight - 1; i++)
            {
                if (levels[i] % 2 == 1)
                    result.Add(i - 1);
            }
            return result;
        }

        /// <summary>Insert U+00AD soft hyphens at every legal break point.</summary>
        public static string WithSoftHyphens(string word)
        {
            var breaks = Hyphenate(word);
            if (breaks.Count == 0) return word;
            var set = new HashSet<int>(breaks);
            var sb = new StringBuilder(word.Length + breaks.Count);
            for (var i = 0; i <= word.Length; i++)
            {
                if (set.Contains(i)) sb.Append((char)0x00AD);
                if (i < word.Length) sb.Append(word[i]);
            }
            return sb.ToString();
        }

        /// <summary>Word hyphenated with visible "-" at break points, for preview.</summary>
        public static string HyphenatedPreview(string word)
        {
            var breaks = Hyphenate(word);
            if (breaks.Count == 0) return word;
            var set = new HashSet<int>(breaks);
            var sb = new StringBuilder();
            for (var i = 0; i < word.Length; i++)
            {
                if (i > 0 && set.Contains(i)) sb.Append('-');
                sb.Append(word[i]);
            }
            return sb.ToString();
        }

        /// <summary>Remove soft hyphens previously inserted by WithSoftHyphens.</summary>
        public static string StripSoftHyphens(string text) => text.Replace(((char)0x00AD).ToString(), "");

        // ---------- pattern loading ----------

        private static (List<Pat>, Dictionary<string, HashSet<int>>) Load()
        {
            var asm = Assembly.GetExecutingAssembly();
            var patterns = new List<Pat>(5000);
            using (var stream = asm.GetManifestResourceStream(PatResource))
            using (var reader = new StreamReader(stream!))
            {
                string? line;
                while ((line = reader.ReadLine()) is not null)
                {
                    var p = line.Trim();
                    if (p.Length == 0) continue;
                    if (TryParsePattern(p, out var pat)) patterns.Add(pat);
                }
            }

            var exceptions = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
            using (var stream = asm.GetManifestResourceStream(HypResource))
            using (var reader = new StreamReader(stream!))
            {
                string? line;
                while ((line = reader.ReadLine()) is not null)
                {
                    var p = line.Trim();
                    if (p.Length == 0) continue;
                    // "acad-e-my" → word "academy", breaks before offsets 4,6
                    var breaks = new HashSet<int>();
                    var clean = new StringBuilder();
                    foreach (var ch in p)
                    {
                        if (ch == '-') { breaks.Add(clean.Length); continue; }
                        clean.Append(char.ToLowerInvariant(ch));
                    }
                    exceptions[clean.ToString()] = breaks;
                }
            }
            return (patterns, exceptions);
        }

        /// <summary>
        /// Parse a TeX pattern like ".ach4", "a5bal", "week1n", "z3o1phr".
        /// Letters/dots form the match string; digits become break weights at
        /// the gap before the following char (trailing digit = after last char).
        /// </summary>
        private static bool TryParsePattern(string raw, out Pat pat)
        {
            pat = null!;
            var letters = new StringBuilder();
            var digits = new List<byte> { 0 };
            foreach (var ch in raw)
            {
                if (ch is >= '0' and <= '9')
                {
                    // multi-digit weights are rare; accumulate into current slot
                    digits[digits.Count - 1] = (byte)Math.Min(9,
                        digits[digits.Count - 1] * 10 + (ch - '0'));
                }
                else
                {
                    letters.Append(char.ToLowerInvariant(ch));
                    digits.Add(0);
                }
            }
            if (letters.Length == 0) return false;
            pat = new Pat { Letters = letters.ToString(), Digits = digits.ToArray() };
            return true;
        }
    }
}
