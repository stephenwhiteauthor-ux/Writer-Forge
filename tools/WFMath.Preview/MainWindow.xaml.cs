using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WriterForge.Math.Controls;
using WriterForge.Math.Model;

namespace WFMath.Preview
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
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
