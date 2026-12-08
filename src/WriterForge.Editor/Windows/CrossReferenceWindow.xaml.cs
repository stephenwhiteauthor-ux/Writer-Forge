using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Pick a heading/bookmark/caption to cross-reference.</summary>
    public partial class CrossReferenceWindow : Window
    {
        /// <summary>Index of the chosen item, or -1 when cancelled.</summary>
        public int SelectedIndex { get; private set; } = -1;

        public CrossReferenceWindow(System.Collections.Generic.IEnumerable<string> items)
        {
            InitializeComponent();
            foreach (var item in items) ItemList.Items.Add(item);
            if (ItemList.Items.Count > 0) ItemList.SelectedIndex = 0;
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            if (ItemList.SelectedIndex < 0) { DialogResult = false; Close(); return; }
            SelectedIndex = ItemList.SelectedIndex;
            DialogResult = true;
            Close();
        }
    }
}
