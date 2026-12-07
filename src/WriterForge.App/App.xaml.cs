using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace WriterForge.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Options → Display → Hardware acceleration: must be set before any
        // window renders to take effect.
        if (!WriterForge.Editor.Services.AppSettings.Load().HardwareAcceleration)
            System.Windows.Media.RenderOptions.ProcessRenderMode =
                System.Windows.Interop.RenderMode.SoftwareOnly;

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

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

        // WPF framework bug: StylusWisp throws a NullReferenceException inside
        // Popup.OnLostMouseCapture when a context menu closes while stylus/touch
        // capture is being restored. The popup is already closed and UI state is
        // consistent, so this one is safe to swallow rather than crash the app.
        if (e.Exception is NullReferenceException &&
            e.Exception.StackTrace?.Contains("StylusWisp") == true)
        {
            e.Handled = true;
        }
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
