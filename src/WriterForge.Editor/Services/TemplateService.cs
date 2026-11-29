using System.IO;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Locates and manages .forgedotm template files — WriterForge's equivalent
    /// of Word's Normal.dotm. The built-in default lives at
    /// %APPDATA%\WriterForge\template.forgedotm and is regenerated if missing
    /// or corrupt; user templates live in %APPDATA%\WriterForge\Templates\.
    /// </summary>
    public static class TemplateService
    {
        public static string AppDataDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WriterForge");

        /// <summary>The master default template (Word's Normal.dotm equivalent).</summary>
        public static string DefaultTemplatePath => Path.Combine(AppDataDir, "template.forgedotm");

        /// <summary>User-created templates.</summary>
        public static string TemplatesDir => Path.Combine(AppDataDir, "Templates");

        public sealed record TemplateInfo(string Name, string Path, bool IsDefault);

        /// <summary>All available templates: the default first, then user templates.</summary>
        public static IReadOnlyList<TemplateInfo> ListTemplates()
        {
            EnsureDefaultTemplate();
            var list = new List<TemplateInfo>();

            var def = TryLoad(DefaultTemplatePath);
            list.Add(new TemplateInfo(def?.Name ?? "WriterForge Standard", DefaultTemplatePath, true));

            if (Directory.Exists(TemplatesDir))
            {
                foreach (var path in Directory.GetFiles(TemplatesDir, "*.forgedotm").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    var pkg = TryLoad(path);
                    list.Add(new TemplateInfo(pkg?.Name ?? Path.GetFileNameWithoutExtension(path), path, false));
                }
            }
            return list;
        }

        /// <summary>
        /// Load the default template, regenerating it if missing/corrupt.
        /// Falls back to an in-memory factory template if even that fails.
        /// </summary>
        public static TemplatePackage LoadDefault()
        {
            EnsureDefaultTemplate();
            try { return TemplatePackage.Load(DefaultTemplatePath); }
            catch { return TemplatePackage.CreateDefault(); }
        }

        /// <summary>Load a template by path; returns null on failure.</summary>
        public static TemplatePackage? TryLoad(string path)
        {
            try { return TemplatePackage.Load(path); }
            catch { return null; }
        }

        /// <summary>Write the built-in default template if absent or unreadable.</summary>
        public static void EnsureDefaultTemplate()
        {
            if (TryLoad(DefaultTemplatePath) is not null) return;
            try
            {
                Directory.CreateDirectory(AppDataDir);
                TemplatePackage.CreateDefault().Save(DefaultTemplatePath);
            }
            catch { /* best effort — New will fall back to built-in styles */ }
        }

        /// <summary>Save a package into the user Templates folder.</summary>
        public static string SaveUserTemplate(TemplatePackage pkg, string fileName)
        {
            Directory.CreateDirectory(TemplatesDir);
            var safe = string.Concat(fileName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var path = Path.Combine(TemplatesDir, safe + ".forgedotm");
            pkg.Save(path);
            return path;
        }

        /// <summary>
        /// Word's "Set as Default": write paragraph-format defaults into the
        /// Normal style record of the built-in template so future documents
        /// inherit them. Font fields on the record are preserved.
        /// </summary>
        public static void SetDefaultParagraphFormat(TemplateStyleRecord patch)
        {
            var pkg = LoadDefault();
            var rec = pkg.Styles.FirstOrDefault(s => s.Key == "StyleNormal");
            if (rec is null)
            {
                rec = new TemplateStyleRecord { Key = "StyleNormal", Name = "Normal" };
                pkg.Styles.Add(rec);
            }
            rec.Alignment = patch.Alignment;
            rec.MarginLeft = patch.MarginLeft;
            rec.MarginTop = patch.MarginTop;
            rec.MarginRight = patch.MarginRight;
            rec.MarginBottom = patch.MarginBottom;
            rec.TextIndent = patch.TextIndent;
            rec.LineHeight = patch.LineHeight;
            rec.LineHeightRule = patch.LineHeightRule;
            rec.WidowOrphan = patch.WidowOrphan;
            rec.KeepWithNext = patch.KeepWithNext;
            rec.KeepLinesTogether = patch.KeepLinesTogether;
            rec.PageBreakBefore = patch.PageBreakBefore;
            rec.SuppressLineNumbers = patch.SuppressLineNumbers;
            rec.NoHyphenate = patch.NoHyphenate;
            rec.MirrorIndents = patch.MirrorIndents;
            rec.ContextualSpacing = patch.ContextualSpacing;
            pkg.Save(DefaultTemplatePath);
        }
    }
}
