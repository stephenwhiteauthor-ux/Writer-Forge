using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;
using Svg.Skia;
using IconForge;

var xamlPath = args.Length > 0 ? args[0] : @"D:\WriterForge\src\WriterForge.App\MainWindow.xaml";
var iconDir = @"D:\WriterForge\src\WriterForge.App\Assets\Icons";
Directory.CreateDirectory(iconDir);
var xaml = File.ReadAllText(xamlPath);

// ---------- collect unique labels ----------
var tagRx = new Regex(@"<(RibbonButton|RibbonToggleButton|RibbonMenuButton|local:MenuButton|MenuItem)\b[^>]*>", RegexOptions.Singleline);
var labelRx = new Regex(@"\b(Label|Header)=""([^""]*)""", RegexOptions.Singleline);

var labels = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
var matches = tagRx.Matches(xaml);
foreach (Match m in matches)
{
    var lm = labelRx.Match(m.Value);
    if (!lm.Success) continue;
    var label = System.Net.WebUtility.HtmlDecode(lm.Groups[2].Value).Trim();
    if (label.Length == 0) continue;
    labels.Add(label);
}
Console.WriteLine($"{labels.Count} unique labels, {matches.Count} tagged controls");

// ---------- render each icon ----------
string Xml(string s) => System.Security.SecurityElement.Escape(s);
var rendered = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // slug -> png path

foreach (var label in labels)
{
    var slug = IconMap.Slug(label);
    if (rendered.ContainsKey(slug)) continue;
    var (glyph, c1, c2, body) = IconMap.Spec(label);
    var fontSize = glyph.Length > 3 ? 15 : glyph.Length > 1 ? 19 : 24;
    var inner = body ?? $"""  <text x="24" y="{(glyph.Length > 1 ? 32 : 34)}" font-family="Segoe UI Symbol" font-size="{fontSize}" font-weight="bold" fill="white" text-anchor="middle">{Xml(glyph)}</text>""";
    var svg = $$"""
<svg xmlns="http://www.w3.org/2000/svg" width="48" height="48" viewBox="0 0 48 48">
  <defs>
    <linearGradient id="g" x1="0" y1="0" x2="0" y2="1">
      <stop offset="0" stop-color="{{c1}}"/><stop offset="1" stop-color="{{c2}}"/>
    </linearGradient>
  </defs>
  <rect x="1.5" y="1.5" width="45" height="45" rx="11" fill="url(#g)"/>
  <rect x="1.5" y="1.5" width="45" height="45" rx="11" fill="none" stroke="rgba(0,0,0,0.18)" stroke-width="1"/>
{{inner}}
</svg>
""";
    var svgPath = Path.Combine(iconDir, slug + ".svg");
    File.WriteAllText(svgPath, svg);

    // render PNG at 48px
    var o = new SKSvg();
    o.Load(svgPath);
    using var surface = SKSurface.Create(new SKImageInfo(48, 48));
    using (var canvas = surface.Canvas)
    {
        canvas.Clear(SKColors.Transparent);
        canvas.DrawPicture(o.Picture, new SKPoint(0, 0));
    }
    using var img = surface.Snapshot();
    var data = img.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(Path.Combine(iconDir, slug + ".png"), data.ToArray());
    rendered[slug] = slug + ".png";
}
Console.WriteLine($"rendered {rendered.Count} icons");

// ---------- inject ImageSource/Icon into XAML ----------
var sb = new StringBuilder(xaml.Length + 65536);
var pos = 0;
var injected = 0;
var iconAttrRx = new Regex(@"\s+(?:SmallImageSource|LargeImageSource|ImageSource|Icon)=""pack://application:,,,/assets/icons/[^""]*""");

foreach (Match m in tagRx.Matches(xaml))
{
    var tag = m.Value;
    var lm = labelRx.Match(tag);
    if (!lm.Success) { sb.Append(xaml, pos, m.Index - pos + tag.Length); pos = m.Index + tag.Length; continue; }
    var label = System.Net.WebUtility.HtmlDecode(lm.Groups[2].Value).Trim();
    if (label.Length == 0) { sb.Append(xaml, pos, m.Index - pos + tag.Length); pos = m.Index + tag.Length; continue; }
    var slug = IconMap.Slug(label);
    var kind = m.Groups[1].Value;

    // strip any previously injected icon attrs, then add the right ones for this control type
    tag = iconAttrRx.Replace(tag, "");
    var uri = $"pack://application:,,,/assets/icons/{slug}.png";
    var insert = kind == "MenuItem"
        ? $" Icon=\"{uri}\""
        : $" SmallImageSource=\"{uri}\" LargeImageSource=\"{uri}\"";

    // append preceding xaml + modified tag
    sb.Append(xaml, pos, m.Index - pos);
    var isSelfClose = tag.TrimEnd().EndsWith("/>");
    if (isSelfClose)
    {
        var cut = tag.LastIndexOf("/>", StringComparison.Ordinal);
        sb.Append(tag[..cut]).Append(insert).Append("/>");
    }
    else
    {
        sb.Append(tag[..^1]).Append(insert).Append(">");
    }
    pos = m.Index + m.Value.Length;
    injected++;
}
sb.Append(xaml, pos, xaml.Length - pos);
File.WriteAllText(xamlPath, sb.ToString());
Console.WriteLine($"injected {injected} icon attributes");
