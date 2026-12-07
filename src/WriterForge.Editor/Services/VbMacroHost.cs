using System.IO;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace WriterForge.Editor.Services
{
    /// <summary>A single compile diagnostic mapped back to user line numbers.</summary>
    public sealed record VbDiagnostic(int Line, int Column, string Severity, string Id, string Message);

    /// <summary>
    /// Compiles and runs Visual Basic macro code at runtime using Roslyn.
    /// A macro is a .vb file containing a Module with a parameterless
    /// <c>Sub Main()</c> or <c>Sub Main(api As MacroApi)</c>; the api overload
    /// receives the live editor API.
    /// </summary>
    public static class VbMacroHost
    {
        private const string ApiImport = "Imports WriterForge.Editor.Services";

        private static VisualBasicCompilation CreateCompilation(string code)
        {
            // Prepend the API import so `api As MacroApi` resolves unqualified.
            var tree = VisualBasicSyntaxTree.ParseText(ApiImport + "\n" + code);

            var refs = new List<MetadataReference>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string? path)
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path) || !seen.Add(path)) return;
                try { refs.Add(MetadataReference.CreateFromFile(path)); } catch { }
            }

            foreach (var p in ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator))
                Add(p);
            Add(typeof(Controls.EditorControl).Assembly.Location);
            Add(typeof(System.Windows.Application).Assembly.Location);

            return VisualBasicCompilation.Create(
                "WriterForgeMacro",
                new[] { tree },
                refs,
                new VisualBasicCompilationOptions(
                    OutputKind.DynamicallyLinkedLibrary,
                    optionStrict: OptionStrict.Off,
                    optionExplicit: false,
                    optionInfer: true));
        }

        /// <summary>
        /// Compile without running. Returns all errors and warnings with
        /// positions in the user's source (the injected import line is removed).
        /// </summary>
        public static IReadOnlyList<VbDiagnostic> Compile(string code)
        {
            try
            {
                var compilation = CreateCompilation(code);
                return compilation.GetDeclarationDiagnostics()
                    .Concat(compilation.GetMethodBodyDiagnostics())
                    .Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
                    .OrderBy(d => d.Location.GetLineSpan().StartLinePosition.Line)
                    .Select(d =>
                    {
                        var pos = d.Location.GetLineSpan().StartLinePosition;
                        // Source line 0 is our injected import; user line 1 is source line 1.
                        return new VbDiagnostic(
                            Math.Max(1, pos.Line),
                            pos.Character + 1,
                            d.Severity == DiagnosticSeverity.Error ? "Error" : "Warning",
                            d.Id,
                            d.GetMessage());
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                return new[] { new VbDiagnostic(1, 1, "Error", "WF000", ex.Message) };
            }
        }

        private static readonly System.Text.RegularExpressions.Regex SubDecl =
            new(@"^\s*Sub\s+([A-Za-z_]\w*)\s*\(",
                System.Text.RegularExpressions.RegexOptions.Multiline |
                System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// Names of every Sub declared at module level — the runnable macro
        /// entry points shown in the editor's Run menu. Parameterless or
        /// MacroApi signatures both qualify; the host validates at invoke time.
        /// </summary>
        public static List<string> EntryPoints(string code)
        {
            var names = new List<string>();
            foreach (System.Text.RegularExpressions.Match m in SubDecl.Matches(code))
            {
                var name = m.Groups[1].Value;
                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                    names.Add(name);
            }
            return names;
        }

        /// <summary>Run VB source. Returns (success, message). Must be called on the UI thread.</summary>
        public static (bool Ok, string Message) Run(string code, MacroApi api, string? entryName = null)
        {
            // Options → Trust Center → "Trust access to the VBA project":
            // VB macros are arbitrary code, so execution requires trust.
            if (!AppSettings.Load().TrustVbaProjectAccess)
                return (false, "VBA project access is not trusted. Enable it under Options → Trust Center.");
            try
            {
                var compilation = CreateCompilation(code);

                using var ms = new MemoryStream();
                var result = compilation.Emit(ms);
                if (!result.Success)
                {
                    var diags = Compile(code).Where(d => d.Severity == "Error").Take(8);
                    return (false, "Compile failed:\n" + string.Join("\n",
                        diags.Select(d => $"  {d.Id}: {d.Message} (line {d.Line})")));
                }

                ms.Seek(0, SeekOrigin.Begin);
                var asm = Assembly.Load(ms.ToArray());

                var methods = asm.GetTypes()
                    .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                    .Where(m => !m.IsSpecialName)
                    .ToList();

                MethodInfo? entry;
                if (entryName is not null)
                {
                    entry = methods.FirstOrDefault(m =>
                        string.Equals(m.Name, entryName, StringComparison.OrdinalIgnoreCase));
                    if (entry is null)
                        return (false, $"Sub '{entryName}' not found in the compiled macro.");
                }
                else
                {
                    entry = methods
                        .Where(m => m.Name is "Main" or "Run")
                        .OrderBy(m => m.Name == "Main" ? 0 : 1)
                        .FirstOrDefault()
                        ?? methods.FirstOrDefault(m => m.GetParameters().Length <= 1);
                    if (entry is null)
                        return (false, "No runnable Sub found — pick one from the Run menu or define 'Sub Main(api As MacroApi)'.");
                }

                var ps = entry.GetParameters();
                if (ps.Length > 1 || (ps.Length == 1 && ps[0].ParameterType != typeof(MacroApi)))
                    return (false, $"Sub '{entry.Name}' has an unsupported signature — use () or (api As MacroApi).");

                object?[] args = ps.Length == 0 ? Array.Empty<object?>() : new object?[] { api };

                try
                {
                    entry.Invoke(null, args);
                }
                catch (TargetInvocationException tie)
                {
                    return (false, $"Runtime error: {tie.InnerException?.Message}");
                }

                return (true, api.Output.Length > 0 ? api.Output : "Macro completed.");
            }
            catch (Exception ex)
            {
                return (false, $"Macro failed: {ex.Message}");
            }
        }
    }
}
