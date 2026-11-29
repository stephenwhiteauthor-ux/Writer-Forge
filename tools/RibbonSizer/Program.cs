using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

var xamlPath = args.Length > 0 ? args[0] : @"D:\WriterForge\src\WriterForge.App\MainWindow.xaml";
var xaml = File.ReadAllText(xamlPath);

// namespace declarations from the root element, for fragment parsing
var rootStart = xaml.IndexOf('<'); // file starts with the root element
var openEnd = xaml.IndexOf('>', rootStart);
var nsDecls = string.Join(" ", Regex.Matches(xaml[rootStart..openEnd], @"xmlns(:\w+)?=""[^""]*""")
    .Cast<Match>().Select(m => m.Value));

// strip the broken GroupSizeDefinitions blocks injected earlier
xaml = Regex.Replace(xaml, @"\s*<RibbonGroup\.GroupSizeDefinitions>.*?</RibbonGroup\.GroupSizeDefinitions>", "", RegexOptions.Singleline);

// find each <RibbonGroup ...> ... </RibbonGroup> span
var groupRx = new Regex(@"<RibbonGroup\b[^>]*>.*?</RibbonGroup>", RegexOptions.Singleline);
var sb = new StringBuilder(xaml.Length + 65536);
var pos = 0; var groups = 0; var totalControls = 0;

string Defs(int n)
{
    static string Entries(int n, string img, string label) =>
        string.Concat(Enumerable.Repeat($"        <RibbonControlSizeDefinition ImageSize=\"{img}\" IsLabelVisible=\"{label}\"/>\n", n));
    var s = new StringBuilder();
    s.Append("    <RibbonGroup.GroupSizeDefinitions>\n");
    s.Append("        <RibbonGroupSizeDefinition>\n"); s.Append(Entries(n, "Large", "True")); s.Append("        </RibbonGroupSizeDefinition>\n");
    s.Append("        <RibbonGroupSizeDefinition>\n"); s.Append(Entries(n, "Small", "True")); s.Append("        </RibbonGroupSizeDefinition>\n");
    s.Append("        <RibbonGroupSizeDefinition>\n"); s.Append(Entries(n, "Small", "False")); s.Append("        </RibbonGroupSizeDefinition>\n");
    s.Append("        <RibbonGroupSizeDefinition IsCollapsed=\"True\"/>\n");
    s.Append("    </RibbonGroup.GroupSizeDefinitions>\n");
    return s.ToString();
}

foreach (Match m in groupRx.Matches(xaml))
{
    var block = m.Value;
    var openTagEnd = block.IndexOf('>') + 1;
    var inner = block[openTagEnd..^"</RibbonGroup>".Length];
    var indent = Regex.Match(block, @"^\s*").Value;

    // count direct child elements (skip property elements whose name contains '.')
    int n = 0;
    try
    {
        var frag = XElement.Parse($"<root {nsDecls}><RibbonGroup>{inner}</RibbonGroup></root>");
        var groupEl = frag.Elements().First();
        n = groupEl.Elements().Count(e => !e.Name.LocalName.Contains('.'));
    }
    catch (Exception ex) { Console.WriteLine($"parse fail: {ex.Message}"); }

    sb.Append(xaml, pos, m.Index - pos);
    sb.Append(block[..openTagEnd]);
    sb.Append(Defs(n));
    sb.Append(inner);
    sb.Append("</RibbonGroup>");
    pos = m.Index + block.Length;
    groups++; totalControls += n;
    var hdr = Regex.Match(block, @"Header=""([^""]*)""").Groups[1].Value;
    Console.WriteLine($"  {hdr}: {n}");
}
sb.Append(xaml, pos, xaml.Length - pos);
File.WriteAllText(xamlPath, sb.ToString());
Console.WriteLine($"{groups} groups, {totalControls} total control slots");
