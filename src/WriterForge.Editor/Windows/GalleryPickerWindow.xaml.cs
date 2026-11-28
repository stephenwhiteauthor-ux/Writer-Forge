using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Building-block gallery (Developer tab): pick a content control,
    /// repeating section, or saved snippet to insert at the caret.
    /// The callback receives a payload string ("control:&lt;Kind&gt;",
    /// "section", or "snippet:&lt;Name&gt;") and returns true to close.
    /// </summary>
    public partial class GalleryPickerWindow : Window
    {
        private readonly Func<string, bool> _insert;
        private readonly IReadOnlyList<EditorControl.SnippetItem> _snippets;

        public GalleryPickerWindow(Func<string, bool> insert, IReadOnlyList<EditorControl.SnippetItem> snippets)
        {
            InitializeComponent();
            _insert = insert;
            _snippets = snippets;
            BuildItems();
        }

        private void BuildItems()
        {
            var controls = new (string Label, string Payload)[]
            {
                ("Rich Text Field", "control:RichText"),
                ("Plain Text Field", "control:PlainText"),
                ("Picture Field", "control:Picture"),
                ("Check Box", "control:CheckBox"),
                ("Combo Box", "control:ComboBox"),
                ("Drop-Down List", "control:DropDown"),
                ("Date Picker", "control:DatePicker"),
                ("Repeating Section", "section"),
            };
            foreach (var (label, payload) in controls)
                GalleryPanel.Children.Add(MakeButton(label, payload));

            if (_snippets.Count > 0)
            {
                GalleryPanel.Children.Add(new Border
                {
                    BorderThickness = new Thickness(0, 8, 0, 4),
                    Child = new TextBlock { Text = "Snippets", FontWeight = FontWeights.SemiBold },
                    Width = 380,
                });
                foreach (var s in _snippets)
                    GalleryPanel.Children.Add(MakeButton("✎ " + s.Name, "snippet:" + s.Name));
            }
        }

        private Button MakeButton(string label, string payload)
        {
            var b = new Button
            {
                Content = label,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(12, 5, 12, 5),
                MinWidth = 170,
            };
            b.Click += (_, _) =>
            {
                if (_insert(payload)) { DialogResult = true; Close(); }
            };
            return b;
        }
    }
}
