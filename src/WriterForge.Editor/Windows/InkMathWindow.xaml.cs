using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using NativeMath.Editor.Parsing;
using WinPoint = global::Windows.Foundation.Point;
using WinSize = global::Windows.Foundation.Size;
using Windows.UI.Input;
using Windows.UI.Input.Inking;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Ink-to-Math: draw an equation by hand, recognize the handwriting with
    /// the Windows Ink engine (InkManager + PointerPoint bridge), convert
    /// the recognized text through the AsciiMath parser, and insert the
    /// resulting LaTeX equation.
    /// </summary>
    public partial class InkMathWindow : Window
    {
        private readonly InkManager _ink = new();
        private readonly List<List<System.Windows.Point>> _strokes = new();
        private List<System.Windows.Point>? _current;
        private Polyline? _currentLine;
        private uint _pointerId;
        private bool _pointerIdKnown;
        private string? _recognizedLatex;
        private readonly Func<string, bool, bool>? _insert;

        /// <param name="insert">Called with (latex, display); return true to close.</param>
        public InkMathWindow(Func<string, bool, bool>? insert = null)
        {
            InitializeComponent();
            _insert = insert;
            _ink.SetDefaultDrawingAttributes(new InkDrawingAttributes
            {
                Color = global::Windows.UI.Color.FromArgb(255, 0, 0, 0),
                Size = new WinSize(4, 4),
            });
        }

        private void InkSurface_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            InkCanvas.Width = e.NewSize.Width;
            InkCanvas.Height = e.NewSize.Height;
        }

        /// <summary>Find the WinRT pointer id matching this mouse event.</summary>
        private PointerPoint? MatchPointerPoint(MouseEventArgs e, bool requireContact)
        {
            var pos = e.GetPosition(InkSurface);
            for (uint id = 1; id <= 32; id++)
            {
                PointerPoint? pp;
                try { pp = PointerPoint.GetCurrentPoint(id); }
                catch { continue; }
                if (pp is null) continue;
                var d = pp.Position;
                var dx = d.X - pos.X; var dy = d.Y - pos.Y;
                if (dx * dx + dy * dy > 16) continue; // within 4 px
                if (requireContact && !pp.IsInContact) continue;
                return pp;
            }
            return null;
        }

        private void InkSurface_Down(object sender, MouseButtonEventArgs e)
        {
            var pp = MatchPointerPoint(e, requireContact: true);
            if (pp is null)
            {
                // PointerPoint unavailable — still let the user draw, but
                // recognition will report it needs real pointer input.
                _pointerIdKnown = false;
            }
            else
            {
                _pointerId = pp.PointerId;
                _pointerIdKnown = true;
                try { _ink.ProcessPointerDown(pp); } catch { }
            }

            InkSurface.CaptureMouse();
            _current = new List<System.Windows.Point> { e.GetPosition(InkSurface) };
            _currentLine = new Polyline
            {
                Stroke = Brushes.Black,
                StrokeThickness = 2.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            };
            InkCanvas.Children.Add(_currentLine);
            _recognizedLatex = null;
        }

        private void InkSurface_Move(object sender, MouseEventArgs e)
        {
            if (_current is null || _currentLine is null) return;
            var p = e.GetPosition(InkSurface);
            _current.Add(p);
            _currentLine.Points.Add(p);
            if (_pointerIdKnown)
            {
                var pp = MatchPointerPoint(e, requireContact: true);
                if (pp is not null)
                    try { _ink.ProcessPointerUpdate(pp); } catch { }
            }
        }

        private void InkSurface_Up(object sender, MouseButtonEventArgs e)
        {
            if (_current is { Count: > 1 }) _strokes.Add(_current);
            _current = null;
            _currentLine = null;
            InkSurface.ReleaseMouseCapture();
            if (_pointerIdKnown)
            {
                var pp = MatchPointerPoint(e, requireContact: false);
                if (pp is not null)
                    try { _ink.ProcessPointerUp(pp); } catch { }
            }
        }

        private void InkSurface_ClearClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Right) ClearAll();
        }

        private void Clear_Click(object sender, RoutedEventArgs e) => ClearAll();

        private void ClearAll()
        {
            _strokes.Clear();
            InkCanvas.Children.Clear();
            _recognizedLatex = null;
            try { _ink.GetStrokes(); } catch { }
            StatusText.Text = "Draw your equation with the mouse, then Recognize.";
        }

        private async void Recognize_Click(object sender, RoutedEventArgs e)
        {
            if (_strokes.Count == 0)
            {
                StatusText.Text = "Draw something first.";
                return;
            }
            StatusText.Text = "Recognizing…";
            try
            {
                var results = await _ink.RecognizeAsync(InkRecognitionTarget.All);
                var text = "";
                foreach (var r in results)
                {
                    var cands = r.GetTextCandidates();
                    if (cands.Count > 0) { text = cands[0].Trim(); break; }
                }
                if (text.Length == 0)
                {
                    StatusText.Text = "Nothing recognized — try writing larger and darker.";
                    return;
                }

                // Handwriting recognition yields plain text ("x2+y"). Lift
                // digit runs into AsciiMath superscripts, then parse to LaTeX.
                var ascii = LiftPowers(text);
                var atoms = AsciiMathParser.Parse(ascii);
                var latex = atoms.ToLatex();
                _recognizedLatex = latex;
                StatusText.Text = $"Recognized: \"{text}\" → {ascii}\n{latex}";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Recognition failed: " + ex.Message;
            }
        }

        /// <summary>Convert "x2+y3" style recognition output to "x^2+y^3".</summary>
        internal static string LiftPowers(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length + 8);
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (char.IsDigit(c) && i > 0 &&
                    (char.IsLetterOrDigit(s[i - 1]) || s[i - 1] is ')' or ']'))
                {
                    if (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
                    sb.Append('^');
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private void Insert(bool display)
        {
            if (_recognizedLatex is null)
            {
                StatusText.Text = "Recognize the drawing first.";
                return;
            }
            if (_insert?.Invoke(_recognizedLatex, display) == true)
            {
                DialogResult = true;
                Close();
            }
        }

        private void InsertInline_Click(object sender, RoutedEventArgs e) => Insert(false);
        private void InsertDisplay_Click(object sender, RoutedEventArgs e) => Insert(true);
    }
}
