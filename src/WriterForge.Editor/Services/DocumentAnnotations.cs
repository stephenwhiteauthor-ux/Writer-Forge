using System.Windows;
using System.Windows.Documents;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Persists document annotations that RTF cannot carry: named paragraph
    /// style keys, footnote/endnote marker links, and note ids. Records are
    /// keyed by paragraph ordinal (BlockTree.AllParagraphs order) plus, for
    /// markers, the character offset inside the paragraph — stable because the
    /// saved document is exactly what gets reloaded.
    /// </summary>
    internal static class DocumentAnnotations
    {
        /// <summary>Collect style tags and footnote markers for saving.</summary>
        public static void Collect(FlowDocument document, DocumentMetadata metadata)
        {
            var paragraphs = BlockTree.AllParagraphs(document).ToList();
            var indexOf = paragraphs.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i);

            var styles = new List<ParaStyleRecord>();
            for (var i = 0; i < paragraphs.Count; i++)
            {
                var p = paragraphs[i];
                var key = EditorTags.GetStyleKey(p);
                var noteId = EditorTags.GetFootnoteId(p);
                var tocLevel = EditorTags.GetTocLevel(p);
                var objId = EditorTags.GetObjectId(p);
                if (key is not null || noteId != 0 || tocLevel != 0 || objId is not null)
                    styles.Add(new ParaStyleRecord { Index = i, StyleKey = key ?? "", FootnoteId = noteId, TocLevel = tocLevel, ObjectId = objId });
            }
            metadata.ParagraphStyles = styles.Count > 0 ? styles : null;

            var formats = new List<ParaFormatRecord>();
            for (var i = 0; i < paragraphs.Count; i++)
            {
                var p = paragraphs[i];
                var tabs = EditorTags.GetTabStops(p);
                var rule = EditorTags.GetLineHeightRule(p);
                var autoBefore = double.IsNaN(p.Margin.Top);
                var autoAfter = double.IsNaN(p.Margin.Bottom);
                var needs =
                    tabs is { Count: > 0 } ||
                    !EditorTags.GetWidowOrphan(p) ||
                    EditorTags.GetKeepWithNext(p) ||
                    EditorTags.GetKeepLinesTogether(p) ||
                    EditorTags.GetPageBreakBefore(p) ||
                    EditorTags.GetSuppressLineNumbers(p) ||
                    EditorTags.GetNoHyphenate(p) ||
                    EditorTags.GetMirrorIndents(p) ||
                    EditorTags.GetContextualSpacing(p) ||
                    rule != 0 || autoBefore || autoAfter;
                if (!needs) continue;
                formats.Add(new ParaFormatRecord
                {
                    Index = i,
                    WidowOrphan = EditorTags.GetWidowOrphan(p),
                    KeepWithNext = EditorTags.GetKeepWithNext(p),
                    KeepLinesTogether = EditorTags.GetKeepLinesTogether(p),
                    PageBreakBefore = EditorTags.GetPageBreakBefore(p),
                    SuppressLineNumbers = EditorTags.GetSuppressLineNumbers(p),
                    NoHyphenate = EditorTags.GetNoHyphenate(p),
                    MirrorIndents = EditorTags.GetMirrorIndents(p),
                    ContextualSpacing = EditorTags.GetContextualSpacing(p),
                    LineHeightRule = rule,
                    LineHeight = rule != 0 && !double.IsNaN(p.LineHeight) ? p.LineHeight : null,
                    SpaceBefore = autoBefore ? null : p.Margin.Top,
                    SpaceAfter = autoAfter ? null : p.Margin.Bottom,
                    TabStops = tabs?.Select(t => t.Clone()).ToList(),
                });
            }
            metadata.ParaFormats = formats.Count > 0 ? formats : null;

            var markers = new List<FootnoteMarkerRecord>();
            for (var i = 0; i < paragraphs.Count; i++)
            {
                var p = paragraphs[i];
                foreach (var run in DocumentTextMap.EnumerateRuns(p.Inlines))
                {
                    var id = EditorTags.GetFootnoteId(run);
                    if (id == 0) continue;
                    var offset = p.ContentStart.GetOffsetToPosition(run.ContentStart);
                    if (offset >= 0)
                        markers.Add(new FootnoteMarkerRecord { ParagraphIndex = i, Offset = offset, Id = id });
                }
            }
            metadata.FootnoteMarkers = markers.Count > 0 ? markers : null;

            var fields = new List<FieldRecord>();
            for (var i = 0; i < paragraphs.Count; i++)
            {
                var p = paragraphs[i];
                var pk = EditorTags.GetFieldKind(p);
                if (pk is not null)
                    fields.Add(new FieldRecord
                    {
                        ParagraphIndex = i, Offset = -1, Kind = pk,
                        Arg = EditorTags.GetFieldArg(p) ?? "",
                    });
                foreach (var run in DocumentTextMap.EnumerateRuns(p.Inlines))
                {
                    var k = EditorTags.GetFieldKind(run);
                    if (k is null) continue;
                    var offset = p.ContentStart.GetOffsetToPosition(run.ContentStart);
                    if (offset >= 0)
                        fields.Add(new FieldRecord
                        {
                            ParagraphIndex = i, Offset = offset, Kind = k,
                            Arg = EditorTags.GetFieldArg(run) ?? "",
                        });
                }
            }
            metadata.Fields = fields.Count > 0 ? fields : null;

            var controls = ContentControlService.Collect(document);
            metadata.ContentControls = controls.Count > 0 ? controls : null;

            metadata.CodeBlocks = CodeBlockService.Collect(document) is { Count: > 0 } cbs ? cbs : null;

            metadata.DirectoryTrees = TreeBlockService.Collect(document) is { Count: > 0 } trees ? trees : null;

            metadata.RepeatingSections = RepeatingSectionService.Collect(document) is { Count: > 0 } rss ? rss : null;

            ImageStore.Collect(document, metadata);

            var tableMeta = CollectTableMeta(document);
            metadata.TableMeta = tableMeta.Count > 0 ? tableMeta : null;

            var xml = CustomXmlPart.GetXml(document);
            metadata.CustomXml = xml.Length > 0 ? xml : null;

            var placeholders = CollectBlockPlaceholders(document);
            metadata.BlockPlaceholders = placeholders.Count > 0 ? placeholders : null;
        }

        /// <summary>
        /// Paragraph boundary (ImageStore.AllParas order — table cells
        /// included) for every BlockUIContainer in document order. RTF drops
        /// each BUC to an empty paragraph, so these are the positions where
        /// paragraph ordinals shift on load.
        /// </summary>
        private static List<int> CollectBlockPlaceholders(FlowDocument document)
        {
            var boundaries = new List<int>();
            var seen = 0;

            void Walk(IEnumerable<Block> blocks)
            {
                foreach (var b in blocks)
                {
                    switch (b)
                    {
                        case Paragraph:
                            seen++;
                            break;
                        case Section section:
                            Walk(section.Blocks);
                            break;
                        case List list:
                            foreach (var item in list.ListItems) Walk(item.Blocks);
                            break;
                        case Table table:
                            foreach (var group in table.RowGroups)
                            foreach (var row in group.Rows)
                            foreach (var cell in row.Cells)
                                Walk(cell.Blocks);
                            break;
                        case BlockUIContainer:
                            boundaries.Add(seen);
                            break;
                    }
                }
            }
            Walk(document.Blocks);
            return boundaries;
        }

        /// <summary>
        /// Re-apply collected annotations to a freshly loaded document.
        /// Returns false when the document doesn't match the collected shape
        /// (structurally altered, or RTF placeholders can't be identified) —
        /// annotations are skipped rather than misapplied.
        /// </summary>
        public static bool Apply(FlowDocument document, DocumentMetadata metadata)
        {
            // RTF replaces every BlockUIContainer with an empty paragraph,
            // shifting all paragraph ordinals recorded at collect time.
            // Remove those placeholders first so ordinals line up again.
            if (!RemoveBlockPlaceholders(document, metadata)) return false;

            var paragraphs = BlockTree.AllParagraphs(document).ToList();

            // Validate everything up-front: a structurally different document
            // gets no annotations rather than misapplied ones.
            if (metadata.ParagraphStyles is { } styles &&
                styles.Any(s => s.Index < 0 || s.Index >= paragraphs.Count)) return false;
            if (metadata.ParaFormats is { } formats &&
                formats.Any(f => f.Index < 0 || f.Index >= paragraphs.Count)) return false;
            if (metadata.FootnoteMarkers is { } markers &&
                markers.Any(m => m.ParagraphIndex < 0 || m.ParagraphIndex >= paragraphs.Count)) return false;
            if (metadata.Fields is { } fields &&
                fields.Any(f => f.ParagraphIndex < 0 || f.ParagraphIndex >= paragraphs.Count)) return false;

            if (metadata.ParagraphStyles is { Count: > 0 } tagged)
            {
                foreach (var s in tagged)
                {
                    var p = paragraphs[s.Index];
                    if (s.StyleKey.Length > 0) EditorTags.SetStyleKey(p, s.StyleKey);
                    if (s.FootnoteId != 0) EditorTags.SetFootnoteId(p, s.FootnoteId);
                    if (s.TocLevel != 0) EditorTags.SetTocLevel(p, s.TocLevel);
                    if (s.ObjectId is not null) EditorTags.SetObjectId(p, s.ObjectId);
                }
            }

            if (metadata.ParaFormats is { Count: > 0 } pformats)
            {
                foreach (var f in pformats)
                {
                    var p = paragraphs[f.Index];
                    EditorTags.SetWidowOrphan(p, f.WidowOrphan);
                    EditorTags.SetKeepWithNext(p, f.KeepWithNext);
                    EditorTags.SetKeepLinesTogether(p, f.KeepLinesTogether);
                    EditorTags.SetPageBreakBefore(p, f.PageBreakBefore);
                    EditorTags.SetSuppressLineNumbers(p, f.SuppressLineNumbers);
                    EditorTags.SetNoHyphenate(p, f.NoHyphenate);
                    EditorTags.SetMirrorIndents(p, f.MirrorIndents);
                    EditorTags.SetContextualSpacing(p, f.ContextualSpacing);
                    EditorTags.SetLineHeightRule(p, f.LineHeightRule);
                    if (f.LineHeight is { } lh) p.LineHeight = lh;
                    if (f.TabStops is { Count: > 0 } stops)
                        EditorTags.SetTabStops(p, stops);
                    else if (f.TabStops is not null)
                        EditorTags.SetTabStops(p, null);
                    // Restore Auto (NaN) or the precise explicit spacing — RTF
                    // only carries twips-rounded values and can't express Auto.
                    var m = p.Margin;
                    p.Margin = new Thickness(m.Left,
                        f.SpaceBefore ?? double.NaN, m.Right,
                        f.SpaceAfter ?? double.NaN);
                }
            }

            if (metadata.FootnoteMarkers is { Count: > 0 } marks)
            {
                foreach (var m in marks)
                {
                    var p = paragraphs[m.ParagraphIndex];
                    var run = FindRunByOffset(p, m.Offset);
                    if (run is not null) EditorTags.SetFootnoteId(run, m.Id);
                }
            }

            if (metadata.Fields is { Count: > 0 } fieldRecs)
            {
                foreach (var f in fieldRecs)
                {
                    var p = paragraphs[f.ParagraphIndex];
                    if (f.Offset < 0)
                    {
                        EditorTags.SetFieldKind(p, f.Kind);
                        EditorTags.SetFieldArg(p, f.Arg);
                    }
                    else
                    {
                        var run = FindRunByOffset(p, f.Offset);
                        if (run is not null)
                        {
                            EditorTags.SetFieldKind(run, f.Kind);
                            EditorTags.SetFieldArg(run, f.Arg);
                        }
                    }
                }
            }

            if (metadata.ContentControls is { Count: > 0 } controls)
                ContentControlService.Apply(document, controls);

            if (metadata.CodeBlocks is { Count: > 0 } codeBlocks)
                CodeBlockService.Apply(document, codeBlocks);

            if (metadata.DirectoryTrees is { Count: > 0 } dirTrees)
                TreeBlockService.Apply(document, dirTrees);

            if (metadata.RepeatingSections is { Count: > 0 } repSections)
                RepeatingSectionService.Apply(document, repSections);

            // Images last: other services re-create their own UI containers
            // first so inline text offsets line up with collect-time records.
            ImageStore.Apply(document, metadata);

            if (metadata.TableMeta is { Count: > 0 } tableMeta
                && tableMeta.All(t => t.Index >= 0))
                ApplyTableMeta(document, tableMeta);

            if (metadata.CustomXml is { Length: > 0 } xml)
                CustomXmlPart.SetXml(document, xml);

            return true;
        }

        // ---------- Table object metadata (alt text / decorative / id) ----------

        /// <summary>All Table blocks in document order (pre-order; nested tables included).</summary>
        private static List<Table> AllTables(FlowDocument doc)
        {
            var list = new List<Table>();
            void Walk(IEnumerable<Block> blocks)
            {
                foreach (var b in blocks)
                {
                    switch (b)
                    {
                        case Table t:
                            list.Add(t);
                            foreach (TableRowGroup g in t.RowGroups)
                            foreach (TableRow row in g.Rows)
                            foreach (TableCell cell in row.Cells)
                                Walk(cell.Blocks);
                            break;
                        case Section s: Walk(s.Blocks); break;
                        case List l:
                            foreach (ListItem item in l.ListItems) Walk(item.Blocks);
                            break;
                    }
                }
            }
            Walk(doc.Blocks);
            return list;
        }

        private static List<TableRecord> CollectTableMeta(FlowDocument document)
        {
            var records = new List<TableRecord>();
            var tables = AllTables(document);
            for (var i = 0; i < tables.Count; i++)
            {
                var t = tables[i];
                var alt = EditorTags.GetObjectAltText(t);
                var dec = EditorTags.GetObjectDecorative(t);
                if (alt is null && !dec) continue;
                records.Add(new TableRecord
                {
                    Index = i,
                    AltText = alt,
                    Decorative = dec,
                    Id = EditorTags.EnsureObjectId(t),
                });
            }
            return records;
        }

        private static void ApplyTableMeta(FlowDocument document, List<TableRecord> records)
        {
            var tables = AllTables(document);
            foreach (var rec in records)
            {
                if (rec.Index < 0 || rec.Index >= tables.Count) continue;
                var t = tables[rec.Index];
                if (rec.AltText is not null) EditorTags.SetObjectAltText(t, rec.AltText);
                EditorTags.SetObjectDecorative(t, rec.Decorative);
                if (rec.Id is not null) EditorTags.SetObjectId(t, rec.Id);
            }
        }

        /// <summary>
        /// Locate the run at a collect-time character offset. Resolved by
        /// offset rather than TextPointer so offsets landing on a
        /// InlineUIContainer's one-unit span still find the adjacent run.
        /// </summary>
        private static Run? FindRunByOffset(Paragraph paragraph, int offset)
        {
            Run? containing = null, after = null, before = null;
            var afterStart = int.MaxValue;
            var beforeStart = -1;
            foreach (var run in DocumentTextMap.EnumerateRuns(paragraph.Inlines))
            {
                var start = paragraph.ContentStart.GetOffsetToPosition(run.ContentStart);
                if (start < 0) continue;
                if (start == offset) return run;
                var end = paragraph.ContentStart.GetOffsetToPosition(run.ContentEnd);
                if (end < 0) end = start + run.Text.Length;
                if (start < offset && offset < end) containing = run;
                if (start > offset && start < afterStart) { afterStart = start; after = run; }
                else if (start < offset && start > beforeStart) { beforeStart = start; before = run; }
            }
            return containing ?? after ?? before;
        }

        // ---------- RTF block-object placeholders ----------

        /// <summary>
        /// Delete the empty paragraphs RTF emits in place of each
        /// BlockUIContainer so collect-time paragraph ordinals line up again.
        /// Placeholders are identified purely by position: exactly one empty
        /// paragraph per recorded block object, at the boundaries stored in
        /// <see cref="DocumentMetadata.BlockPlaceholders"/>. Any deviation —
        /// count mismatch or a non-empty paragraph where a placeholder is
        /// expected — aborts with false and nothing is removed.
        /// </summary>
        private static bool RemoveBlockPlaceholders(FlowDocument document, DocumentMetadata metadata)
        {
            var boundaries = metadata.BlockPlaceholders ?? FallbackPlaceholders(metadata);
            if (boundaries is not { Count: > 0 }) return true;

            var paras = ImageStore.AllParas(document);
            var n = paras.Count - boundaries.Count;
            if (n < 0) return false;

            var counts = new int[n + 1];
            foreach (var b in boundaries)
            {
                if (b < 0 || b > n) return false;
                counts[b]++;
            }

            // Verify-then-delete: collect the placeholders first so a failed
            // match never leaves the document half-stripped.
            var remove = new List<Paragraph>();
            var l = 0;
            for (var c = 0; c <= n; c++)
            {
                for (var i = 0; i < counts[c]; i++)
                {
                    if (l >= paras.Count || !IsPlaceholder(paras[l])) return false;
                    remove.Add(paras[l]);
                    l++;
                }
                if (c < n)
                {
                    if (l >= paras.Count) return false;
                    l++; // the real paragraph at collect ordinal c
                }
            }
            if (l != paras.Count) return false;

            foreach (var p in remove) RemoveBlock(document, p);
            return true;
        }

        /// <summary>
        /// Pre-<see cref="DocumentMetadata.BlockPlaceholders"/> packages:
        /// approximate placeholder boundaries from the object records
        /// themselves (AllParagraphs-space anchors treated as AllParas
        /// boundaries — exact whenever no table-cell paragraphs intervene).
        /// </summary>
        private static List<int>? FallbackPlaceholders(DocumentMetadata metadata)
        {
            var list = new List<int>();
            if (metadata.CodeBlocks is { } codeBlocks)
                foreach (var r in codeBlocks) list.Add(r.BeforeParagraph);
            if (metadata.DirectoryTrees is { } dirTrees)
                foreach (var r in dirTrees) list.Add(r.BeforeParagraph);
            if (metadata.RepeatingSections is { } repSections)
                foreach (var r in repSections) list.Add(r.BeforeParagraph);
            if (metadata.Images is { } images)
                foreach (var r in images.Where(r => r.IsBlock))
                    list.Add(r.ParaIndex < 0 ? -1 : r.ParaIndex + (r.BeforeAnchor ? 0 : 1));
            return list.Count > 0 ? list : null;
        }

        /// <summary>An RTF placeholder is a paragraph carrying no content at all.</summary>
        private static bool IsPlaceholder(Paragraph paragraph)
        {
            foreach (var inline in paragraph.Inlines)
                if (InlineHasContent(inline)) return false;
            return true;
        }

        private static bool InlineHasContent(Inline inline) => inline switch
        {
            Run r => r.Text.Length > 0,
            LineBreak => true,
            InlineUIContainer => true,
            Span s => s.Inlines.Cast<Inline>().Any(InlineHasContent),
            _ => false,
        };

        private static void RemoveBlock(FlowDocument document, Paragraph paragraph)
        {
            var coll = paragraph.Parent switch
            {
                Section s => s.Blocks,
                TableCell tc => tc.Blocks,
                ListItem li => li.Blocks,
                _ => document.Blocks,
            };
            if (!coll.Cast<Block>().Contains(paragraph)) coll = document.Blocks;
            if (coll.Cast<Block>().Contains(paragraph))
                ((System.Collections.IList)coll).Remove(paragraph);
        }
    }
}
