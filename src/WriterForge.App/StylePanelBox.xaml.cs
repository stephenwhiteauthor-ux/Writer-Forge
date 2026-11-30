using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.App;

/// <summary>
/// Compact styles panel embedded in the ribbon Styles group: search box,
/// type/filter selector and a scrollable style list. Single click applies;
/// the group launcher arrow opens the full styles pane.
/// </summary>
public partial class StylePanelBox : UserControl
{
    public event Action<string>? StylePicked;

    private List<EditorControl.StyleSummary> _styles = new();
    private IReadOnlySet<string> _activeKeys = new HashSet<string>();

    public StylePanelBox()
    {
        InitializeComponent();
    }

    public void SetStyles(IEnumerable<EditorControl.StyleSummary> styles)
    {
        _styles = styles.ToList();
        Rebuild();
    }

    public void SetActiveKeys(IReadOnlySet<string> keys)
    {
        _activeKeys = keys;
        RefreshHighlights();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => Rebuild();
    private void FilterBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => Rebuild();

    private void Rebuild()
    {
        if (StyleList is null || FilterBox is null) return;
        var filter = (FilterBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
        var query = SearchBox.Text.Trim();

        StyleList.Items.Clear();
        foreach (var s in _styles.Where(s => Matches(s, filter, query)))
        {
            var item = new ListBoxItem
            {
                Content = PreviewBlock(s),
                Tag = s.Key,
                Padding = new Thickness(4, 1, 4, 1),
                ToolTip = $"{s.Name} — {s.Type}{(s.IsCustom ? " (custom)" : "")}",
            };
            item.PreviewMouseLeftButtonUp += (_, _) => StylePicked?.Invoke(s.Key);
            StyleList.Items.Add(item);
        }
        RefreshHighlights();
    }

    private static bool Matches(EditorControl.StyleSummary s, string filter, string query)
    {
        var typeOk = filter switch
        {
            "Paragraph" or "Character" or "List" or "Table" => s.Type == filter,
            "custom" => s.IsCustom,
            "inuse" => s.UsageCount > 0,
            "hidden" => s.Hidden,
            _ => !s.Hidden, // "all" shows non-hidden styles
        };
        return typeOk && (query.Length == 0 ||
                          s.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private TextBlock PreviewBlock(EditorControl.StyleSummary s)
    {
        var tb = new TextBlock
        {
            Text = s.Name,
            FontSize = s.FontSize is { } sz ? Math.Min(sz, 14) : 11,
            FontWeight = s.Bold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = s.Italic ? FontStyles.Italic : FontStyles.Normal,
            FontFamily = s.FontFamily is { Length: > 0 } ff ? new FontFamily(ff) : null,
            Foreground = ThemeService.ParseColor(s.Color) ?? Brushes.Black,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        return tb;
    }

    private void RefreshHighlights()
    {
        var active = new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x78, 0xD7));
        foreach (var item in StyleList.Items.OfType<ListBoxItem>())
            if (item.Tag is string k)
                item.Background = _activeKeys.Contains(k) ? active : Brushes.Transparent;
    }

    private void StyleList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (StyleList.SelectedItem is ListBoxItem { Tag: string key })
            StylePicked?.Invoke(key);
    }
}
