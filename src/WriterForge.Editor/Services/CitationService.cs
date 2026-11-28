using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Formats bibliography sources as in-text citations and reference-list
    /// entries for the supported citation styles (simplified — author/year/
    /// title only, no full bibliographic fields).
    /// </summary>
    public static class CitationService
    {
        public static readonly string[] Styles = { "APA", "MLA", "Chicago", "IEEE" };

        /// <summary>In-text citation, e.g. "(Smith, 2026)". IEEE uses the source's list index.</summary>
        public static string FormatCitation(SourceRecord s, string style, int index = 0) => style switch
        {
            "MLA" => $"({s.Author})",
            "Chicago" => $"({s.Author} {s.Year ?? "n.d."})",
            "IEEE" => $"[{index}]",
            _ => $"({s.Author}, {s.Year ?? "n.d."})",
        };

        /// <summary>Reference-list entry for a bibliography.</summary>
        public static string FormatBibliographyEntry(SourceRecord s, string style) => style switch
        {
            "APA" => $"{s.Author} ({s.Year ?? "n.d."}). {s.Title}.",
            "MLA" => $"{s.Author}. \"{s.Title}.\" {s.Year ?? "n.d."}.",
            "Chicago" => $"{s.Author}. \"{s.Title}.\" {s.Year ?? "n.d."}.",
            "IEEE" => $"{s.Author}, \"{s.Title},\" {s.Year ?? "n.d."}.",
            _ => $"{s.Author} ({s.Year ?? "n.d."}). {s.Title}.",
        };

        /// <summary>Heading text for a bibliography kind.</summary>
        public static string BibliographyHeading(string kind) => kind switch
        {
            "references" => "References",
            "workscited" => "Works Cited",
            _ => "Bibliography",
        };
    }
}
