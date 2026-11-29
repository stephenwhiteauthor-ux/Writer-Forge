using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Ribbon;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WriterForge.App;

/// <summary>
/// Adds a Word-style "dialog launcher" arrow to the bottom-right corner of a
/// <see cref="RibbonGroup"/>. Clicking it raises <see cref="LauncherClickEvent"/>.
/// </summary>
public static class RibbonGroupLauncher
{
    public static readonly DependencyProperty ShowLauncherProperty =
        DependencyProperty.RegisterAttached(
            "ShowLauncher", typeof(bool), typeof(RibbonGroupLauncher),
            new FrameworkPropertyMetadata(false, OnShowLauncherChanged));

    public static readonly DependencyProperty LauncherToolTipProperty =
        DependencyProperty.RegisterAttached(
            "LauncherToolTip", typeof(string), typeof(RibbonGroupLauncher),
            new FrameworkPropertyMetadata(null));

    public static readonly RoutedEvent LauncherClickEvent =
        EventManager.RegisterRoutedEvent(
            "LauncherClick", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(RibbonGroupLauncher));

    private static readonly Dictionary<RibbonGroup, int> _attachRetries = new();

    private static readonly DependencyPropertyKey ButtonPropertyKey =
        DependencyProperty.RegisterAttachedReadOnly(
            "LauncherButton", typeof(FrameworkElement), typeof(RibbonGroupLauncher),
            new FrameworkPropertyMetadata(null));

    public static bool GetShowLauncher(DependencyObject obj) => (bool)obj.GetValue(ShowLauncherProperty);
    public static void SetShowLauncher(DependencyObject obj, bool value) => obj.SetValue(ShowLauncherProperty, value);
    public static string? GetLauncherToolTip(DependencyObject obj) => (string?)obj.GetValue(LauncherToolTipProperty);
    public static void SetLauncherToolTip(DependencyObject obj, string? value) => obj.SetValue(LauncherToolTipProperty, value);

    public static void AddLauncherClickHandler(DependencyObject obj, RoutedEventHandler handler) =>
        ((UIElement)obj).AddHandler(LauncherClickEvent, handler);
    public static void RemoveLauncherClickHandler(DependencyObject obj, RoutedEventHandler handler) =>
        ((UIElement)obj).RemoveHandler(LauncherClickEvent, handler);

    private static void OnShowLauncherChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not RibbonGroup group) return;
        if ((bool)e.NewValue)
        {
            group.Loaded += OnGroupLoaded;
            group.IsVisibleChanged += OnGroupVisibleChanged;
        }
        else
        {
            group.Loaded -= OnGroupLoaded;
            group.IsVisibleChanged -= OnGroupVisibleChanged;
            if (group.GetValue(ButtonPropertyKey.DependencyProperty) is FrameworkElement b && b.Parent is Panel p)
                p.Children.Remove(b);
        }
    }

    private static void OnGroupVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is RibbonGroup { IsVisible: true } g)
            g.Dispatcher.BeginInvoke(new Action(() => TryAttach(g)),
                System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static void OnGroupLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not RibbonGroup group) return;
        group.Loaded -= OnGroupLoaded;
        group.IsVisibleChanged -= OnGroupVisibleChanged;
        // Template parts may not be realized yet at Loaded; retry once at lower priority.
        group.Dispatcher.BeginInvoke(new Action(() => TryAttach(group)),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static void TryAttach(RibbonGroup group)
    {
        if (group.GetValue(ButtonPropertyKey.DependencyProperty) is not null) return;

        // Force template realization — at Loaded time the RibbonGroup template
        // may not be applied yet, which previously made the attach silently fail.
        group.ApplyTemplate();

        // The ribbon template hosts the group's items in a named ItemsPresenter
        // inside a Grid that also holds the header. Anchor the arrow to the
        // outermost Panel below the group so it sits at the bottom-right of the
        // whole group frame.
        var presenter = group.Template?.FindName("ItemsPresenter", group) as ItemsPresenter
                        ?? FindVisualChild<ItemsPresenter>(group);
        Panel? root = null;
        for (var node = presenter as DependencyObject; node != null && node != group; node = VisualTreeHelper.GetParent(node))
            if (node is Panel p) root = p;
        if (root == null)
        {
            // Template still not ready — retry on a timer until the ribbon
            // finishes realizing (lazy tab content can take a moment).
            var n = _attachRetries.GetValueOrDefault(group);
            if (n < 50)
            {
                _attachRetries[group] = n + 1;
                var t = new System.Windows.Threading.DispatcherTimer(
                    System.Windows.Threading.DispatcherPriority.ContextIdle, group.Dispatcher)
                { Interval = System.TimeSpan.FromMilliseconds(100) };
                t.Tick += (_, _) => { t.Stop(); TryAttach(group); };
                t.Start();
            }
            return;
        }

        var btn = new Border
        {
            Width = 16,
            Height = 16,
            Margin = new Thickness(0, 0, 3, 0),
            Background = Brushes.Transparent,
            CornerRadius = new CornerRadius(2),
            Cursor = Cursors.Hand,
            ToolTip = GetLauncherToolTip(group),
            Child = MakeArrowGlyph()
        };
        btn.MouseLeftButtonUp += (_, _) =>
            group.RaiseEvent(new RoutedEventArgs(LauncherClickEvent, btn));
        Panel.SetZIndex(btn, int.MaxValue);
        Grid.SetRowSpan(btn, 99);
        Grid.SetColumnSpan(btn, 99);
        btn.HorizontalAlignment = HorizontalAlignment.Right;
        btn.VerticalAlignment = VerticalAlignment.Bottom;
        root.Children.Add(btn);
        group.SetValue(ButtonPropertyKey, btn);
        _attachRetries.Remove(group);

        // Hide the arrow while the group is collapsed into its drop-down button.
        System.ComponentModel.DependencyPropertyDescriptor
            .FromProperty(RibbonGroup.IsCollapsedProperty, typeof(RibbonGroup))
            ?.AddValueChanged(group, (_, _) =>
                btn.Visibility = group.IsCollapsed ? Visibility.Collapsed : Visibility.Visible);
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            if (FindVisualChild<T>(child) is { } found) return found;
        }
        return null;
    }

    private static UIElement MakeArrowGlyph()
    {
        // Word-style dialog launcher: small arrow pointing down-right.
        return new Path
        {
            Width = 10,
            Height = 10,
            Stroke = new SolidColorBrush(Color.FromRgb(0x59, 0x59, 0x59)),
            StrokeThickness = 1.1,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Stretch = Stretch.Uniform,
            Data = Geometry.Parse("M1.5,1.5 L8.5,8.5 M8.5,3.5 L8.5,8.5 L3.5,8.5")
        };
    }
}
