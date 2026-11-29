using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Template picker shown for File → New: lists the built-in default
    /// template plus any user .forgedotm templates. SelectedPackage is set
    /// when the user confirms; null when cancelled.
    /// </summary>
    public partial class TemplatePickerWindow : Window
    {
        private readonly List<TemplateService.TemplateInfo> _templates = new();

        /// <summary>The chosen template path, or null if cancelled.</summary>
        public string? SelectedPath { get; private set; }

        public TemplatePickerWindow()
        {
            InitializeComponent();
            foreach (var t in TemplateService.ListTemplates())
            {
                _templates.Add(t);
                TemplateList.Items.Add(new TemplateItem(t));
            }
            if (TemplateList.Items.Count > 0) TemplateList.SelectedIndex = 0;
        }

        private void Ok_Click(object sender, RoutedEventArgs e) => Confirm();

        private void TemplateList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (TemplateList.SelectedItem is not null) Confirm();
        }

        private void Confirm()
        {
            if (TemplateList.SelectedItem is TemplateItem item)
            {
                SelectedPath = item.Info.Path;
                DialogResult = true;
            }
        }

        private sealed class TemplateItem
        {
            public TemplateService.TemplateInfo Info { get; }
            public TemplateItem(TemplateService.TemplateInfo info) => Info = info;
            public override string ToString() =>
                Info.IsDefault ? $"{Info.Name}  (default)" : Info.Name;
        }
    }
}
