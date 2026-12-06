using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Lists the version snapshots embedded in a .wforge package. The chosen
    /// entry is exposed via <see cref="SelectedEntry"/>; the caller decides
    /// whether to open a copy or restore it over the current file.
    /// </summary>
    public partial class VersionHistoryWindow : Window
    {
        public const string ActionOpenCopy = "open-copy";
        public const string ActionRestore = "restore";

        /// <summary>"open-copy" or "restore" after a successful button click.</summary>
        public string? SelectedAction { get; private set; }

        /// <summary>The chosen versions/ entry name inside the package.</summary>
        public string? SelectedEntry { get; private set; }

        public VersionHistoryWindow(string path)
        {
            InitializeComponent();
            var rows = WforgePackage.ListVersions(path)
                .Select(v => new Row(v)).ToList();
            VersionList.ItemsSource = rows;
            if (rows.Count == 0)
            {
                VersionList.IsEnabled = false;
                VersionList.ToolTip = "No saved versions yet — versions are created on each save.";
            }
        }

        private void VersionList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (VersionList.SelectedItem is not null) Choose(ActionOpenCopy);
        }

        private void OpenCopy_Click(object sender, RoutedEventArgs e) => Choose(ActionOpenCopy);

        private void Restore_Click(object sender, RoutedEventArgs e) => Choose(ActionRestore);

        private void Choose(string action)
        {
            if (VersionList.SelectedItem is not Row row) return;
            SelectedAction = action;
            SelectedEntry = row.Entry.Name;
            DialogResult = true;
        }

        private sealed class Row
        {
            public WforgePackage.VersionEntry Entry { get; }
            public string WhenText { get; }
            public string SizeText { get; }

            public Row(WforgePackage.VersionEntry v)
            {
                Entry = v;
                WhenText = v.Timestamp == DateTimeOffset.MinValue
                    ? "(unknown time)"
                    : v.Timestamp.LocalDateTime.ToString("yyyy-MM-dd  HH:mm:ss");
                SizeText = v.Size >= 1024 * 1024
                    ? $"{v.Size / 1024.0 / 1024.0:F1} MB"
                    : $"{v.Size / 1024.0:F0} KB";
            }
        }
    }
}
