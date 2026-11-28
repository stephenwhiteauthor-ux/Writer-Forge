using System.IO;
using System.Reflection;
using System.Text;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// English thesaurus backed by the public-domain Moby Thesaurus
    /// (Grady Ward, ~30k headwords). Each line is
    /// "headword,synonym,synonym,...". Loaded lazily from an embedded
    /// resource; lookups are exact then case-insensitive.
    /// </summary>
    public static class ThesaurusService
    {
        private static Dictionary<string, string[]>? _exact;
        private static Dictionary<string, string[]>? _lower;
        private static readonly object Sync = new();

        public static bool IsAvailable => Load() is not null;

        private static Dictionary<string, string[]>? Load()
        {
            lock (Sync)
            {
                if (_exact is not null) return _exact;
                try
                {
                    var asm = typeof(ThesaurusService).Assembly;
                    using var stream = asm.GetManifestResourceStream(
                        "WriterForge.Editor.Services.mthesaur.txt");
                    if (stream is null) return null;
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    var exact = new Dictionary<string, string[]>(StringComparer.Ordinal);
                    var lower = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
                    string? line;
                    while ((line = reader.ReadLine()) is not null)
                    {
                        var comma = line.IndexOf(',');
                        if (comma <= 0) continue;
                        var head = line[..comma].Trim();
                        var syns = line[(comma + 1)..]
                            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                        if (head.Length == 0 || syns.Length == 0) continue;
                        exact[head] = syns;
                        lower.TryAdd(head, syns);
                    }
                    _exact = exact;
                    _lower = lower;
                    return exact;
                }
                catch
                {
                    return null;
                }
            }
        }

        /// <summary>Synonyms for a word, or empty when unknown.</summary>
        public static IReadOnlyList<string> Synonyms(string word)
        {
            var table = Load();
            if (table is null) return Array.Empty<string>();
            var key = word.Trim();
            if (key.Length == 0) return Array.Empty<string>();
            if (_exact!.TryGetValue(key, out var syns)) return syns;
            if (_lower!.TryGetValue(key, out syns)) return syns;
            // try capitalized / lowercased forms
            if (_lower!.TryGetValue(key.ToLowerInvariant(), out syns)) return syns;
            return Array.Empty<string>();
        }

        /// <summary>True when the word has a thesaurus entry.</summary>
        public static bool Contains(string word)
        {
            var table = Load();
            if (table is null) return false;
            var key = word.Trim();
            return _exact!.ContainsKey(key) || _lower!.ContainsKey(key);
        }
    }
}
