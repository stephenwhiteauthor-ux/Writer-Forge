using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Persists embedded images across save/load. RTF cannot carry
    /// InlineUIContainer/BlockUIContainer, so images are written as
    /// <see cref="ImageRecord"/>s: base64 PNG pixels (self-contained package)
    /// plus an anchor (paragraph ordinal + text offset, or a sibling paragraph
    /// for block images) and the object-metadata tags (alt text, decorative,
    /// id). Anchors use a private paragraph enumeration that includes table
    /// cells, so it is independent of BlockTree.AllParagraphs.
    /// </summary>
    internal static class ImageStore
    {
        /// <summary>All paragraphs in document order, including table cells.</summary>
        internal static List<Paragraph> AllParas(FlowDocument doc)
        {
            var list = new List<Paragraph>();
            void Walk(IEnumerable<Block> blocks)
            {
                foreach (var b in blocks)
                {
                    switch (b)
                    {
                        case Paragraph p: list.Add(p); break;
                        case Section s: Walk(s.Blocks); break;
                        case List l:
                            foreach (ListItem item in l.ListItems) Walk(item.Blocks);
                            break;
                        case Table t:
                            foreach (TableRowGroup g in t.RowGroups)
                            foreach (TableRow row in g.Rows)
                            foreach (TableCell cell in row.Cells)
                                Walk(cell.Blocks);
                            break;
                    }
                }
            }
            Walk(doc.Blocks);
            return list;
        }

        private static int InlineLen(Inline inline) => inline switch
        {
            Run r => r.Text.Length,
            LineBreak => 1,
            InlineUIContainer => 1,
            Hyperlink h => h.Inlines.Cast<Inline>().Sum(InlineLen),
            Span s => s.Inlines.Cast<Inline>().Sum(InlineLen),
            _ => 0,
        };

        private static System.Windows.Controls.Image? ImageOf(UIElement? child) => child switch
        {
            System.Windows.Controls.Image img => img,
            System.Windows.Controls.Border { Child: System.Windows.Controls.Image img } => img,
            _ => null,
        };

        /// <summary>Encode a BitmapSource as PNG bytes (null when not encodable).</summary>
        internal static byte[]? PngBytes(BitmapSource? src)
        {
            if (src is null) return null;
            try
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(src));
                using var ms = new MemoryStream();
                enc.Save(ms);
                return ms.ToArray();
            }
            catch { return null; }
        }

        private static string? EncodePng(BitmapSource? src) =>
            PngBytes(src) is { } bytes ? Convert.ToBase64String(bytes) : null;

        private static BitmapImage? DecodePng(string? b64)
        {
            if (string.IsNullOrEmpty(b64)) return null;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = new MemoryStream(Convert.FromBase64String(b64));
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        private static ImageRecord MakeRecord(
            System.Windows.Controls.Image img, DependencyObject unit,
            int paraIndex, int textOffset, bool isBlock, bool before)
        {
            var rec = new ImageRecord
            {
                ParaIndex = paraIndex,
                TextOffset = textOffset,
                IsBlock = isBlock,
                Png = EncodePng(img.Source as BitmapSource),
                AltText = EditorTags.GetObjectAltText(unit),
                Decorative = EditorTags.GetObjectDecorative(unit),
                Id = EditorTags.EnsureObjectId(unit),
            };
            if (isBlock)
            {
                rec.BeforeAnchor = before;
                rec.Align = img.HorizontalAlignment switch
                {
                    HorizontalAlignment.Center => "center",
                    HorizontalAlignment.Right => "right",
                    _ => "left",
                };
            }
            if (!double.IsNaN(img.Width)) rec.Width = img.Width;
            if (!double.IsNaN(img.Height)) rec.Height = img.Height;
            if (double.IsFinite(img.MaxWidth)) rec.MaxWidth = img.MaxWidth;
            if (double.IsFinite(img.MaxHeight)) rec.MaxHeight = img.MaxHeight;
            rec.Stretch = img.Stretch.ToString();
            if (img.Source is BitmapImage bi && bi.UriSource is { } uri)
            {
                try { rec.SourcePath = uri.IsFile ? uri.LocalPath : uri.OriginalString; }
                catch { }
            }
            return rec;
        }

        /// <summary>Collect image records for saving.</summary>
        public static void Collect(FlowDocument document, DocumentMetadata metadata)
        {
            var paras = AllParas(document);
            var paraIndex = paras.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i);
            var images = new List<ImageRecord>();

            // Inline images: paragraph ordinal + text offset.
            foreach (var p in paras)
            {
                if (!paraIndex.TryGetValue(p, out var pi)) continue;
                var offset = 0;
                foreach (var inline in p.Inlines)
                {
                    if (inline is InlineUIContainer c && c.Child is System.Windows.Controls.Image img)
                    {
                        images.Add(MakeRecord(img, c, pi, offset, false, false));
                        offset += 1;
                    }
                    else if (inline is Hyperlink or Span)
                    {
                        // nested containers — measure recursively below
                        CollectInlineRecursive(inline, pi, ref offset, images);
                    }
                    else offset += InlineLen(inline);
                }
            }

            // Block images: anchored to a sibling paragraph (insert before/after).
            void WalkBlocks(IEnumerable<Block> blocks)
            {
                Paragraph? lastPara = null;
                var list = blocks.Cast<Block>().ToList();
                for (var i = 0; i < list.Count; i++)
                {
                    var b = list[i];
                    if (b is Paragraph p)
                    {
                        lastPara = p;
                    }
                    else if (b is BlockUIContainer buc && ImageOf(buc.Child) is { } img)
                    {
                        // Prefer the next paragraph sibling (insert before it);
                        // else the previous one (insert after it).
                        Paragraph? next = null;
                        for (var j = i + 1; j < list.Count && next is null; j++)
                            if (list[j] is Paragraph np) next = np;
                        if (next is not null && paraIndex.TryGetValue(next, out var ni))
                            images.Add(MakeRecord(img, buc, ni, 0, true, true));
                        else if (lastPara is not null && paraIndex.TryGetValue(lastPara, out var li))
                            images.Add(MakeRecord(img, buc, li, 0, true, false));
                        // no paragraph sibling at all — cannot anchor; skip
                    }

                    switch (b)
                    {
                        case Section s: WalkBlocks(s.Blocks); break;
                        case List l:
                            foreach (ListItem item in l.ListItems) WalkBlocks(item.Blocks);
                            break;
                        case Table t:
                            foreach (TableRowGroup g in t.RowGroups)
                            foreach (TableRow row in g.Rows)
                            foreach (TableCell cell in row.Cells)
                                WalkBlocks(cell.Blocks);
                            break;
                    }
                }
            }
            WalkBlocks(document.Blocks);

            metadata.Images = images.Count > 0 ? images : null;
        }

        private static void CollectInlineRecursive(
            Inline inline, int paraIndex, ref int offset,
            List<ImageRecord> images)
        {
            var children = inline switch
            {
                Hyperlink h => h.Inlines.Cast<Inline>(),
                Span s => s.Inlines.Cast<Inline>(),
                _ => Enumerable.Empty<Inline>(),
            };
            foreach (var child in children)
            {
                if (child is InlineUIContainer c && c.Child is System.Windows.Controls.Image img)
                {
                    images.Add(MakeRecord(img, c, paraIndex, offset, false, false));
                    offset += 1;
                }
                else if (child is Hyperlink or Span)
                    CollectInlineRecursive(child, paraIndex, ref offset, images);
                else offset += InlineLen(child);
            }
        }

        /// <summary>Re-create collected images on a freshly loaded document.</summary>
        public static void Apply(FlowDocument document, DocumentMetadata metadata)
        {
            if (metadata.Images is not { Count: > 0 } records) return;
            var paras = AllParas(document);

            // Inline records grouped by paragraph, ordered by offset.
            var inlineGroups = records.Where(r => !r.IsBlock && r.ParaIndex >= 0 && r.ParaIndex < paras.Count)
                .GroupBy(r => r.ParaIndex)
                .ToDictionary(g => g.Key, g => g.OrderBy(r => r.TextOffset).ToList());
            foreach (var (pi, group) in inlineGroups)
                ApplyInline(paras[pi], group);

            // Block records anchored to a sibling paragraph.
            foreach (var rec in records.Where(r => r.IsBlock))
            {
                var bmp = DecodePng(rec.Png);
                if (bmp is null) continue;
                var img = BuildImage(bmp, rec);
                var buc = new BlockUIContainer(WrapBlock(img, rec.Align));
                ApplyTags(buc, rec);

                if (rec.ParaIndex >= 0 && rec.ParaIndex < paras.Count)
                {
                    var anchor = paras[rec.ParaIndex];
                    var coll = ParentBlocks(anchor, document);
                    var idx = IndexOf(coll, anchor);
                    if (idx < 0) continue;
                    ((System.Collections.IList)coll).Insert(rec.BeforeAnchor ? idx : idx + 1, buc);
                }
                else
                {
                    ((System.Collections.IList)document.Blocks).Insert(0, buc);
                }
            }
        }

        private static void ApplyInline(Paragraph para, List<ImageRecord> group)
        {
            var pending = new Queue<ImageRecord>(group);
            var offset = 0;

            void FlushBefore(Inline? before, InlineCollection coll)
            {
                while (pending.Count > 0 && pending.Peek().TextOffset <= offset)
                {
                    var rec = pending.Dequeue();
                    // RTF round-trips InlineUIContainer>Image natively — when the
                    // loader already restored this image, tag it in place instead
                    // of inserting a duplicate.
                    if (before is InlineUIContainer bc &&
                        bc.Child is System.Windows.Controls.Image existing &&
                        rec.TextOffset == offset)
                    {
                        // The switch below counts this container's text unit.
                        ApplyTags(bc, rec);
                        ApplyLayout(existing, rec);
                        continue;
                    }
                    var bmp = DecodePng(rec.Png);
                    if (bmp is null) continue;
                    var c = new InlineUIContainer(BuildImage(bmp, rec));
                    ApplyTags(c, rec);
                    if (before is null) coll.Add(c); else coll.InsertBefore(before, c);
                    offset += 1; // the restored container occupies one text unit
                }
            }

            void Walk(InlineCollection coll)
            {
                foreach (var inline in coll.ToList())
                {
                    FlushBefore(inline, coll);
                    switch (inline)
                    {
                        case Run r: offset += r.Text.Length; break;
                        case LineBreak: offset += 1; break;
                        case InlineUIContainer: offset += 1; break;
                        case Hyperlink h: Walk(h.Inlines); break;
                        case Span s: Walk(s.Inlines); break;
                    }
                }
            }
            Walk(para.Inlines);
            // Anything left (image was the last inline) appends at paragraph end.
            FlushBefore(null, para.Inlines);
        }

        private static System.Windows.Controls.Image BuildImage(BitmapImage bmp, ImageRecord rec)
        {
            var img = new System.Windows.Controls.Image
            {
                Source = bmp,
            };
            if (rec.MaxWidth is { } mw) img.MaxWidth = mw;
            if (rec.MaxHeight is { } mh) img.MaxHeight = mh;
            if (Enum.TryParse<Stretch>(rec.Stretch, out var st)) img.Stretch = st;
            if (rec.Width is { } w) img.Width = w;
            if (rec.Height is { } h) img.Height = h;
            return img;
        }

        private static FrameworkElement WrapBlock(System.Windows.Controls.Image img, string? align)
        {
            img.HorizontalAlignment = align switch
            {
                "center" => HorizontalAlignment.Center,
                "right" => HorizontalAlignment.Right,
                _ => HorizontalAlignment.Left,
            };
            return new System.Windows.Controls.Border
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Child = img,
            };
        }

        /// <summary>Apply saved layout to an RTF-restored image (tags handled separately).</summary>
        private static void ApplyLayout(System.Windows.Controls.Image img, ImageRecord rec)
        {
            img.Width = rec.Width ?? double.NaN;
            img.Height = rec.Height ?? double.NaN;
            img.MaxWidth = rec.MaxWidth ?? double.PositiveInfinity;
            img.MaxHeight = rec.MaxHeight ?? double.PositiveInfinity;
            if (Enum.TryParse<Stretch>(rec.Stretch, out var st)) img.Stretch = st;
        }

        private static void ApplyTags(DependencyObject container, ImageRecord rec)
        {
            if (rec.AltText is not null) EditorTags.SetObjectAltText(container, rec.AltText);
            EditorTags.SetObjectDecorative(container, rec.Decorative);
            if (rec.Id is not null) EditorTags.SetObjectId(container, rec.Id);
        }

        /// <summary>The Blocks collection holding a paragraph (top-level fallback).</summary>
        private static BlockCollection ParentBlocks(Paragraph para, FlowDocument doc)
        {
            var coll = para.Parent switch
            {
                Section s => s.Blocks,
                TableCell tc => tc.Blocks,
                ListItem li => li.Blocks,
                _ => doc.Blocks,
            };
            return coll.Cast<Block>().Contains(para) ? coll : doc.Blocks;
        }

        private static int IndexOf(BlockCollection coll, Block block) =>
            ((System.Collections.IList)coll).IndexOf(block);
    }
}
