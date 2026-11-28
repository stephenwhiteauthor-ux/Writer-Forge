using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Build a Karnaugh map: pick size, click cells, insert into the equation.</summary>
    public partial class KMapWindow : Window
    {
        private int _rows = 2, _cols = 4;
        private readonly int[] _cells = new int[64]; // -1 dc, 0, 1
        private Button?[,]? _buttons;

        public string ResultLatex { get; private set; } = "";

        public KMapWindow()
        {
            InitializeComponent();
            for (var i = 0; i < _cells.Length; i++) _cells[i] = -1;
            RebuildGrid();
            UpdatePreview();
        }

        private void Size_Changed(object sender, RoutedEventArgs e)
        {
            _rows = int.Parse(((ComboBoxItem)RowsBox.SelectedItem).Content.ToString()!);
            _cols = int.Parse(((ComboBoxItem)ColsBox.SelectedItem).Content.ToString()!);
            RebuildGrid();
            UpdatePreview();
        }

        private void Label_Changed(object sender, TextChangedEventArgs e) => UpdatePreview();

        private void RebuildGrid()
        {
            var grid = new Grid { Margin = new Thickness(0) };
            for (var r = 0; r < _rows; r++)
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var c = 0; c < _cols; c++)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            _buttons = new Button[_rows, _cols];
            for (var r = 0; r < _rows; r++)
                for (var c = 0; c < _cols; c++)
                {
                    var rr = r; var cc = c;
                    var b = new Button
                    {
                        Content = "–",
                        Margin = new Thickness(1),
                        Padding = new Thickness(0, 4, 0, 4),
                        FontSize = 14,
                    };
                    b.Click += (_, _) => { Cycle(rr, cc); };
                    Grid.SetRow(b, r); Grid.SetColumn(b, c);
                    grid.Children.Add(b);
                    _buttons[r, c] = b;
                    SyncCell(r, c);
                }
            CellHost.Child = grid;
        }

        private void Cycle(int r, int c)
        {
            var i = r * _cols + c;
            _cells[i] = (_cells[i] + 2) % 3 - 1; // -1→0→1→-1
            SyncCell(r, c);
            UpdatePreview();
        }

        private void SyncCell(int r, int c)
        {
            var v = _cells[r * _cols + c];
            var b = _buttons?[r, c];
            if (b is null) return;
            b.Content = v switch { 1 => "1", 0 => "0", _ => "–" };
            b.Background = v == 1
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xDD, 0xF0, 0xDD))
                : v == 0
                    ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF0, 0xDD, 0xDD))
                    : System.Windows.Media.Brushes.White;
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            for (var i = 0; i < _cells.Length; i++) _cells[i] = -1;
            for (var r = 0; r < _rows; r++)
                for (var c = 0; c < _cols; c++) SyncCell(r, c);
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < _rows * _cols; i++)
                sb.Append(_cells[i] switch { 1 => '1', 0 => '0', _ => '.' });
            var label = LabelBox.Text.Trim();
            Preview.Latex = $@"\kmap{{{_rows}x{_cols}}}{{{sb}}}{{{label}}}";
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            ResultLatex = Preview.Latex;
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
