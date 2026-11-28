using System.IO;
using System.Windows;
using Microsoft.Win32;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Add-ins inventory: lists Word template add-ins (.dotm/.wll in the user's
    /// Templates and STARTUP folders) and COM add-ins registered for Word in
    /// the registry. Read-only — loading/unloading is managed via Document
    /// Template and Windows itself.
    /// </summary>
    public partial class AddinsWindow : Window
    {
        public AddinsWindow(EditorControl editor)
        {
            InitializeComponent();
            LoadWordAddins();
            LoadComAddins();
        }

        private void LoadWordAddins()
        {
            var items = new List<string>();
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var folders = new[]
            {
                Path.Combine(appData, "Microsoft", "Templates"),
                Path.Combine(appData, "Microsoft", "Word", "STARTUP"),
            };
            foreach (var dir in folders)
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir).Where(f =>
                    f.EndsWith(".dotm", StringComparison.OrdinalIgnoreCase) ||
                    f.EndsWith(".dot", StringComparison.OrdinalIgnoreCase) ||
                    f.EndsWith(".wll", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f))
                    items.Add($"{Path.GetFileName(f)}\n    {f}");
            }
            WordAddinsList.ItemsSource = items.Count > 0
                ? items
                : new[] { "(no .dotm/.wll add-ins found in Templates or STARTUP folders)" };
        }

        private void LoadComAddins()
        {
            var items = new List<string>();
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                    using var addins = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Office\Word\Addins");
                    if (addins is null) continue;
                    foreach (var name in addins.GetSubKeyNames())
                    {
                        using var sub = addins.OpenSubKey(name);
                        var friendly = sub?.GetValue("FriendlyName") as string ?? name;
                        var load = sub?.GetValue("LoadBehavior");
                        var state = load is int lb ? (lb >= 2 ? "enabled" : "disabled") : "?";
                        items.Add($"{friendly}  [{state}]\n    {name}  ({hive})");
                    }
                }
                catch { /* hive unreadable */ }
            }
            ComAddinsList.ItemsSource = items.Count > 0
                ? items
                : new[] { "(no COM add-ins registered for Word)" };
        }
    }
}
