using System.Windows;

namespace WriterForge.Editor.Services
{
    /// <summary>One entry in the Office Clipboard history (last ~12 copies/cuts).</summary>
    public sealed class OfficeClipboardItem
    {
        /// <summary>Single-line preview for the menu.</summary>
        public string Preview { get; init; } = "";
        /// <summary>RTF payload when the source app supplied one.</summary>
        public string? Rtf { get; init; }
        /// <summary>Plain-text payload.</summary>
        public string? Text { get; init; }
        /// <summary>When the item was copied (local time).</summary>
        public DateTime Timestamp { get; init; }
        /// <summary>Application that produced the copy (e.g. "WriterForge").</summary>
        public string SourceApp { get; init; } = "";
        /// <summary>Display name of the source document (file name or "Untitled").</summary>
        public string? SourceDoc { get; init; }
        /// <summary>Full path of the source document, when saved.</summary>
        public string? SourcePath { get; init; }
        /// <summary>"Rich Text" | "Text" | "Object" — derived from captured formats.</summary>
        public string ContentType { get; init; } = "Text";

        /// <summary>One-line source summary for the clipboard pane.</summary>
        public string SourceLine =>
            $"{SourceDoc ?? "(no document)"} — {SourceApp} — {ContentType} — {Timestamp:HH:mm}";
    }

    /// <summary>
    /// Clipboard writes with retry — WPF throws CLIPBRD_E_CANT_CLOSE when
    /// another app briefly holds the clipboard open.
    /// </summary>
    public static class ClipboardWrites
    {
        public static void SetText(string text) => Retry(() => Clipboard.SetText(text));

        public static void SetDataObject(object data) => Retry(() => Clipboard.SetDataObject(data));

        public static void SetImage(System.Windows.Media.Imaging.BitmapSource image) =>
            Retry(() => Clipboard.SetImage(image));

        private static void Retry(Action set)
        {
            for (var i = 0; i < 10; i++)
            {
                try { set(); return; }
                catch (System.Runtime.InteropServices.COMException) when (i < 9)
                {
                    System.Threading.Thread.Sleep(50);
                }
            }
        }
    }

    /// <summary>
    /// In-memory clipboard history mirroring Word's Office Clipboard.
    /// Entries capture whatever the clipboard held right after a Copy/Cut,
    /// stamped with the source document known to the editor at that moment.
    /// </summary>
    public static class OfficeClipboard
    {
        private const int MaxItems = 12;
        private const string RtfFormat = "Rich Text Format";

        public static List<OfficeClipboardItem> Items { get; } = new();

        /// <summary>Raised after the history changes (for menu/pane refresh).</summary>
        public static event Action? Changed;

        /// <summary>
        /// Snapshot the current clipboard into the history (call after Copy/Cut).
        /// <paramref name="sourceDoc"/>/<paramref name="sourcePath"/> identify the
        /// document the copy came from; <paramref name="sourceApp"/> defaults to
        /// this application's name. <paramref name="previewFallback"/> supplies
        /// preview text when the clipboard's plain-text format isn't readable
        /// yet (WPF flushes clipboard formats asynchronously after Copy/Cut).
        /// </summary>
        public static void Record(string? sourceDoc = null, string? sourcePath = null,
            string sourceApp = "WriterForge", string? previewFallback = null)
        {
            string? rtf = null, text = null;
            try
            {
                // One snapshot keeps the format reads consistent — separate
                // Contains/Get calls can race the async clipboard flush.
                if (Clipboard.GetDataObject() is { } data)
                {
                    if (data.GetDataPresent(RtfFormat))
                        rtf = data.GetData(RtfFormat) as string;
                    if (data.GetDataPresent(DataFormats.UnicodeText))
                        text = data.GetData(DataFormats.UnicodeText) as string;
                    else if (data.GetDataPresent(DataFormats.Text))
                        text = data.GetData(DataFormats.Text) as string;
                }
            }
            catch { /* clipboard busy */ }

            if (rtf is null && text is null) return;
            if (Items.Count > 0 && Items[0].Rtf == rtf && Items[0].Text == text) return;

            var preview = (text ?? previewFallback ?? "")
                .Replace("\r", " ").Replace("\n", " ").Trim();
            if (preview.Length > 60) preview = preview[..57] + "…";
            if (preview.Length == 0) preview = "(image or object)";

            Items.Insert(0, new OfficeClipboardItem
            {
                Preview = preview,
                Rtf = rtf,
                Text = text,
                Timestamp = DateTime.Now,
                SourceApp = sourceApp,
                SourceDoc = sourceDoc,
                SourcePath = sourcePath,
                ContentType = rtf is not null ? "Rich Text" : text is not null || previewFallback is not null ? "Text" : "Object",
            });
            while (Items.Count > MaxItems) Items.RemoveAt(Items.Count - 1);
            Changed?.Invoke();
        }

        /// <summary>Remove one entry by index.</summary>
        public static void RemoveAt(int index)
        {
            if (index < 0 || index >= Items.Count) return;
            Items.RemoveAt(index);
            Changed?.Invoke();
        }

        /// <summary>Remove all entries.</summary>
        public static void Clear()
        {
            if (Items.Count == 0) return;
            Items.Clear();
            Changed?.Invoke();
        }

        /// <summary>Push an entry back onto the clipboard for pasting.</summary>
        public static bool Restore(OfficeClipboardItem item)
        {
            try
            {
                var data = new DataObject();
                var has = false;
                if (item.Rtf is not null) { data.SetData(RtfFormat, item.Rtf); has = true; }
                if (item.Text is not null) { data.SetData(DataFormats.UnicodeText, item.Text); has = true; }
                if (!has) return false;
                ClipboardWrites.SetDataObject(data);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
