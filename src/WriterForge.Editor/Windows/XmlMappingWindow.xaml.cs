using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using System.Xml.XPath;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// XML Mapping pane (Developer tab): lists every content control, lets
    /// the user set each control's Tag to an XPath into the document's
    /// custom XML part, and pushes values both directions.
    /// </summary>
    public partial class XmlMappingWindow : Window
    {
        private readonly EditorControl _editor;
        private bool _syncing;
        private List<(FrameworkElement Root, ControlProps Props)> _controls = new();

        public XmlMappingWindow(EditorControl editor)
        {
            InitializeComponent();
            _editor = editor;
            XmlBox.Text = editor.CustomXml;
            RefreshGrid();
        }

        private void RefreshGrid()
        {
            _controls = _editor.EnumerateContentControls()
                .Select(x => (x.Root, x.Props)).ToList();
            var rows = _controls.Select(c => new MapRow
            {
                Title = c.Props.Title,
                Kind = c.Props.Kind.ToString(),
                Tag = c.Props.Tag,
                Value = ContentControlService.ReadValue(c.Root) ?? "",
                Root = c.Root,
                Props = c.Props,
            }).ToList();
            MapGrid.ItemsSource = rows;
        }

        private XDocument? ParseXml()
        {
            var text = XmlBox.Text.Trim();
            if (text.Length == 0) return null;
            try { return XDocument.Parse(text); }
            catch { return null; }
        }

        private void Fill_Click(object sender, RoutedEventArgs e)
        {
            var doc = ParseXml();
            if (doc is null) { MessageBox.Show(this, "The XML part is empty or not well-formed.", "XML Mapping"); return; }
            var filled = 0;
            foreach (var row in Rows())
            {
                if (string.IsNullOrWhiteSpace(row.Tag)) continue;
                var el = SelectElement(doc, row.Tag);
                if (el is null) continue;
                ContentControlService.RestoreValue(row.Root, el.Value);
                filled++;
            }
            RefreshGrid();
            MessageBox.Show(this, $"Filled {filled} control(s) from XML.", "XML Mapping");
        }

        private void Write_Click(object sender, RoutedEventArgs e)
        {
            var doc = ParseXml();
            if (doc is null)
            {
                // start a default part
                doc = new XDocument(new XElement("data"));
            }
            var written = 0;
            foreach (var row in Rows())
            {
                var tag = (row.Tag ?? "").Trim();
                if (tag.Length == 0 || !tag.StartsWith('/')) continue;
                var el = SelectElement(doc, tag);
                if (el is null) el = EnsurePath(doc, tag);
                if (el is null) continue;
                el.Value = ContentControlService.ReadValue(row.Root) ?? "";
                written++;
            }
            XmlBox.Text = doc.ToString();
            MessageBox.Show(this, $"Wrote {written} control value(s) into the XML part.", "XML Mapping");
        }

        private IEnumerable<MapRow> Rows() =>
            MapGrid.ItemsSource is IEnumerable<MapRow> rows ? rows : Enumerable.Empty<MapRow>();

        private static XElement? SelectElement(XDocument doc, string xpath)
        {
            try { return doc.XPathSelectElement(Normalize(xpath)); }
            catch { return null; }
        }

        private static string Normalize(string xpath) =>
            xpath.StartsWith('/') ? xpath : "/" + xpath.TrimStart('/');

        private static XElement? EnsurePath(XDocument doc, string xpath)
        {
            // only simple /a/b/c paths supported for creation
            var parts = Normalize(xpath).Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return null;
            var current = doc.Root;
            if (current is null)
            {
                current = new XElement(parts[0]);
                doc.Add(current);
            }
            else if (current.Name.LocalName != parts[0])
            {
                // rename root to first path segment when it doesn't match
                if (doc.Root!.Elements().Any()) return null; // ambiguous — don't restructure
                current.Name = parts[0];
            }
            for (var i = 1; i < parts.Length; i++)
            {
                var next = current.Element(parts[i]);
                if (next is null) { next = new XElement(parts[i]); current.Add(next); }
                current = next;
            }
            return current;
        }

        private void MapGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != DataGridEditAction.Commit || e.Row.Item is not MapRow row) return;
            if (e.Column.Header as string == "XPath (Tag)" && row.Props is not null)
                row.Props.Tag = row.Tag ?? "";
        }

        private void XmlBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncing) return;
            _editor.CustomXml = XmlBox.Text;
        }

        private void LoadXml_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "XML files (*.xml)|*.xml|All files|*.*" };
            if (dlg.ShowDialog(this) == true) XmlBox.Text = System.IO.File.ReadAllText(dlg.FileName);
        }

        private void SaveXml_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "XML files (*.xml)|*.xml" };
            if (dlg.ShowDialog(this) == true) System.IO.File.WriteAllText(dlg.FileName, XmlBox.Text);
        }

        private sealed class MapRow
        {
            public string Title { get; set; } = "";
            public string Kind { get; set; } = "";
            public string? Tag { get; set; }
            public string Value { get; set; } = "";
            public FrameworkElement? Root { get; set; }
            public ControlProps? Props { get; set; }
        }
    }
}
