using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Word-style Font dialog: family/style/size, colour, underline style and
    /// colour, character effects, and OpenType features — with a live preview.
    /// Changes apply to the document on OK; Cancel leaves the document untouched.
    /// </summary>
    public partial class FontDialogWindow : Window
    {
        private static readonly double[] SizePresets =
            { 8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72 };

        private readonly EditorControl _editor;
        private readonly AppSettings? _settings;
        private readonly EditorControl.FontState _initial;
        private string? _fontColorHex;
        private string? _underlineColorHex;
        private bool _loading;

        public FontDialogWindow(EditorControl editor, AppSettings? settings = null)
        {
            InitializeComponent();
            _editor = editor;
            _settings = settings;
            _initial = editor.GetFontState();

            PopulateFamilyBox();
            PopulateSizeBox();
            LoadState(_initial);
            HookEditableText(FamilyBox);
            HookEditableText(SizeBox);
            UpdatePreview();
        }

        private void HookEditableText(ComboBox box)
        {
            box.Loaded += (_, _) =>
            {
                if (box.Template.FindName("PART_EditableTextBox", box) is TextBox tb)
                    tb.TextChanged += (_, _) => UpdatePreview();
            };
        }

        // ---------- load ----------

        private void PopulateFamilyBox()
        {
            var names = Fonts.SystemFontFamilies
                .Select(f => f.Source)
                .Where(FontManager.IsFontEnabled)
                .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            // Recently used fonts first, deduplicated.
            if (_settings?.RecentFonts is { Count: > 0 } recents)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var ordered = new List<string>();
                foreach (var r in recents)
                    if (seen.Add(r)) ordered.Add(r);
                foreach (var n in names)
                    if (seen.Add(n)) ordered.Add(n);
                names = ordered;
            }
            foreach (var n in names)
                FamilyBox.Items.Add(n);
        }

        private void PopulateSizeBox()
        {
            foreach (var s in SizePresets)
                SizeBox.Items.Add(new ComboBoxItem { Content = s.ToString(CultureInfo.InvariantCulture), Tag = s.ToString(CultureInfo.InvariantCulture) });
        }

        private void LoadState(EditorControl.FontState s)
        {
            _loading = true;
            try
            {
                FamilyBox.Text = s.Family ?? string.Empty;
                StyleBox.SelectedIndex = (s.Bold, s.Italic) switch
                {
                    (true, true) => 3,
                    (true, false) => 1,
                    (false, true) => 2,
                    _ => 0,
                };
                SizeBox.Text = s.Size.ToString("0.##", CultureInfo.InvariantCulture);

                var ulKey = s.UnderlineStyleKey ?? "None";
                SelectByTag(UnderlineBox, ulKey);

                _fontColorHex = s.ColorHex;
                _underlineColorHex = null;
                UpdateSwatch(FontColorSwatch, _fontColorHex ?? "#000000");
                UpdateSwatch(UnderlineSwatch, _fontColorHex ?? "#000000");

                ChkStrike.IsChecked = s.Strikethrough;
                ChkSup.IsChecked = s.Superscript;
                ChkSub.IsChecked = s.Subscript;
                ChkSmallCaps.IsChecked = s.SmallCaps;

                ChkLigatures.IsChecked = s.Ligatures;
                ChkContextual.IsChecked = s.Contextual;
                ChkSlashedZero.IsChecked = s.SlashedZero;
                ChkHistorical.IsChecked = s.Historical;
                ChkFractions.IsChecked = s.Fractions;
            }
            finally { _loading = false; }
            UpdatePreview();
        }

        // ---------- preview ----------

        private void UpdatePreview()
        {
            if (_loading) return;
            var family = FamilyBox.Text.Trim();
            if (family.Length > 0)
            {
                try { PreviewText.FontFamily = new FontFamily(family); }
                catch { /* unknown family name — keep current */ }
            }
            if (double.TryParse(SizeBox.Text.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var size) && size > 0)
                PreviewText.FontSize = size;

            var bold = StyleBox.SelectedIndex is 1 or 3;
            var italic = StyleBox.SelectedIndex is 2 or 3;
            PreviewText.FontWeight = bold ? FontWeights.Bold : FontWeights.Normal;
            PreviewText.FontStyle = italic ? FontStyles.Italic : FontStyles.Normal;

            if (_fontColorHex is { } fc)
            {
                try { PreviewText.Foreground = BrushOf(fc); } catch { }
            }

            var decs = new TextDecorationCollection();
            if (UnderlineBox.SelectedIndex > 0)
            {
                var key = (UnderlineBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Single";
                var (thickness, dash) = key switch
                {
                    "Thick" => (2.2, DashStyles.Solid),
                    "Dotted" => (1.0, DashStyles.Dot),
                    "Dashed" => (1.0, DashStyles.Dash),
                    "DashDot" => (1.0, DashStyles.DashDot),
                    "DashDotDot" => (1.0, DashStyles.DashDotDot),
                    _ => (1.0, DashStyles.Solid),
                };
                decs.Add(new TextDecoration
                {
                    Location = TextDecorationLocation.Underline,
                    Pen = new Pen(BrushOf(_underlineColorHex ?? _fontColorHex ?? "#000000"), thickness)
                    { DashStyle = dash },
                });
            }
            if (ChkStrike.IsChecked == true)
                decs.Add(TextDecorations.Strikethrough[0]);
            PreviewText.TextDecorations = decs.Count > 0 ? decs : null;

            Typography.SetCapitals(PreviewText, ChkSmallCaps.IsChecked == true
                ? FontCapitals.AllSmallCaps : FontCapitals.Normal);
            Typography.SetStandardLigatures(PreviewText, ChkLigatures.IsChecked == true);
            Typography.SetContextualAlternates(PreviewText, ChkContextual.IsChecked == true);
            Typography.SetSlashedZero(PreviewText, ChkSlashedZero.IsChecked == true);
            Typography.SetHistoricalForms(PreviewText, ChkHistorical.IsChecked == true);
            Typography.SetFraction(PreviewText, ChkFractions.IsChecked == true
                ? FontFraction.Slashed : FontFraction.Normal);
        }

        private void Field_Changed(object sender, RoutedEventArgs e) => UpdatePreview();
        private void Field_Changed(object sender, SelectionChangedEventArgs e) => UpdatePreview();
        private void Field_Changed(object sender, TextChangedEventArgs e) => UpdatePreview();

        // ---------- colour pickers ----------

        private void FontColor_Click(object sender, RoutedEventArgs e) =>
            ShowPalette(FontColorBtn, EditorControl.FontColorPalette, hex =>
            {
                _fontColorHex = hex;
                UpdateSwatch(FontColorSwatch, hex);
                UpdatePreview();
            });

        private void UnderlineColor_Click(object sender, RoutedEventArgs e) =>
            ShowPalette(UnderlineColorBtn, EditorControl.FontColorPalette, hex =>
            {
                _underlineColorHex = hex;
                UpdateSwatch(UnderlineSwatch, hex);
                UpdatePreview();
            });

        private void ShowPalette(Button anchor, (string Name, string Hex)[] palette, Action<string> onPick)
        {
            var popup = new Popup
            {
                PlacementTarget = anchor,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
            };
            var wrap = new WrapPanel { Margin = new Thickness(4) };
            foreach (var (name, hex) in palette)
            {
                var h = hex;
                var swatch = new Border
                {
                    Width = 20,
                    Height = 20,
                    Margin = new Thickness(1),
                    Background = BrushOf(h),
                    BorderBrush = Brushes.Gray,
                    BorderThickness = new Thickness(0.5),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = name,
                };
                swatch.MouseLeftButtonDown += (_, _) =>
                {
                    onPick(h);
                    popup.IsOpen = false;
                };
                wrap.Children.Add(swatch);
            }
            popup.Child = new Border
            {
                BorderBrush = SystemColors.ControlDarkBrush,
                BorderThickness = new Thickness(1),
                Background = SystemColors.WindowBrush,
                Child = wrap,
            };
            popup.IsOpen = true;
        }

        private static void UpdateSwatch(Border swatch, string hex)
        {
            try { swatch.Background = BrushOf(hex); } catch { }
        }

        private static SolidColorBrush BrushOf(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        // ---------- apply ----------

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            var family = FamilyBox.Text.Trim();
            if (family.Length > 0) _editor.SetFontFamily(family);

            switch (StyleBox.SelectedIndex)
            {
                case 1: _editor.SetBold(true); _editor.SetItalic(false); break;
                case 2: _editor.SetBold(false); _editor.SetItalic(true); break;
                case 3: _editor.SetBold(true); _editor.SetItalic(true); break;
                default: _editor.SetBold(false); _editor.SetItalic(false); break;
            }

            if (double.TryParse(SizeBox.Text.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var size) && size > 0)
                _editor.SetFontSize(size);

            if (_fontColorHex is { } fc) _editor.SetFontColorHex(fc);
            if (_underlineColorHex is { } uc) _editor.SetUnderlineColor(uc);

            var ulKey = (UnderlineBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "None";
            _editor.SetUnderlineStyle(ulKey == "None" ? null : ulKey);

            _editor.SetStrikethrough(ChkStrike.IsChecked == true);
            if (ChkSup.IsChecked == true) _editor.SetBaselineAlignment(BaselineAlignment.Superscript);
            else if (ChkSub.IsChecked == true) _editor.SetBaselineAlignment(BaselineAlignment.Subscript);
            else _editor.SetBaselineAlignment(BaselineAlignment.Baseline);
            _editor.SetSmallCaps(ChkSmallCaps.IsChecked == true);

            _editor.SetTypographyFeature("Ligatures", ChkLigatures.IsChecked == true);
            _editor.SetTypographyFeature("Contextual", ChkContextual.IsChecked == true);
            _editor.SetTypographyFeature("SlashedZero", ChkSlashedZero.IsChecked == true);
            _editor.SetTypographyFeature("Historical", ChkHistorical.IsChecked == true);
            _editor.SetTypographyFeature("Fractions", ChkFractions.IsChecked == true);

            DialogResult = true;
        }

        /// <summary>Word's "Set as Default": persist family/size for new documents.</summary>
        private void SetDefault_Click(object sender, RoutedEventArgs e)
        {
            var family = FamilyBox.Text.Trim();
            if (family.Length == 0 ||
                !double.TryParse(SizeBox.Text.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var size) || size <= 0)
            {
                MessageBox.Show(this, "Enter a font and size before setting the default.",
                    "Set as Default", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (_settings is null)
            {
                MessageBox.Show(this, "Settings are not available in this context.",
                    "Set as Default", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _editor.SaveFontDefaults(_settings, family, size);
            MessageBox.Show(this,
                "Font saved as the default for new documents.",
                "Set as Default", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static void SelectByTag(ComboBox box, string tag)
        {
            foreach (ComboBoxItem item in box.Items)
                if ((item.Tag as string) == tag) { box.SelectedItem = item; return; }
            box.SelectedIndex = 0;
        }
    }
}
