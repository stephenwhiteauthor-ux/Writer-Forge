using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace WriterForge.App;

/// <summary>Standard ribbon button sizes per the layout spec.</summary>
public enum RbSize { Large, Medium, Small }

/// <summary>Base for Forge ribbon controls: icon + label + size kind.</summary>
public abstract class RbControlBase : Button
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(ImageSource), typeof(RbControlBase));
    public ImageSource? Icon
    {
        get => (ImageSource?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(RbControlBase),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure));
    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public static readonly DependencyProperty ButtonSizeProperty =
        DependencyProperty.Register(nameof(ButtonSize), typeof(RbSize), typeof(RbControlBase),
            new FrameworkPropertyMetadata(RbSize.Medium, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public RbSize ButtonSize
    {
        get => (RbSize)GetValue(ButtonSizeProperty);
        set => SetValue(ButtonSizeProperty, value);
    }
}

/// <summary>Standard Forge ribbon button (spec sizes 64/32/24).</summary>
public class RbButton : RbControlBase
{
    static RbButton() => DefaultStyleKeyProperty.OverrideMetadata(typeof(RbButton),
        new FrameworkPropertyMetadata(typeof(RbButton)));
}

/// <summary>Toggle variant of the standard button.</summary>
public class RbToggle : ToggleButton
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(ImageSource), typeof(RbToggle));
    public ImageSource? Icon
    {
        get => (ImageSource?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(RbToggle),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure));
    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public static readonly DependencyProperty ButtonSizeProperty =
        DependencyProperty.Register(nameof(ButtonSize), typeof(RbSize), typeof(RbToggle),
            new FrameworkPropertyMetadata(RbSize.Medium, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
    public RbSize ButtonSize
    {
        get => (RbSize)GetValue(ButtonSizeProperty);
        set => SetValue(ButtonSizeProperty, value);
    }

    static RbToggle() => DefaultStyleKeyProperty.OverrideMetadata(typeof(RbToggle),
        new FrameworkPropertyMetadata(typeof(RbToggle)));
}

/// <summary>
/// Forge dropdown button: button face + ContextMenu popup. Declare the menu
/// via the Menu property element containing ordinary MenuItems.
/// </summary>
public class RbMenuButton : RbControlBase
{
    public static readonly DependencyProperty MenuProperty =
        DependencyProperty.Register(nameof(Menu), typeof(ContextMenu), typeof(RbMenuButton));
    public ContextMenu? Menu
    {
        get => (ContextMenu?)GetValue(MenuProperty);
        set => SetValue(MenuProperty, value);
    }

    public RbMenuButton()
    {
        Click += (_, _) =>
        {
            if (Menu is null) return;
            Menu.PlacementTarget = this;
            Menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            Menu.IsOpen = true;
        };
    }

    static RbMenuButton() => DefaultStyleKeyProperty.OverrideMetadata(typeof(RbMenuButton),
        new FrameworkPropertyMetadata(typeof(RbMenuButton)));
}
