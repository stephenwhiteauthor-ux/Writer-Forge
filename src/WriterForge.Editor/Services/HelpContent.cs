namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Built-in help content for the Help tab: topic index (alphabetical),
    /// chapter cards, step-by-step tutorials, and the keyboard shortcut sheet.
    /// </summary>
    public static class HelpContent
    {
        public sealed record Topic(string Title, string Chapter, string[] Steps);
        public sealed record ShortcutGroup(string Title, (string Keys, string Action)[] Shortcuts);

        public static readonly Topic[] Topics =
        {
            new("Accessibility check", "Review",
            [
                "Open the Review tab and click Accessibility.",
                "WriterForge scans the document for missing alt text on images, tables, code blocks and directory trees, plus heading-order gaps and low-contrast issues.",
                "Right-click any object → Alt Text to describe it, or mark it decorative if it's purely visual.",
                "Fix each finding listed, then re-run the check.",
            ]),
            new("AutoCorrect", "Review",
            [
                "File → Options → Proofing → AutoCorrect Options sets the rules.",
                "Capitalize first letter, fix two initial capitals, replace quotes, and ordinal numbers (1st → 1ˢᵗ) are built in.",
                "Add your own replacement pairs to the list — they apply as you type.",
            ]),
            new("Charts and tables", "Insert",
            [
                "Place the caret where the table goes, then Insert → Table and pick a grid size.",
                "Use the Table Layout tools to add/remove rows and columns, merge cells, and sort.",
                "Right-click inside a table for row/column tools, Cell Shading for background colour, Alt Text for an accessible summary, and Caption for a numbered label.",
            ]),
            new("Checking code", "Coding",
            [
                "Insert a code block with Coding → New Code Block, then pick a language under Language.",
                "Coding → Check Code scans every code block in the document.",
                "C# and VB get real compiler diagnostics; other languages get bracket/string checks.",
                "Select a finding and click Go To to jump to that line in the block.",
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
                "Pick a language under Language for syntax highlighting; Smart Guard fixes quotes and indentation.",
                "Coding → New Directory Tree imports a real folder or parses pasted tree output.",
                "Imported trees are live: they re-scan the folder each time the document opens.",
                "Coding → Link Active Tree to Folder attaches an existing tree; Refresh re-scans now.",
                "Copy As → Plain Unicode Tree produces ASCII-art output for docs and READMEs.",
            ]),
            new("Comments and review", "Review",
            [
                "Select text and click New Comment — or right-click an image, table, code block or directory tree and choose Comment to anchor the note to that object.",
                "The review pane lists comments; filter by Object or Text, navigate with Previous/Next, and Resolve/Reopen each one.",
                "Review → Export Log saves a .txt report of all comments with authors, timestamps and anchors.",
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
                "The Chapters & Scenes section breaks the count down by Heading 1 (chapter) and Heading 2 (scene).",
                "The status bar updates live as you type.",
            ]),
            new("Document properties and recent files", "File",
            [
                "File → Document Properties edits the document Title and Author (saved inside .wforge files).",
                "The File backstage lists Recent Files — your last ten opened or saved documents; missing files are greyed out.",
            ]),
            new("Equations from MathForge", "Insert",
            [
                "Equations are created in MathForge, the companion math application — not inside WriterForge.",
                "In MathForge, build the formula with the palette or the logic diagram builder, then Copy PNG.",
                "Paste the image into WriterForge at the caret — it behaves like any picture.",
                "Caption it with References → Caption (type Equation) to include it in a Table of Figures.",
            ]),
            new("Find and replace", "Home",
            [
                "Press Ctrl+F or Home → Find to search the document.",
                "Ctrl+H opens replace; options cover case, whole word, wildcards, and searching alt text.",
                "Matches are highlighted as you step through them.",
            ]),
            new("Fonts and styles", "Home",
            [
                "Select text, then pick a font, size, and color from the Home ribbon.",
                "The Styles gallery applies paragraph styles (Heading 1–9, Title, Quote…).",
                "Headings 1–9 all appear in the Outline view and round-trip through DOCX.",
                "Right-click a style to modify it, or assign it a keyboard shortcut under Format → Shortcut Key.",
            ]),
            new("Headers, footers, and page numbers", "Insert",
            [
                "Insert → Header/Footer opens an editable area at the top or bottom of each page.",
                "Header/Footer → Options opens a style gallery plus field insert buttons. Fields: {PAGE} and {PAGES} (page numbers, {PAGE:lowerRoman} for a style), {DATE}, {TIME}, {TITLE}.",
                "Insert → Page Number places numbers top/bottom with format options.",
                "Different first page and odd/even options live under Header & Footer Tools.",
            ]),
            new("Images, captions, and alt text", "Insert",
            [
                "Insert → Picture places an image at the caret; Picture Tools → Arrange controls position, wrap, and alignment.",
                "Right-click an image (or table, code block, directory tree) → Alt Text describes it for screen readers; mark decorative objects to skip them.",
                "Right-click → Caption adds a numbered label (Figure, Table, Equation or custom) — numbers renumber automatically when objects move.",
                "Cross Reference inserts live links to captions; Table of Figures rebuilds itself after edits.",
                "Effects adds shadows, glows, and soft edges to pictures and WordArt.",
            ]),
            new("Captions and cross-references", "References",
            [
                "References → Caption numbers figures, tables and equations; numbering updates itself as you edit.",
                "Cross Reference links to a heading, bookmark, caption or footnote — the number stays live if things renumber.",
                "Table of Figures lists captions with page numbers and refreshes automatically.",
                "Citations are live fields: change the citation style or edit a source and every citation plus the bibliography re-renders.",
            ]),
            new("Outline view", "View",
            [
                "View → Outline shows the document's heading structure (levels 1–9) with collapsible sections.",
                "Promote/Demote and Move Up/Down reorganise sections; double-click an entry to jump to it.",
                "Alt+Shift+arrow keys do the same from the keyboard.",
            ]),
            new("Writing analysis", "Review",
            [
                "Review → Analysis opens the writing-analysis report: repeated words, sentence starters, adverbs, passive voice and overused words.",
                "Edit names… stores your character list; mention counts appear in the analysis and double-click jumps to the first mention.",
            ]),
            new("Keyboard shortcuts", "Help",
            [
                "Help → Shortcut Sheet lists every built-in shortcut in one place.",
                "You can assign your own chords to styles under Format → Shortcut Key.",
                "Ctrl+N new, Ctrl+O open, Ctrl+S save, Ctrl+P print, Ctrl+F find, Ctrl+H replace.",
            ]),
            new("Layout and sections", "Layout",
            [
                "Layout → Margins, Orientation, and Size set page geometry.",
                "Columns and Section Breaks split the document into independently laid-out parts.",
                "Line Numbers, Hyphenation, and Watermark live in the same tab.",
            ]),
            new("Markdown files", "File",
            [
                "Open .md files directly — headings, lists, tables, quotes and fenced code import as real document structure.",
                "File → Export as Markdown writes the document back out (headings, bold/italic, lists, tables, code blocks).",
                "Save As → .md also exports; it's a one-way snapshot, not the native format.",
            ]),
            new("Mail merge", "Developer",
            [
                "Developer → Mail Merge → Insert Merge Field adds a field named after a CSV column.",
                "Tag any content control with a column name (Properties → Tag) to use it as a field.",
                "Mail Merge → Mail Merge picks a .csv source, previews rows, and produces one combined",
                "document (page break per record) or a folder of .docx/.pdf/.wforge files.",
            ]),
            new("Macros", "Developer",
            [
                "Developer → Record Macro captures your editing actions.",
                "Macros… lists saved macros; Visual Basic opens the VB editor.",
                "Macro Security controls whether macros may run.",
            ]),
            new("Page setup and printing", "Layout",
            [
                "File → Page Setup covers paper size — presets plus a Custom width×height option — margins, and orientation.",
                "File → Print opens a range picker: all pages, current page, selection, or a page range — then the system print dialog.",
                "File → Print Preview shows the same paginated output without printing.",
                "Export as PDF writes a PDF copy; Export as Tagged PDF adds accessibility structure.",
                "Options → Print controls what reaches paper: background shading, comment highlights, track-changes markup, and drawing objects (code blocks print as text when objects are off).",
                "View → Print Layout shows the paginated result.",
            ]),
            new("Quick Parts and snippets", "Insert",
            [
                "Select text and Insert → Save Selection as Snippet stores it.",
                "Insert → Snippet inserts a saved snippet at the caret.",
                "Snippets and Quick Parts persist in your settings across documents.",
            ]),
            new("Saving and opening", "File",
            [
                "Ctrl+S saves to .wforge (native) format with full fidelity.",
                "File → Open reads .wforge and .docx files.",
                "Autosave runs to a recovery copy so a crash doesn't lose work.",
            ]),
            new("Spell check and thesaurus", "Review",
            [
                "Review → Spelling opens the spell-check pane with suggestions.",
                "Review → Thesaurus lists synonyms for the word at the caret.",
                "File → Options → Proofing picks the dictionary — English (US) or English (UK).",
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
            new("Technical presets", "File",
            [
                "File → Technical Presets offers ready-made document structures.",
                "API Reference: endpoints list, request example code block, response codes.",
                "Operations Runbook: prerequisites, numbered procedure, verification, rollback.",
                "Project README: features, install/usage code blocks, layout, license.",
                "Presets are starting points — edit freely, then save as a template if you reuse them.",
            ]),
            new("Version history", "File",
            [
                "Every save of a .wforge document embeds a snapshot inside the file (newest 25 kept).",
                "File → Version History lists them with time and size.",
                "Open Copy loads a version as a new document; Restore overwrites the current file (a .bak is kept).",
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

        /// <summary>Built-in keyboard shortcuts, grouped for the cheat sheet.</summary>
        public static readonly ShortcutGroup[] ShortcutGroups =
        {
            new("Files", new (string, string)[]
            {
                ("Ctrl+N", "New document"),
                ("Ctrl+O", "Open document"),
                ("Ctrl+S", "Save"),
                ("Ctrl+Shift+S", "Save As"),
                ("Ctrl+P", "Print"),
            }),
            new("Editing", new (string, string)[]
            {
                ("Ctrl+Z / Ctrl+Y", "Undo / Redo"),
                ("Ctrl+X / Ctrl+C / Ctrl+V", "Cut / Copy / Paste"),
                ("Ctrl+A", "Select all"),
                ("Ctrl+B / Ctrl+I / Ctrl+U", "Bold / Italic / Underline"),
                ("Ctrl+Shift+K", "Inline code"),
                ("Delete / Backspace", "Delete forward / backward"),
            }),
            new("Find and navigate", new (string, string)[]
            {
                ("Ctrl+F", "Find"),
                ("Ctrl+H", "Replace"),
                ("Ctrl+G", "Go To (page, line, bookmark)"),
                ("Alt+Shift+← / →", "Decrease / increase outline level"),
                ("Alt+Shift+↑ / ↓", "Move outline item up / down"),
            }),
            new("Tables and objects", new (string, string)[]
            {
                ("Tab / Shift+Tab", "Next / previous table cell"),
                ("Delete", "Delete selected object"),
                ("Escape", "Cancel table drawing / deselect objects"),
            }),
            new("Coding", new (string, string)[]
            {
                ("Ctrl+Alt+C", "New code block"),
            }),
            new("Custom", new (string, string)[]
            {
                ("Format → Shortcut Key", "Assign any chord to a style — your own shortcuts"),
            }),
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
