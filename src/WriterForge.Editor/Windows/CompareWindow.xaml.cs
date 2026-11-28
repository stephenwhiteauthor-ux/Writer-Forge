using System.Windows;
using System.Windows.Documents;

namespace WriterForge.Editor.Windows
{
    /// <summary>Read-only viewer for a paragraph-level document comparison.</summary>
    public partial class CompareWindow : Window
    {
        public CompareWindow(FlowDocument diff, string otherName)
        {
            InitializeComponent();
            DiffViewer.Document = diff;
            InfoText.Text = $"Red strikethrough = only in this document; green = only in {otherName}.";
        }
    }
}
