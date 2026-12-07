using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Contact Support task pane: issue description, automated diagnostic
    /// checks with suggestions, and support-request actions.
    /// </summary>
    public partial class ContactSupportPane : UserControl
    {
        private readonly Func<int> _wordCount;
        private readonly Func<string?> _filePath;
        private List<DiagnosticsService.Check> _checks = new();
        private string _report = "";

        public ContactSupportPane(Func<int> wordCount, Func<string?> filePath)
        {
            InitializeComponent();
            _wordCount = wordCount;
            _filePath = filePath;
        }

        private void Diagnostics_Click(object sender, RoutedEventArgs e)
        {
            var (checks, report) = DiagnosticsService.Collect(_wordCount(), _filePath());
            _checks = checks;
            _report = report;
            CheckList.ItemsSource = checks.Select(c => new CheckRow(c)).ToList();
        }

        private sealed record CheckRow(DiagnosticsService.Check Check)
        {
            public string Status => Check.Ok ? "✓" : "✗";
            public string Name => Check.Name;
            public string Detail => Check.Detail;
            public string Suggestion => Check.Suggestion;
        }

        private void Email_Click(object sender, RoutedEventArgs e)
        {
            if (_report.Length == 0) Diagnostics_Click(sender, e);
            var subject = "WriterForge support request";
            var body = Uri.EscapeDataString(
                $"Issue:\n{IssueBox.Text}\n\n{_report}");
            OpenMail("support@writerforge.local", subject, body);
        }

        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            if (_report.Length == 0) Diagnostics_Click(sender, e);
            ClipboardWrites.SetText($"Issue:\n{IssueBox.Text}\n\n{_report}");
            MessageBox.Show("Diagnostics copied to the clipboard.", "WriterForge",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void Callback_Click(object sender, RoutedEventArgs e)
        {
            if (_report.Length == 0) Diagnostics_Click(sender, e);
            // Callback requests are queued into the feedback log the same way
            // problem reports are — a support engineer picks them up.
            FeedbackService.Queue("callback", IssueBox.Text, _report);
            MessageBox.Show(
                "Callback request recorded. We'll reach out using the contact details in your issue description.",
                "WriterForge", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        internal static void OpenMail(string to, string subject, string escapedBody)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = $"mailto:{to}?subject={Uri.EscapeDataString(subject)}&body={escapedBody}",
                    UseShellExecute = true,
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not open the mail client: " + ex.Message, "WriterForge",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
