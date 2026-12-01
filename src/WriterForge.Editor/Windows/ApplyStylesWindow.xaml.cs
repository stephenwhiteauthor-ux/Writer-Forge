using System.Windows;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Windows;

/// <summary>
/// Apply Styles dialog: pick or type a style name and apply it to the current
/// paragraph/selection. Launched from the expanded style gallery.
/// </summary>
public partial class ApplyStylesWindow : Window
{
    private readonly EditorControl _editor;
    private readonly List<EditorControl.StyleSummary> _styles;

    public ApplyStylesWindow(EditorControl editor)
    {
        InitializeComponent();
        _editor = editor;
        Owner = Window.GetWindow(editor);
        _styles = editor.GetStyleSummaries()
            .Where(s => !s.Hidden)
            .OrderBy(s => s.Type).ThenBy(s => s.Name)
            .ToList();
        foreach (var s in _styles)
            StyleBox.Items.Add(s.Name);
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var name = StyleBox.Text.Trim();
        var match = _styles.FirstOrDefault(s =>
            string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            MessageBox.Show(this, $"Style '{name}' was not found.",
                "Apply Styles", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _editor.SetStyle(match.Key);
        DialogResult = true;
    }

    private void Modify_Click(object sender, RoutedEventArgs e)
    {
        var name = StyleBox.Text.Trim();
        var match = _styles.FirstOrDefault(s =>
            string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        if (match is not null) _editor.ModifyStyle(match.Key);
    }

    private void NewStyle_Click(object sender, RoutedEventArgs e) => _editor.NewStyle();
}
