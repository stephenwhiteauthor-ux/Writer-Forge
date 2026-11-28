using System.Xml.Linq;
using NativeMath.Editor.Model;

namespace NativeMath.Editor.Parsing
{
    /// <summary>
    /// Imports Presentation MathML into a MathAtom tree. Handles the common
    /// content elements: mi/mn/mo/mtext, mrow, mfrac, msqrt, mroot,
    /// msup/msub/msubsup, mover/munder, mfenced, mtable/mtr/mtd, mstyle.
    /// </summary>
    public static class MathMlImport
    {
        private static readonly XNamespace M = "http://www.w3.org/1998/Math/MathML";

        public static MathListAtom Parse(string mathml)
        {
            var doc = XDocument.Parse(mathml);
            var math = doc.Descendants(M + "math").FirstOrDefault() ?? doc.Root;
            var root = new MathListAtom();
            if (math is not null)
                root.AddRange(MathListAtom.Body, Children(math));
            return root;
        }

        private static IEnumerable<MathAtom> Children(XElement e)
        {
            foreach (var child in e.Elements())
            {
                var atom = Atom(child);
                if (atom is not null) yield return atom;
            }
        }

        /// <summary>Content of an element that may itself be a leaf (mi/mn/mo) —
        /// Children() alone would yield nothing for those.</summary>
        private static IEnumerable<MathAtom> Content(XElement e)
        {
            if (!e.Elements().Any())
            {
                var a = Atom(e);
                if (a is not null) yield return a;
                yield break;
            }
            foreach (var x in Children(e)) yield return x;
        }

        private static MathAtom? Atom(XElement e)
        {
            var name = e.Name.LocalName;
            switch (name)
            {
                case "math": case "mrow": case "mstyle": case "semantics":
                    var l = new MathListAtom();
                    l.AddRange(MathListAtom.Body, Children(e));
                    return l;
                case "annotation": return null;
                case "mi": case "mn": case "mo": case "mtext":
                    var text = string.Concat(e.Nodes().OfType<XText>().Select(t => t.Value));
                    return new TextAtom(string.IsNullOrWhiteSpace(text) ? " " : text,
                        name is "mi" ? "italic" : "upright");
                case "mspace": return new TextAtom(" ", "upright");
                case "mfrac":
                    var f = new FractionAtom();
                    var kids = e.Elements().ToList();
                    if (kids.Count > 0) f.AddRange(FractionAtom.Num, Content(kids[0]));
                    if (kids.Count > 1) f.AddRange(FractionAtom.Den, Content(kids[1]));
                    return f;
                case "msqrt":
                    var r = new RadicalAtom();
                    r.AddRange(RadicalAtom.BodyB, Children(e));
                    return r;
                case "mroot":
                    var kids2 = e.Elements().ToList();
                    var rr = new RadicalAtom();
                    if (kids2.Count > 0) rr.AddRange(RadicalAtom.BodyB, Content(kids2[0]));
                    if (kids2.Count > 1) rr.AddRange(RadicalAtom.DegreeB, Content(kids2[1]));
                    return rr;
                case "msup": case "msub": case "msubsup": case "mover": case "munder":
                    return Scripts(e, name);
                case "mfenced":
                    var d = new DelimiterAtom
                    {
                        Left = e.Attribute("open")?.Value is { Length: > 0 } lo ? lo : "(",
                        Right = e.Attribute("close")?.Value is { Length: > 0 } rc ? rc : ")",
                    };
                    d.AddRange(DelimiterAtom.BodyB, Children(e));
                    return d;
                case "mtable":
                    return Table(e);
                case "munderover":
                    var s = new ScriptsAtom { Layout = ScriptLayout.UnderOver };
                    var uk = e.Elements().ToList();
                    if (uk.Count > 0) s.Add(ScriptsAtom.BaseB, WrapList(Content(uk[0])));
                    if (uk.Count > 1) s.Add(ScriptsAtom.UnderB, WrapList(Content(uk[1])));
                    if (uk.Count > 2) s.Add(ScriptsAtom.OverB, WrapList(Content(uk[2])));
                    return s;
                default:
                    var wrap = new MathListAtom();
                    wrap.AddRange(MathListAtom.Body, Children(e));
                    return wrap.Branch(MathListAtom.Body).Count == 1 ? wrap.Branch(MathListAtom.Body)[0] : wrap;
            }
        }

        private static MathAtom Scripts(XElement e, string name)
        {
            var kids = e.Elements().ToList();
            var s = new ScriptsAtom();
            if (kids.Count > 0) s.Add(ScriptsAtom.BaseB, WrapList(Content(kids[0])));
            if (name is "msup" or "msubsup" && kids.Count > (name == "msubsup" ? 2 : 1))
                s.Add(ScriptsAtom.SupB, WrapList(Content(kids[^1])));
            if (name is "msub" or "msubsup" && kids.Count > 1)
                s.Add(ScriptsAtom.SubB, WrapList(Content(kids[1])));
            if (name == "mover" && kids.Count > 1)
            {
                // treat mover as accent when single child overbar, else over-script
                s.Add(ScriptsAtom.OverB, WrapList(Content(kids[1])));
            }
            if (name == "munder" && kids.Count > 1)
                s.Add(ScriptsAtom.UnderB, WrapList(Content(kids[1])));
            return s;
        }

        private static MathAtom Table(XElement e)
        {
            var arr = new ArrayAtom();
            var rows = e.Elements(M + "mtr").ToList();
            for (var r = 0; r < rows.Count; r++)
            {
                var cells = rows[r].Elements(M + "mtd").ToList();
                for (var c = 0; c < cells.Count; c++)
                {
                    var cellAtoms = Children(cells[c]).ToList();
                    arr.Cell(r, c).AddRange(cellAtoms);
                }
            }
            return arr;
        }

        private static MathAtom WrapList(IEnumerable<MathAtom> atoms)
        {
            var list = atoms.ToList();
            if (list.Count == 1) return list[0];
            var l = new MathListAtom();
            l.AddRange(MathListAtom.Body, list);
            return l;
        }
    }
}
