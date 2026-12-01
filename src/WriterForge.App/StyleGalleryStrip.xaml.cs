using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Controls;

namespace WriterForge.App;

/// <summary>
/// Word-style visible style gallery: a wrapping viewport of live preview tiles
/// with a vertical navigation strip on the right edge — spinner up/down for
/// page scrolling plus an expand button for the full gallery popup.
/// </summary>
public partial class StyleGalleryStrip : UserControl, IStyleGalleryCommands
{
    public event Action<string>? StylePicked;
    public event Action<string>? ModifyRequested;
    public event Action<string>? UpdateMatchRequested;
    public event Action<string>? RenameRequested;
    public event Action<string>? DeleteRequested;
    public event Action<string>? ToggleGalleryRequested;
    public event Action<string>? PreviewEnterRequested;
    public event Action? PreviewLeaveRequested;
    public event Action? ExpandRequested;

    /// <summary>Provider for gallery-membership state (Add/Remove menu header).</summary>
    public Func<string, bool>? GalleryStateProvider
    {
        get => _handlers?.IsInGallery;
        set { if (_handlers is not null) _handlers.IsInGallery = value; }
    }

    private readonly List<EditorControl.StyleSummary> _styles = new();
    private readonly Dictionary<string, Border> _tiles = new();
    private IReadOnlySet<string> _activeKeys = new HashSet<string>();
    private StyleTileHandlers? _handlers;

    public StyleGalleryStrip()
    {
        InitializeComponent();
        _handlers = new StyleTileHandlers
        {
            Pick = key => StylePicked?.Invoke(key),
            Modify = key => ModifyRequested?.Invoke(key),
            UpdateMatch = key => UpdateMatchRequested?.Invoke(key),
            Rename = key => RenameRequested?.Invoke(key),
            Delete = key => DeleteRequested?.Invoke(key),
            ToggleGallery = key => ToggleGalleryRequested?.Invoke(key),
            PreviewEnter = key => PreviewEnterRequested?.Invoke(key),
            PreviewLeave = () => PreviewLeaveRequested?.Invoke(),
        };
    }

    /// <summary>Rebuild tiles from style summaries (gallery-visible styles only,
    /// in gallery order — visibility is the ShowInGallery flag, not type).</summary>
    public void SetStyles(IEnumerable<EditorControl.StyleSummary> styles)
    {
        _styles.Clear();
        _styles.AddRange(styles
            .Where(s => s.IsInGallery && !s.Hidden)
            .OrderBy(s => s.GalleryOrder).ThenBy(s => s.Name));
        _tiles.Clear();
        TileHost.Items.Clear();
        foreach (var s in _styles)
        {
            var tile = StyleTileFactory.Build(s, _handlers!);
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

    /// <summary>Page the gallery viewport by roughly one visible page.</summary>
    private void Page(int direction)
    {
        var page = Math.Max(Scroller.ViewportHeight - 8, 40);
        var target = Scroller.VerticalOffset + direction * page;
        Scroller.ScrollToVerticalOffset(Math.Clamp(target, 0, Scroller.ScrollableHeight));
    }

    private void ScrollUp_Click(object sender, RoutedEventArgs e) => Page(-1);
    private void ScrollDown_Click(object sender, RoutedEventArgs e) => Page(1);
    private void Expand_Click(object sender, RoutedEventArgs e) => ExpandRequested?.Invoke();
}
