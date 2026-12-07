using System.Windows;
using System.Windows.Controls;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Header/footer editor: pick the slot (odd/even/first page), choose a
    /// built-in style, edit the template, and insert field tokens
    /// ({PAGE}, {PAGES}, {DATE}, {TIME}, {TITLE}) that resolve per page.
    /// </summary>
    public partial class HeaderFooterWindow : Window
    {
        /// <summary>odd | even | first — the slot the user chose.</summary>
        public string Slot { get; private set; } = "odd";

        /// <summary>The raw template text (may contain {…} field tokens).</summary>
        public string Text => TemplateBox.Text;

        private readonly bool _isHeader;
        private readonly DocumentMetadata _meta;
        private readonly Dictionary<string, string> _slotText = new();
        private bool _loading;

        private sealed record StylePreset(string Name, string Template);

        private static readonly StylePreset[] Presets =
        {
            new("Blank", ""),
            new("Page number", "{PAGE}"),
            new("Page X of Y", "{PAGE} of {PAGES}"),
            new("Title", "{TITLE}"),
            new("Title + page number", "{TITLE}    {PAGE}"),
            new("Date", "{DATE}"),
            new("Time", "{TIME}"),
            new("Date and time", "{DATE}    {TIME}"),
            new("Confidential", "Confidential"),
        };

        public HeaderFooterWindow(bool isHeader, DocumentMetadata meta)
        {
            InitializeComponent();
            _isHeader = isHeader;
            _meta = meta;
            Title = isHeader ? "Header" : "Footer";
            TemplateLabel.Text = isHeader ? "Header text:" : "Footer text:";

            _slotText["odd"] = isHeader ? meta.Header ?? "" : meta.Footer ?? "";
            _slotText["even"] = isHeader ? meta.HeaderEven ?? "" : meta.FooterEven ?? "";
            _slotText["first"] = isHeader ? meta.HeaderFirst ?? "" : meta.FooterFirst ?? "";

            foreach (var p in Presets)
                StyleList.Items.Add(p.Name);

            _loading = true;
            try
            {
                OddRadio.IsChecked = true;
                LoadSlotText();
            }
            finally { _loading = false; }
        }

        private void Slot_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading || sender is not RadioButton { IsChecked: true } rb) return;
            StoreSlotText();
            Slot = rb == EvenRadio ? "even" : rb == FirstRadio ? "first" : "odd";
            LoadSlotText();
        }

        private void LoadSlotText()
        {
            _loading = true;
            try { TemplateBox.Text = _slotText[Slot]; }
            finally { _loading = false; }
        }

        private void StoreSlotText()
        {
            var slot = Slot;
            _slotText[slot] = TemplateBox.Text;
        }

        private void StyleList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (StyleList.SelectedIndex < 0 || StyleList.SelectedIndex >= Presets.Length) return;
            TemplateBox.Text = Presets[StyleList.SelectedIndex].Template;
        }

        private void InsertToken(string token)
        {
            var caret = TemplateBox.CaretIndex;
            TemplateBox.Text = TemplateBox.Text.Insert(caret, token);
            TemplateBox.CaretIndex = caret + token.Length;
            TemplateBox.Focus();
        }

        private void InsertPageNumber_Click(object sender, RoutedEventArgs e) =>
            InsertToken("{PAGE:" + ((ComboBoxItem)NumberFormatBox.SelectedItem).Tag + "}");

        private void InsertPageCount_Click(object sender, RoutedEventArgs e) =>
            InsertToken("{PAGES}");

        private void InsertDate_Click(object sender, RoutedEventArgs e) => InsertToken("{DATE}");
        private void InsertTime_Click(object sender, RoutedEventArgs e) => InsertToken("{TIME}");
        private void InsertTitle_Click(object sender, RoutedEventArgs e) => InsertToken("{TITLE}");

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            StoreSlotText();
            // Commit every slot the dialog touched — even/first slots only
            // matter when the corresponding variant is enabled, but storing
            // them unconditionally keeps the metadata consistent.
            Apply("odd", _slotText["odd"]);
            Apply("even", _slotText["even"]);
            Apply("first", _slotText["first"]);
            DialogResult = true;
            Close();
        }

        private void Apply(string slot, string text)
        {
            if (_isHeader)
            {
                if (slot == "even") _meta.HeaderEven = text;
                else if (slot == "first") _meta.HeaderFirst = text;
                else _meta.Header = text;
            }
            else
            {
                if (slot == "even") _meta.FooterEven = text;
                else if (slot == "first") _meta.FooterFirst = text;
                else _meta.Footer = text;
            }
        }
    }
}
