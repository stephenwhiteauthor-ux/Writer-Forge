using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Word's Tabs dialog: add/update/remove/clear tab stops for the selected
    /// paragraphs. Works on a copy of the current stops; OK commits via
    /// <see cref="EditorControl.SetTabStops"/>.
    /// </summary>
    public partial class TabStopsDialogWindow : Window
    {
        private const double DipPerPoint = 96.0 / 72.0;

        private readonly EditorControl _editor;
        private readonly List<TabStop> _stops = new();
        private List<TabStop> _ordered = new();
        private bool _loading;

        public TabStopsDialogWindow(EditorControl editor)
        {
            InitializeComponent();
            _editor = editor;
            if (editor.GetTabStops() is { } existing)
                _stops.AddRange(existing.Select(t => t.Clone()));
            RefreshList();
        }

        // ---------- list ----------

        private void RefreshList()
        {
            _loading = true;
            try
            {
                _ordered = _stops.OrderBy(t => t.Position).ToList();
                StopsList.Items.Clear();
                foreach (var s in _ordered)
                    StopsList.Items.Add(FormatStop(s));
            }
            finally { _loading = false; }
        }

        private static string FormatStop(TabStop s) =>
            $"{Pt(s.Position)} pt   {AlignName(s.Alignment)}   {LeaderName(s.Leader)}";

        private static string AlignName(TabAlignment a) => a switch
        {
            TabAlignment.Center => "Centre",
            TabAlignment.Right => "Right",
            TabAlignment.Decimal => "Decimal",
            TabAlignment.Bar => "Bar",
            _ => "Left",
        };

        private static string LeaderName(TabLeader l) => l switch
        {
            TabLeader.Dots => "Dot leader",
            TabLeader.Dashes => "Dash leader",
            TabLeader.Underline => "Underline leader",
            _ => "None",
        };

        private void StopsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || StopsList.SelectedIndex < 0 || StopsList.SelectedIndex >= _ordered.Count)
                return;
            var s = _ordered[StopsList.SelectedIndex];
            PositionBox.Text = MeasurementText.Format(s.Position, "cm");
            AlignLeft.IsChecked = s.Alignment == TabAlignment.Left;
            AlignCenter.IsChecked = s.Alignment == TabAlignment.Center;
            AlignRight.IsChecked = s.Alignment == TabAlignment.Right;
            AlignDecimal.IsChecked = s.Alignment == TabAlignment.Decimal;
            AlignBar.IsChecked = s.Alignment == TabAlignment.Bar;
            LeaderNone.IsChecked = s.Leader == TabLeader.None;
            LeaderDots.IsChecked = s.Leader == TabLeader.Dots;
            LeaderDashes.IsChecked = s.Leader == TabLeader.Dashes;
            LeaderUnderline.IsChecked = s.Leader == TabLeader.Underline;
        }

        // ---------- actions ----------

        private TabStop? CollectStop()
        {
            if (!MeasurementText.TryParseDips(PositionBox.Text, out var dips, "cm") || dips <= 0)
                return null;
            var align = AlignCenter.IsChecked == true ? TabAlignment.Center
                : AlignRight.IsChecked == true ? TabAlignment.Right
                : AlignDecimal.IsChecked == true ? TabAlignment.Decimal
                : AlignBar.IsChecked == true ? TabAlignment.Bar
                : TabAlignment.Left;
            var leader = LeaderDots.IsChecked == true ? TabLeader.Dots
                : LeaderDashes.IsChecked == true ? TabLeader.Dashes
                : LeaderUnderline.IsChecked == true ? TabLeader.Underline
                : TabLeader.None;
            return new TabStop(dips, align, leader);
        }

        private void Set_Click(object sender, RoutedEventArgs e)
        {
            var stop = CollectStop();
            if (stop is null)
            {
                MessageBox.Show(this, "Enter a tab stop position greater than zero.",
                    "Tabs", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            // Update an existing stop at the same position, else add.
            var existing = _stops.FirstOrDefault(t => Math.Abs(t.Position - stop.Position) < 0.5);
            if (existing is not null)
            {
                existing.Alignment = stop.Alignment;
                existing.Leader = stop.Leader;
            }
            else
            {
                _stops.Add(stop);
            }
            RefreshList();
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            if (StopsList.SelectedIndex < 0 || StopsList.SelectedIndex >= _ordered.Count) return;
            var s = _ordered[StopsList.SelectedIndex];
            _stops.Remove(s);
            RefreshList();
        }

        private void ClearAll_Click(object sender, RoutedEventArgs e)
        {
            _stops.Clear();
            RefreshList();
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            _editor.SetTabStops(_stops);
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        // ---------- helpers ----------

        private static string Pt(double dips) =>
            (dips / DipPerPoint).ToString("0.##", CultureInfo.InvariantCulture);
    }
}
