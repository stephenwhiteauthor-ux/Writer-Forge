using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WFMath.Controls;
using WFMath.Model;
using WFMath.Palette;
using WFMath.Serialization;
using MathStudio.Windows;

namespace MathStudio
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            Editor.Root = new MathRow();
            Editor.Activate();
            Editor.Changed += (_, _) => UpdateStatus();
            Palette.Configure(InsertSymbol, InsertStructure);
            UpdateStatus();
        }

        // ---------- palette wiring ----------

        /// <summary>Palette glyph → math text at the caret, then refocus the editor.</summary>
        private void InsertSymbol(string glyph)
        {
            var kind = glyph.Length == 1 && char.IsLetter(glyph[0])
                ? MathTextKind.Italic
                : MathTextKind.Upright;
            Editor.InsertSymbolText(glyph, kind);
            Editor.Focus();
            UpdateStatus();
        }

        /// <summary>Palette structure → WFMath node at the caret (or a dialog).</summary>
        private void InsertStructure(string kind, string payload)
        {
            if (kind == "dialog")
            {
                if (payload == "logicdiagram") LogicDiagram_Click(this, new RoutedEventArgs());
                Editor.Focus();
                return;
            }
            var node = WfMathPalette.Build(kind, payload);
            if (node is not null) Editor.InsertNode(node);
            Editor.Focus();
            UpdateStatus();
        }

        private void LogicDiagram_Click(object sender, RoutedEventArgs e)
        {
            var win = new LogicDiagramWindow { Owner = this };
            if (win.ShowDialog() == true && win.ResultExpression is not null)
                Editor.InsertNode(new MathCircuit
                {
                    Expression = win.ResultExpression,
                    Style = win.ResultStyle,
                    InputValues = win.ResultInputValues,
                });
            Editor.Focus();
            UpdateStatus();
        }

        // ---------- file / clipboard ----------

        private void NewEquation_Click(object sender, RoutedEventArgs e)
        {
            Editor.Root = new MathRow();
            Editor.Activate();
            UpdateStatus();
        }

        private void CopyPng_Click(object sender, RoutedEventArgs e)
        {
            if (RenderPng() is { } bmp)
            {
                Clipboard.SetImage(bmp);
                StatusText.Text = "Copied as PNG — paste into any word processor";
            }
        }

        private void SavePng_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "PNG image (*.png)|*.png",
                Title = "Save equation as PNG",
                FileName = "equation.png",
            };
            if (dlg.ShowDialog(this) != true) return;
            if (RenderPng() is not { } bmp) return;
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(dlg.FileName);
            enc.Save(fs);
            StatusText.Text = $"Saved {Path.GetFileName(dlg.FileName)}";
        }

        private void CopyFormula_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(MathSerializer.Write(Editor.Root));
            StatusText.Text = "Formula serialization copied";
        }

        /// <summary>Render the editor to a bitmap (transparent background).</summary>
        private BitmapSource? RenderPng()
        {
            try
            {
                Editor.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Editor.Arrange(new Rect(0, 0, Editor.DesiredSize.Width, Editor.DesiredSize.Height));
                var w = Math.Max(1, (int)Math.Ceiling(Editor.DesiredSize.Width));
                var h = Math.Max(1, (int)Math.Ceiling(Editor.DesiredSize.Height));
                var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(Editor);
                return rtb;
            }
            catch { return null; }
        }

        private void UpdateStatus()
        {
            var ser = MathSerializer.Write(Editor.Root);
            StatusText.Text = $"{ser.Length} chars serialized — {Editor.Root?.Children().Count() ?? 0} top-level nodes";
        }
    }
}
