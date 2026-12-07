using System.Reflection;
using System.Windows;

namespace WriterForge.App;

/// <summary>About dialog: app name, version, and author.</summary>
public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        var v = typeof(App).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(App).Assembly.GetName().Version?.ToString(3)
            ?? "";
        VersionText.Text = $"Version {v}";
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => Close();
}
