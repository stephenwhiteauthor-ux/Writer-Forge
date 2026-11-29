using System.Windows;
using System.Windows.Documents;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Paginates a FlowDocument into <see cref="PageModel"/>s. Line breaking is
    /// done by WPF's own layout engine via <see cref="DocumentMeasurer"/>;
    /// this class only flows measured lines onto fixed-size pages.
    /// Supports multi-column layouts (each column is a PageModel sharing a
    /// SheetId) and section breaks with per-section page setup.
    /// Footnotes are placed at the bottom of the column containing their
    /// marker via an iterative reserve-and-repaginate pass.
    /// </summary>
    internal static class PaginationEngine
    {
        private const double DefaultPageWidth = 816;   // US Letter at 96dpi
        private const double DefaultPageHeight = 1056;
        private const double NoteGap = 6;
        private const double ColumnGap = 28;           // ~0.75cm gutter between columns

        /// <summary>Resolved page/column geometry for one layout region.</summary>
        private sealed class LayoutSpec
        {
            public required double Width;
            public required double Height;
            public required Thickness Pad;
            public int Columns = 1;
            public bool ColumnRule;

            public double ContentWidth => Width - Pad.Left - Pad.Right;
            /// <summary>Width used for line measurement (column width when in columns).</summary>
            public double MeasureWidth => Columns <= 1 ? ContentWidth
                : (ContentWidth - (Columns - 1) * ColumnGap) / Columns;

            /// <summary>Padding that carves column <paramref name="slot"/> out of the full page.</summary>
            public Thickness ColumnPadding(int slot)
            {
                if (Columns <= 1) return Pad;
                var cw = MeasureWidth;
                var left = Pad.Left + slot * (cw + ColumnGap);
                var right = Width - Pad.Left - slot * (cw + ColumnGap) - cw;
                return new Thickness(left, Pad.Top, right, Pad.Bottom);
            }
        }

        public static List<PageModel> Paginate(
            FlowDocument document, string? header = null, string? footer = null,
            DocumentMetadata? meta = null)
        {
            FootnoteService.Renumber(document);

            var docW = document.PageWidth > 0 ? document.PageWidth : DefaultPageWidth;
            var docH = document.PageHeight > 0 ? document.PageHeight : DefaultPageHeight;
            var docPad = document.PagePadding;
            var records = meta?.Sections;

            LayoutSpec DocSpec() => new()
            {
                Width = docW, Height = docH, Pad = docPad,
                Columns = Math.Clamp(meta?.Columns ?? 1, 1, 8),
                ColumnRule = meta?.ColumnRule ?? false,
            };

            LayoutSpec? SpecFor(int recordIndex)
            {
                if (records is null || recordIndex < 1 || recordIndex > records.Count) return null;
                var r = records[recordIndex - 1];
                return new LayoutSpec
                {
                    Width = r.PageWidth is > 0 ? r.PageWidth.Value : docW,
                    Height = r.PageHeight is > 0 ? r.PageHeight.Value : docH,
                    Pad = new Thickness(
                        r.MarginLeft ?? docPad.Left, r.MarginTop ?? docPad.Top,
                        r.MarginRight ?? docPad.Right, r.MarginBottom ?? docPad.Bottom),
                    Columns = Math.Clamp(r.Columns, 1, 8),
                    ColumnRule = r.ColumnRule,
                };
            }

            var docSpec = DocSpec();

            // Measure the document once per distinct text width needed.
            var widths = new SortedSet<double> { docSpec.MeasureWidth };
            if (records is not null)
                foreach (var r in records)
                {
                    var s = SpecFor(records.IndexOf(r) + 1);
                    if (s is not null) widths.Add(s.MeasureWidth);
                }
            var measuredByWidth = new Dictionary<double, MeasuredDocument>();
            foreach (var w in widths)
                measuredByWidth[w] = DocumentMeasurer.Measure(document, w);

            MeasuredDocument MeasureFor(double w)
            {
                if (measuredByWidth.TryGetValue(w, out var m)) return m;
                var key = measuredByWidth.Keys.MinBy(k => Math.Abs(k - w));
                return measuredByWidth[key];
            }

            var notesCache = new Dictionary<double, Dictionary<int, NoteMeasure>>();
            Dictionary<int, NoteMeasure> NotesFor(double w)
            {
                if (!notesCache.TryGetValue(w, out var notes))
                    notesCache[w] = notes = NoteMeasures(document, MeasureFor(w));
                return notes;
            }

            var numbers = NoteNumbers(document);

            // Iterate: reservations depend on which page each marker lands,
            // which depends on reservations. Converges quickly in practice.
            var reservations = new Dictionary<int, double>();
            List<PageModel> pages = new();
            for (var iter = 0; iter < 3; iter++)
            {
                pages = PaginateCore(document, MeasureFor, SpecFor, docSpec,
                    records, i => reservations.TryGetValue(i, out var r) ? r : 0);
                var next = ComputeReservations(pages, NotesFor);
                if (SameReservations(reservations, next)) break;
                reservations = next;
            }

            AttachFootnotes(pages, NotesFor, numbers);
            foreach (var page in pages)
            {
                page.Header = header;
                page.Footer = footer;
            }
            return pages;
        }

        // ---------- core flow ----------

        private static List<PageModel> PaginateCore(
            FlowDocument document,
            Func<double, MeasuredDocument> measureFor,
            Func<int, LayoutSpec?> specFor,
            LayoutSpec docSpec,
            IReadOnlyList<SectionRecord>? records,
            Func<int, double> reservedHeight)
        {
            var pages = new List<PageModel>();
            var spec = docSpec;
            var colSlot = 0;
            var sheetCount = 0;
            int? pendingParity = null; // 1 = want odd sheet number, 0 = want even
            PageModel? page = null;
            var y = 0.0;

            PageModel NewPage()
            {
                // Odd/even section start: emit a blank sheet first if the next
                // sheet's parity doesn't match (sheetId 0 = page 1 = odd).
                if (pendingParity is { } want)
                {
                    pendingParity = null;
                    if ((sheetCount % 2 == 0) != (want == 1))
                    {
                        pages.Add(new PageModel
                        {
                            Index = pages.Count,
                            Size = new Size(spec.Width, spec.Height),
                            Padding = spec.Pad,
                            SheetPadding = spec.Pad,
                            SheetId = sheetCount++,
                            ColumnIndex = 0,
                            SheetColumns = 1,
                        });
                    }
                }

                Thickness pad;
                int cols, colIdx, sheetId;
                if (spec.Columns > 1)
                {
                    pad = spec.ColumnPadding(colSlot);
                    cols = spec.Columns;
                    colIdx = colSlot;
                    sheetId = sheetCount;
                    colSlot++;
                    if (colSlot >= spec.Columns) { colSlot = 0; sheetCount++; }
                }
                else
                {
                    pad = spec.Pad;
                    cols = 1;
                    colIdx = 0;
                    sheetId = sheetCount;
                    sheetCount++;
                }
                var p = new PageModel
                {
                    Index = pages.Count,
                    Size = new Size(spec.Width, spec.Height),
                    Padding = pad,
                    SheetPadding = spec.Pad,
                    SheetId = sheetId,
                    ColumnIndex = colIdx,
                    SheetColumns = cols,
                    DrawColumnRule = spec.ColumnRule && cols > 1 && colIdx < cols - 1,
                };
                pages.Add(p);
                return p;
            }

            bool PageHasContent(PageModel? p) =>
                p is not null && (p.Lines.Count > 0 || p.Tables.Count > 0 || p.UiBlocks.Count > 0);

            var flowBlocks = BlockTree.FlowBlocks(document).ToList();
            Paragraph? prevFlowPara = null;
            var prevSpaceAfter = 0.0;
            for (var fbi = 0; fbi < flowBlocks.Count; fbi++)
            {
                var block = flowBlocks[fbi];
                // Section break marker: switch layout for subsequent content.
                if (block is Paragraph marker && EditorTags.GetSectionBreak(marker) is > 0 and var bi
                    && specFor(bi) is { } newSpec)
                {
                    var type = records is not null && bi - 1 < records.Count
                        ? records[bi - 1].BreakType : "nextPage";
                    // Zero-height anchor line so page-edit merge can relocate the marker.
                    page ??= NewPage();
                    page.Lines.Add(new LineModel
                    {
                        Paragraph = marker,
                        Top = y,
                        Height = 0,
                        StartOffset = 0,
                        Length = 0,
                        Baseline = 0,
                        IsLastInParagraph = true,
                    });
                    // All break types end the current page: the engine can't
                    // reflow mid-page, so "continuous" behaves like nextPage.
                    page = null;
                    y = 0;
                    spec = newSpec;
                    colSlot = 0;
                    sheetCount++;
                    prevFlowPara = null;
                    if (type is "evenPage" or "oddPage")
                        pendingParity = type == "oddPage" ? 1 : 0;
                    continue;
                }

                // Tables are atomic: they move whole to the next page/column
                // rather than split (a table taller than a page overflows — rare).
                // Atomic UI blocks (code listings, directory trees): never split,
                // which also satisfies keep-together — they move whole to the
                // next page/column like tables.
                if (block is BlockUIContainer buc)
                {
                    var height = buc.Child switch
                    {
                        Controls.CodeBlockControl c => c.EstimatedHeight,
                        Controls.DirectoryTreeControl t => t.EstimatedHeight,
                        _ => 120.0,
                    };
                    height = Math.Min(height, spec.Height > 0 ? spec.Height * 0.9 : height);
                    if (PageHasContent(page) &&
                        y + height > page!.ContentHeight - reservedHeight(page.Index))
                    {
                        page = null;
                        y = 0;
                    }
                    page ??= NewPage();
                    page.UiBlocks.Add(new UiBlockPlacement { Container = buc, Top = y, Height = height });
                    y += height + 6;
                    prevFlowPara = null;
                    continue;
                }

                if (block is Table table)
                {
                    var tm = measureFor(spec.MeasureWidth).ByTable.TryGetValue(table, out var t)
                        ? t : null;
                    if (tm is null) continue;
                    if (PageHasContent(page) &&
                        y + tm.Height > page!.ContentHeight - reservedHeight(page.Index))
                    {
                        page = null;
                        y = 0;
                    }
                    page ??= NewPage();
                    page.Tables.Add(new TablePlacement { Table = table, Top = y, Height = tm.Height });
                    y += tm.Height;
                    prevFlowPara = null;
                    continue;
                }

                if (block is not Paragraph para) continue;

                // Footnote paragraphs render in the page-bottom area, not the body flow.
                // (Endnote paragraphs stay in the flow — they collect at the document end.)
                if (EditorTags.GetStyleKey(para) == FootnoteService.FootnoteStyleKey) continue;
                var measured = measureFor(spec.MeasureWidth);
                if (!measured.ByParagraph.TryGetValue(para, out var pm)) continue;

                // Space before: suppressed at the top of a fresh page.
                // NaN (auto) resolves through the paragraph style.
                var spaceBefore = ParagraphMetrics.SpacingBefore(para);
                if (spaceBefore > 0 && PageHasContent(page))
                {
                    // Contextual spacing: same-style neighbours don't stack
                    // before+after — the gap is the larger of the two, not
                    // the sum. prevSpaceAfter is already in y, so only the
                    // excess of spaceBefore over it is added.
                    if (prevFlowPara is not null &&
                        EditorTags.GetStyleKey(prevFlowPara) == EditorTags.GetStyleKey(para) &&
                        (EditorTags.GetContextualSpacing(para) ||
                         EditorTags.GetContextualSpacing(prevFlowPara)))
                        spaceBefore = Math.Max(0, spaceBefore - prevSpaceAfter);
                    y += spaceBefore;
                }

                var pmLines = pm.Lines;
                var widowOrphan = EditorTags.GetWidowOrphan(para);
                var para_fits_one_page = pmLines.Count > 0 &&
                    pmLines.Sum(l => l.Height) <= (page?.ContentHeight ?? double.MaxValue);

                // Page break before: always start this paragraph on a fresh page.
                if (EditorTags.GetPageBreakBefore(para) && PageHasContent(page))
                {
                    page = null;
                    y = 0;
                    colSlot = 0;
                }

                // Keep lines together: if the whole paragraph can't fit in the
                // remaining space, move it entirely to the next page/column.
                if (EditorTags.GetKeepLinesTogether(para) && PageHasContent(page) &&
                    y + pmLines.Sum(l => l.Height) > page!.ContentHeight - reservedHeight(page.Index))
                {
                    page = null;
                    y = 0;
                    colSlot = 0;
                }

                // Keep with next: this paragraph can't be the last content on a
                // page — the following paragraph's first line must also fit,
                // otherwise the whole paragraph moves to the next page.
                if (EditorTags.GetKeepWithNext(para) && PageHasContent(page))
                {
                    for (var ni = fbi + 1; ni < flowBlocks.Count; ni++)
                    {
                        var nb = flowBlocks[ni];
                        if (nb is not Paragraph np) break;
                        if (EditorTags.GetSectionBreak(np) > 0) continue;
                        if (EditorTags.GetStyleKey(np) == FootnoteService.FootnoteStyleKey) continue;
                        if (!measureFor(spec.MeasureWidth).ByParagraph.TryGetValue(np, out var npm)
                            || npm.Lines.Count == 0) continue;
                        var need = npm.Lines[0].Height + ParagraphMetrics.SpacingBefore(np);
                        if (y + need > page!.ContentHeight - reservedHeight(page.Index))
                        {
                            page = null;
                            y = 0;
                            colSlot = 0;
                        }
                        break;
                    }
                }

                for (var i = 0; i < pmLines.Count; i++)
                {
                    var ml = pmLines[i];
                    var lineHeight = ml.Height;
                    if (PageHasContent(page) &&
                        y + lineHeight > page!.ContentHeight - reservedHeight(page.Index))
                    {
                        // Widow/orphan control: a page break mid-paragraph must not
                        // strand a single line — neither the last line alone at the
                        // bottom (orphan) nor the first line alone at the top (widow).
                        // Fix: pull this paragraph's already-placed lines off the page
                        // and restart the whole paragraph on a fresh page.
                        var placed = i;
                        var remaining = pmLines.Count - i;
                        if (widowOrphan && para_fits_one_page && pmLines.Count > 2 &&
                            (placed == 1 || remaining == 1) &&
                            page!.Lines.Count > 0 &&
                            ReferenceEquals(page.Lines[^1].Paragraph, para))
                        {
                            while (page.Lines.Count > 0 &&
                                   ReferenceEquals(page.Lines[^1].Paragraph, para))
                                page.Lines.RemoveAt(page.Lines.Count - 1);
                            page = null;
                            y = 0;
                            i = -1;
                            continue;
                        }
                        page = null; // break to a new page/column
                        y = 0;
                    }
                    page ??= NewPage();

                    var model = new LineModel
                    {
                        Paragraph = para,
                        Top = y,
                        Height = lineHeight,
                        StartOffset = ml.StartOffset,
                        Length = ml.Length,
                        Baseline = ml.GlyphExtent * 0.8,
                        IsLastInParagraph = i == pm.Lines.Count - 1,
                    };
                    foreach (var m in pm.Markers)
                        if (m.Offset >= ml.StartOffset && m.Offset < ml.StartOffset + Math.Max(ml.Length, 1))
                            model.Markers.Add(m);
                    foreach (var s in pm.Scripts)
                        if (s.Span.Start < ml.StartOffset + Math.Max(ml.Length, 1) &&
                            s.Span.Start + s.Span.Length > ml.StartOffset)
                            model.Scripts.Add(s);
                    page.Lines.Add(model);
                    y += lineHeight;
                }

                var spaceAfter = ParagraphMetrics.SpacingAfter(para);
                if (spaceAfter > 0) y += spaceAfter;
                prevFlowPara = para;
                prevSpaceAfter = spaceAfter;
            }

            page ??= NewPage(); // empty document still gets one page
            return pages;
        }

        // ---------- footnotes ----------

        private sealed class NoteMeasure
        {
            public required int Id;
            public required Paragraph Paragraph;
            public required ParagraphMeasure Measure;
            public double Height;
        }

        private static Dictionary<int, NoteMeasure> NoteMeasures(
            FlowDocument document, MeasuredDocument measured)
        {
            var notes = new Dictionary<int, NoteMeasure>();
            foreach (var p in BlockTree.AllParagraphs(document))
            {
                var id = EditorTags.GetFootnoteId(p);
                if (id == 0 || !FootnoteService.IsNoteParagraph(p) || notes.ContainsKey(id)) continue;
                if (!measured.ByParagraph.TryGetValue(p, out var pm)) continue;
                var height = pm.Lines.Sum(l => l.Height) + 2;
                notes[id] = new NoteMeasure { Id = id, Paragraph = p, Measure = pm, Height = height };
            }
            return notes;
        }

        private static Dictionary<int, int> NoteNumbers(FlowDocument document)
        {
            var map = new Dictionary<int, int>();
            var n = 0;
            foreach (var f in FootnoteService.Collect(document))
                map[f.Id] = ++n;
            return map;
        }

        /// <summary>Marker ids present on each page, in first-appearance order.</summary>
        private static List<int> PageMarkerIds(PageModel page)
        {
            var ids = new List<int>();
            var seen = new HashSet<int>();
            foreach (var line in page.Lines)
                foreach (var m in line.Markers)
                    if (seen.Add(m.Id)) ids.Add(m.Id);
            return ids;
        }

        private static Dictionary<int, double> ComputeReservations(
            List<PageModel> pages, Func<double, Dictionary<int, NoteMeasure>> notesFor)
        {
            var map = new Dictionary<int, double>();
            foreach (var page in pages)
            {
                var notes = notesFor(page.ContentWidth);
                var h = 0.0;
                var any = false;
                foreach (var id in PageMarkerIds(page))
                    if (notes.TryGetValue(id, out var note)) { h += note.Height; any = true; }
                if (any) map[page.Index] = h + NoteGap;
            }
            return map;
        }

        private static bool SameReservations(Dictionary<int, double> a, Dictionary<int, double> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var (k, v) in a)
                if (!b.TryGetValue(k, out var bv) || Math.Abs(bv - v) > 0.5) return false;
            return true;
        }

        private static void AttachFootnotes(
            List<PageModel> pages,
            Func<double, Dictionary<int, NoteMeasure>> notesFor,
            Dictionary<int, int> numbers)
        {
            foreach (var page in pages)
            {
                var notes = notesFor(page.ContentWidth);
                var ids = PageMarkerIds(page);
                if (ids.Count == 0) continue;

                var total = ids.Where(notes.ContainsKey).Sum(id => notes[id].Height) + NoteGap;
                if (total <= 0) continue;

                var y = page.ContentHeight - total;
                page.FootnoteAreaHeight = total;
                foreach (var id in ids)
                {
                    if (!notes.TryGetValue(id, out var note)) continue;
                    var placement = new FootnotePlacement
                    {
                        Id = id,
                        Number = numbers.TryGetValue(id, out var num) ? num : id,
                        Top = y,
                        Height = note.Height,
                        Lines = new List<LineModel>(),
                    };
                    foreach (var ml in note.Measure.Lines)
                    {
                        var lm = new LineModel
                        {
                            Paragraph = note.Paragraph,
                            Top = y,
                            Height = ml.Height,
                            StartOffset = ml.StartOffset,
                            Length = ml.Length,
                            Baseline = ml.GlyphExtent * 0.8,
                            IsLastInParagraph = false,
                        };
                        placement.Lines.Add(lm);
                        y += ml.Height;
                    }
                    page.Footnotes.Add(placement);
                    y += 2;
                }
            }
        }
    }
}
