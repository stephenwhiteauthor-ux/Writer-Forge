using System.Windows;
using System.Windows.Controls.Ribbon;

namespace WriterForge.App;

/// <summary>
/// RibbonMenuButton plus an IsChecked property. The stock WPF ribbon template
/// binds the inner PART_ToggleButton's IsChecked to the menu button; without
/// this property every instance logs a binding warning.
/// </summary>
public class MenuButton : RibbonMenuButton
{
    public static readonly DependencyProperty IsCheckedProperty =
        DependencyProperty.Register(nameof(IsChecked), typeof(bool), typeof(MenuButton),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public bool IsChecked
    {
        get => (bool)GetValue(IsCheckedProperty);
        set => SetValue(IsCheckedProperty, value);
    }
}
