using System.Windows;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Stand-in for the VBA editor: shows a recorded macro as readable
    /// pseudo-code. WriterForge has no VBA engine — macros are action lists.
    /// </summary>
    public partial class MacroEditorWindow : Window
    {
        public MacroEditorWindow(string name, IReadOnlyList<MacroAction> actions)
        {
            InitializeComponent();
            TitleText.Text = $"Macro: {name}  ({actions.Count} step(s))";
            CodeBox.Text = string.Join("\n", actions.Select((a, i) =>
                $"{i + 1,3}. {a.Name}{(a.Arg is null ? "" : $"  '{a.Arg}'")}"));
        }
    }
}
