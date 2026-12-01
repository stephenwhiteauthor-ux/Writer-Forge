using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Ribbon;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace WriterForge.App;

/// <summary>
/// RibbonMenuButton that shows its items in a plain <see cref="ContextMenu"/>.
/// The stock ribbon drop-down renders a duplicate offset menu in this app, so
/// IsDropDownOpen is coerced closed and the menu is hosted by us instead.
/// Items are moved into the ContextMenu while it is open and restored on close,
/// so runtime code can keep mutating <see cref="ItemsControl.Items"/>.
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

    public MenuButton()
    {
        PreviewMouseLeftButtonUp += OnPreviewLeftButtonUp;
    }

    private void OnPreviewLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled || !IsEnabled || Items.Count == 0)
            return;

        var items = Items.Cast<object>().ToList();
        Items.Clear();

        var menu = new ContextMenu
        {
            PlacementTarget = this,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
        };
        foreach (var item in items)
            menu.Items.Add(item);

        menu.Closed += (_, _) =>
        {
            var hosted = menu.Items.Cast<object>().ToList();
            menu.Items.Clear();
            foreach (var item in hosted)
                Items.Add(item);
        };

        menu.IsOpen = true;
        e.Handled = true;
    }
}
