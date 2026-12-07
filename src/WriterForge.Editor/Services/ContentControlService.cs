using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>Kinds of interactive form fields (Developer tab content controls).</summary>
    public enum ControlKind
    {
        RichText,
        PlainText,
        Picture,
        CheckBox,
        ComboBox,
        DropDown,
        DatePicker,
    }

    /// <summary>
    /// Metadata attached to a content control's root element so the control can
    /// be re-serialized, styled in Design Mode, and edited via Properties.
    /// </summary>
    public sealed class ControlProps
    {
        public ControlKind Kind { get; set; }
        public string Title { get; set; } = "";
        public string Tag { get; set; } = "";
        public string Items { get; set; } = "";   // '|'-separated list items
        /// <summary>Protected-group name; empty = ungrouped.</summary>
        public string Group { get; set; } = "";
        public bool Touched { get; set; }          // user typed/chose a value

        public static readonly DependencyProperty PropsProperty =
            DependencyProperty.RegisterAttached("Props", typeof(ControlProps), typeof(ContentControlService));

        public static ControlProps? Get(DependencyObject d) => (ControlProps?)d.GetValue(PropsProperty);
        public static void Set(DependencyObject d, ControlProps? v) => d.SetValue(PropsProperty, v);
    }

    /// <summary>
    /// Builds, tracks, and serializes inline content controls (Word-style form
    /// fields). Controls are real WPF elements hosted in InlineUIContainers, so
    /// they stay interactive even when the document itself is read-only — that
    /// is what makes Restrict Editing → "fill in forms" work.
    /// </summary>
    public static class ContentControlService
    {
        public static bool DesignMode { get; private set; }

        /// <summary>Legacy Tools: shade form fields like Word 97-2003.</summary>
        public static bool FormFieldShading
        {
            get => _formFieldShading;
            set
            {
                _formFieldShading = value;
                var brush = value
                    ? new SolidColorBrush(Color.FromRgb(0xFF, 0xF2, 0xCC))
                    : Brushes.Transparent;
                Live.RemoveAll(el => PresentationSource.FromVisual(el) is null);
                foreach (var el in Live)
                    if (el is Border b) b.Background = brush;
            }
        }
        private static bool _formFieldShading;

        private static readonly List<FrameworkElement> Live = new();

        public static void SetDesignMode(bool on)
        {
            DesignMode = on;
            Live.RemoveAll(el => PresentationSource.FromVisual(el) is null);
            foreach (var el in Live)
                ApplyChrome(el);
        }

        private static string KindName(ControlKind k) => k switch
        {
            ControlKind.RichText => "Rich Text",
            ControlKind.PlainText => "Plain Text",
            ControlKind.Picture => "Picture",
            ControlKind.CheckBox => "Check Box",
            ControlKind.ComboBox => "Combo Box",
            ControlKind.DropDown => "Drop-Down List",
            ControlKind.DatePicker => "Date Picker",
            _ => "Control",
        };

        private static string Placeholder(ControlKind k) => k switch
        {
            ControlKind.RichText or ControlKind.PlainText => "Click or tap here to enter text.",
            ControlKind.Picture => "Click to insert a picture",
            ControlKind.ComboBox or ControlKind.DropDown => "(Select an item)",
            ControlKind.DatePicker => "Select a date",
            _ => "",
        };

        /// <summary>Build the root element for a control kind.</summary>
        public static FrameworkElement Build(ControlKind kind, string title = "", string tag = "", string items = "")
        {
            var props = new ControlProps
            {
                Kind = kind,
                Title = string.IsNullOrWhiteSpace(title) ? KindName(kind) : title,
                Tag = tag,
                Items = items,
            };

            FrameworkElement inner = kind switch
            {
                ControlKind.RichText => MakeTextBox(multiline: true, props),
                ControlKind.PlainText => MakeTextBox(multiline: false, props),
                ControlKind.Picture => MakePicture(props),
                ControlKind.CheckBox => MakeCheckBox(props),
                ControlKind.ComboBox => MakeCombo(editable: true, props),
                ControlKind.DropDown => MakeCombo(editable: false, props),
                ControlKind.DatePicker => MakeDatePicker(props),
                _ => MakeTextBox(multiline: false, props),
            };

            var border = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x9C, 0xB3, 0xD0)),
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(3, 1, 3, 1),
                Margin = new Thickness(1, 0, 1, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = FormFieldShading
                    ? new SolidColorBrush(Color.FromRgb(0xFF, 0xF2, 0xCC))
                    : Brushes.Transparent,
                Child = inner,
            };
            ControlProps.Set(border, props);
            Live.Add(border);
            ApplyChrome(border);
            return border;
        }

        /// <summary>Rebuild a control from a saved record (used on document load).</summary>
        public static FrameworkElement Build(ContentControlRecord rec)
        {
            var el = Build(Enum.TryParse<ControlKind>(rec.Kind, true, out var k) ? k : ControlKind.PlainText,
                rec.Title ?? "", rec.Tag ?? "", rec.Items ?? "");
            if (ControlProps.Get(el) is { } p) p.Group = rec.Group ?? "";
            RestoreValue(el, rec.Value);
            return el;
        }

        /// <summary>Update list items on an existing combo/drop-down control.</summary>
        public static void SetItems(FrameworkElement root, string items)
        {
            var props = ControlProps.Get(root);
            if (props is null) return;
            props.Items = items;
            if (root is Border { Child: ComboBox cb }) FillItems(cb, items);
        }

        private static void ApplyChrome(FrameworkElement root)
        {
            if (ControlProps.Get(root) is not { } props) return;
            if (root is not Border border) return;

            if (DesignMode)
            {
                border.BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x75, 0xB6));
                border.BorderThickness = new Thickness(1.25);
                border.ToolTip = $"{props.Title}  (tag: {props.Tag})";
                border.Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xE1, 0x00));
            }
            else
            {
                border.BorderBrush = new SolidColorBrush(Color.FromRgb(0x9C, 0xB3, 0xD0));
                border.BorderThickness = new Thickness(0.75);
                border.ToolTip = null;
                border.Background = Brushes.Transparent;
            }
        }

        // ---------- control factories ----------

        private static TextBox MakeTextBox(bool multiline, ControlProps props)
        {
            var tb = new TextBox
            {
                AcceptsReturn = multiline,
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                MinWidth = 90,
                MaxWidth = 320,
                FontSize = 13,
                Padding = new Thickness(2, 0, 2, 0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
            };
            tb.Text = Placeholder(props.Kind);
            tb.Foreground = Brushes.Gray;
            tb.GotFocus += (_, _) =>
            {
                if (!props.Touched && tb.Text == Placeholder(props.Kind))
                {
                    tb.Text = "";
                    tb.Foreground = Brushes.Black;
                }
            };
            tb.TextChanged += (_, _) =>
            {
                props.Touched = true;
                if (props.Kind == ControlKind.PlainText)
                    tb.Text = tb.Text.Replace("\r\n", " ").Replace('\n', ' ');
            };
            return tb;
        }

        private static FrameworkElement MakePicture(ControlProps props)
        {
            var grid = new Grid { MinWidth = 90, MinHeight = 34 };
            var hint = new TextBlock
            {
                Text = "🖼 " + Placeholder(ControlKind.Picture),
                Foreground = Brushes.Gray,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var btn = new Button
            {
                Content = "Insert…",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Padding = new Thickness(8, 1, 8, 1),
                FontSize = 11,
            };
            btn.Click += (_, _) => PickPicture(grid, props);
            grid.Children.Add(hint);
            grid.Children.Add(btn);
            return grid;
        }

        private static void PickPicture(Grid host, ControlProps props)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Insert Picture",
                Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff",
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var bmp = new System.Windows.Media.Imaging.BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(dlg.FileName);
                bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bmp.EndInit();
                var img = new Image
                {
                    Source = bmp,
                    MaxHeight = 120,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
                host.Children.Clear();
                host.Children.Add(img);
                props.Touched = true;
            }
            catch { /* unreadable image — leave placeholder */ }
        }

        private static CheckBox MakeCheckBox(ControlProps props)
        {
            var cb = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0) };
            cb.Checked += (_, _) => props.Touched = true;
            cb.Unchecked += (_, _) => props.Touched = true;
            return cb;
        }

        private static ComboBox MakeCombo(bool editable, ControlProps props)
        {
            var cb = new ComboBox
            {
                IsEditable = editable,
                MinWidth = 90,
                MaxWidth = 220,
                FontSize = 13,
                Padding = new Thickness(2, 0, 2, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            FillItems(cb, props.Items);
            cb.SelectionChanged += (_, _) => props.Touched = true;
            cb.DropDownClosed += (_, _) => props.Touched = true;
            return cb;
        }

        public static void FillItems(ComboBox cb, string items)
        {
            cb.Items.Clear();
            if (string.IsNullOrWhiteSpace(items)) return;
            foreach (var item in items.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                cb.Items.Add(item);
        }

        private static DatePicker MakeDatePicker(ControlProps props)
        {
            var dp = new DatePicker
            {
                MinWidth = 100,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            dp.SelectedDateChanged += (_, _) => props.Touched = true;
            return dp;
        }

        // ---------- value read/write for persistence ----------

        /// <summary>Find the inner value-bearing control inside a built root.</summary>
        private static FrameworkElement? InnerOf(FrameworkElement root)
        {
            if (root is Border b && b.Child is FrameworkElement inner) return inner;
            return root;
        }

        public static string? ReadValue(FrameworkElement root)
        {
            var props = ControlProps.Get(root);
            if (props is null || !props.Touched) return null;
            var inner = InnerOf(root);
            return inner switch
            {
                TextBox tb when props.Kind is ControlKind.RichText or ControlKind.PlainText =>
                    tb.Text == Placeholder(props.Kind) ? null : tb.Text,
                CheckBox cb => cb.IsChecked == true ? "true" : "false",
                ComboBox cmb => cmb.IsEditable ? cmb.Text : cmb.SelectedItem?.ToString(),
                DatePicker dp => dp.SelectedDate?.ToString("yyyy-MM-dd"),
                _ => null,
            };
        }

        public static void RestoreValue(FrameworkElement root, string? value)
        {
            if (value is null) return;
            var props = ControlProps.Get(root);
            var inner = InnerOf(root);
            switch (inner)
            {
                case TextBox tb when props?.Kind is ControlKind.RichText or ControlKind.PlainText:
                    tb.Text = value;
                    tb.Foreground = Brushes.Black;
                    if (props is not null) props.Touched = true;
                    break;
                case CheckBox cb:
                    cb.IsChecked = value == "true";
                    if (props is not null) props.Touched = true;
                    break;
                case ComboBox cmb:
                    if (cmb.IsEditable) cmb.Text = value; else cmb.SelectedItem = value;
                    if (props is not null) props.Touched = true;
                    break;
                case DatePicker dp when DateTime.TryParse(value, out var dt):
                    dp.SelectedDate = dt;
                    if (props is not null) props.Touched = true;
                    break;
            }
        }

        /// <summary>Serialize every content control in the document.</summary>
        public static List<ContentControlRecord> Collect(FlowDocument document)
        {
            var records = new List<ContentControlRecord>();
            var paragraphs = BlockTree.AllParagraphs(document).ToList();
            for (var i = 0; i < paragraphs.Count; i++)
            {
                var p = paragraphs[i];
                foreach (var inline in p.Inlines)
                {
                    if (inline is not InlineUIContainer c) continue;
                    var root = FindRoot(c.Child as DependencyObject);
                    if (root is null || ControlProps.Get(root) is not { } props) continue;
                    var offset = p.ContentStart.GetOffsetToPosition(inline.ContentStart);
                    if (offset < 0) continue;
                    records.Add(new ContentControlRecord
                    {
                        ParagraphIndex = i,
                        Offset = offset,
                        Kind = props.Kind.ToString(),
                        Value = ReadValue(root),
                        Title = props.Title,
                        Tag = props.Tag,
                        Items = props.Items,
                        Group = props.Group,
                    });
                }
            }
            return records;
        }

        internal static FrameworkElement? FindRoot(DependencyObject? d)
        {
            for (var cur = d; cur is not null; cur = System.Windows.Media.VisualTreeHelper.GetParent(cur))
            {
                if (cur is FrameworkElement fe && ControlProps.Get(fe) is not null)
                    return fe;
            }
            return null;
        }

        /// <summary>Re-insert saved controls into a freshly loaded document.</summary>
        public static void Apply(FlowDocument document, IReadOnlyList<ContentControlRecord> records)
        {
            var paragraphs = BlockTree.AllParagraphs(document).ToList();
            var valid = records.Where(r => r.ParagraphIndex >= 0 && r.ParagraphIndex < paragraphs.Count).ToList();
            if (valid.Count == 0) return;

            // Insert from the end of the document backwards so earlier offsets stay valid.
            foreach (var rec in valid.OrderByDescending(r => r.ParagraphIndex).ThenByDescending(r => r.Offset))
            {
                var p = paragraphs[rec.ParagraphIndex];
                var container = new InlineUIContainer(Build(rec));

                Inline? before = null;
                foreach (Inline inline in p.Inlines)
                {
                    var start = p.ContentStart.GetOffsetToPosition(inline.ContentStart);
                    if (start < 0) continue;
                    if (start >= rec.Offset) { before = inline; break; }
                }
                if (before is not null) p.Inlines.InsertBefore(before, container);
                else p.Inlines.Add(container);
            }
        }

        /// <summary>Find the content-control root at the caret's inline position.</summary>
        public static FrameworkElement? AtCaret(System.Windows.Controls.RichTextBox box)
        {
            if (box.CaretPosition.Paragraph is not Paragraph para) return null;
            var caretOffset = para.ContentStart.GetOffsetToPosition(
                box.CaretPosition.GetInsertionPosition(LogicalDirection.Forward));
            foreach (Inline inline in para.Inlines)
            {
                if (inline is not InlineUIContainer c) continue;
                var start = para.ContentStart.GetOffsetToPosition(inline.ContentStart);
                var end = para.ContentStart.GetOffsetToPosition(inline.ContentEnd);
                if (start >= 0 && caretOffset >= start && caretOffset <= end)
                    return FindRoot(c.Child as DependencyObject);
            }
            return null;
        }
    }
}
