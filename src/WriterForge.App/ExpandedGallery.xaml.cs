using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Controls;

namespace WriterForge.App;

/// <summary>
/// The expanded style gallery: a larger popup listing every non-hidden style
/// as a live preview tile, with the bottom command row (New Style, Clear
/// Formatting, Apply Styles, Manage Styles) per the styles-group spec.
/// </summary>
public partial class ExpandedGallery : UserControl
{
    public event Action<string>? StylePicked;
    public event Action<string>? ModifyRequested;
    public event Action? NewStyleRequested;
    public event Action? ClearFormattingRequested;
    public event Action? ApplyStylesRequested;
    public event Action? ManageStylesRequested;
    public event Action? PickedAndClose;

    private readonly Dictionary<string, Border> _tiles = new();
    private IReadOnlySet<string> _activeKeys = new HashSet<string>();
    private List<EditorControl.StyleSummary> _all = new();

    public ExpandedGallery()
    {
        InitializeComponent();
    }

    /// <summary>Rebuild tiles from all style summaries (non-hidden).</summary>
    public void SetStyles(IEnumerable<EditorControl.StyleSummary> styles)
    {
        _all = styles.Where(s => !s.Hidden).OrderBy(s => s.Type).ThenBy(s => s.Name).ToList();
        _tiles.Clear();
        GalleryHost.Items.Clear();

        foreach (var group in _all.GroupBy(s => s.Type))
        {
            GalleryHost.Items.Add(new TextBlock
            {
                Text = group.Key,
                FontWeight = FontWeights.SemiBold,
                FontSize = 11,
                Margin = new Thickness(2, 6, 0, 2),
            });
            foreach (var s in group)
            {
                var tile = StyleTileFactory.Build(s, Pick, Modify);
                _tiles[s.Key] = tile;
                GalleryHost.Items.Add(tile);
            }
        }
        ApplyActiveHighlight();
    }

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

    private void Pick(string key)
    {
        StylePicked?.Invoke(key);
        PickedAndClose?.Invoke();
    }

    private void Modify(string key) => ModifyRequested?.Invoke(key);

    private void NewStyle_Click(object sender, RoutedEventArgs e) => NewStyleRequested?.Invoke();
    private void ClearFormatting_Click(object sender, RoutedEventArgs e) => ClearFormattingRequested?.Invoke();
    private void ApplyStyles_Click(object sender, RoutedEventArgs e) => ApplyStylesRequested?.Invoke();
    private void ManageStyles_Click(object sender, RoutedEventArgs e) => ManageStylesRequested?.Invoke();
}
