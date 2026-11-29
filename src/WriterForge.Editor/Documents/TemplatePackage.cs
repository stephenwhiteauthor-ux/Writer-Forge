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
        public string? FontFamily { get; set; }
        public double? FontSize { get; set; }
        public bool Bold { get; set; }
        public bool Italic { get; set; }
        /// <summary>Left | Center | Right | Justify.</summary>
        public string? Alignment { get; set; }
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
