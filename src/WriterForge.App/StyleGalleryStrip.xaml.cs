using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.App;

/// <summary>
/// Word-style visible style gallery: a horizontal strip of live preview tiles
/// (style name rendered in the style's own formatting), scroll buttons and an
/// expand button. Tiles show selection state for the active style.
/// </summary>
public partial class StyleGalleryStrip : UserControl
{
    public event Action<string>? StylePicked;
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
            var tile = BuildTile(s);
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
        var active = new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x78, 0xD7));
        foreach (var (key, tile) in _tiles)
            tile.Background = _activeKeys.Contains(key) ? active : Brushes.Transparent;
    }

    private Border BuildTile(EditorControl.StyleSummary s)
    {
        var preview = new TextBlock
        {
            Text = s.Name,
            FontSize = s.FontSize is { } sz ? Math.Min(sz, 20) : 12,
            FontWeight = s.Bold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = s.Italic ? FontStyles.Italic : FontStyles.Normal,
            FontFamily = s.FontFamily is { Length: > 0 } ff ? new FontFamily(ff) : null,
            Foreground = ThemeService.ParseColor(s.Color) ?? Brushes.Black,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 10, 0, 4),
        };
        var tile = new Border
        {
            Width = 92,
            Height = 46,
            Margin = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD0)),
            BorderThickness = new Thickness(1),
            Background = Brushes.White,
            Child = new StackPanel
            {
                Children =
                {
                    preview,
                    new TextBlock
                    {
                        Text = s.Name,
                        FontSize = 9,
                        Foreground = Brushes.Gray,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        TextAlignment = TextAlignment.Center,
                        Margin = new Thickness(2, 0, 2, 3),
                    },
                },
            },
            ToolTip = s.IsCustom ? $"{s.Name} (custom)" : s.Name,
            Tag = s.Key,
            Cursor = Cursors.Hand,
        };
        tile.MouseLeftButtonUp += (_, _) => StylePicked?.Invoke(s.Key);
        tile.ContextMenu = BuildTileMenu(s.Key);
        return tile;
    }

    private ContextMenu BuildTileMenu(string key)
    {
        var menu = new ContextMenu();
        void Add(string header, Action act)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => act();
            menu.Items.Add(mi);
        }
        Add("Apply Style", () => StylePicked?.Invoke(key));
        menu.Items.Add(new Separator());
        Add("Modify…", () => ModifyRequested?.Invoke(key));
        return menu;
    }

    /// <summary>Raised when a tile's Modify menu item is chosen.</summary>
    public event Action<string>? ModifyRequested;

    private void ScrollUp_Click(object sender, RoutedEventArgs e) =>
        Scroller.LineLeft();

    private void ScrollDown_Click(object sender, RoutedEventArgs e) =>
        Scroller.LineRight();

    private void Expand_Click(object sender, RoutedEventArgs e) =>
        ExpandRequested?.Invoke();
}
