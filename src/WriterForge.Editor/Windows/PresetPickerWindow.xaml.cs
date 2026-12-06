using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WriterForge.Editor.Windows
{
    /// <summary>Picker for built-in technical document presets.</summary>
    public partial class PresetPickerWindow : Window
    {
        /// <summary>"api" | "runbook" | "readme" after a successful pick.</summary>
        public string? SelectedPreset { get; private set; }

        public PresetPickerWindow()
        {
            InitializeComponent();
            PresetList.SelectedIndex = 0;
        }

        private void Ok_Click(object sender, RoutedEventArgs e) => Confirm();

        private void PresetList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (PresetList.SelectedItem is not null) Confirm();
        }

        private void Confirm()
        {
            if (PresetList.SelectedItem is ListBoxItem { Tag: string tag })
            {
                SelectedPreset = tag;
                DialogResult = true;
            }
        }
    }
}
