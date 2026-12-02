using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Controls.Ribbon;
using System.Windows.Input;

namespace WriterForge.App;

/// <summary>
/// RibbonMenuButton that shows its items in a plain <see cref="ContextMenu"/>.
/// The stock ribbon drop-down renders a duplicate offset menu in this app, so
/// IsDropDownOpen is coerced closed and the menu is hosted by us instead.
/// Items are moved into the ContextMenu while it is open and restored on close,
/// so runtime code can keep mutating <see cref="ItemsControl.Items"/>.
/// Plain <see cref="Separator"/> elements crash inside ContextMenu because
/// MenuItem.PrepareMenuItem resolves the ribbon theme's RibbonSeparator style
/// for them, so they are swapped for <see cref="RibbonSeparator"/> while hosted.
/// </summary>
public class MenuButton : RibbonMenuButton
{
    static MenuButton()
    {
        IsDropDownOpenProperty.OverrideMetadata(typeof(MenuButton),
            new FrameworkPropertyMetadata(false, null, static (_, _) => false));
    }

    public static readonly DependencyProperty IsCheckedProperty =
        DependencyProperty.Register(nameof(IsChecked), typeof(bool), typeof(MenuButton),
            new FrameworkPropertyMetadata(false));

    public bool IsChecked
    {
        get => (bool)GetValue(IsCheckedProperty);
        set => SetValue(IsCheckedProperty, value);
    }

    private ContextMenu? _openMenu;

    public MenuButton()
    {
        PreviewMouseLeftButtonUp += OnPreviewLeftButtonUp;
    }

    private void OnPreviewLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled || _openMenu is { IsOpen: true } || !IsEnabled || Items.Count == 0)
            return;

        var restore = Items.Cast<object>().ToList();
        Items.Clear();

        var menu = new ContextMenu
        {
            PlacementTarget = this,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
        };
        _openMenu = menu;

        foreach (var item in restore)
            menu.Items.Add(Hostable(item));

        menu.Closed += (_, _) =>
        {
            menu.Items.Clear();
            foreach (var item in restore)
                Items.Add(item);
            if (ReferenceEquals(_openMenu, menu))
                _openMenu = null;
        };

        menu.IsOpen = true;
        e.Handled = true;
    }

    private static object Hostable(object item)
    {
        if (item is Separator && item.GetType() == typeof(Separator))
            return new RibbonSeparator();
        if (item is MenuItem menuItem)
            FixNestedSeparators(menuItem);
        return item;
    }

    private static void FixNestedSeparators(MenuItem menuItem)
    {
        for (var i = 0; i < menuItem.Items.Count; i++)
        {
            var child = menuItem.Items[i];
            if (child is Separator && child.GetType() == typeof(Separator))
                menuItem.Items[i] = new RibbonSeparator();
            else if (child is MenuItem nested)
                FixNestedSeparators(nested);
        }
    }
}
