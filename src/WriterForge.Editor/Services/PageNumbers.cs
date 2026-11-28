namespace WriterForge.Editor.Services
{
    /// <summary>Page-number formatting shared by the preview and PDF export.</summary>
    public static class PageNumbers
    {
        /// <summary>Format a 1-based page number per the chosen scheme.</summary>
        public static string Format(int number, string? format) => format switch
        {
            "lowerLetter" => Letters(number).ToLowerInvariant(),
            "upperLetter" => Letters(number),
            "lowerRoman" => Roman(number).ToLowerInvariant(),
            "upperRoman" => Roman(number),
            _ => number.ToString(),
        };

        /// <summary>Spreadsheet-style letters: 1→A, 26→Z, 27→AA.</summary>
        private static string Letters(int n)
        {
            var s = "";
            while (n > 0)
            {
                n--;
                s = (char)('A' + n % 26) + s;
                n /= 26;
            }
            return s;
        }

        private static string Roman(int n)
        {
            if (n <= 0 || n > 3999) return n.ToString();
            var sb = new System.Text.StringBuilder();
            foreach (var (v, s) in new[]
            {
                (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"),
                (100, "C"), (90, "XC"), (50, "L"), (40, "XL"),
                (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I"),
            })
                while (n >= v) { sb.Append(s); n -= v; }
            return sb.ToString();
        }
    }
}
