using System.Text.RegularExpressions;
using System.Windows;
using WriterForge.Editor.Services;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Find and replace dialog. Searches within individual runs, so matches
    /// spanning formatting boundaries are not found (v1 limitation).
    /// </summary>
    public partial class FindReplaceDialog : Window
    {
        private static readonly SolidColorBrush MatchBrush = new(Color.FromRgb(255, 242, 204));
        private static readonly SolidColorBrush CurrentBrush = new(Color.FromRgb(255, 204, 128));

        private readonly RichTextBox _editor;
        private readonly List<TextRange> _matches = new();
        private readonly List<ObjectMatch> _objectMatches = new();
        private readonly List<NavEntry> _nav = new();
        private int _navIndex = -1;
        private string _signature = "";

        /// <summary>An alt-text match on an annotatable object (image, table, code block…).</summary>
        private sealed class ObjectMatch
        {
            public required DependencyObject Unit;
            public required TextPointer Anchor;
            public required string Alt;
            public int Start;
            public int Length;
        }

        /// <summary>One navigable result: either a text range or an object alt-text match.</summary>
        private sealed class NavEntry
        {
            public required bool IsObject;
            public TextRange? Range;
            public ObjectMatch? Obj;
            public required TextPointer SortPos;
        }

        public FindReplaceDialog(RichTextBox editor)
        {
            InitializeComponent();
            _editor = editor;
            Owner = Window.GetWindow(editor);
            FindBox.Focus();
            FindBox.SelectAll();
        }

        // ---------- Searching ----------

        private string Signature =>
            $"{FindBox.Text}|{MatchCaseBox.IsChecked}|{WholeWordBox.IsChecked}|{RegexBox.IsChecked}" +
            $"|{IgnorePunctBox.IsChecked}|{IgnoreSpaceBox.IsChecked}|{AltTextBox.IsChecked}";

        private void EnsureMatches()
        {
            if (Signature == _signature) return;
            _signature = Signature;
            _matches.Clear();
            _objectMatches.Clear();
            _nav.Clear();
            _navIndex = -1;

            var query = FindBox.Text;
            if (query.Length == 0) { UpdateStatus(); return; }

            try
            {
                _matches.AddRange(FindAll(query));
                if (AltTextBox.IsChecked == true)
                    FindObjectMatches(query);
                BuildNav();
            }
            catch (ArgumentException)
            {
                UpdateStatus("Invalid regular expression");
                return;
            }
            UpdateStatus();
        }

        /// <summary>Merge text and object matches into document order for Find Next.</summary>
        private void BuildNav()
        {
            foreach (var r in _matches)
                _nav.Add(new NavEntry { IsObject = false, Range = r, SortPos = r.Start });
            foreach (var o in _objectMatches)
                _nav.Add(new NavEntry { IsObject = true, Obj = o, SortPos = o.Anchor });
            _nav.Sort((a, b) => a.SortPos.CompareTo(b.SortPos));
        }

        /// <summary>Search alt text on images, tables, code blocks and other tagged objects.</summary>
        private void FindObjectMatches(string query)
        {
            var matchCase = MatchCaseBox.IsChecked == true;
            var useRegex = RegexBox.IsChecked == true;
            var wholeWord = WholeWordBox.IsChecked == true;
            var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

            foreach (var (unit, anchor) in EnumerateAnnotatable(_editor.Document))
            {
                var alt = EditorTags.GetObjectAltText(unit);
                if (string.IsNullOrEmpty(alt)) continue;

                if (useRegex)
                {
                    var pattern = wholeWord ? $@"\b(?:{query})\b" : query;
                    var options = matchCase ? RegexOptions.None : RegexOptions.IgnoreCase;
                    foreach (Match m in Regex.Matches(alt, pattern, options))
                        _objectMatches.Add(new ObjectMatch
                        { Unit = unit, Anchor = anchor, Alt = alt, Start = m.Index, Length = m.Length });
                }
                else
                {
                    var index = 0;
                    while (index <= alt.Length - query.Length)
                    {
                        var found = alt.IndexOf(query, index, comparison);
                        if (found < 0) break;
                        if (!wholeWord || IsWholeWord(alt, found, query.Length))
                            _objectMatches.Add(new ObjectMatch
                            { Unit = unit, Anchor = anchor, Alt = alt, Start = found, Length = query.Length });
                        index = found + Math.Max(1, query.Length);
                    }
                }
            }
        }

        /// <summary>All objects carrying alt-text metadata, with a sort anchor in the document.</summary>
        private static IEnumerable<(DependencyObject Unit, TextPointer Anchor)> EnumerateAnnotatable(FlowDocument doc)
        {
            var results = new List<(DependencyObject, TextPointer)>();
            void CollectBlocks(IEnumerable<Block> blocks)
            {
                foreach (var b in blocks)
                {
                    switch (b)
                    {
                        case Paragraph p: CollectInlines(p.Inlines); break;
                        case BlockUIContainer buc:
                            if ((EditorTags.GetObjectAltText(buc) is not null
                                 || EditorTags.GetObjectDecorative(buc))
                                && AnchorOf(buc) is { } a1) results.Add((buc, a1));
                            break;
                        case Table t:
                            if ((EditorTags.GetObjectAltText(t) is not null
                                 || EditorTags.GetObjectDecorative(t))
                                && FirstParagraph(t) is { } ft) results.Add((t, ft.ContentStart));
                            foreach (TableRowGroup g in t.RowGroups)
                            foreach (TableRow row in g.Rows)
                            foreach (TableCell cell in row.Cells)
                                CollectBlocks(cell.Blocks);
                            break;
                        case Section s: CollectBlocks(s.Blocks); break;
                        case List l:
                            foreach (ListItem item in l.ListItems) CollectBlocks(item.Blocks);
                            break;
                    }
                }
            }
            void CollectInlines(IEnumerable<Inline> inlines)
            {
                foreach (var inline in inlines)
                {
                    switch (inline)
                    {
                        case InlineUIContainer c:
                            if ((EditorTags.GetObjectAltText(c) is not null
                                 || EditorTags.GetObjectDecorative(c))
                                && AnchorOf(c) is { } a) results.Add((c, a));
                            break;
                        case Hyperlink h: CollectInlines(h.Inlines); break;
                        case Span s: CollectInlines(s.Inlines); break;
                    }
                }
            }
            CollectBlocks(doc.Blocks);
            return results;
        }

        private static TextPointer? AnchorOf(DependencyObject unit) => unit switch
        {
            InlineUIContainer c => c.ContentStart,
            BlockUIContainer b => b.ContentStart,
            _ => null,
        };

        /// <summary>First paragraph inside a table (for caret placement / sort anchor).</summary>
        private static Paragraph? FirstParagraph(Block block)
        {
            switch (block)
            {
                case Paragraph p: return p;
                case Table t:
                    foreach (TableRowGroup g in t.RowGroups)
                    foreach (TableRow row in g.Rows)
                    foreach (TableCell cell in row.Cells)
                        foreach (var b in cell.Blocks)
                            if (FirstParagraph(b) is { } fp) return fp;
                    return null;
                case Section s:
                    foreach (var b in s.Blocks) if (FirstParagraph(b) is { } fp) return fp;
                    return null;
                case List l:
                    foreach (ListItem item in l.ListItems)
                        foreach (var b in item.Blocks)
                            if (FirstParagraph(b) is { } fp) return fp;
                    return null;
                default: return null;
            }
        }

        private List<TextRange> FindAll(string query)
        {
            var matches = new List<TextRange>();
            var matchCase = MatchCaseBox.IsChecked == true;
            var wholeWord = WholeWordBox.IsChecked == true;
            var useRegex = RegexBox.IsChecked == true;
            var ignorePunct = IgnorePunctBox.IsChecked == true;
            var ignoreSpace = IgnoreSpaceBox.IsChecked == true;

            // Literal search with punctuation/whitespace ignored: normalize both
            // sides and keep a map back to original offsets.
            var (normQuery, _) = Normalize(query, ignorePunct, ignoreSpace);
            if (normQuery.Length == 0) return matches;

            foreach (var run in EnumerateRuns(_editor.Document))
            {
                var text = run.Text;
                if (string.IsNullOrEmpty(text)) continue;

                if (useRegex)
                {
                    var pattern = wholeWord ? $@"\b(?:{query})\b" : query;
                    var options = matchCase ? RegexOptions.None : RegexOptions.IgnoreCase;
                    foreach (Match m in Regex.Matches(text, pattern, options))
                        AddRange(matches, run, m.Index, m.Length);
                }
                else if (ignorePunct || ignoreSpace)
                {
                    var (norm, map) = Normalize(text, ignorePunct, ignoreSpace);
                    var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                    var index = 0;
                    while (index <= norm.Length - normQuery.Length)
                    {
                        var found = norm.IndexOf(normQuery, index, comparison);
                        if (found < 0) break;
                        if (!wholeWord || IsWholeWord(norm, found, normQuery.Length))
                        {
                            var origStart = map[found];
                            var origEnd = map[found + normQuery.Length - 1] + 1;
                            AddRange(matches, run, origStart, origEnd - origStart);
                        }
                        index = found + Math.Max(1, normQuery.Length);
                    }
                }
                else
                {
                    var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                    var index = 0;
                    while (index <= text.Length - query.Length)
                    {
                        var found = text.IndexOf(query, index, comparison);
                        if (found < 0) break;
                        if (!wholeWord || IsWholeWord(text, found, query.Length))
                            AddRange(matches, run, found, query.Length);
                        index = found + Math.Max(1, query.Length);
                    }
                }
            }
            return matches;
        }

        /// <summary>
        /// Strip punctuation and/or collapse whitespace, returning the normalized
        /// string plus a map from each normalized char index to its original index.
        /// </summary>
        private static (string Text, int[] Map) Normalize(string text, bool ignorePunct, bool ignoreSpace)
        {
            var sb = new System.Text.StringBuilder(text.Length);
            var map = new List<int>(text.Length);
            var pendingSpace = false;
            foreach (var (c, i) in text.Select((c, i) => (c, i)))
            {
                if (ignoreSpace && char.IsWhiteSpace(c))
                {
                    if (sb.Length > 0) pendingSpace = true;
                    continue;
                }
                if (pendingSpace)
                {
                    sb.Append(' ');
                    map.Add(i); // map the synthetic space to this char's slot
                    pendingSpace = false;
                }
                if (ignorePunct && char.IsPunctuation(c)) continue;
                sb.Append(c);
                map.Add(i);
            }
            return (sb.ToString(), map.ToArray());
        }

        private static void AddRange(List<TextRange> matches, Run run, int start, int length)
        {
            var s = run.ContentStart.GetPositionAtOffset(start);
            var e = run.ContentStart.GetPositionAtOffset(start + length);
            if (s is not null && e is not null)
                matches.Add(new TextRange(s, e));
        }

        private static bool IsWholeWord(string text, int index, int length)
        {
            bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
            var before = index > 0 && IsWordChar(text[index - 1]);
            var after = index + length < text.Length && IsWordChar(text[index + length]);
            return !before && !after;
        }

        private static IEnumerable<Run> EnumerateRuns(FlowDocument document)
        {
            foreach (var paragraph in BlockTree.AllParagraphs(document))
                foreach (var run in EnumerateRuns(paragraph.Inlines))
                    yield return run;
        }

        private static IEnumerable<Run> EnumerateRuns(IEnumerable<Inline> inlines)
        {
            foreach (var inline in inlines)
            {
                if (inline is Run run)
                    yield return run;
                else if (inline is Span span)
                    foreach (var nested in EnumerateRuns(span.Inlines))
                        yield return nested;
                else if (inline is Hyperlink link)
                    foreach (var nested in EnumerateRuns(link.Inlines))
                        yield return nested;
            }
        }

        // ---------- Highlighting / navigation ----------

        private void HighlightCurrent()
        {
            foreach (var range in _matches)
                range.ApplyPropertyValue(TextElement.BackgroundProperty, MatchBrush);

            if (_navIndex < 0 || _navIndex >= _nav.Count) { UpdateStatus(); return; }
            var entry = _nav[_navIndex];
            if (entry.IsObject)
            {
                HighlightObject(entry.Obj!);
                UpdateStatus($"Alt text: \"{entry.Obj!.Alt.Substring(entry.Obj.Start, Math.Min(entry.Obj.Length, entry.Obj.Alt.Length - entry.Obj.Start))}\"");
                return;
            }

            var current = entry.Range!;
            current.ApplyPropertyValue(TextElement.BackgroundProperty, CurrentBrush);
            _editor.Selection.Select(current.Start, current.End);
            UpdateStatus();
        }

        /// <summary>Select an inline image unit, or place the caret at a block/table anchor.</summary>
        private void HighlightObject(ObjectMatch m)
        {
            try
            {
                if (m.Unit is InlineUIContainer c)
                    _editor.Selection.Select(c.ContentStart, c.ContentEnd);
                else
                    _editor.CaretPosition = m.Anchor;
            }
            catch { /* anchor may be stale after edits */ }
        }

        private void ClearHighlights()
        {
            foreach (var range in _matches)
                range.ApplyPropertyValue(TextElement.BackgroundProperty, Brushes.Transparent);
            _matches.Clear();
            _objectMatches.Clear();
            _nav.Clear();
            _navIndex = -1;
        }

        private void UpdateStatus(string? message = null)
        {
            StatusText.Text = message ?? (_nav.Count == 0
                ? "No matches"
                : $"{_navIndex + 1} of {_nav.Count}");
        }

        // ---------- Button handlers ----------

        private void FindNext_Click(object sender, RoutedEventArgs e)
        {
            var research = EnsureMatchesFresh();
            if (_nav.Count == 0) return;

            var forward = DirDownBox.IsChecked == true;
            if (research || _navIndex < 0)
            {
                // First search: start at the first match after (or before) the caret.
                _navIndex = forward
                    ? IndexFromCaret(forward: true)
                    : IndexFromCaret(forward: false);
            }
            else
            {
                _navIndex = (_navIndex + (forward ? 1 : -1) + _nav.Count) % _nav.Count;
            }
            HighlightCurrent();
        }

        private bool EnsureMatchesFresh()
        {
            var sig = Signature;
            if (sig == _signature) return false;
            EnsureMatches();
            return true;
        }

        /// <summary>Index of first nav entry after the caret (forward) or before it.</summary>
        private int IndexFromCaret(bool forward)
        {
            var caret = _editor.CaretPosition;
            if (forward)
            {
                for (var i = 0; i < _nav.Count; i++)
                    if (_nav[i].SortPos.CompareTo(caret) >= 0) return i;
                return 0;
            }
            for (var i = _nav.Count - 1; i >= 0; i--)
                if (_nav[i].SortPos.CompareTo(caret) <= 0) return i;
            return _nav.Count - 1;
        }

        private void Replace_Click(object sender, RoutedEventArgs e)
        {
            EnsureMatches();
            if (_navIndex < 0 || _navIndex >= _nav.Count) return;

            var entry = _nav[_navIndex];
            if (entry.IsObject)
            {
                var m = entry.Obj!;
                var alt = EditorTags.GetObjectAltText(m.Unit) ?? m.Alt;
                var safeStart = Math.Min(m.Start, Math.Max(0, alt.Length - m.Length));
                var newAlt = alt.Remove(safeStart, Math.Min(m.Length, alt.Length - safeStart))
                    .Insert(safeStart, ReplaceBox.Text);
                EditorTags.SetObjectAltText(m.Unit, newAlt.Length > 0 ? newAlt : null);
            }
            else
            {
                entry.Range!.Text = ReplaceBox.Text;
            }
            _signature = ""; // force rebuild — document changed
            EnsureMatches();
            if (_nav.Count > 0)
            {
                _navIndex = Math.Min(_navIndex, _nav.Count - 1);
                HighlightCurrent();
            }
        }

        private void ReplaceAll_Click(object sender, RoutedEventArgs e)
        {
            EnsureMatches();
            if (_nav.Count == 0) return;

            var textCount = _matches.Count;
            var objCount = _objectMatches.Count;
            foreach (var range in _matches)
                range.Text = ReplaceBox.Text;

            // Group object matches by unit and apply all replacements back-to-front
            // so earlier offsets stay valid within each alt string.
            foreach (var g in _objectMatches.GroupBy(m => m.Unit))
            {
                var alt = EditorTags.GetObjectAltText(g.Key) ?? g.First().Alt;
                foreach (var m in g.OrderByDescending(m => m.Start))
                {
                    var start = Math.Min(m.Start, Math.Max(0, alt.Length - m.Length));
                    alt = alt.Remove(start, Math.Min(m.Length, alt.Length - start))
                        .Insert(start, ReplaceBox.Text);
                }
                EditorTags.SetObjectAltText(g.Key, alt.Length > 0 ? alt : null);
            }

            _signature = "";
            EnsureMatches();
            _navIndex = -1;
            HighlightCurrent();
            UpdateStatus($"Replaced {textCount + objCount} occurrence{(textCount + objCount == 1 ? "" : "s")}");
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        protected override void OnClosed(EventArgs e)
        {
            ClearHighlights();
            base.OnClosed(e);
        }
    }
}
