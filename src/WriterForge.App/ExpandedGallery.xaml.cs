using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Controls;

namespace WriterForge.App;

/// <summary>
/// The expanded style gallery: a larger popup listing every non-hidden style
/// as a live preview tile, grouped into Recommended / Built-In / Document /
/// Custom sections, with the bottom command row per the styles-group spec.
/// </summary>
public partial class ExpandedGallery : UserControl, IStyleGalleryCommands
{
    public event Action<string>? StylePicked;
    public event Action<string>? ModifyRequested;
    public event Action<string>? UpdateMatchRequested;
    public event Action<string>? RenameRequested;
    public event Action<string>? DeleteRequested;
    public event Action<string>? ToggleGalleryRequested;
    public event Action<string>? PreviewEnterRequested;
    public event Action? PreviewLeaveRequested;
    public event Action? NewStyleRequested;
    public event Action? ClearFormattingRequested;
    public event Action? ApplyStylesRequested;
    public event Action? ManageStylesRequested;
    public event Action? PickedAndClose;

    /// <summary>Provider for gallery-membership state (Add/Remove menu header).</summary>
    public Func<string, bool>? GalleryStateProvider { get; set; }

    private readonly Dictionary<string, Border> _tiles = new();
    private IReadOnlySet<string> _activeKeys = new HashSet<string>();
    private StyleTileHandlers? _handlers;

    public ExpandedGallery()
    {
        InitializeComponent();
        _handlers = new StyleTileHandlers
        {
            Pick = key => { StylePicked?.Invoke(key); PickedAndClose?.Invoke(); },
            Modify = key => ModifyRequested?.Invoke(key),
            UpdateMatch = key => UpdateMatchRequested?.Invoke(key),
            Rename = key => RenameRequested?.Invoke(key),
            Delete = key => DeleteRequested?.Invoke(key),
            ToggleGallery = key => ToggleGalleryRequested?.Invoke(key),
            PreviewEnter = key => PreviewEnterRequested?.Invoke(key),
            PreviewLeave = () => PreviewLeaveRequested?.Invoke(),
        };
    }

    /// <summary>Rebuild tiles grouped into Recommended / Built-In / Document / Custom.</summary>
    public void SetStyles(IEnumerable<EditorControl.StyleSummary> styles)
    {
        var all = styles.Where(s => !s.Hidden).ToList();
        _tiles.Clear();
        GalleryHost.Items.Clear();

        void Section(string title, IEnumerable<EditorControl.StyleSummary> items)
        {
            var list = items
                .OrderBy(s => s.GalleryOrder).ThenBy(s => s.Name).ToList();
            if (list.Count == 0) return;
            GalleryHost.Items.Add(new TextBlock
            {
                Text = title,
                FontWeight = FontWeights.SemiBold,
                FontSize = 11,
                Margin = new Thickness(2, 8, 0, 3),
            });
            foreach (var s in list)
            {
                var tile = StyleTileFactory.Build(s, _handlers!);
                _tiles[s.Key] = tile;
                GalleryHost.Items.Add(tile);
            }
        }

        Section("Recommended Styles", all.Where(s => s.Recommended));
        Section("Built-In Styles", all.Where(s => s.Origin == "BuiltIn" && !s.Recommended));
        Section("Document Styles", all.Where(s => s.Origin == "Document"));
        Section("Custom Styles", all.Where(s => s.Origin == "Custom"));

        _handlers!.IsInGallery = GalleryStateProvider;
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

    private void NewStyle_Click(object sender, RoutedEventArgs e) => NewStyleRequested?.Invoke();
    private void ClearFormatting_Click(object sender, RoutedEventArgs e) => ClearFormattingRequested?.Invoke();
    private void ApplyStyles_Click(object sender, RoutedEventArgs e) => ApplyStylesRequested?.Invoke();
    private void ManageStyles_Click(object sender, RoutedEventArgs e) => ManageStylesRequested?.Invoke();
}
