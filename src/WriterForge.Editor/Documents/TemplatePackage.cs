using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace WriterForge.Editor.Documents
{
    /// <summary>
    /// Serializable definition of one paragraph style inside a .forgedotm
    /// template. All lengths are in DIPs. A null numeric field means "auto"
    /// (inherit / fall back), matching the Paragraph dialog's Auto semantics.
    /// </summary>
    public sealed class TemplateStyleRecord
    {
        /// <summary>Style key, e.g. "StyleNormal", "StyleHeading1", "Custom3".</summary>
        public string Key { get; set; } = "";
        /// <summary>Display name shown in the style gallery.</summary>
        public string Name { get; set; } = "";
        /// <summary>"Paragraph" (default), "Character" or "List" — what the style applies to.</summary>
        public string? StyleType { get; set; }
        public string? FontFamily { get; set; }
        public double? FontSize { get; set; }
        /// <summary>Tri-state: null = inherit from the based-on style.</summary>
        public bool? Bold { get; set; }
        /// <summary>Tri-state: null = inherit from the based-on style.</summary>
        public bool? Italic { get; set; }
        /// <summary>Left | Center | Right | Justify.</summary>
        public string? Alignment { get; set; }
        /// <summary>Font colour, hex RRGGBB (null = automatic / inherit).</summary>
        public string? Color { get; set; }
        /// <summary>Parent style key for property inheritance (null = document default).</summary>
        public string? BasedOn { get; set; }
        /// <summary>Style applied to the paragraph after this one (null = same style).</summary>
        public string? FollowingStyle { get; set; }
        /// <summary>Hide the style from gallery/pane lists.</summary>
        public bool Hidden { get; set; }
        /// <summary>Mark the style as recommended (shown in the Recommended section).</summary>
        public bool Recommended { get; set; }
        /// <summary>Explicit position in the style gallery (null = default ordering).</summary>
        public int? GalleryOrder { get; set; }
        /// <summary>Space before / left / right / after in DIPs (null = auto).</summary>
        public double? MarginLeft { get; set; }
        public double? MarginTop { get; set; }
        public double? MarginRight { get; set; }
        public double? MarginBottom { get; set; }
        /// <summary>Signed first-line/hanging indent in DIPs (null = none).</summary>
        public double? TextIndent { get; set; }
        /// <summary>Absolute line height in DIPs (null = font-derived).</summary>
        public double? LineHeight { get; set; }
        /// <summary>multiple | atLeast | exact.</summary>
        public string? LineHeightRule { get; set; }
        /// <summary>Bottom border thickness in DIPs (heading rule, null = none).</summary>
        public double? RuleBelow { get; set; }

        // Character-level effects (set via the style dialog's Format menu).
        /// <summary>Underline style key: Single/Thick/Dotted/Dashed/DashDot/DashDotDot,
        /// "None" = explicitly off, null = inherit.</summary>
        public string? Underline { get; set; }
        /// <summary>Tri-state strikethrough (null = inherit).</summary>
        public bool? Strikethrough { get; set; }
        /// <summary>"Subscript" | "Superscript" | "Baseline" (null = inherit).</summary>
        public string? Baseline { get; set; }
        /// <summary>Custom tab stops (null = inherit / default tabs).</summary>
        public List<TabStop>? TabStops { get; set; }
        /// <summary>Proofing language as a BCP-47 tag (null = inherit).</summary>
        public string? Language { get; set; }
        /// <summary>Numbering: a <see cref="TextMarkerStyle"/> name (Disc, Decimal,
        /// LowerRoman, …), "None" = explicitly unnumbered, null = inherit.</summary>
        public string? Numbering { get; set; }
        /// <summary>Keyboard chord that applies this style ("Ctrl+Alt+1"), null = none.
        /// Not inherited — shortcuts belong to the style itself.</summary>
        public string? Shortcut { get; set; }

        // Table-style fields (StyleType = "Table").
        /// <summary>Cell border thickness in DIPs (null = none).</summary>
        public double? TableBorder { get; set; }
        /// <summary>Cell shading colour, hex RRGGBB (null = none).</summary>
        public string? TableShading { get; set; }
        /// <summary>Tri-state: bold text in the table's first row (null = inherit/off).</summary>
        public bool? TableHeaderBold { get; set; }

        // Line and Page Breaks flags (Word stores these on styles too).
        public bool WidowOrphan { get; set; } = true;
        public bool KeepWithNext { get; set; }
        public bool KeepLinesTogether { get; set; }
        public bool PageBreakBefore { get; set; }
        public bool SuppressLineNumbers { get; set; }
        public bool NoHyphenate { get; set; }
        public bool MirrorIndents { get; set; }
        public bool ContextualSpacing { get; set; }
    }

    /// <summary>
    /// A WriterForge template (.forgedotm): the equivalent of Word's Normal.dotm.
    /// A ZIP package containing template.json (defaults + styles) and an
    /// optional preview.png thumbnail.
    /// </summary>
    public sealed class TemplatePackage
    {
        public string Format { get; set; } = "forgedotm";
        public int Version { get; set; } = 1;
        public string Name { get; set; } = "Untitled Template";

        /// <summary>Document-level defaults copied into every new document.</summary>
        public DocumentMetadata? Defaults { get; set; }

        /// <summary>Paragraph style definitions; they override built-ins by key.</summary>
        public List<TemplateStyleRecord> Styles { get; set; } = new();

        /// <summary>Path the template was loaded from (not serialized).</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string? SourcePath { get; set; }

        private const string TemplateEntry = "template.json";
        private const string PreviewEntry = "preview.png";

        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        public void Save(string path)
        {
            using var stream = File.Create(path);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

            var jsonEntry = archive.CreateEntry(TemplateEntry);
            using (var writer = new StreamWriter(jsonEntry.Open()))
                writer.Write(JsonSerializer.Serialize(this, JsonOptions));
        }

        public static TemplatePackage Load(string path)
        {
            using var stream = File.OpenRead(path);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

            var entry = archive.GetEntry(TemplateEntry)
                ?? throw new InvalidDataException("Not a WriterForge template: missing template.json");

            using var reader = new StreamReader(entry.Open());
            var pkg = JsonSerializer.Deserialize<TemplatePackage>(reader.ReadToEnd(), JsonOptions)
                ?? throw new InvalidDataException("Template file is empty or corrupt.");
            pkg.SourcePath = path;
            return pkg;
        }

        /// <summary>
        /// The built-in default template — equivalent of Normal.dotm. Captures
        /// the current built-in styles so the factory look matches the app.
        /// </summary>
        public static TemplatePackage CreateDefault()
        {
            var meta = new DocumentMetadata { DefaultFontSize = 14 };
            var styles = Services.ThemeService.BuildStyles(meta)
                .Select(kv => Services.ThemeService.CaptureStyle(kv.Key, kv.Key, kv.Value))
                .ToList();
            // Give the records proper display names.
            var names = EditorControlNames();
            foreach (var s in styles)
                if (names.TryGetValue(s.Key, out var n)) s.Name = n;

            return new TemplatePackage
            {
                Name = "WriterForge Standard",
                Defaults = meta,
                Styles = styles,
            };
        }

        private static Dictionary<string, string> EditorControlNames() => new()
        {
            ["StyleNormal"] = "Normal",
            ["StyleHeading1"] = "Heading 1",
            ["StyleHeading2"] = "Heading 2",
            ["StyleHeading3"] = "Heading 3",
            ["StyleQuote"] = "Quote",
            ["StyleCaption"] = "Caption",
        };
    }
}
