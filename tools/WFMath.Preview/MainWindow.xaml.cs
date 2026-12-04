using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WFMath.Controls;
using WFMath.Model;

namespace WFMath.Preview
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            Editor.Activate();
            Editor.Changed += (_, _) => { };
            var samples = BuildSamples();
            foreach (var (name, node) in samples)
            {
                var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
                panel.Children.Add(new TextBlock { Text = name, FontSize = 11, Foreground = Brushes.Gray, Margin = new Thickness(0, 18, 0, 4) });
                var canvas = new MathCanvas { Root = node, FontSize = 26, HorizontalAlignment = HorizontalAlignment.Left };
                panel.Children.Add(canvas);
                Samples.Items.Add(panel);
                SavePng(name, canvas);
            }
        }

        private static void SavePng(string name, MathCanvas canvas)
        {
            try
            {
                canvas.Measure(new Size(3000, 400));
                canvas.Arrange(new Rect(0, 0, 3000, 400));
                var w = (int)Math.Ceiling(canvas.DesiredSize.Width);
                var h = (int)Math.Ceiling(canvas.DesiredSize.Height);
                var rtb = new RenderTargetBitmap(Math.Max(1, w), Math.Max(1, h), 96, 96, PixelFormats.Pbgra32);
                rtb.Render(canvas);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                var safe = string.Concat(name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_'));
                var path = Path.Combine(Path.GetTempPath(), $"wfmath_{safe}.png");
                using var fs = File.Create(path);
                enc.Save(fs);
            }
            catch { }
        }

        // ---------- editable playground ----------

        /// <summary>Editable slot row — a visible placeholder (with hint) the user clicks and types into.</summary>
        private static MathRow ER(string? hint = null)
        {
            var r = new MathRow();
            r.Add(new MathPlaceholder { Hint = hint });
            return r;
        }

        /// <summary>Insert a node then return keyboard focus to the editor
        /// (the clicked button steals focus otherwise).</summary>
        private void Ins(MathNode node)
        {
            Editor.InsertNode(node);
            Editor.Focus();
        }

        private void InsFraction(object sender, RoutedEventArgs e)
        {
            var f = new MathFraction
            {
                Num = ER("a"), Den = ER("b"), Style = FractionStyle.Stacked,
            };
            Ins(f);
        }

        private void InsSup(object sender, RoutedEventArgs e)
        {
            var s = new MathScript { Base = ER("x"), Sup = ER("n"), Layout = ScriptLayout.Super };
            Ins(s);
        }

        private void InsSub(object sender, RoutedEventArgs e)
        {
            var s = new MathScript { Base = ER("x"), Sub = ER("n"), Layout = ScriptLayout.Sub };
            Ins(s);
        }

        private void InsSuperSub(object sender, RoutedEventArgs e)
        {
            var s = new MathScript { Base = ER("x"), Sup = ER("n"), Sub = ER("m"), Layout = ScriptLayout.SuperSub };
            Ins(s);
        }

        private void InsRadical(object sender, RoutedEventArgs e)
        {
            var r = new MathRadical { Radicand = ER("x") };
            Ins(r);
        }

        private void InsCbrt(object sender, RoutedEventArgs e)
        {
            var r = new MathRadical { Radicand = ER("x"), Degree = ER("n") };
            Ins(r);
        }

        private void InsParen(object sender, RoutedEventArgs e)
        {
            var d = new MathDelimiter { Left = "(", Right = ")", Body = ER("x") };
            Ins(d);
        }

        private void InsBrackets(object sender, RoutedEventArgs e)
        {
            var d = new MathDelimiter { Left = "[", Right = "]", Body = ER("x") };
            Ins(d);
        }

        private void InsSum(object sender, RoutedEventArgs e)
        {
            var uo = new MathUnderOver { Base = new MathText("∑", MathTextKind.Upright), Over = ER("n"), Under = ER("i=1") };
            Ins(uo);
        }

        private void InsMatrix(object sender, RoutedEventArgs e)
        {
            var m = MathMatrix.Create(2, 2);
            for (var r = 0; r < 2; r++)
                for (var c = 0; c < 2; c++)
                    m.Cell(r, c).Add(new MathPlaceholder());
            Ins(m);
        }

        /// <summary>Auto-test: fresh radical, programmatic click into the
        /// radicand slot, type text, report what landed where.</summary>
        private void RadTest_Click(object sender, RoutedEventArgs e)
        {
            Editor.Root = new MathRow();
            var rad = new MathRadical { Radicand = ER("x") };
            Editor.InsertNode(rad);
            Editor.Focus();

            // radicand placeholder approx position: Pad + RadicandOffset, TopPad + ~0.5em
            var u = Editor.FontSize;
            var rx = 4 + u * 0.44 + u * 0.3;   // inside the placeholder box
            var ry = 12 + u * 0.35;
            var clicked = Editor.ClickAt(rx, ry);

            var rowBefore = Editor.CaretRow?.GetType().Name ?? "null";
            Editor.InputText("6");
            var sb = new System.Text.StringBuilder();
            Dump(Editor.Root, 0, sb);
            var report =
                $"clickAt({rx:F0},{ry:F0}) = {clicked}\ncaretRow before type = {rowBefore}\n\n{sb}";
            var dir = @"D:\WriterForge\logs";
            System.IO.Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, "radtest.txt");
            System.IO.File.WriteAllText(path, report);
            MessageBox.Show($"Report written to:\n{path}", "RadTest");
            try { System.Diagnostics.Process.Start("notepad.exe", path); } catch { }
        }

        private void DebugDump(object sender, RoutedEventArgs e)
        {
            var sb = new System.Text.StringBuilder();
            Dump(Editor.Root, 0, sb);
            var ser = WFMath.Serialization.MathSerializer.Write(Editor.Root);
            sb.AppendLine("--- serialized ---").AppendLine(ser);
            var status = "";
            try
            {
                var back = WFMath.Serialization.MathSerializer.Parse(ser);
                var ser2 = WFMath.Serialization.MathSerializer.Write(back);
                status = ser == ser2 ? "round-trip OK" : "ROUND-TRIP MISMATCH";
                if (ser != ser2) sb.AppendLine(ser2);
            }
            catch (Exception ex) { status = "PARSE FAIL: " + ex.Message; }
            sb.AppendLine("--- " + status + " ---");

            var dir = @"D:\WriterForge\logs";
            System.IO.Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, "wfmath_debug.txt");
            System.IO.File.WriteAllText(path, sb.ToString());
            MessageBox.Show(status + "\n\nFull dump written to:\n" + path, "Tree dump");
            try { System.Diagnostics.Process.Start("notepad.exe", path); } catch { }
        }

        private static void Dump(MathNode? n, int depth, System.Text.StringBuilder sb)
        {
            if (n is null) { sb.Append(' ', depth * 2).AppendLine("<null>"); return; }
            sb.Append(' ', depth * 2).Append(n.GetType().Name);
            if (n is MathText t) sb.Append($" \"{t.Text}\"");
            if (n is MathPlaceholder) sb.Append(" (slot)");
            sb.AppendLine();
            foreach (var c in n.Children()) Dump(c, depth + 1, sb);
        }

        private void ClearEditor(object sender, RoutedEventArgs e)
        {
            Editor.Root = new MathRow();
            Editor.Activate();
        }

        // ---------- sample formulas ----------

        private static MathText T(string s, MathTextKind k = MathTextKind.Italic) => new(s, k);

        private static (string, MathNode)[] BuildSamples()
        {
            MathRow Row(params MathNode[] ns) { var r = new MathRow(); r.AddRange(ns); return r; }

            // x² − 3x³ + (46×2) = z
            var x2 = new MathScript { Base = T("x"), Sup = T("2", MathTextKind.Upright), Layout = ScriptLayout.Super };
            var x3 = new MathScript { Base = T("x"), Sup = T("3", MathTextKind.Upright), Layout = ScriptLayout.Super };
            var paren = new MathDelimiter
            {
                Left = "(", Right = ")",
                Body = Row(T("4", MathTextKind.Upright), T("6", MathTextKind.Upright),
                    T("×", MathTextKind.Upright), T("2", MathTextKind.Upright)),
            };
            var formula1 = Row(x2, T("−", MathTextKind.Upright), T("3", MathTextKind.Upright), x3,
                T("+", MathTextKind.Upright), paren, T("=", MathTextKind.Upright), T("z"));

            // fraction a/b stacked
            var frac = new MathFraction
            {
                Num = Row(T("a")), Den = Row(T("b")), Style = FractionStyle.Stacked,
            };

            // scripts: x_y^z
            var subSup = new MathScript
            {
                Base = T("x"), Sub = T("i", MathTextKind.Upright), Sup = T("2", MathTextKind.Upright),
                Layout = ScriptLayout.SuperSub,
            };

            // radical with degree ∛x
            var cbrt = new MathRadical
            {
                Radicand = Row(T("x"), T("+", MathTextKind.Upright), T("1", MathTextKind.Upright)),
                Degree = T("3", MathTextKind.Upright),
            };

            // matrix 2x2
            var mat = MathMatrix.Create(2, 2);
            mat.Cell(0, 0).Add(T("a")); mat.Cell(0, 1).Add(T("b"));
            mat.Cell(1, 0).Add(T("c")); mat.Cell(1, 1).Add(T("d"));

            // cases
            var cases = MathMatrix.Create(2, 1);
            cases.HasFences = true; cases.LeftFence = "{"; cases.RightFence = "";
            cases.Cell(0, 0).Add(Row(T("x", MathTextKind.Italic), T(">", MathTextKind.Upright), T("0", MathTextKind.Upright)));
            cases.Cell(1, 0).Add(Row(T("−x", MathTextKind.Italic)));

            // accent hat
            var hat = new MathAccent { Accent = "^", Base = Row(T("v")) };

            // summation with limits
            var sum = new MathUnderOver
            {
                Base = T("∑", MathTextKind.Upright),
                Over = Row(T("n", MathTextKind.Italic)),
                Under = Row(T("i=1", MathTextKind.Upright)),
            };

            // boxed result
            var boxed = new MathBoxed { Body = Row(T("E", MathTextKind.Italic), T("=", MathTextKind.Upright), T("mc²", MathTextKind.Italic)) };

            // placeholder
            var ph = new MathPlaceholder { Hint = "a" };

            return new (string, MathNode)[]
            {
                ("01_formula", formula1),
                ("02_fraction", frac),
                ("03_subsup", subSup),
                ("04_radical", cbrt),
                ("05_matrix", mat),
                ("06_cases", cases),
                ("07_accent", hat),
                ("08_summation", sum),
                ("09_boxed", boxed),
                ("10_placeholder", ph),
                ("11_mixed", Row(
                    T("σ", MathTextKind.Italic), T("=", MathTextKind.Upright),
                    new MathFraction { Num = Row(T("F", MathTextKind.Italic)), Den = Row(T("A", MathTextKind.Italic)) },
                    T("  where  ", MathTextKind.Upright),
                    new MathDelimiter { Left = "[", Right = "]", Body = Row(T("N/mm²", MathTextKind.Upright)) })),
            };
        }
    }
}
