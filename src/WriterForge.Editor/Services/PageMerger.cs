using System.Windows;
using System.Windows.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Merges edited page-view slice documents back into a single master
    /// FlowDocument. Slice paragraphs carry their source ordinal; fragments
    /// of the same source paragraph are concatenated in page order. Tables
    /// are atomic — each slice replaces its source table wholesale. List
    /// membership is reconstructed from the source document.
    /// </summary>
    internal static class PageMerger
    {
        /// <summary>
        /// Merge page body documents (in page order) into a document matching
        /// the source structure. Footnote paragraphs (excluded from page flow)
        /// are appended at the end.
        /// </summary>
        public static FlowDocument Merge(
            IReadOnlyList<FlowDocument> pageDocs, FlowDocument source)
        {
            var sourceParas = BlockTree.AllParagraphs(source).ToList();
            var sourceTables = BlockTree.FlowTables(source);

            // Gather paragraph fragments per source ordinal and table slices
            // per table ordinal, recording the interleaved document order.
            var paraFrags = new Dictionary<int, List<Paragraph>>();
            var tableSlices = new Dictionary<int, Table>();
            var seq = new List<(bool IsTable, int Ordinal)>();
            var seenParas = new HashSet<int>();
            var seenTables = new HashSet<int>();

            foreach (var pageDoc in pageDocs)
            foreach (var block in pageDoc.Blocks)
            {
                switch (block)
                {
                    case Paragraph frag:
                    {
                        var ord = EditorTags.GetSourceOrdinal(frag);
                        if (ord < 0 || ord >= sourceParas.Count) break;
                        if (seenParas.Add(ord)) seq.Add((false, ord));
                        if (!paraFrags.TryGetValue(ord, out var list))
                            paraFrags[ord] = list = new List<Paragraph>();
                        list.Add(frag);
                        break;
                    }
                    case Table table:
                    {
                        var ord = EditorTags.GetSourceOrdinal(table);
                        if (ord < 0 || ord >= sourceTables.Count || !seenTables.Add(ord)) break;
                        seq.Add((true, ord));
                        tableSlices[ord] = table;
                        break;
                    }
                }
            }

            var result = new FlowDocument
            {
                PageWidth = source.PageWidth,
                PageHeight = source.PageHeight,
                PagePadding = source.PagePadding,
            };

            // Lists are rebuilt per nesting level: levelSrcs tracks which source
            // List each open output list mirrors, levelItems the current ListItem.
            var levelLists = new List<List?>();
            var levelSrcs = new List<List?>();
            var levelItems = new List<ListItem?>();
            var levelSrcItems = new List<ListItem?>();

            static int ListLevel(Paragraph p)
            {
                var level = -1;
                for (DependencyObject? e = p.Parent; e is not null; e = (e as FrameworkContentElement)?.Parent)
                    if (e is List) level++;
                return Math.Max(level, 0);
            }

            void CloseFrom(int level)
            {
                for (var i = level; i < levelLists.Count; i++)
                {
                    levelLists[i] = null;
                    levelSrcs[i] = null;
                    levelItems[i] = null;
                    levelSrcItems[i] = null;
                }
            }

            void EmitTable(Table slice)
            {
                CloseFrom(0);
                result.Blocks.Add(DocumentCopier.Copy(slice));
            }

            void EmitParagraph(Paragraph merged, int ordinal)
            {
                var sourcePara = sourceParas[ordinal];
                var list = BlockTree.ParentList(sourcePara);
                var item = sourcePara.Parent as ListItem;

                if (list is null)
                {
                    CloseFrom(0);
                    result.Blocks.Add(merged);
                    return;
                }

                var level = ListLevel(sourcePara);
                while (levelLists.Count <= level)
                {
                    levelLists.Add(null);
                    levelSrcs.Add(null);
                    levelItems.Add(null);
                    levelSrcItems.Add(null);
                }
                CloseFrom(level + 1);

                if (!ReferenceEquals(list, levelSrcs[level]))
                {
                    CloseFrom(level);
                    var newList = new List { MarkerStyle = list.MarkerStyle, StartIndex = list.StartIndex };
                    if (level == 0) result.Blocks.Add(newList);
                    else if (levelItems[level - 1] is { } host) host.Blocks.Add(newList);
                    else result.Blocks.Add(newList);
                    levelLists[level] = newList;
                    levelSrcs[level] = list;
                }

                if (levelSrcItems[level] is null || !ReferenceEquals(item, levelSrcItems[level]))
                {
                    var li = new ListItem();
                    levelLists[level]!.ListItems.Add(li);
                    levelItems[level] = li;
                    levelSrcItems[level] = item;
                }
                levelItems[level]!.Blocks.Add(merged);
            }

            Paragraph MergeParagraphFragments(int ordinal)
            {
                var frags = paraFrags[ordinal];
                var para = DocumentCopier.Copy(frags[0]);
                // Undo the mirror-indents swap applied to even-page slices so
                // the source paragraph keeps its real left/right margins.
                if (EditorTags.GetMarginMirrored(frags[0]))
                {
                    var m = para.Margin;
                    para.Margin = new Thickness(m.Right, m.Top, m.Left, m.Bottom);
                }
                for (var i = 1; i < frags.Count; i++)
                    MoveInlines(frags[i], para);
                return para;
            }

            foreach (var (isTable, ordinal) in seq)
            {
                if (isTable)
                {
                    if (tableSlices.TryGetValue(ordinal, out var slice)) EmitTable(slice);
                }
                else
                {
                    EmitParagraph(MergeParagraphFragments(ordinal), ordinal);
                }
            }

            // Safety net: source content that produced no slice is appended
            // whole rather than lost (shouldn't happen in practice).
            for (var i = 0; i < sourceParas.Count; i++)
            {
                if (seenParas.Contains(i)) continue;
                if (StyleKeys.IsNoteStyle(EditorTags.GetStyleKey(sourceParas[i]))) continue;
                EmitParagraph(DocumentCopier.Copy(sourceParas[i]), i);
            }
            for (var i = 0; i < sourceTables.Count; i++)
                if (!seenTables.Contains(i)) EmitTable(sourceTables[i]);

            // Footnote paragraphs live outside the page flow — restore at end.
            foreach (var p in sourceParas)
                if (EditorTags.GetStyleKey(p) == FootnoteService.FootnoteStyleKey)
                    result.Blocks.Add(DocumentCopier.Copy(p));

            return result;
        }

        private static void MoveInlines(Paragraph from, Paragraph to)
        {
            foreach (var inline in from.Inlines.ToList())
            {
                from.Inlines.Remove(inline);
                to.Inlines.Add(inline);
            }
        }
    }
}
