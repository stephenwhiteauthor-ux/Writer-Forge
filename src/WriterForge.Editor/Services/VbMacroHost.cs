using System.IO;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.VisualBasic;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Compiles and runs Visual Basic macro code at runtime using Roslyn.
    /// A macro is a .vb file containing a Module with a parameterless
    /// <c>Sub Main()</c> or <c>Sub Main(api As MacroApi)</c>; the api overload
    /// receives the live editor API.
    /// </summary>
    public static class VbMacroHost
    {
        /// <summary>Run VB source. Returns (success, message). Must be called on the UI thread.</summary>
        public static (bool Ok, string Message) Run(string code, MacroApi api)
        {
            try
            {
                // Prepend the API import so `api As MacroApi` resolves unqualified.
                var source = "Imports WriterForge.Editor.Services\n" + code;
                var tree = VisualBasicSyntaxTree.ParseText(source);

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

                var compilation = VisualBasicCompilation.Create(
                    "WriterForgeMacro",
                    new[] { tree },
                    refs,
                    new VisualBasicCompilationOptions(
                        OutputKind.DynamicallyLinkedLibrary,
                        optionStrict: OptionStrict.Off,
                        optionExplicit: false,
                        optionInfer: true));

                using var ms = new MemoryStream();
                var result = compilation.Emit(ms);
                if (!result.Success)
                {
                    var errors = result.Diagnostics
                        .Where(d => d.Severity == DiagnosticSeverity.Error)
                        .Take(8)
                        .Select(d => $"  {d.Id}: {d.GetMessage()} (line {d.Location.GetLineSpan().StartLinePosition.Line + 1})");
                    return (false, "Compile failed:\n" + string.Join("\n", errors));
                }

                ms.Seek(0, SeekOrigin.Begin);
                var asm = Assembly.Load(ms.ToArray());

                var entry = asm.GetTypes()
                    .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                    .Where(m => m.Name is "Main" or "Run" && !m.IsSpecialName)
                    .OrderBy(m => m.Name == "Main" ? 0 : 1)
                    .FirstOrDefault();

                if (entry is null)
                    return (false, "No entry point found — define 'Sub Main()' or 'Sub Main(api As MacroApi)' in a Module.");

                object?[] args = entry.GetParameters().Length switch
                {
                    0 => Array.Empty<object?>(),
                    1 when entry.GetParameters()[0].ParameterType == typeof(MacroApi) => new object?[] { api },
                    _ => new object?[] { api },
                };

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
