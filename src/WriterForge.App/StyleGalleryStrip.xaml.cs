using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Controls;

namespace WriterForge.App;

/// <summary>
/// Word-style visible style gallery: a horizontal strip of live preview tiles
/// (style name rendered in the style's own formatting), scroll buttons and an
/// expand button. Tiles show selection state for the active style.
/// </summary>
public partial class StyleGalleryStrip : UserControl
{
    public event Action<string>? StylePicked;
    public event Action<string>? ModifyRequested;
    public event Action? ExpandRequested;

    private readonly List<EditorControl.StyleSummary> _styles = new();
    private readonly Dictionary<string, Border> _tiles = new();
    private IReadOnlySet<string> _activeKeys = new HashSet<string>();

    public StyleGalleryStrip()
    {
        InitializeComponent();
    }

    /// <summary>Rebuild tiles from style summaries (gallery-visible styles only).</summary>
    public void SetStyles(IEnumerable<EditorControl.StyleSummary> styles)
    {
        _styles.Clear();
        _styles.AddRange(styles.Where(s => s.IsInGallery && !s.Hidden && s.Type == "Paragraph"));
        _tiles.Clear();
        TileHost.Items.Clear();
        foreach (var s in _styles)
        {
            var tile = StyleTileFactory.Build(s, Pick, Modify);
            _tiles[s.Key] = tile;
            TileHost.Items.Add(tile);
        }
        ApplyActiveHighlight();
    }

    /// <summary>Highlight tiles for styles active at the caret.</summary>
    public void SetActiveKeys(IReadOnlySet<string> keys)
    {
        _activeKeys = keys;
        ApplyActiveHighlight();
    }

    private void ApplyActiveHighlight()
    {
        var active = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb(0x33, 0x00, 0x78, 0xD7));
        foreach (var (key, tile) in _tiles)
            tile.Background = _activeKeys.Contains(key) ? active : System.Windows.Media.Brushes.Transparent;
    }

    private void Pick(string key) => StylePicked?.Invoke(key);
    private void Modify(string key) => ModifyRequested?.Invoke(key);

    private void ScrollUp_Click(object sender, RoutedEventArgs e) =>
        Scroller.LineLeft();

    private void ScrollDown_Click(object sender, RoutedEventArgs e) =>
        Scroller.LineRight();

    private void Expand_Click(object sender, RoutedEventArgs e) =>
        ExpandRequested?.Invoke();
}
