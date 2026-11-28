using System.Text;
using NativeMath.Editor.Model;

namespace NativeMath.Editor.Rendering
{
    /// <summary>Basic MathML export for the atom tree (presentation markup).</summary>
    public static class MathMlExport
    {
        public static string Export(MathListAtom root)
        {
            var sb = new StringBuilder();
            sb.Append("<math xmlns=\"http://www.w3.org/1998/Math/MathML\">");
            foreach (var a in root.Branch(MathListAtom.Body)) sb.Append(Atom(a));
            sb.Append("</math>");
            return sb.ToString();
        }

        private static string Atom(MathAtom a) => a switch
        {
            TextAtom t => $"<mi>{Esc(t.Text)}</mi>",
            PlaceholderAtom => "<mi>□</mi>",
            FractionAtom f => $"<mfrac>{Seq(f.Branch(FractionAtom.Num))}{Seq(f.Branch(FractionAtom.Den))}</mfrac>",
            RadicalAtom r => $"<msqrt>{Seq(r.Branch(RadicalAtom.BodyB))}</msqrt>",
            ScriptsAtom s => Scripts(s),
            DelimiterAtom d => $"<mo>{Esc(d.Left)}</mo>{Seq(d.Branch(DelimiterAtom.BodyB))}<mo>{Esc(d.Right)}</mo>",
            AccentAtom ac => $"<mover>{Seq(ac.Branch(AccentAtom.BodyB))}<mo>{AccentGlyph(ac.Kind)}</mo></mover>",
            ArrayAtom arr => Array(arr),
            MathListAtom l => Seq(l.Branch(MathListAtom.Body)),
            _ => Seq(a.Branches.Values.SelectMany(b => b)),
        };

        private static string Scripts(ScriptsAtom s)
        {
            var b = Seq(s.Branch(ScriptsAtom.BaseB));
            var sub = s.Branch(ScriptsAtom.SubB);
            var sup = s.Branch(ScriptsAtom.SupB);
            if (sub.Count > 0 && sup.Count > 0)
                return $"<msubsup>{b}{Seq(sub)}{Seq(sup)}</msubsup>";
            if (sup.Count > 0) return $"<msup>{b}{Seq(sup)}</msup>";
            if (sub.Count > 0) return $"<msub>{b}{Seq(sub)}</msub>";
            return b;
        }

        private static string Array(ArrayAtom a)
        {
            var sb = new StringBuilder("<mtable>");
            for (var r = 0; r < a.Rows; r++)
            {
                sb.Append("<mtr>");
                for (var c = 0; c < a.Cols; c++)
                    sb.Append("<mtd>").Append(Seq(a.Cell(r, c))).Append("</mtd>");
                sb.Append("</mtr>");
            }
            return sb.Append("</mtable>").ToString();
        }

        private static string Seq(IEnumerable<MathAtom> atoms)
        {
            var sb = new StringBuilder();
            foreach (var a in atoms) sb.Append(Atom(a));
            return sb.ToString();
        }

        private static string AccentGlyph(string kind) => kind switch
        {
            "hat" => "^", "vec" => "→", "tilde" => "~", "dot" => "˙", "ddot" => "¨",
            "bar" or "overline" => "―", "underbar" or "underline" => "_",
            "cancel" or "bcancel" or "xcancel" => "╱",
            _ => "^",
        };

        private static string Esc(string s) => s
            .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
