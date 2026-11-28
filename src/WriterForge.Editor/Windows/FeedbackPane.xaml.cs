using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Send Feedback task pane: compliment / report-a-problem / suggestion
    /// paths. Submissions are queued to the Feedback folder with optional
    /// screenshot + diagnostics, then handed to the mail client.
    /// </summary>
    public partial class FeedbackPane : UserControl
    {
        private readonly Func<int> _wordCount;
        private readonly Func<string?> _filePath;
        private readonly Func<string?> _captureScreenshot;
        private string _mode = "";

        /// <param name="captureScreenshot">Returns a saved PNG path or null.</param>
        public FeedbackPane(Func<int> wordCount, Func<string?> filePath,
            Func<string?> captureScreenshot)
        {
            InitializeComponent();
            _wordCount = wordCount;
            _filePath = filePath;
            _captureScreenshot = captureScreenshot;
        }

        private void Compliment_Click(object sender, RoutedEventArgs e) => ShowNoteForm("compliment");
        private void Suggestion_Click(object sender, RoutedEventArgs e) => ShowNoteForm("suggestion");
        private void Problem_Click(object sender, RoutedEventArgs e)
        {
            _mode = "problem";
            ProblemForm.Visibility = Visibility.Visible;
            NoteForm.Visibility = Visibility.Collapsed;
            ProblemBox.Focus();
        }

        private void ShowNoteForm(string mode)
        {
            _mode = mode;
            NoteForm.Visibility = Visibility.Visible;
            ProblemForm.Visibility = Visibility.Collapsed;
            NotePrompt.Text = mode == "compliment"
                ? "What did you enjoy?"
                : "Describe your feature request:";
            NoteSubmit.Content = mode == "compliment" ? "Send Compliment" : "Send Suggestion";
            NoteBox.Focus();
        }

        private void SubmitProblem_Click(object sender, RoutedEventArgs e) => Submit("problem", ProblemBox.Text);
        private void SubmitNote_Click(object sender, RoutedEventArgs e) => Submit(_mode, NoteBox.Text);

        private void Submit(string kind, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                MessageBox.Show("Please describe your feedback first.", "WriterForge",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var diagnostics = DiagnosticsService.Collect(_wordCount(), _filePath()).Report;
            string? shot = null;
            var wantShot = kind == "problem" && ShotCheck.IsChecked == true;
            var wantDiag = (kind == "problem" && DiagCheck.IsChecked == true)
                || (kind != "problem" && NoteDiagCheck.IsChecked == true);
            if (wantShot) shot = _captureScreenshot();
            var dir = FeedbackService.Queue(kind, text,
                wantDiag ? diagnostics : "(diagnostics not attached)", shot);

            var subject = kind switch
            {
                "compliment" => "WriterForge compliment",
                "suggestion" => "WriterForge feature suggestion",
                _ => "WriterForge problem report",
            };
            var body = Uri.EscapeDataString($"{text}\n\nFeedback saved to: {dir}");
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = $"mailto:feedback@writerforge.local?subject={Uri.EscapeDataString(subject)}&body={body}",
                    UseShellExecute = true,
                });
            }
            catch { /* mail client optional — files are already saved */ }
            try { Process.Start("explorer.exe", $"\"{dir}\""); } catch { }
            MessageBox.Show($"Feedback saved to:\n{dir}", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
            ProblemBox.Clear(); NoteBox.Clear();
            ProblemForm.Visibility = Visibility.Collapsed;
            NoteForm.Visibility = Visibility.Collapsed;
        }
    }
}
