namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Normalises paragraph style keys to heading levels. Tags may be stored
    /// either as "Heading1" (docx-imported/legacy) or "StyleHeading1"
    /// (ribbon-applied resource key) — both map to the same level.
    /// </summary>
    internal static class StyleKeys
    {
        /// <summary>Heading level 1–9, or 0 for non-heading paragraphs.</summary>
        public static int HeadingLevel(string? key)
        {
            if (key is null) return 0;
            var k = key.StartsWith("Style", StringComparison.Ordinal) ? key["Style".Length..] : key;
            return k.Length == "Heading".Length + 1 &&
                   k.StartsWith("Heading", StringComparison.Ordinal) &&
                   k[^1] is >= '1' and <= '9'
                ? k[^1] - '0'
                : 0;
        }

        /// <summary>Style tag for a heading level (1–9); null for body text.</summary>
        public static string? KeyForLevel(int level) => level is >= 1 and <= 9
            ? $"StyleHeading{level}"
            : null;

        /// <summary>True for footnote/endnote paragraph styles (excluded from outline/page flow).</summary>
        public static bool IsNoteStyle(string? key) =>
            key is FootnoteService.FootnoteStyleKey or FootnoteService.EndnoteStyleKey;
    }
}
