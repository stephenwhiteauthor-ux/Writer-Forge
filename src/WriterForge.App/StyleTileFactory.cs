using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.App;

/// <summary>Builds the live-preview style tiles shared by the ribbon gallery
/// strip and the expanded gallery popup.</summary>
public static class StyleTileFactory
{
    public static Border Build(EditorControl.StyleSummary s,
        Action<string> onPick, Action<string> onModify)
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
        tile.MouseLeftButtonUp += (_, _) => onPick(s.Key);
        tile.ContextMenu = BuildMenu(s.Key, onPick, onModify);
        return tile;
    }

    private static ContextMenu BuildMenu(string key, Action<string> onPick, Action<string> onModify)
    {
        var menu = new ContextMenu();
        void Add(string header, Action act)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => act();
            menu.Items.Add(mi);
        }
        Add("Apply Style", () => onPick(key));
        menu.Items.Add(new Separator());
        Add("Modify…", () => onModify(key));
        return menu;
    }
}
