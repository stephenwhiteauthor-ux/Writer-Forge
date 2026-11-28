using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WriterForge.Editor.Controls
{
    /// <summary>
    /// Block-level repeating section (Developer tab): a titled grid of
    /// editable rows over a fixed set of columns, with add/remove row
    /// buttons. Serializes via RepeatingSectionService.
    /// </summary>
    public sealed class RepeatingSectionControl : UserControl
    {
        private readonly StackPanel _body = new();
        private readonly TextBlock _titleBlock;

        public string Title { get; set; } = "Repeating Section";
        public List<string> Fields { get; } = new();
        public List<string?[]> Rows { get; } = new();

        public RepeatingSectionControl()
        {
            var border = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x9C, 0xB3, 0xD0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(8),
                Margin = new Thickness(0, 4, 0, 4),
                Background = Brushes.White,
            };
            var root = new DockPanel();
            _titleBlock = new TextBlock
            {
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 6),
            };
            DockPanel.SetDock(_titleBlock, Dock.Top);
            root.Children.Add(_titleBlock);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 6, 0, 0),
            };
            var add = new Button { Content = "+ Row", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(4, 0, 0, 0) };
            var del = new Button { Content = "− Row", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(4, 0, 0, 0) };
            add.Click += (_, _) => { AddRow(); Rebuild(); };
            del.Click += (_, _) => { if (Rows.Count > 0) { Rows.RemoveAt(Rows.Count - 1); Rebuild(); } };
            buttons.Children.Add(add);
            buttons.Children.Add(del);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);

            root.Children.Add(new ScrollViewer
            {
                Content = _body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 320,
            });
            border.Child = root;
            Content = border;
            Rebuild();
        }

        /// <summary>Replace fields/rows and rebuild the grid.</summary>
        public void SetData(IEnumerable<string> fields, IEnumerable<string?[]> rows)
        {
            Fields.Clear();
            Fields.AddRange(fields);
            Rows.Clear();
            Rows.AddRange(rows);
            Rebuild();
        }

        public void AddRow()
        {
            Rows.Add(new string?[Math.Max(1, Fields.Count)]);
        }

        /// <summary>Snapshot current TextBox values back into Rows.</summary>
        private void Harvest()
        {
            for (var r = 0; r < Rows.Count; r++)
            {
                var rowPanel = _body.Children.OfType<StackPanel>().ElementAtOrDefault(r + 1); // +1 = header row
                if (rowPanel is null) continue;
                for (var c = 0; c < Fields.Count && c < rowPanel.Children.Count; c++)
                    if (rowPanel.Children[c] is TextBox tb)
                        Rows[r][c] = tb.Text;
            }
        }

        private void Rebuild()
        {
            Harvest();
            _body.Children.Clear();
            _titleBlock.Text = string.IsNullOrWhiteSpace(Title) ? "Repeating Section" : Title;

            // header row
            var header = MakeRow(Fields.Select(f => (string?)f).ToArray(), isHeader: true);
            _body.Children.Add(header);

            for (var r = 0; r < Rows.Count; r++)
            {
                var row = Rows[r];
                if (row.Length < Fields.Count)
                {
                    var grown = new string?[Fields.Count];
                    Array.Copy(row, grown, row.Length);
                    Rows[r] = grown;
                    row = grown;
                }
                _body.Children.Add(MakeRow(row, isHeader: false));
            }
        }

        private StackPanel MakeRow(string?[] values, bool isHeader)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            for (var c = 0; c < Fields.Count; c++)
            {
                var tb = new TextBox
                {
                    Text = c < values.Length ? values[c] ?? "" : "",
                    MinWidth = 90,
                    Margin = new Thickness(c == 0 ? 0 : 6, 0, 0, 0),
                    IsReadOnly = isHeader,
                    Background = isHeader ? new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0)) : Brushes.White,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0xC0, 0xC0, 0xC0)),
                };
                if (isHeader) tb.Text = Fields[c];
                sp.Children.Add(tb);
            }
            return sp;
        }

        /// <summary>Rows as JSON for serialization.</summary>
        public string RowsToJson()
        {
            Harvest();
            return JsonSerializer.Serialize(Rows.Select(r => r.Select(c => c ?? "").ToArray()).ToArray());
        }
    }
}
