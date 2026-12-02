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

        DumpTopLevelWindows($"MenuButton '{Label}' open");
    }

    // TEMP DIAGNOSTIC: list this process's visible top-level windows to prove
    // whether the dropdown opens one popup or two.
    internal static void DumpTopLevelWindows(string tag)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"--- {DateTime.Now:HH:mm:ss.fff} {tag} ---");
        var procId = Environment.ProcessId;
        EnumWindows((hWnd, _) =>
        {
            GetWindowThreadProcessId(hWnd, out var pid);
            if (pid != procId || !IsWindowVisible(hWnd)) return true;
            GetWindowRect(hWnd, out var rc);
            var cls = new char[256];
            GetClassName(hWnd, cls, cls.Length);
            var title = new char[256];
            GetWindowText(hWnd, title, title.Length);
            var style = GetWindowLong(hWnd, GWL_STYLE);
            var owner = GetWindow(hWnd, GW_OWNER);
            sb.AppendLine($"hwnd={hWnd} class={new string(cls).TrimEnd('\0')} title='{new string(title).TrimEnd('\0')}' " +
                          $"style=0x{style:X8} owner={owner} rect=({rc.Left},{rc.Top})-({rc.Right},{rc.Bottom})");
            return true;
        }, IntPtr.Zero);
        var path = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WriterForge", "popup-debug.log");
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        System.IO.File.AppendAllText(path, sb.ToString());
    }

    private const int GWL_STYLE = -16;
    private const uint GW_OWNER = 4;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, char[] lpClassName, int nMaxCount);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, char[] lpString, int nMaxCount);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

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
