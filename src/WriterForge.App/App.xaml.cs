using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WriterForge.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

        // MenuItem.Icon is object-typed: a pack-URI string renders as clipped
        // text ("pac…") in the icon column instead of an image. Convert string
        // icons to Image elements as each menu item loads.
        EventManager.RegisterClassHandler(typeof(MenuItem), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((_, e) =>
            {
                if (e.OriginalSource is MenuItem { Icon: string uri } mi
                    && uri.StartsWith("pack://", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        mi.Icon = new Image
                        {
                            Width = 16,
                            Height = 16,
                            Source = new BitmapImage(new Uri(uri, UriKind.Absolute)),
                        };
                    }
                    catch { }
                }
            }));

        base.OnStartup(e);
    }

    private static string CrashLogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "WriterForge", "crash.log");

    private static void WriteCrashLog(string kind, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrashLogPath)!);
            File.AppendAllText(CrashLogPath,
                $"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss} [{kind}] ===\n{ex}\n\n");
        }
        catch { }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog("Dispatcher", e.Exception);
        // Let the app crash — the log captures the stack for diagnosis.
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteCrashLog("Task", e.Exception);
        e.SetObserved();
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            WriteCrashLog("AppDomain", ex);
    }
}
