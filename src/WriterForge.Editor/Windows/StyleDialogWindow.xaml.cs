using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Documents;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Word-style New/Modify Style dialog. Edits the explicit record for a
    /// style: fields the user doesn't touch stay null and keep inheriting
    /// from the based-on chain; touched fields become explicit overrides.
    /// </summary>
    public partial class StyleDialogWindow : Window
    {
        private const double DipPerPoint = 96.0 / 72.0;
        private const double DipPerCm = 96.0 / 2.54;

        private readonly EditorControl _editor;
        private readonly string? _key;
        private readonly string _previewKey;
        private readonly TemplateStyleRecord _draft;
        private readonly HashSet<string> _dirty = new(StringComparer.Ordinal);
        private bool _loading = true;

        public StyleDialogWindow(EditorControl editor, string? key)
        {
            InitializeComponent();
            _editor = editor;
            _key = key;
            _previewKey = key ?? "__newstyle__";

            _draft = key is not null
                ? editor.GetStyleDefinitionForEdit(key) ?? new TemplateStyleRecord { Key = key }
                : new TemplateStyleRecord { BasedOn = "StyleNormal" };
            _draft.Key = _previewKey;

            Title = key is null ? "New Style" : $"Modify Style — {_editor.GetStyleSummaries().FirstOrDefault(s => s.Key == key)?.Name ?? key}";

            PopulateFamilies();
            PopulateStyleBoxes();
            LoadFields();
            // Style type is chosen at creation; locked on Modify like Word.
            TypeBox.IsEnabled = key is null;
            ApplyTypeState();
            HookEditable(FamilyBox);
            HookText(SizeBox); HookText(SpaceBeforeBox); HookText(SpaceAfterBox);
            HookText(IndentBox); HookText(NameBox);
            NameBox.TextChanged += (_, _) => _dirty.Add("name");
            UpdatePreview();
            _loading = false;

            // Delete only makes sense when an explicit definition exists.
            DeleteButton.Visibility = key is not null &&
                editor.GetStyleDefinitionForEdit(key) is not null
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void PopulateFamilies()
        {
            foreach (var f in Fonts.SystemFontFamilies
                         .Select(f => f.Source)
                         .Where(FontManager.IsFontEnabled)
                         .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
                FamilyBox.Items.Add(f);
        }

        private void PopulateStyleBoxes()
        {
            var summaries = _editor.GetStyleSummaries();
            BasedOnBox.Items.Add(new ComboBoxItem { Content = "(automatic)", Tag = (string?)null });
            FollowingBox.Items.Add(new ComboBoxItem { Content = "(same as this style)", Tag = "" });
            foreach (var s in summaries.Where(s => !s.Hidden))
            {
                if (s.Key == _key) continue;   // can't base a style on itself
                BasedOnBox.Items.Add(new ComboBoxItem { Content = s.Name, Tag = s.Key });
                if (s.Type == "Paragraph")
                    FollowingBox.Items.Add(new ComboBoxItem { Content = s.Name, Tag = s.Key });
            }
        }

        private void HookEditable(ComboBox box)
        {
            box.Loaded += (_, _) =>
            {
                if (box.Template.FindName("PART_EditableTextBox", box) is TextBox tb)
                    tb.TextChanged += (_, _) => { _dirty.Add("family"); UpdatePreview(); };
            };
        }

        private void HookText(TextBox box)
        {
            box.TextChanged += (_, _) =>
            {
                var field = box.Name switch
                {
                    "SizeBox" => "size", "SpaceBeforeBox" => "before",
                    "SpaceAfterBox" => "after", "IndentBox" => "indent",
                    _ => null,
                };
                if (field is not null) _dirty.Add(field);
                UpdatePreview();
            };
        }

        private void Field_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            if (sender == BoldToggle) _dirty.Add("bold");
            else if (sender == ItalicToggle) _dirty.Add("italic");
            else if (sender == AlignBox) _dirty.Add("align");
            else if (sender == LineSpacingBox) _dirty.Add("linespacing");
            UpdatePreview();
        }

        // ---------- load ----------

        private void LoadFields()
        {
            _loading = true;
            try
            {
                var eff = _editor.PreviewStyleRecord(_previewKey, _draft);
                NameBox.Text = _key is null ? "" : (_draft.Name.Length > 0 ? _draft.Name : eff?.Name ?? "");

                SelectByTag(BasedOnBox, _draft.BasedOn);
                // Show the effective next style (defaults like Heading→Normal
                // included); "" records select the same-style placeholder.
                SelectByTag(FollowingBox, eff?.FollowingStyle is { Length: > 0 } nf ? nf : "");
                SelectByTag(TypeBox, _draft.StyleType ?? "Paragraph");

                FamilyBox.Text = eff?.FontFamily ?? "";
                SizeBox.Text = eff?.FontSize?.ToString("0.#", CultureInfo.InvariantCulture) ?? "";
                BoldToggle.IsChecked = eff?.Bold == true;
                ItalicToggle.IsChecked = eff?.Italic == true;

                var color = ThemeService.ParseColor(eff?.Color);
                ColorButton.Background = color ?? Brushes.Transparent;
                ColorButton.Content = eff?.Color ?? "Auto";

                SelectByTag(AlignBox, eff?.Alignment ?? "Left");

                SpaceBeforeBox.Text = eff?.MarginTop is { } sb ? Pt(sb) : "Auto";
                SpaceAfterBox.Text = eff?.MarginBottom is { } sa ? Pt(sa) : "Auto";
                IndentBox.Text = eff?.MarginLeft is { } il ? Cm(il) : "Auto";

                // Map effective absolute line height back to a preset.
                var lh = eff?.LineHeight;
                var fs = eff?.FontSize ?? 14;
                var factor = FontLineSpacing(eff?.FontFamily) * fs;
                var mult = lh is { } h && factor > 0 ? h / factor : 1.0;
                LineSpacingBox.SelectedIndex = lh is null ? 0
                    : Math.Abs(mult - 1.5) < 0.05 ? 2
                    : mult > 1.75 ? 3
                    : Math.Abs(mult - 1.0) < 0.15 ? 1 : 0;
            }
            finally { _loading = false; }
        }

        private static double FontLineSpacing(string? family) =>
            family is { Length: > 0 } f ? new FontFamily(f).LineSpacing : 1.2;

        private static string Pt(double dips) =>
            (dips / DipPerPoint).ToString("0.#", CultureInfo.InvariantCulture);

        private static string Cm(double dips) =>
            (dips / DipPerCm).ToString("0.#", CultureInfo.InvariantCulture);

        private static double? ParsePt(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0
                ? v * DipPerPoint : null;

        private static double? ParseCm(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0
                ? v * DipPerCm : null;

        private static void SelectByTag(ComboBox box, string? tag)
        {
            foreach (ComboBoxItem item in box.Items)
            {
                if ((item.Tag as string) == tag ||
                    (tag is null && item.Tag is null))
                {
                    box.SelectedItem = item;
                    return;
                }
            }
            box.SelectedIndex = 0;
        }

        // ---------- preview ----------

        private void UpdatePreview()
        {
            if (_loading) return;
            SyncDraft();
            var eff = _editor.PreviewStyleRecord(_previewKey, _draft);
            PreviewText.FontFamily = eff?.FontFamily is { Length: > 0 } ff
                ? FontManager.FontFamilyFor(ff) : new FontFamily("Georgia");
            PreviewText.FontSize = eff?.FontSize ?? 13;
            PreviewText.FontWeight = eff?.Bold == true ? FontWeights.Bold : FontWeights.Normal;
            PreviewText.FontStyle = eff?.Italic == true ? FontStyles.Italic : FontStyles.Normal;
            PreviewText.Foreground = ThemeService.ParseColor(eff?.Color) ?? Brushes.Black;
            PreviewText.TextDecorations = eff is null ? null : ThemeService.BuildTextDecorations(eff);
            PreviewText.TextAlignment = eff?.Alignment switch
            {
                "Center" => TextAlignment.Center,
                "Right" => TextAlignment.Right,
                "Justify" => TextAlignment.Justify,
                _ => TextAlignment.Left,
            };
        }

        /// <summary>Push dirty control values into the draft record.</summary>
        private void SyncDraft()
        {
            if (_dirty.Contains("name")) _draft.Name = NameBox.Text.Trim();
            if (_dirty.Contains("family"))
                _draft.FontFamily = string.IsNullOrWhiteSpace(FamilyBox.Text) ? null : FamilyBox.Text.Trim();
            if (_dirty.Contains("size") &&
                double.TryParse(SizeBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var sz) && sz > 0)
                _draft.FontSize = sz;
            if (_dirty.Contains("bold")) _draft.Bold = BoldToggle.IsChecked == true;
            if (_dirty.Contains("italic")) _draft.Italic = ItalicToggle.IsChecked == true;
            if (_dirty.Contains("align") && AlignBox.SelectedItem is ComboBoxItem { Tag: string a })
                _draft.Alignment = a;
            if (_dirty.Contains("before"))
                _draft.MarginTop = SpaceBeforeBox.Text.Trim().Equals("Auto", StringComparison.OrdinalIgnoreCase)
                    ? null : ParsePt(SpaceBeforeBox.Text);
            if (_dirty.Contains("after"))
                _draft.MarginBottom = SpaceAfterBox.Text.Trim().Equals("Auto", StringComparison.OrdinalIgnoreCase)
                    ? null : ParsePt(SpaceAfterBox.Text);
            if (_dirty.Contains("indent"))
                _draft.MarginLeft = IndentBox.Text.Trim().Equals("Auto", StringComparison.OrdinalIgnoreCase)
                    ? null : ParseCm(IndentBox.Text);
            if (_dirty.Contains("linespacing")) SyncLineSpacing();
            if (_dirty.Contains("basedon"))
                _draft.BasedOn = (BasedOnBox.SelectedItem as ComboBoxItem)?.Tag as string;
            if (_dirty.Contains("following"))
                _draft.FollowingStyle = (FollowingBox.SelectedItem as ComboBoxItem)?.Tag as string;
            if (_dirty.Contains("type"))
                _draft.StyleType = (TypeBox.SelectedItem as ComboBoxItem)?.Tag as string;
            if (_dirty.Contains("color"))
                _draft.Color = _pickedColorHex;
        }

        private string? _pickedColorHex;

        private void SyncLineSpacing()
        {
            var tag = (LineSpacingBox.SelectedItem as ComboBoxItem)?.Tag as string;
            var eff = _editor.PreviewStyleRecord(_previewKey, _draft);
            var size = eff?.FontSize ?? 14;
            var factor = FontLineSpacing(eff?.FontFamily) * size;
            _draft.LineHeight = tag switch
            {
                "single" => factor,
                "1.5" => factor * 1.5,
                "double" => factor * 2.0,
                _ => null,
            };
            _draft.LineHeightRule = _draft.LineHeight is null ? null : "multiple";
        }

        // ---------- colour ----------

        private void ColorButton_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ColourPickerWindow(_draft.Color ?? _pickedColorHex)
            {
                Owner = this,
            };
            if (dlg.ShowDialog() == true && dlg.ResultHex is { } hex)
            {
                _pickedColorHex = hex;
                _dirty.Add("color");
                ColorButton.Background = ThemeService.ParseColor(hex) ?? Brushes.Transparent;
                ColorButton.Content = hex;
                UpdatePreview();
            }
        }

        private void AutoColor_Click(object sender, RoutedEventArgs e)
        {
            _pickedColorHex = null;
            _dirty.Add("color");
            ColorButton.Background = Brushes.Transparent;
            ColorButton.Content = "Auto";
            UpdatePreview();
        }

        // ---------- Format button menu ----------

        private void OpenFormat(StyleFormatSection section)
        {
            var dlg = new StyleFormatWindow(_editor, _draft, _previewKey, section)
            {
                Owner = this,
            };
            if (dlg.ShowDialog() == true)
                UpdatePreview();
        }

        private void FormatFont_Click(object sender, RoutedEventArgs e) =>
            OpenFormat(StyleFormatSection.Font);
        private void FormatParagraph_Click(object sender, RoutedEventArgs e) =>
            OpenFormat(StyleFormatSection.Paragraph);
        private void FormatTabs_Click(object sender, RoutedEventArgs e) =>
            OpenFormat(StyleFormatSection.Tabs);
        private void FormatBorder_Click(object sender, RoutedEventArgs e) =>
            OpenFormat(StyleFormatSection.Border);
        private void FormatLanguage_Click(object sender, RoutedEventArgs e) =>
            OpenFormat(StyleFormatSection.Language);
        private void FormatNumbering_Click(object sender, RoutedEventArgs e) =>
            OpenFormat(StyleFormatSection.Numbering);
        private void FormatTable_Click(object sender, RoutedEventArgs e) =>
            OpenFormat(StyleFormatSection.Table);
        private void FormatShortcut_Click(object sender, RoutedEventArgs e) =>
            OpenFormat(StyleFormatSection.Shortcut);
        private void FormatEffects_Click(object sender, RoutedEventArgs e) =>
            OpenFormat(StyleFormatSection.TextEffects);

        private void BasedOnBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _dirty.Add("basedon");
            UpdatePreview();
        }

        private void FollowingBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _dirty.Add("following");
        }

        private string DraftType =>
            (TypeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Paragraph";

        private bool IsCharacterDraft => DraftType == "Character";
        private bool IsTableDraft => DraftType == "Table";

        private void TypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _dirty.Add("type");
            ApplyTypeState();
            UpdatePreview();
        }

        /// <summary>
        /// Character styles only carry character formatting — disable the
        /// paragraph-level controls and Format-menu sections for them.
        /// </summary>
        private void ApplyTypeState()
        {
            var para = !IsCharacterDraft && !IsTableDraft;
            AlignBox.IsEnabled = LineSpacingBox.IsEnabled = para;
            SpaceBeforeBox.IsEnabled = SpaceAfterBox.IsEnabled = IndentBox.IsEnabled = para;
            FollowingBox.IsEnabled = para;
            FormatParagraphItem.IsEnabled = para;
            FormatTabsItem.IsEnabled = para;
            FormatBorderItem.IsEnabled = para;
            FormatLanguageItem.IsEnabled = para;
            FormatNumberingItem.IsEnabled = para;
            // Table styles keep font/effects (cell text) + their own section.
            FormatTableItem.IsEnabled = IsTableDraft;
        }

        // ---------- buttons ----------

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            SyncDraft();
            _draft.Name = string.IsNullOrWhiteSpace(_draft.Name) && _key is not null
                ? _editor.GetStyleSummaries().FirstOrDefault(s => s.Key == _key)?.Name ?? _draft.Name
                : _draft.Name;
            if (_key is null)
                _editor.CreateStyleDefinition(_draft);
            else
                _editor.UpdateStyleDefinition(_draft);
            DialogResult = true;
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (_key is not null && _editor.DeleteStyle(_key))
                DialogResult = true;
        }
    }
}
