using System.Windows;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Edit the metadata fields persisted in a .wforge package (Title/Author);
    /// Created/Modified are shown read-only. Values are only applied on OK.
    /// </summary>
    public partial class DocumentPropertiesWindow : Window
    {
        public DocumentPropertiesWindow(DocumentMetadata metadata)
        {
            InitializeComponent();
            TitleBox.Text = metadata.Title ?? "";
            AuthorBox.Text = metadata.Author ?? "";
            CreatedText.Text = metadata.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            ModifiedText.Text = metadata.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        }

        /// <summary>Title after OK (null when blank).</summary>
        public string? NewTitle { get; private set; }

        /// <summary>Author after OK (null when blank).</summary>
        public string? NewAuthor { get; private set; }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            NewTitle = string.IsNullOrWhiteSpace(TitleBox.Text) ? null : TitleBox.Text.Trim();
            NewAuthor = string.IsNullOrWhiteSpace(AuthorBox.Text) ? null : AuthorBox.Text.Trim();
            DialogResult = true;
            Close();
        }
    }
}
