using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Documents;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Word-style Paragraph dialog: "Indents and Spacing" + "Line and Page Breaks".
    /// Reads/writes <see cref="EditorControl.ParagraphFormat"/> on the selection.
    /// </summary>
    public partial class ParagraphDialogWindow : Window
    {
        private const double DipPerPoint = 96.0 / 72.0;

        private readonly EditorControl _editor;
        private readonly List<EditorControl.ParaFormatState> _original;
        private bool _loading;

        public ParagraphDialogWindow(EditorControl editor)
        {
            InitializeComponent();
            _editor = editor;
            LoadFormat(editor.GetParagraphFormat());
            // Snapshot so Cancel can restore the exact prior formatting
            // (live-apply means changes are already on the paragraphs).
            _original = editor.CaptureParagraphFormatState();
            // Editable combos don't expose TextChanged — hook their inner text box
            // so typed values apply live like the preset selections do.
            HookEditableText(SpaceBeforeBox);
            HookEditableText(SpaceAfterBox);
            Preview.UpdateFrom(editor.FirstSelectedParagraph);
        }

        private void HookEditableText(ComboBox box)
        {
            box.Loaded += (_, _) =>
            {
                if (box.Template.FindName("PART_EditableTextBox", box) is TextBox tb)
                    tb.TextChanged += (_, _) => ApplyLive();
            };
        }

        private void ApplyLive()
        {
            if (_loading) return;
            _editor.ApplyParagraphFormat(Collect());
            Preview.UpdateFrom(_editor.FirstSelectedParagraph);
        }

        // ---------- load ----------

        private void LoadFormat(EditorControl.ParagraphFormat f)
        {
            _loading = true;
            try
            {
                SelectByTag(AlignBox, f.Alignment switch
                {
                    TextAlignment.Center => "Center",
                    TextAlignment.Right => "Right",
                    TextAlignment.Justify => "Justify",
                    _ => "Left",
                });
                SelectByTag(OutlineBox, f.OutlineLevel.ToString(CultureInfo.InvariantCulture));

                IndentLeftBox.Text = Cm(f.IndentLeft);
                IndentRightBox.Text = Cm(f.IndentRight);

                SpecialBox.SelectedIndex = Math.Clamp(f.SpecialIndent, 0, 2);
                SpecialByBox.Text = Cm(f.SpecialIndentBy);
                SpecialByBox.IsEnabled = f.SpecialIndent != 0;

                SpaceBeforeBox.Text = double.IsNaN(f.SpaceBefore) ? "Auto" : Pt(f.SpaceBefore);
                SpaceAfterBox.Text = double.IsNaN(f.SpaceAfter) ? "Auto" : Pt(f.SpaceAfter);

                switch (f.LineSpacingRule)
                {
                    case 1:
                        LineSpacingBox.SelectedIndex = 3; // At least
                        LineSpacingValueBox.Text = Cm(f.LineSpacingAt);
                        break;
                    case 2:
                        LineSpacingBox.SelectedIndex = 4; // Exactly
                        LineSpacingValueBox.Text = Cm(f.LineSpacingAt);
                        break;
                    default:
                        var mult = f.LineSpacing;
                        if (Math.Abs(mult - 1.0) < 0.001) LineSpacingBox.SelectedIndex = 0;
                        else if (Math.Abs(mult - 1.5) < 0.001) LineSpacingBox.SelectedIndex = 1;
                        else if (Math.Abs(mult - 2.0) < 0.001) LineSpacingBox.SelectedIndex = 2;
                        else
                        {
                            LineSpacingBox.SelectedIndex = 5; // Multiple
                            LineSpacingValueBox.Text = mult.ToString("0.##", CultureInfo.InvariantCulture);
                        }
                        break;
                }
                SyncLineSpacingEnabled();

                ChkMirrorIndents.IsChecked = f.MirrorIndents;
                ChkContextualSpacing.IsChecked = f.ContextualSpacing;
                ChkWidowOrphan.IsChecked = f.WidowOrphan;
                ChkKeepNext.IsChecked = f.KeepWithNext;
                ChkKeepLines.IsChecked = f.KeepLinesTogether;
                ChkPageBreak.IsChecked = f.PageBreakBefore;
                ChkSuppressNumbers.IsChecked = f.SuppressLineNumbers;
                ChkNoHyphenate.IsChecked = f.NoHyphenate;
            }
            finally { _loading = false; }
        }

        // ---------- collect ----------

        private EditorControl.ParagraphFormat Collect()
        {
            var f = new EditorControl.ParagraphFormat
            {
                Alignment = ((AlignBox.SelectedItem as ComboBoxItem)?.Tag as string) switch
                {
                    "Center" => TextAlignment.Center,
                    "Right" => TextAlignment.Right,
                    "Justify" => TextAlignment.Justify,
                    _ => TextAlignment.Left,
                },
                OutlineLevel = int.TryParse(
                    (OutlineBox.SelectedItem as ComboBoxItem)?.Tag as string,
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out var ol) ? ol : 0,
                IndentLeft = MeasurementDips(IndentLeftBox.Text),
                IndentRight = MeasurementDips(IndentRightBox.Text),
                SpecialIndent = SpecialBox.SelectedIndex,
                SpecialIndentBy = MeasurementDips(SpecialByBox.Text),
                SpaceBefore = ParseSpacing(SpaceBeforeBox.Text),
                SpaceAfter = ParseSpacing(SpaceAfterBox.Text),
                WidowOrphan = ChkWidowOrphan.IsChecked == true,
                KeepWithNext = ChkKeepNext.IsChecked == true,
                KeepLinesTogether = ChkKeepLines.IsChecked == true,
                PageBreakBefore = ChkPageBreak.IsChecked == true,
                SuppressLineNumbers = ChkSuppressNumbers.IsChecked == true,
                NoHyphenate = ChkNoHyphenate.IsChecked == true,
                MirrorIndents = ChkMirrorIndents.IsChecked == true,
                ContextualSpacing = ChkContextualSpacing.IsChecked == true,
            };

            switch (LineSpacingBox.SelectedIndex)
            {
                case 3: // At least
                    f.LineSpacingRule = 1;
                    f.LineSpacingAt = MeasurementDips(LineSpacingValueBox.Text);
                    break;
                case 4: // Exactly
                    f.LineSpacingRule = 2;
                    f.LineSpacingAt = MeasurementDips(LineSpacingValueBox.Text);
                    break;
                case 5: // Multiple
                    f.LineSpacing = ParseDouble(LineSpacingValueBox.Text, 1.0);
                    break;
                case 1:
                    f.LineSpacing = 1.5;
                    break;
                case 2:
                    f.LineSpacing = 2.0;
                    break;
                default:
                    f.LineSpacing = 1.0;
                    break;
            }
            return f;
        }

        // ---------- events ----------

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            _editor.ApplyParagraphFormat(Collect());
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _editor.RestoreParagraphFormatState(_original);
        }

        private void Tabs_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new TabStopsDialogWindow(_editor) { Owner = this };
            dlg.ShowDialog();
        }

        /// <summary>
        /// Word's "Set as Default": write the current paragraph format into the
        /// Normal style record of template.forgedotm so future documents
        /// inherit it. The current document is not changed.
        /// </summary>
        private void SetDefault_Click(object sender, RoutedEventArgs e)
        {
            var f = Collect();
            var cur = _editor.GetParagraphFormat();
            double? D(double v) => double.IsNaN(v) ? null : v;

            var rec = new TemplateStyleRecord
            {
                Alignment = f.Alignment switch
                {
                    TextAlignment.Center => "Center",
                    TextAlignment.Right => "Right",
                    TextAlignment.Justify => "Justify",
                    _ => "Left",
                },
                MarginLeft = D(f.IndentLeft),
                MarginRight = D(f.IndentRight),
                MarginTop = D(f.SpaceBefore),
                MarginBottom = D(f.SpaceAfter),
                TextIndent = f.SpecialIndent switch
                {
                    1 => f.SpecialIndentBy,
                    2 => -f.SpecialIndentBy,
                    _ => (double?)null,
                },
                LineHeight = cur.LineSpacingAt > 0 ? cur.LineSpacingAt : null,
                LineHeightRule = f.LineSpacingRule switch
                {
                    1 => "atLeast",
                    2 => "exact",
                    _ => "multiple",
                },
                WidowOrphan = f.WidowOrphan,
                KeepWithNext = f.KeepWithNext,
                KeepLinesTogether = f.KeepLinesTogether,
                PageBreakBefore = f.PageBreakBefore,
                SuppressLineNumbers = f.SuppressLineNumbers,
                NoHyphenate = f.NoHyphenate,
                MirrorIndents = f.MirrorIndents,
                ContextualSpacing = f.ContextualSpacing,
            };

            try
            {
                TemplateService.SetDefaultParagraphFormat(rec);
                MessageBox.Show(this,
                    "Paragraph formatting saved as the default for new documents.",
                    "Set as Default", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    $"Could not update the default template:\n{ex.Message}",
                    "Set as Default", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Field_Changed(object sender, RoutedEventArgs e) => ApplyLive();

        private void Measurement_Changed(object sender, TextChangedEventArgs e) => ApplyLive();

        private void Special_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!_loading)
                SpecialByBox.IsEnabled = SpecialBox.SelectedIndex != 0;
            Field_Changed(sender, e);
        }

        private void LineSpacing_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            SyncLineSpacingEnabled();
            // Prefill an empty At least/Exactly box with the current line height.
            if (LineSpacingBox.SelectedIndex is 3 or 4 &&
                string.IsNullOrWhiteSpace(LineSpacingValueBox.Text))
            {
                var at = _editor.GetParagraphFormat().LineSpacingAt;
                if (at > 0) LineSpacingValueBox.Text = Cm(at);
            }
            Field_Changed(sender, e);
        }

        private void SyncLineSpacingEnabled()
        {
            var idx = LineSpacingBox.SelectedIndex;
            LineSpacingValueBox.IsEnabled = idx is 3 or 4 or 5;
            // At least/Exactly take a measurement (units allowed); Multiple is
            // a bare factor.
            LineSpacingValueBox.MeasurementMode = idx is 3 or 4;
            LineSpacingValueBox.Step = 0.1;
            LineSpacingValueBox.DisplayUnit = "cm";
        }

        // ---------- helpers ----------

        private static void SelectByTag(ComboBox box, string tag)
        {
            foreach (ComboBoxItem item in box.Items)
                if ((item.Tag as string) == tag) { box.SelectedItem = item; return; }
            box.SelectedIndex = 0;
        }

        private static string Pt(double dips) =>
            (dips / DipPerPoint).ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>Format DIPs as "valuecm" for the spinner boxes.</summary>
        private static string Cm(double dips) => MeasurementText.Format(dips, "cm");

        /// <summary>Parse a measurement ("2.5", "2.5cm", "10mm", "12pt") to DIPs; bare numbers are cm.</summary>
        private static double MeasurementDips(string text) =>
            MeasurementText.TryParseDips(text, out var dips, "cm") ? dips : 0;

        /// <summary>"Auto" (or blank) → NaN (inherit from style); otherwise a measurement in DIPs.</summary>
        private static double ParseSpacing(string text)
        {
            var t = text.Trim();
            if (t.Length == 0 || t.Equals("auto", StringComparison.OrdinalIgnoreCase))
                return double.NaN;
            return MeasurementText.TryParseDips(t, out var dips) ? dips : 0;
        }

        private static double ParseDouble(string text, double fallback) =>
            double.TryParse(text.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }
}
