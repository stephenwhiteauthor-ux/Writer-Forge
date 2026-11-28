using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Column count + rule picker (Layout → Columns → More Columns).</summary>
    public partial class ColumnsWindow : Window
    {
        public ColumnsWindow(int columns, bool rule)
        {
            InitializeComponent();
            PresetBox.SelectedIndex = Math.Clamp(columns - 1, 0, 7);
            RuleBox.IsChecked = rule;
        }

        public int ColumnCount { get; private set; } = 1;
        public bool DrawRule { get; private set; }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            ColumnCount = PresetBox.SelectedItem is ComboBoxItem { Tag: string t }
                && int.TryParse(t, out var n) ? Math.Clamp(n, 1, 8) : 1;
            DrawRule = RuleBox.IsChecked == true && ColumnCount > 1;
            DialogResult = true;
            Close();
        }
    }
}
