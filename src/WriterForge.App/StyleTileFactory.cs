using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.App;

/// <summary>Common command/preview events exposed by the gallery strip and the
/// expanded gallery popup so MainWindow can wire them identically.</summary>
public interface IStyleGalleryCommands
{
    event Action<string>? StylePicked;
    event Action<string>? ModifyRequested;
    event Action<string>? UpdateMatchRequested;
    event Action<string>? RenameRequested;
    event Action<string>? DeleteRequested;
    event Action<string>? ToggleGalleryRequested;
    event Action<string>? PreviewEnterRequested;
    event Action? PreviewLeaveRequested;
}

/// <summary>Callbacks a style tile raises. Gallery and pane share the same set.</summary>
public sealed class StyleTileHandlers
{
    public required Action<string> Pick { get; init; }
    public required Action<string> Modify { get; init; }
    public required Action<string> UpdateMatch { get; init; }
    public required Action<string> Rename { get; init; }
    public required Action<string> Delete { get; init; }
    /// <summary>Toggle gallery membership; header text resolved via <see cref="IsInGallery"/>.</summary>
    public required Action<string> ToggleGallery { get; init; }
    public Func<string, bool>? IsInGallery { get; set; }
    public Action<string>? PreviewEnter { get; set; }
    public Action? PreviewLeave { get; set; }
}

/// <summary>Builds the live-preview style tiles shared by the ribbon gallery
/// strip and the expanded gallery popup.</summary>
public static class StyleTileFactory
{
    public static Border Build(EditorControl.StyleSummary s, StyleTileHandlers h)
    {
        var preview = new TextBlock
        {
            Text = s.Name,
            FontSize = s.FontSize is { } sz ? Math.Min(sz, 20) : 12,
            FontWeight = s.Bold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = s.Italic ? FontStyles.Italic : FontStyles.Normal,
            FontFamily = s.FontFamily is { Length: > 0 } ff ? FontManager.FontFamilyFor(ff) : null,
            Foreground = ThemeService.ParseColor(s.Color) ?? Brushes.Black,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 8, 0, 3),
        };
        var tile = new Border
        {
            Width = 88,
            Height = 42,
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
                        Margin = new Thickness(2, 0, 2, 2),
                    },
                },
            },
            ToolTip = s.IsCustom ? $"{s.Name} (custom)" : s.Name,
            Tag = s.Key,
            Cursor = Cursors.Hand,
        };
        tile.MouseLeftButtonUp += (_, _) => h.Pick(s.Key);
        tile.MouseEnter += (_, _) => h.PreviewEnter?.Invoke(s.Key);
        tile.MouseLeave += (_, _) => h.PreviewLeave?.Invoke();
        tile.ContextMenu = BuildMenu(s.Key, h);
        return tile;
    }

    private static ContextMenu BuildMenu(string key, StyleTileHandlers h)
    {
        var menu = new ContextMenu();
        void Add(string header, Action act)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => act();
            menu.Items.Add(mi);
        }
        Add("Apply Style", () => h.Pick(key));
        menu.Items.Add(new Separator());
        Add("Modify", () => h.Modify(key));
        Add("Update Style to Match Selection", () => h.UpdateMatch(key));
        Add("Rename", () => h.Rename(key));
        Add("Delete", () => h.Delete(key));
        menu.Items.Add(new Separator());
        var galleryItem = new MenuItem { Header = "Add to Gallery" };
        galleryItem.Click += (_, _) => h.ToggleGallery(key);
        menu.Items.Add(galleryItem);
        // Resolve the header when the menu opens so it reflects current state.
        menu.Opened += (_, _) =>
            galleryItem.Header = h.IsInGallery?.Invoke(key) == true
                ? "Remove from Gallery" : "Add to Gallery";
        return menu;
    }
}
