namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Built-in help content for the Help tab: topic index (alphabetical),
    /// chapter cards, and step-by-step tutorials.
    /// </summary>
    public static class HelpContent
    {
        public sealed record Topic(string Title, string Chapter, string[] Steps);

        public static readonly Topic[] Topics =
        {
            new("Accessibility check", "Review",
            [
                "Open the Review tab and click Accessibility.",
                "WriterForge scans the document for missing alt text, heading-order gaps, and low-contrast issues.",
                "Fix each finding listed, then re-run the check.",
            ]),
            new("Math keyboard", "Mathematics",
            [
                "Mathematics → Type Equation inserts an equation you edit in place — click it, then type or use the math keyboard pane.",
                "The Structures tab builds fractions, scripts, radicals, matrices, and logic-gate symbols with clickable slots.",
                "The Logic Gates → Diagram… button builds a full gate schematic from a Boolean expression.",
            ]),
            new("Charts and tables", "Insert",
            [
                "Place the caret where the table goes, then Insert → Table and pick a grid size.",
                "Use the Table Layout tools to add/remove rows and columns, merge cells, and sort.",
                "Right-click the table for borders, shading, and header-row options.",
            ]),
            new("Citations and bibliography", "References",
            [
                "Add sources under References → Manage Sources.",
                "Place the caret and insert a citation; it links to the source record.",
                "Insert a bibliography at the end — it updates automatically when sources change.",
            ]),
            new("Code blocks and trees", "Coding",
            [
                "Coding → New Code Block inserts a bordered, spellcheck-immune listing.",
                "Pick a language under Language for syntax highlighting.",
                "Coding → New Directory Tree imports a real folder or parses pasted tree output.",
            ]),
            new("Comments and track changes", "Review",
            [
                "Select text and click New Comment, or use Review → Track Changes before editing.",
                "The review pane lists comments; navigate with Previous/Next.",
                "Accept or reject each tracked change from the pane.",
            ]),
            new("Content controls and forms", "Developer",
            [
                "Developer → Controls inserts rich text, check box, combo box, date picker fields.",
                "Design Mode shows field boundaries; Properties edits title, tag, and items.",
                "Restrict Editing locks the document text while fields stay fillable.",
            ]),
            new("Document statistics", "Review",
            [
                "Review → Word Count shows words, characters, paragraphs, and pages.",
                "The status bar updates live as you type.",
            ]),
            new("Equations and formulas", "Mathematics",
            [
                "Mathematics → Type Equation inserts an inline equation you edit directly in the page.",
                "Click inside the equation to place the caret; type letters, digits, and operators, or click the math keyboard pane.",
                "Structures on the keyboard build multi-part formulas — click each highlighted slot and type to fill it.",
            ]),
            new("Find and replace", "Home",
            [
                "Press Ctrl+F or Home → Find to search the document.",
                "Ctrl+H opens replace; options cover case, whole word, and wildcards.",
                "Matches are highlighted as you step through them.",
            ]),
            new("Fonts and styles", "Home",
            [
                "Select text, then pick a font, size, and color from the Home ribbon.",
                "The Styles gallery applies paragraph styles (Heading 1–3, Title, Quote…).",
                "Right-click a style to modify or set it as the document default.",
            ]),
            new("Headers, footers, and page numbers", "Insert",
            [
                "Insert → Header/Footer opens an editable area at the top or bottom of each page.",
                "Insert → Page Number places numbers top/bottom with format options.",
                "Different first page and odd/even options live under Header & Footer Tools.",
            ]),
            new("Images and objects", "Insert",
            [
                "Insert → Picture places an image at the caret.",
                "Picture Tools → Arrange controls position, wrap, and alignment.",
                "Effects adds shadows, glows, and soft edges to pictures and WordArt.",
            ]),
            new("Ink to Math", "Mathematics",
            [
                "Mathematics → Ink to Math opens a drawing pad.",
                "Draw the equation with the mouse, then click Recognize.",
                "Insert Inline or Display places the converted formula in the document.",
            ]),
            new("Keyboard shortcuts", "Help",
            [
                "Ctrl+N new document, Ctrl+O open, Ctrl+S save, Ctrl+P print.",
                "Ctrl+B/I/U bold/italic/underline; Ctrl+Z/Y undo/redo.",
                "Alt+= inserts an inline equation; Ctrl+F/H find/replace.",
            ]),
            new("Layout and sections", "Layout",
            [
                "Layout → Margins, Orientation, and Size set page geometry.",
                "Columns and Section Breaks split the document into independently laid-out parts.",
                "Line Numbers, Hyphenation, and Watermark live in the same tab.",
            ]),
            new("Macros", "Developer",
            [
                "Developer → Record Macro captures your editing actions.",
                "Macros… lists saved macros; Visual Basic opens the VB editor (Alt+F11).",
                "Macro Security controls whether macros may run.",
            ]),
            new("Page setup and printing", "Layout",
            [
                "File → Page Setup covers paper size, margins, and orientation.",
                "File → Print previews and prints; Export as PDF writes a PDF copy.",
                "View → Print Layout shows the paginated result.",
            ]),
            new("Saving and opening", "File",
            [
                "Ctrl+S saves to .wforge (native) format with full fidelity.",
                "File → Open reads .wforge and .docx files.",
                "Autosave runs every 30 seconds to a backup copy.",
            ]),
            new("Snippets and quick parts", "Insert",
            [
                "Select text and Insert → Save Selection as Snippet stores it.",
                "Insert → Snippet inserts a saved snippet at the caret.",
                "Snippets persist in your settings across documents.",
            ]),
            new("Spell check and thesaurus", "Review",
            [
                "Review → Spelling opens the spell-check pane with suggestions.",
                "Review → Thesaurus lists synonyms for the word at the caret.",
                "Add words to your personal dictionary from the suggestion menu.",
            ]),
            new("Styles and themes", "Design",
            [
                "Design → Themes switches the whole document's fonts and colors.",
                "Style Sets offer alternate heading/body combinations.",
                "Set as Default makes the current theme apply to new documents.",
            ]),
            new("Tables of contents and indexes", "References",
            [
                "Apply Heading styles, then References → Table of Contents builds the TOC.",
                "Mark Index entries with Mark Entry; Insert Index compiles them.",
                "Update TOC refreshes entries after editing.",
            ]),
            new("Text effects and WordArt", "Insert",
            [
                "Insert → WordArt inserts styled display text.",
                "WordArt Tools → Effects adds shadow, glow, reflection, and warp.",
                "Format options cover fill, outline, and 3-D rotation.",
            ]),
            new("Tracking and comparing documents", "Review",
            [
                "Review → Compare shows differences between this document and another.",
                "Track Changes records insertions and deletions for later accept/reject.",
                "The markup pane lists every change in order.",
            ]),
            new("Views and zoom", "View",
            [
                "View switches between Print Layout, Web Layout, Read Mode, and Draft.",
                "Zoom presets and Fit Page/Width adjust magnification.",
                "Split and Side by Side open a second window for comparison.",
            ]),
            new("Watermarks and page color", "Design",
            [
                "Design → Watermark applies preset or custom text watermarks.",
                "Page Color fills the page background; Page Borders adds a frame.",
                "These settings export correctly to PDF.",
            ]),
        };

        /// <summary>Topics in alphabetical order (the full index).</summary>
        public static IReadOnlyList<Topic> AlphabeticalIndex =>
            Topics.OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>Chapter names in alphabetical order.</summary>
        public static IReadOnlyList<string> Chapters =>
            Topics.Select(t => t.Chapter).Distinct(StringComparer.OrdinalIgnoreCase)
                  .OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>Topics filtered by a search query (title + steps).</summary>
        public static IEnumerable<Topic> Search(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return AlphabeticalIndex;
            var q = query.Trim();
            return AlphabeticalIndex.Where(t =>
                t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                t.Chapter.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                t.Steps.Any(s => s.Contains(q, StringComparison.OrdinalIgnoreCase)));
        }
    }
}
