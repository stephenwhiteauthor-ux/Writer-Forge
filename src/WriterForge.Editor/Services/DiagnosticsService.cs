using System.IO;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Collects real diagnostic checks for the Help tab's Contact Support
    /// and Feedback panes: environment info, dictionary availability,
    /// storage writability, and document statistics.
    /// </summary>
    public static class DiagnosticsService
    {
        public sealed record Check(string Name, bool Ok, string Detail, string Suggestion);

        /// <summary>Run all checks; returns (checks, fullTextReport).</summary>
        public static (List<Check> Checks, string Report) Collect(int wordCount = 0, string? filePath = null)
        {
            var checks = new List<Check>();

            // Spell-check dictionary present and loaded?
            var dictDir = Path.Combine(AppContext.BaseDirectory, "Dictionaries");
            var aff = Path.Combine(dictDir, "en_US.aff");
            var dic = Path.Combine(dictDir, "en_US.dic");
            var dictOk = File.Exists(aff) && File.Exists(dic) && SpellCheckService.Instance.IsAvailable;
            checks.Add(new Check("Spell-check dictionary",
                dictOk,
                dictOk ? "en_US Hunspell dictionary loaded" : "en_US.aff/.dic missing or failed to load",
                dictOk ? "" : "Reinstall WriterForge or restore the Dictionaries folder next to the executable."));

            // Settings writable?
            var settingsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WriterForge");
            string settingsDetail;
            try
            {
                Directory.CreateDirectory(settingsDir);
                var probe = Path.Combine(settingsDir, ".probe");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                settingsDetail = settingsDir;
                checks.Add(new Check("Settings storage", true, settingsDetail, ""));
            }
            catch (Exception ex)
            {
                settingsDetail = "unwritable: " + ex.Message;
                checks.Add(new Check("Settings storage", false, settingsDetail,
                    "Check that %APPDATA%\\WriterForge is writable."));
            }

            // Free disk space on the document drive
            try
            {
                var root = filePath is { Length: > 0 } ? Path.GetPathRoot(Path.GetFullPath(filePath)) : null;
                var drive = new DriveInfo(root ?? settingsDir);
                var freeGb = drive.AvailableFreeSpace / 1073741824.0;
                var ok = freeGb > 0.1;
                checks.Add(new Check("Disk space", ok, $"{freeGb:F1} GB free on {drive.Name}",
                    ok ? "" : "Free up disk space before saving large documents."));
            }
            catch (Exception ex)
            {
                checks.Add(new Check("Disk space", false, ex.Message, ""));
            }

            // Document saved?
            checks.Add(new Check("Document saved",
                filePath is { Length: > 0 },
                filePath ?? "untitled / not saved",
                filePath is null ? "Use File → Save to persist your work." : ""));

            var report = BuildReport(checks, wordCount, filePath);
            return (checks, report);
        }

        private static string BuildReport(List<Check> checks, int wordCount, string? filePath)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("WriterForge diagnostics");
            sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine($"OS: {Environment.OSVersion}");
            sb.AppendLine($"CLR: {Environment.Version}");
            sb.AppendLine($"Machine: {Environment.MachineName}");
            sb.AppendLine($"64-bit process: {Environment.Is64BitProcess}");
            sb.AppendLine($"Document: {(filePath ?? "(unsaved)")} — {wordCount} words");
            sb.AppendLine();
            sb.AppendLine("Checks:");
            foreach (var c in checks)
                sb.AppendLine($"  [{(c.Ok ? "OK" : "FAIL")}] {c.Name}: {c.Detail}");
            return sb.ToString();
        }
    }
}
