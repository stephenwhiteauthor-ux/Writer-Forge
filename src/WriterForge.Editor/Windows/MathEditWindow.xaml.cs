using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NativeMath.Editor.Controls;
using NativeMath.Editor.Parsing;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Modeless equation editor. Hosts a real MathEditorControl with genuine
    /// keyboard focus — ribbon commands reach it through EditorControl.MathTarget().
    /// On Apply the caller copies the control's state back into the document.
    /// </summary>
    public partial class MathEditWindow : Window
    {
        /// <summary>True when the user applied (vs cancelled/closed).</summary>
        public bool Accepted { get; private set; }

        /// <summary>The live math editor — ribbon commands target this.</summary>
        public MathEditorControl Editor => MathEditor;

        public MathEditWindow()
        {
            InitializeComponent();
            Palette.Configure(InsertSymbol, InsertStructure);
            MathEditor.DiagnosticsChanged += (_, _) => RefreshLatexErrors();
            Loaded += (_, _) => MathEditor.Focus();
            Activated += (_, _) => Dispatcher.BeginInvoke(() => MathEditor.Focus());
        }

        private void InsertSymbol(string glyph)
        {
            MathEditor.InsertSymbolText(glyph);
            MathEditor.Focus();
        }

        private void InsertStructure(string kind, string payload)
        {
            if (kind == "cmd")
                MathEditor.ExecuteCommand(Enum.Parse<NativeMath.Editor.Controls.MathCommand>(payload));
            else
                MathEditor.InsertLatexTemplate(payload);
            MathEditor.Focus();
        }

        /// <summary>Load formula state into the editor.</summary>
        public void LoadFrom(MathEditorControl source)
        {
            MathEditor.Latex = source.ToLatex();
            MathEditor.DisplayMode = source.DisplayMode;
            MathEditor.SyntaxMode = source.SyntaxMode;
            MathEditor.EquationNumber = source.EquationNumber;
            MathEditor.NextEquationNumberHint = source.NextEquationNumberHint;
            MathEditor.FrameEnabled = source.FrameEnabled;
            MathEditor.LinearMode = source.LinearMode;
            MathEditor.Focus();
            MathEditor.Activate();
        }

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            Accepted = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        // ---------- LaTeX source pane ----------

        private bool _sourceOpen;
        private bool _syncingSource;
        private readonly DispatcherTimer _sourceDebounce = new() { Interval = TimeSpan.FromMilliseconds(300) };

        private void ToggleSource_Click(object sender, RoutedEventArgs e)
        {
            _sourceOpen = !_sourceOpen;
            SourcePanel.Visibility = _sourceOpen ? Visibility.Visible : Visibility.Collapsed;
            SourceToggle.Content = _sourceOpen ? "Hide Source" : "LaTeX Source";
            if (_sourceOpen)
            {
                _syncingSource = true;
                LatexSource.Text = MathEditor.ToLatex();
                _syncingSource = false;
                RefreshLatexErrors();
                LatexSource.Focus();
            }
        }

        private void LatexSource_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingSource || !_sourceOpen) return;
            _sourceDebounce.Stop();
            _sourceDebounce.Tick -= SourceDebounce_Tick;
            _sourceDebounce.Tick += SourceDebounce_Tick;
            _sourceDebounce.Start();
        }

        private void SourceDebounce_Tick(object? sender, EventArgs e)
        {
            _sourceDebounce.Stop();
            _sourceDebounce.Tick -= SourceDebounce_Tick;
            MathEditor.Latex = LatexSource.Text;
            RefreshLatexErrors();
        }

        private void RefreshLatexErrors()
        {
            var diags = MathEditor.LastDiagnostics;
            if (diags.Count == 0)
            {
                LatexErrors.Text = "";
                SourceHint.Text = "";
                return;
            }
            var src = LatexSource.Text;
            var lines = diags.Select(d =>
            {
                var (line, col) = LineCol(src, d.Position);
                return $"Ln {line}, Col {col}: {d.Message}";
            });
            LatexErrors.Text = string.Join(Environment.NewLine, lines);
            SourceHint.Text = $"{diags.Count} problem(s) found";
        }

        private static (int Line, int Col) LineCol(string src, int pos)
        {
            pos = Math.Clamp(pos, 0, src.Length);
            var line = 1; var col = 1;
            for (var i = 0; i < pos; i++)
            {
                if (src[i] == '\n') { line++; col = 1; }
                else col++;
            }
            return (line, col);
        }
    }
}
