using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Linear-format equation editor: type math syntax, see a live preview,
    /// insert the rendered inlines into the document.
    /// </summary>
    public partial class EquationWindow : Window
    {
        /// <summary>Rendered inlines to insert, or null when cancelled/invalid.</summary>
        public List<Inline>? Result { get; private set; }

        public EquationWindow()
        {
            InitializeComponent();
            Loaded += (_, _) => InputBox.Focus();
        }

        private void Input_Changed(object sender, TextChangedEventArgs e) => UpdatePreview();

        private void UpdatePreview()
        {
            Preview.Inlines.Clear();
            var node = EquationService.Parse(InputBox.Text);
            if (node is null)
            {
                if (!string.IsNullOrWhiteSpace(InputBox.Text))
                    Preview.Inlines.Add(new Run("— can't parse —") { Foreground = System.Windows.Media.Brushes.Gray });
                return;
            }
            foreach (var inline in EquationService.Render(node, 16))
                Preview.Inlines.Add(inline);
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            var node = EquationService.Parse(InputBox.Text);
            if (node is null) return;
            Result = EquationService.Render(node, 13);
            DialogResult = true;
            Close();
        }
    }
}
