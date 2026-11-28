using System.IO;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Queues feedback submissions (compliment / problem / suggestion /
    /// callback) as timestamped folders under %APPDATA%/WriterForge/Feedback
    /// containing description.txt and diagnostics.txt.
    /// </summary>
    public static class FeedbackService
    {
        public static string FeedbackRoot =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "WriterForge", "Feedback");

        /// <summary>Write a feedback entry; returns the folder path.</summary>
        public static string Queue(string kind, string description, string diagnostics,
            string? screenshotPath = null)
        {
            var dir = Path.Combine(FeedbackRoot,
                DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + kind);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "description.txt"),
                $"Kind: {kind}\n\n{description}");
            File.WriteAllText(Path.Combine(dir, "diagnostics.txt"), diagnostics);
            if (screenshotPath is { Length: > 0 } && File.Exists(screenshotPath))
            {
                try { File.Copy(screenshotPath, Path.Combine(dir, "screenshot.png"), overwrite: true); }
                catch { /* non-fatal */ }
            }
            return dir;
        }
    }
}
