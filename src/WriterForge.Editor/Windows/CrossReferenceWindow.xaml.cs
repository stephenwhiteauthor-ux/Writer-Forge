using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Pick a heading/bookmark/caption to cross-reference.</summary>
    public partial class CrossReferenceWindow : Window
    {
        /// <summary>The display text to insert, or null when cancelled.</summary>
        public string? Selected { get; private set; }

        public CrossReferenceWindow(System.Collections.Generic.IEnumerable<string> items)
        {
            InitializeComponent();
            foreach (var item in items) ItemList.Items.Add(item);
            if (ItemList.Items.Count > 0) ItemList.SelectedIndex = 0;
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            Selected = ItemList.SelectedItem as string;
            if (Selected is null) { DialogResult = false; Close(); return; }
            DialogResult = true;
            Close();
        }
    }
}
