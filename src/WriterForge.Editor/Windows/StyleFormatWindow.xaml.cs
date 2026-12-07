using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Documents;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>Which slice of the style record a <see cref="StyleFormatWindow"/> edits.</summary>
    public enum StyleFormatSection { Font, TextEffects, Paragraph, Tabs, Border, Language, Numbering, Shortcut, Table }

    /// <summary>
    /// Word's Format button inside the style dialog: edits one component of the
    /// style record (font, text effects, paragraph, tabs, border, language).
    /// Controls show the effective value (explicit ?? inherited); a changed
    /// control writes an explicit value into the draft record, untouched fields
    /// keep inheriting. Cancel restores the draft to its open-time state.
    /// </summary>
    public partial class StyleFormatWindow : Window
    {
        private const double DipPerPoint = 96.0 / 72.0;
        private const double DipPerCm = 96.0 / 2.54;

        private readonly TemplateStyleRecord _draft;
        private readonly TemplateStyleRecord? _eff;
        private readonly string _snapshot;
        private readonly List<TabStop> _stops = new();
        private bool _loading = true;

        public StyleFormatWindow(EditorControl editor, TemplateStyleRecord draft,
            string previewKey, StyleFormatSection section)
        {
            InitializeComponent();
            _draft = draft;
            _eff = editor.PreviewStyleRecord(previewKey, draft);
            _snapshot = JsonSerializer.Serialize(draft);

            ShowSection(section);
            PopulateFonts();
            LoadSection(section);
            _loading = false;
        }

        private void ShowSection(StyleFormatSection section)
        {
            FontSection.Visibility = section == StyleFormatSection.Font ? Visibility.Visible : Visibility.Collapsed;
            FxSection.Visibility = section == StyleFormatSection.TextEffects ? Visibility.Visible : Visibility.Collapsed;
            ParaSection.Visibility = section == StyleFormatSection.Paragraph ? Visibility.Visible : Visibility.Collapsed;
            TabsSection.Visibility = section == StyleFormatSection.Tabs ? Visibility.Visible : Visibility.Collapsed;
            BorderSection.Visibility = section == StyleFormatSection.Border ? Visibility.Visible : Visibility.Collapsed;
            LangSection.Visibility = section == StyleFormatSection.Language ? Visibility.Visible : Visibility.Collapsed;
            NumberingSection.Visibility = section == StyleFormatSection.Numbering ? Visibility.Visible : Visibility.Collapsed;
            ShortcutSection.Visibility = section == StyleFormatSection.Shortcut ? Visibility.Visible : Visibility.Collapsed;
            TableSection.Visibility = section == StyleFormatSection.Table ? Visibility.Visible : Visibility.Collapsed;
            Title = section switch
            {
                StyleFormatSection.Font => "Font",
                StyleFormatSection.TextEffects => "Text Effects",
                StyleFormatSection.Paragraph => "Paragraph",
                StyleFormatSection.Tabs => "Tabs",
                StyleFormatSection.Border => "Borders and Shading",
                StyleFormatSection.Numbering => "Numbering",
                StyleFormatSection.Shortcut => "Shortcut Key",
                StyleFormatSection.Table => "Table",
                _ => "Language",
            };
        }

        // ---------- display helpers ----------

        private string? D(string? draft, string? eff) => draft ?? eff;
        private double? D(double? draft, double? eff) => draft ?? eff;
        private bool? D(bool? draft, bool? eff) => draft ?? eff;

        private static string Pt(double dips) =>
            (dips / DipPerPoint).ToString("0.#", CultureInfo.InvariantCulture);

        private static string Cm(double dips) =>
            (dips / DipPerCm).ToString("0.#", CultureInfo.InvariantCulture);

        private static double? ParsePt(string text) =>
            double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0
                ? v * DipPerPoint : null;

        private static double? ParseCm(string text) =>
            double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 0
                ? v * DipPerCm : null;

        private static bool IsAuto(string text) =>
            text.Trim().Length == 0 || text.Trim().Equals("Auto", StringComparison.OrdinalIgnoreCase);

        private static double FontLineSpacing(string? family) =>
            family is { Length: > 0 } f ? new FontFamily(f).LineSpacing : 1.2;

        private void PopulateFonts()
        {
            foreach (var f in Fonts.SystemFontFamilies
                         .Select(f => f.Source)
                         .Where(FontManager.IsFontEnabled)
                         .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
                FmtFamilyBox.Items.Add(f);
        }

        private void HookEditable(ComboBox box, Action write)
        {
            box.Loaded += (_, _) =>
            {
                if (box.Template.FindName("PART_EditableTextBox", box) is TextBox tb)
                    tb.TextChanged += (_, _) => { if (!_loading) write(); };
            };
        }

        // ---------- load ----------

        private void LoadSection(StyleFormatSection section)
        {
            switch (section)
            {
                case StyleFormatSection.Font: LoadFont(); break;
                case StyleFormatSection.TextEffects: LoadEffects(); break;
                case StyleFormatSection.Paragraph: LoadParagraph(); break;
                case StyleFormatSection.Tabs: LoadTabs(); break;
                case StyleFormatSection.Border: LoadBorder(); break;
                case StyleFormatSection.Language: LoadLanguage(); break;
                case StyleFormatSection.Numbering: LoadNumbering(); break;
                case StyleFormatSection.Shortcut: LoadShortcut(); break;
                case StyleFormatSection.Table: LoadTable(); break;
            }
        }

        private void LoadFont()
        {
            FmtFamilyBox.Text = D(_draft.FontFamily, _eff?.FontFamily) ?? "";
            FmtSizeBox.Text = D(_draft.FontSize, _eff?.FontSize) is { } sz
                ? sz.ToString("0.#", CultureInfo.InvariantCulture) : "";
            var bold = _draft.Bold ?? _eff?.Bold == true;
            var italic = _draft.Italic ?? _eff?.Italic == true;
            SelectTag(FmtStyleBox, (bold, italic) switch
            {
                (true, true) => "BoldItalic", (true, false) => "Bold",
                (false, true) => "Italic", _ => "Regular",
            });
            var color = D(_draft.Color, _eff?.Color);
            FmtColorButton.Background = ThemeService.ParseColor(color) ?? Brushes.Transparent;
            FmtColorButton.Content = color ?? "Auto";

            HookEditable(FmtFamilyBox, () =>
                _draft.FontFamily = string.IsNullOrWhiteSpace(FmtFamilyBox.Text)
                    ? null : FmtFamilyBox.Text.Trim());
            FmtSizeBox.TextChanged += (_, _) =>
            {
                if (_loading) return;
                _draft.FontSize = double.TryParse(FmtSizeBox.Text.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var v) && v > 0 ? v : null;
            };
            FmtStyleBox.SelectionChanged += (_, _) =>
            {
                if (_loading) return;
                var tag = (FmtStyleBox.SelectedItem as ComboBoxItem)?.Tag as string;
                _draft.Bold = tag is "Bold" or "BoldItalic";
                _draft.Italic = tag is "Italic" or "BoldItalic";
            };
        }

        private void LoadEffects()
        {
            var ul = D(_draft.Underline, _eff?.Underline);
            SelectTag(FmtUnderlineBox, ul ?? "");
            var strike = _draft.Strikethrough ?? _eff?.Strikethrough;
            SelectTag(FmtStrikeBox, strike is null ? "inherit" : strike == true ? "on" : "off");
            var bl = D(_draft.Baseline, _eff?.Baseline);
            SelectTag(FmtBaselineBox, bl is "Subscript" or "Superscript" or "Baseline" ? bl : "");
        }

        private void LoadParagraph()
        {
            SelectTag(FmtAlignBox, D(_draft.Alignment, _eff?.Alignment) ?? "");
            FmtMarginLeft.Text = D(_draft.MarginLeft, _eff?.MarginLeft) is { } ml ? Pt(ml) : "Auto";
            FmtMarginRight.Text = D(_draft.MarginRight, _eff?.MarginRight) is { } mr ? Pt(mr) : "Auto";
            FmtMarginTop.Text = D(_draft.MarginTop, _eff?.MarginTop) is { } mt ? Pt(mt) : "Auto";
            FmtMarginBottom.Text = D(_draft.MarginBottom, _eff?.MarginBottom) is { } mb ? Pt(mb) : "Auto";

            var indent = D(_draft.TextIndent, _eff?.TextIndent) ?? 0;
            SelectTag(FmtSpecialBox, indent > 0.5 ? "first" : indent < -0.5 ? "hanging" : "none");
            FmtSpecialBy.Text = Math.Abs(indent) > 0.5 ? Cm(Math.Abs(indent)) : "";

            LoadLineSpacing();

            FmtWidowOrphan.IsChecked = _draft.WidowOrphan;
            FmtKeepNext.IsChecked = _draft.KeepWithNext;
            FmtKeepLines.IsChecked = _draft.KeepLinesTogether;
            FmtPageBreak.IsChecked = _draft.PageBreakBefore;
            FmtSuppress.IsChecked = _draft.SuppressLineNumbers;
            FmtNoHyphenate.IsChecked = _draft.NoHyphenate;
            FmtMirror.IsChecked = _draft.MirrorIndents;
            FmtContextual.IsChecked = _draft.ContextualSpacing;

            foreach (var tb in new[] { FmtMarginLeft, FmtMarginRight, FmtMarginTop, FmtMarginBottom })
                tb.TextChanged += (_, _) => { if (!_loading) WriteMargin(tb); };
            FmtSpecialBy.TextChanged += (_, _) => { if (!_loading) WriteIndent(); };
            FmtLineSpacingValue.TextChanged += (_, _) => { if (!_loading) WriteLineSpacing(); };
        }

        private void LoadLineSpacing()
        {
            var lh = _eff?.LineHeight;
            var rule = _eff?.LineHeightRule;
            var size = _eff?.FontSize ?? 14;
            var factor = FontLineSpacing(_eff?.FontFamily) * size;
            if (lh is not { } h || h <= 0)
            {
                SelectTag(FmtLineSpacingBox, "auto");
            }
            else if (rule == "atLeast")
            {
                SelectTag(FmtLineSpacingBox, "atLeast");
                FmtLineSpacingValue.Text = Cm(h);
            }
            else if (rule == "exact")
            {
                SelectTag(FmtLineSpacingBox, "exact");
                FmtLineSpacingValue.Text = Cm(h);
            }
            else
            {
                var mult = factor > 0 ? h / factor : 1.0;
                SelectTag(FmtLineSpacingBox,
                    Math.Abs(mult - 1.0) < 0.05 ? "single"
                    : Math.Abs(mult - 1.5) < 0.05 ? "1.5"
                    : Math.Abs(mult - 2.0) < 0.05 ? "double"
                    : "multiple");
                if (Math.Abs(mult - 1.0) >= 0.05 && Math.Abs(mult - 1.5) >= 0.05 &&
                    Math.Abs(mult - 2.0) >= 0.05)
                    FmtLineSpacingValue.Text = mult.ToString("0.##", CultureInfo.InvariantCulture);
            }
        }

        private void LoadTabs()
        {
            var source = _draft.TabStops ?? _eff?.TabStops;
            if (source is not null)
                _stops.AddRange(source.Select(t => t.Clone()));
            RefreshStops(commit: false);
        }

        private void LoadBorder()
        {
            var rb = D(_draft.RuleBelow, _eff?.RuleBelow);
            FmtRuleBelow.Text = rb is { } v ? Pt(v) : "";
            FmtRuleBelow.TextChanged += (_, _) =>
            {
                if (_loading) return;
                _draft.RuleBelow = IsAuto(FmtRuleBelow.Text) ? null : ParsePt(FmtRuleBelow.Text);
            };
        }

        private void LoadLanguage()
        {
            var lang = D(_draft.Language, _eff?.Language);
            SelectTag(FmtLangBox, lang ?? "");
        }

        private void LoadNumbering()
        {
            var numbering = D(_draft.Numbering, _eff?.Numbering);
            SelectTag(FmtNumberingBox, numbering ?? "");
        }

        private void LoadTable()
        {
            var tb = D(_draft.TableBorder, _eff?.TableBorder);
            FmtTableBorder.Text = tb is { } v ? Pt(v) : "";
            FmtTableBorder.TextChanged += (_, _) =>
            {
                if (_loading) return;
                _draft.TableBorder = IsAuto(FmtTableBorder.Text)
                    ? null : ParsePt(FmtTableBorder.Text);
            };
            var shade = D(_draft.TableShading, _eff?.TableShading);
            FmtTableShadeButton.Background = ThemeService.ParseColor(shade) ?? Brushes.Transparent;
            FmtTableShadeButton.Content = shade ?? "None";
            var hb = D(_draft.TableHeaderBold, _eff?.TableHeaderBold);
            SelectTag(FmtTableHeaderBox, hb is null ? "inherit" : hb == true ? "on" : "off");
        }

        private void FmtTableShade_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ColourPickerWindow(_draft.TableShading ?? _eff?.TableShading)
            { Owner = this };
            if (dlg.ShowDialog() == true && dlg.ResultHex is { } hex)
            {
                _draft.TableShading = hex;
                FmtTableShadeButton.Background = ThemeService.ParseColor(hex) ?? Brushes.Transparent;
                FmtTableShadeButton.Content = hex;
            }
        }

        private void FmtTableShadeNone_Click(object sender, RoutedEventArgs e)
        {
            _draft.TableShading = null;
            FmtTableShadeButton.Background = Brushes.Transparent;
            FmtTableShadeButton.Content = "None";
        }

        private void FmtTableHeader_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _draft.TableHeaderBold = ((FmtTableHeaderBox.SelectedItem as ComboBoxItem)?.Tag as string) switch
            {
                "on" => true, "off" => false, _ => (bool?)null,
            };
        }

        private bool _capturingShortcut;

        private void LoadShortcut()
        {
            FmtShortcutCapture.Content = _draft.Shortcut ?? "(none)";
        }

        private void FmtShortcutCapture_Click(object sender, RoutedEventArgs e)
        {
            _capturingShortcut = true;
            FmtShortcutCapture.Content = "Press keys…";
            FmtShortcutHint.Text = "Listening… (Esc cancels, Backspace clears)";
            Focus();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (!_capturingShortcut) { base.OnPreviewKeyDown(e); return; }
            e.Handled = true;
            if (e.Key == Key.Escape)
            {
                _capturingShortcut = false;
                LoadShortcut();
                return;
            }
            if (e.Key == Key.Back || e.Key == Key.Delete)
            {
                _draft.Shortcut = null;
                _capturingShortcut = false;
                LoadShortcut();
                return;
            }
            // Wait for a complete chord (at least one modifier or a function key).
            var mods = Keyboard.Modifiers;
            var isModifierOnly = e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt
                or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;
            if (isModifierOnly || mods == ModifierKeys.None) return;
            _draft.Shortcut = EditorControl.ChordOf(e.Key, mods);
            _capturingShortcut = false;
            LoadShortcut();
        }

        // ---------- writes ----------

        private void WriteMargin(TextBox tb)
        {
            var dips = IsAuto(tb.Text) ? (double?)null : ParsePt(tb.Text);
            if (!IsAuto(tb.Text) && dips is null) return;   // unparsable — keep last value
            _draft.MarginLeft = tb.Tag as string == "left" ? dips : _draft.MarginLeft;
            _draft.MarginRight = tb.Tag as string == "right" ? dips : _draft.MarginRight;
            _draft.MarginTop = tb.Tag as string == "top" ? dips : _draft.MarginTop;
            _draft.MarginBottom = tb.Tag as string == "bottom" ? dips : _draft.MarginBottom;
        }

        private void WriteIndent()
        {
            var kind = (FmtSpecialBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "none";
            var by = ParseCm(FmtSpecialBy.Text) ?? DipPerCm * 0.5;
            _draft.TextIndent = kind switch
            {
                "first" => by,
                "hanging" => -by,
                _ => (double?)null,
            };
        }

        private void WriteLineSpacing()
        {
            var tag = (FmtLineSpacingBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "auto";
            var size = _eff?.FontSize ?? _draft.FontSize ?? 14;
            var factor = FontLineSpacing(_eff?.FontFamily ?? _draft.FontFamily) * size;
            switch (tag)
            {
                case "single": SetLineHeight(factor, "multiple"); break;
                case "1.5": SetLineHeight(factor * 1.5, "multiple"); break;
                case "double": SetLineHeight(factor * 2.0, "multiple"); break;
                case "multiple":
                    if (double.TryParse(FmtLineSpacingValue.Text.Trim(), NumberStyles.Float,
                            CultureInfo.InvariantCulture, out var m) && m > 0)
                        SetLineHeight(factor * m, "multiple");
                    break;
                case "atLeast":
                case "exact":
                    var dips = ParseCm(FmtLineSpacingValue.Text);
                    if (dips is { } d) SetLineHeight(d, tag);
                    break;
                default:
                    _draft.LineHeight = null;
                    _draft.LineHeightRule = null;
                    break;
            }
        }

        private void SetLineHeight(double dips, string rule)
        {
            _draft.LineHeight = dips;
            _draft.LineHeightRule = rule;
        }

        private void FmtFlag_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading || sender is not CheckBox { Tag: string tag }) return;
            var on = ((CheckBox)sender).IsChecked == true;
            switch (tag)
            {
                case "WidowOrphan": _draft.WidowOrphan = on; break;
                case "KeepWithNext": _draft.KeepWithNext = on; break;
                case "KeepLinesTogether": _draft.KeepLinesTogether = on; break;
                case "PageBreakBefore": _draft.PageBreakBefore = on; break;
                case "SuppressLineNumbers": _draft.SuppressLineNumbers = on; break;
                case "NoHyphenate": _draft.NoHyphenate = on; break;
                case "MirrorIndents": _draft.MirrorIndents = on; break;
                case "ContextualSpacing": _draft.ContextualSpacing = on; break;
            }
        }

        // ---------- events ----------

        private void FmtColor_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ColourPickerWindow(_draft.Color ?? _eff?.Color)
            { Owner = this };
            if (dlg.ShowDialog() == true && dlg.ResultHex is { } hex)
            {
                _draft.Color = hex;
                FmtColorButton.Background = ThemeService.ParseColor(hex) ?? Brushes.Transparent;
                FmtColorButton.Content = hex;
            }
        }

        private void FmtAutoColor_Click(object sender, RoutedEventArgs e)
        {
            _draft.Color = null;
            FmtColorButton.Background = Brushes.Transparent;
            FmtColorButton.Content = "Auto";
        }

        private void FmtUnderline_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            var tag = (FmtUnderlineBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            _draft.Underline = tag.Length == 0 ? null : tag;
        }

        private void FmtStrike_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            _draft.Strikethrough = ((FmtStrikeBox.SelectedItem as ComboBoxItem)?.Tag as string) switch
            {
                "on" => true, "off" => false, _ => (bool?)null,
            };
        }

        private void FmtBaseline_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            var tag = (FmtBaselineBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            _draft.Baseline = tag.Length == 0 ? null : tag;
        }

        private void FmtAlign_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            var tag = (FmtAlignBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            _draft.Alignment = tag.Length == 0 ? null : tag;
        }

        private void FmtSpecial_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            WriteIndent();
        }

        private void FmtSpecialBy_Changed(object sender, TextChangedEventArgs e)
        {
            if (_loading) return;
            WriteIndent();
        }

        private void FmtLineSpacing_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            WriteLineSpacing();
        }

        private void FmtLang_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            var tag = (FmtLangBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            _draft.Language = tag.Length == 0 ? null : tag;
        }

        private void FmtNumbering_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            var tag = (FmtNumberingBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            _draft.Numbering = tag.Length == 0 ? null : tag;
        }

        // ---------- tabs ----------

        private sealed class StopItem
        {
            public required string Display { get; init; }
            public required TabStop Stop { get; init; }
        }

        private void RefreshStops(bool commit = true)
        {
            var ordered = _stops.OrderBy(t => t.Position).ToList();
            FmtStopsList.Items.Clear();
            foreach (var s in ordered)
            {
                var align = s.Alignment switch
                {
                    TabAlignment.Center => "Centre", TabAlignment.Right => "Right",
                    TabAlignment.Decimal => "Decimal", TabAlignment.Bar => "Bar", _ => "Left",
                };
                var leader = s.Leader switch
                {
                    TabLeader.Dots => "dot leader", TabLeader.Dashes => "dash leader",
                    TabLeader.Underline => "underline leader", _ => "",
                };
                FmtStopsList.Items.Add(new StopItem
                {
                    Display = $"{Pt(s.Position)} pt   {align}   {leader}".TrimEnd(),
                    Stop = s,
                });
            }
            if (commit) CommitStops();
        }

        private void CommitStops()
        {
            _draft.TabStops = _stops.Count > 0
                ? _stops.Select(t => t.Clone()).ToList() : null;
        }

        private void FmtStopsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading || FmtStopsList.SelectedItem is not StopItem { } item) return;
            var s = item.Stop;
            FmtTabPos.Text = Cm(s.Position);
            SelectTag(FmtTabAlign, s.Alignment.ToString());
            SelectTag(FmtTabLeader, s.Leader.ToString());
        }

        private void FmtTabSet_Click(object sender, RoutedEventArgs e)
        {
            if (!MeasurementText.TryParseDips(FmtTabPos.Text, out var dips, "cm") || dips <= 0)
                return;
            var align = ((FmtTabAlign.SelectedItem as ComboBoxItem)?.Tag as string) switch
            {
                "Center" => TabAlignment.Center, "Right" => TabAlignment.Right,
                "Decimal" => TabAlignment.Decimal, "Bar" => TabAlignment.Bar,
                _ => TabAlignment.Left,
            };
            var leader = ((FmtTabLeader.SelectedItem as ComboBoxItem)?.Tag as string) switch
            {
                "Dots" => TabLeader.Dots, "Dashes" => TabLeader.Dashes,
                "Underline" => TabLeader.Underline, _ => TabLeader.None,
            };
            var existing = _stops.FirstOrDefault(t => Math.Abs(t.Position - dips) < 0.5);
            if (existing is not null)
            {
                existing.Alignment = align;
                existing.Leader = leader;
            }
            else
            {
                _stops.Add(new TabStop(dips, align, leader));
            }
            RefreshStops();
        }

        private void FmtTabClear_Click(object sender, RoutedEventArgs e)
        {
            if (FmtStopsList.SelectedItem is StopItem { } item)
            {
                _stops.Remove(item.Stop);
                RefreshStops();
            }
        }

        private void FmtTabClearAll_Click(object sender, RoutedEventArgs e)
        {
            _stops.Clear();
            RefreshStops();
        }

        // ---------- buttons ----------

        private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            // The draft was mutated live — restore the open-time snapshot.
            var src = JsonSerializer.Deserialize<TemplateStyleRecord>(_snapshot);
            if (src is null) return;
            foreach (var p in typeof(TemplateStyleRecord).GetProperties())
                if (p.CanWrite) p.SetValue(_draft, p.GetValue(src));
        }

        private static void SelectTag(ComboBox box, string tag)
        {
            foreach (ComboBoxItem item in box.Items)
                if ((item.Tag as string) == tag) { box.SelectedItem = item; return; }
            box.SelectedIndex = 0;
        }
    }
}
