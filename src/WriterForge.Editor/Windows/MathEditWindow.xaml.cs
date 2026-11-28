using System.Windows;
using NativeMath.Editor.Controls;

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
            Loaded += (_, _) => MathEditor.Focus();
            Activated += (_, _) => Dispatcher.BeginInvoke(() => MathEditor.Focus());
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
    }
}
