using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.VisualBasic;

namespace WriterForge.Editor.Services
{
    /// <summary>A single problem found by <see cref="CodeCheckService"/>.</summary>
    public sealed record CodeDiagnostic(int Line, int Column, string Severity, string Message);

    /// <summary>
    /// Static code checking for code blocks. C# and VB get real Roslyn
    /// parse + semantic diagnostics; other languages get a lightweight
    /// lexical check (bracket balance, string/comment termination).
    /// </summary>
    public static class CodeCheckService
    {
        private const int MaxDiagnostics = 300;

        /// <summary>Run all applicable checks for a block's language id.</summary>
        public static IReadOnlyList<CodeDiagnostic> Check(string languageId, string text)
        {
            if (string.IsNullOrEmpty(text)) return Array.Empty<CodeDiagnostic>();
            return languageId.ToLowerInvariant() switch
            {
                "csharp" or "c#" or "cs" => CheckRoslyn(text, Microsoft.CodeAnalysis.CSharp.LanguageNames.CSharp),
                "vb" or "vbnet" or "visualbasic" => CheckRoslyn(text, Microsoft.CodeAnalysis.VisualBasic.LanguageNames.VisualBasic),
                "text" or "plaintext" or "diff" or "terminal" or "tree" => Array.Empty<CodeDiagnostic>(),
                _ => CheckLexical(languageId, text),
            };
        }

        /// <summary>True when the language has a real (Roslyn) checker.</summary>
        public static bool HasRealChecker(string languageId) =>
            languageId.Equals("csharp", StringComparison.OrdinalIgnoreCase) ||
            languageId.Equals("c#", StringComparison.OrdinalIgnoreCase) ||
            languageId.Equals("cs", StringComparison.OrdinalIgnoreCase) ||
            languageId.Equals("vb", StringComparison.OrdinalIgnoreCase) ||
            languageId.Equals("vbnet", StringComparison.OrdinalIgnoreCase) ||
            languageId.Equals("visualbasic", StringComparison.OrdinalIgnoreCase);

        // ---------------- Roslyn (C# / VB) ----------------

        private static IReadOnlyList<CodeDiagnostic> CheckRoslyn(string text, string language)
        {
            try
            {
                var tree = language == Microsoft.CodeAnalysis.CSharp.LanguageNames.CSharp
                    ? (SyntaxTree)CSharpSyntaxTree.ParseText(text, path: "snippet.cs")
                    : VisualBasicSyntaxTree.ParseText(text, path: "snippet.vb");

                var refs = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
                    ?.Split(Path.PathSeparator)
                    .Where(p => p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
                    .ToList() ?? new List<MetadataReference>();

                var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
                var comp = language == Microsoft.CodeAnalysis.CSharp.LanguageNames.CSharp
                    ? CSharpCompilation.Create("Snippet", new[] { tree }, refs, options)
                    : VisualBasicCompilation.Create("Snippet", new[] { tree }, refs,
                        new VisualBasicCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

                // Syntax + declaration + method-body diagnostics, errors and warnings.
                var diags = comp.GetDiagnostics()
                    .Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
                    .Where(d => d.Location.IsInSource && d.Location.SourceTree == tree)
                    .OrderBy(d => d.Location.SourceSpan.Start)
                    .Take(MaxDiagnostics)
                    .Select(d =>
                    {
                        var pos = d.Location.GetLineSpan().StartLinePosition;
                        return new CodeDiagnostic(pos.Line + 1, pos.Character + 1,
                            d.Severity == DiagnosticSeverity.Error ? "error" : "warning",
                            $"{d.Id}: {d.GetMessage()}");
                    })
                    .ToList();
                return diags;
            }
            catch
            {
                return Array.Empty<CodeDiagnostic>();
            }
        }

        // ---------------- lexical check (all other languages) ----------------

        private sealed class LangProfile
        {
            public bool LineComment;      // // or #
            public bool HashComment;      // python/bash/yaml/powershell use #
            public bool BlockComment;     // /* */
            public bool HtmlComment;      // <!-- -->
            public char? VerbatimString;  // @"…" in C#-like handled separately; unused
            public bool SingleQuotes;
            public bool DoubleQuotes;
            public bool BacktickStrings;  // js/ts template literals (approximation)
            public bool RawStrings;       // rust r#"…"#, go backtick — approximate with backtick
            public bool FStrings;         // python f-strings still use normal quotes — no-op
        }

        private static LangProfile ProfileFor(string lang) => lang.ToLowerInvariant() switch
        {
            // C-family: // and /* */ comments, ' " strings
            "cpp" or "c" or "c++" or "java" or "javascript" or "js" or "typescript" or "ts"
                or "rust" or "rs" or "go" or "json" or "css" or "sql" or "csharp" =>
                new() { LineComment = true, BlockComment = true, SingleQuotes = true, DoubleQuotes = true, BacktickStrings = lang is "javascript" or "js" or "typescript" or "ts" or "go" or "rust" or "rs" },
            // hash-comment languages
            "python" or "py" or "bash" or "sh" or "powershell" or "ps1" or "yaml" or "yml"
                or "toml" or "ini" or "makefile" or "dockerfile" or "r" or "ruby" or "perl" =>
                new() { HashComment = true, SingleQuotes = true, DoubleQuotes = true },
            "html" or "htm" or "xml" or "svg" or "markdown" or "md" =>
                new() { HtmlComment = true, SingleQuotes = true, DoubleQuotes = true },
            _ => new() { LineComment = true, BlockComment = true, SingleQuotes = true, DoubleQuotes = true },
        };

        private static readonly (char Open, char Close, string Name)[] Brackets =
        {
            ('(', ')', "parenthesis"), ('[', ']', "bracket"), ('{', '}', "brace"),
        };

        private static IReadOnlyList<CodeDiagnostic> CheckLexical(string languageId, string text)
        {
            var p = ProfileFor(languageId);
            var diags = new List<CodeDiagnostic>();
            var stack = new Stack<(char Ch, int Line, int Col, string Name)>();
            var line = 1;
            var col = 1;
            var i = 0;
            var n = text.Length;

            // string state
            char? strQuote = null;
            var strTriple = false;
            var strLine = 0; var strCol = 0;
            var escape = false;
            // comment state
            var inLineComment = false;
            var inBlockComment = false;
            var inHtmlComment = false;

            void Err(int l, int c, string msg) =>
                diags.Add(new CodeDiagnostic(l, c, "error", msg));

            while (i < n && diags.Count < MaxDiagnostics)
            {
                var ch = text[i];
                var next = i + 1 < n ? text[i + 1] : '\0';

                if (ch == '\n') { line++; col = 1; inLineComment = false; i++; continue; }

                if (inLineComment) { col++; i++; continue; }
                if (inHtmlComment)
                {
                    if (ch == '-' && next == '-' && i + 2 < n && text[i + 2] == '>') { inHtmlComment = false; i += 3; col += 3; continue; }
                    col++; i++; continue;
                }
                if (inBlockComment)
                {
                    if (ch == '*' && next == '/') { inBlockComment = false; i += 2; col += 2; continue; }
                    col++; i++; continue;
                }

                if (strQuote is { } q)
                {
                    if (escape) { escape = false; col++; i++; continue; }
                    if (ch == '\\' && q != '`') { escape = true; col++; i++; continue; }
                    if (strTriple)
                    {
                        if (ch == q && next == q && i + 2 < n && text[i + 2] == q)
                        { strQuote = null; strTriple = false; i += 3; col += 3; continue; }
                        col++; i++; continue;
                    }
                    if (ch == q) strQuote = null;
                    col++; i++; continue;
                }

                // comments
                if (p.LineComment && ch == '/' && next == '/') { inLineComment = true; i += 2; col += 2; continue; }
                if (p.HashComment && ch == '#') { inLineComment = true; i++; col++; continue; }
                if (p.BlockComment && ch == '/' && next == '*') { inBlockComment = true; i += 2; col += 2; continue; }
                if (p.HtmlComment && ch == '<' && next == '!' && i + 3 < n && text[i + 2] == '-' && text[i + 3] == '-')
                { inHtmlComment = true; i += 4; col += 4; continue; }

                // strings
                if ((p.DoubleQuotes && ch == '"') || (p.SingleQuotes && ch == '\'') || (p.BacktickStrings && ch == '`'))
                {
                    strQuote = ch; strLine = line; strCol = col; escape = false; strTriple = false;
                    // python triple-quoted strings (docstrings)
                    if (languageId.Equals("python", StringComparison.OrdinalIgnoreCase) &&
                        next == ch && i + 2 < n && text[i + 2] == ch)
                    { strTriple = true; i += 3; col += 3; continue; }
                    col++; i++; continue;
                }

                // brackets
                foreach (var (open, close, name) in Brackets)
                {
                    if (ch == open) { stack.Push((ch, line, col, name)); col++; i++; goto Next; }
                    if (ch == close)
                    {
                        if (stack.Count == 0 || stack.Peek().Ch != open)
                            Err(line, col, $"Unmatched '{ch}' — no opening {name}");
                        else stack.Pop();
                        col++; i++; goto Next;
                    }
                }
                Next:
                col++;
                i++;
            }

            if (strQuote is { } qf)
                Err(strLine, strCol, $"Unterminated string literal (opened with '{qf}')");
            if (inBlockComment)
                Err(line, col, "Unterminated block comment");
            while (stack.Count > 0)
            {
                var (ch, l, c, name) = stack.Pop();
                Err(l, c, $"Unclosed '{ch}' — missing closing {name}");
            }
            return diags;
        }
    }
}
