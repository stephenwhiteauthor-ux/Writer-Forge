using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Pick matrix dimensions and fences, then insert via callback.</summary>
    public partial class MathMatrixWindow : Window
    {
        private readonly Action<int, int, string, string, string> _onInsert;

        public MathMatrixWindow(Action<int, int, string, string, string> onInsert)
        {
            _onInsert = onInsert;
            InitializeComponent();
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(RowsBox.Text, out var r) || r < 1) r = 2;
            if (!int.TryParse(ColsBox.Text, out var c) || c < 1) c = 2;
            r = System.Math.Clamp(r, 1, 12);
            c = System.Math.Clamp(c, 1, 12);
            // Tag format: "kind,left,right" — "." means invisible fence
            var parts = ((FenceBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "array,(,)").Split(',');
            var kind = parts.Length > 0 && parts[0].Length > 0 ? parts[0] : "array";
            var lf = parts.Length > 1 && parts[1] != "." ? parts[1] : "";
            var rf = parts.Length > 2 && parts[2] != "." ? parts[2] : "";
            _onInsert(r, c, lf, rf, kind);
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
