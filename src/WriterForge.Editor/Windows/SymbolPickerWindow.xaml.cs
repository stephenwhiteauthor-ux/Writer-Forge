using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Word-style Symbol dialog: pick a Unicode subset, browse the characters,
    /// click to insert at the caret. Covers the common typographic, currency,
    /// arrow, geometric and mathematical blocks.
    /// </summary>
    public partial class SymbolPickerWindow : Window
    {
        /// <summary>The chosen symbol, or null if cancelled.</summary>
        public string? Selected { get; private set; }

        private sealed record Subset(string Name, int[] Ranges);

        private static readonly Subset[] Subsets =
        {
            new("Basic Latin", new[] { 0x0020, 0x007E }),
            new("Latin-1 Supplement", new[] { 0x00A0, 0x00FF }),
            new("Latin Extended-A", new[] { 0x0100, 0x017F }),
            new("Latin Extended-B", new[] { 0x0180, 0x024F }),
            new("IPA Extensions", new[] { 0x0250, 0x02AF }),
            new("Spacing Modifier Letters", new[] { 0x02B0, 0x02FF }),
            new("Greek and Coptic", new[] { 0x0370, 0x03FF }),
            new("Greek Extended", new[] { 0x1F00, 0x1FFF }),
            new("General Punctuation", new[] { 0x2000, 0x206F }),
            new("Superscripts and Subscripts", new[] { 0x2070, 0x209F }),
            new("Currency Symbols", new[] { 0x20A0, 0x20BF }),
            new("Letterlike Symbols", new[] { 0x2100, 0x214F }),
            new("Number Forms", new[] { 0x2150, 0x218F }),
            new("Enclosed Alphanumerics", new[] { 0x2460, 0x24FF }),
            new("Box Drawing", new[] { 0x2500, 0x257F }),
            new("Block Elements", new[] { 0x2580, 0x259F }),
            new("Geometric Shapes", new[] { 0x25A0, 0x25FF }),
            new("Miscellaneous Symbols", new[] { 0x2600, 0x26FF }),
            new("Dingbats", new[] { 0x2700, 0x27BF }),
            new("Miscellaneous Mathematical Symbols-A", new[] { 0x27C0, 0x27EF }),
            new("Arrows", new[] { 0x2190, 0x21FF, 0x27F0, 0x27FF, 0x2900, 0x297F }),
            new("Mathematical Operators", new[] { 0x2200, 0x22FF }),
            new("Supplemental Mathematical Operators", new[] { 0x2A00, 0x2AFF }),
            new("Miscellaneous Technical", new[] { 0x2300, 0x23FF }),
            new("Control Pictures", new[] { 0x2400, 0x243F }),
            new("Optical Character Recognition", new[] { 0x2440, 0x245F }),
        };

        public SymbolPickerWindow()
        {
            InitializeComponent();
            foreach (var s in Subsets)
                SubsetBox.Items.Add(s.Name);
            SubsetBox.SelectedIndex = 0;
        }

        private void Subset_Changed(object sender, SelectionChangedEventArgs e)
        {
            SymbolPanel.Children.Clear();
            if (SubsetBox.SelectedIndex < 0) return;
            var subset = Subsets[SubsetBox.SelectedIndex];
            for (var r = 0; r + 1 < subset.Ranges.Length; r += 2)
            {
                for (var cp = subset.Ranges[r]; cp <= subset.Ranges[r + 1]; cp++)
                {
                    var c = (char)cp;
                    // Skip control/format/separator/unassigned categories.
                    var cat = char.GetUnicodeCategory(c);
                    if (cat is UnicodeCategory.Control or UnicodeCategory.Format
                        or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse
                        or UnicodeCategory.OtherNotAssigned or UnicodeCategory.LineSeparator
                        or UnicodeCategory.ParagraphSeparator or UnicodeCategory.SpaceSeparator)
                        continue;
                    AddSymbolButton(c);
                }
            }
        }

        private void AddSymbolButton(char c)
        {
            var text = c.ToString();
            var b = new Button
            {
                Content = text,
                Width = 32,
                Height = 32,
                Margin = new Thickness(1),
                FontSize = 15,
                Padding = new Thickness(0),
                FontFamily = new FontFamily("Segoe UI Symbol"),
                Cursor = Cursors.Hand,
                ToolTip = $"U+{(int)c:X4}  {text}",
            };
            b.Click += (_, _) =>
            {
                Selected = text;
                DialogResult = true;
                Close();
            };
            SymbolPanel.Children.Add(b);
        }
    }
}
