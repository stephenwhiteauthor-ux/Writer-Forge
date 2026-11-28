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
    }

    /// <summary>
    /// In-memory clipboard history mirroring Word's Office Clipboard.
    /// Entries capture whatever the clipboard held right after a Copy/Cut.
    /// </summary>
    public static class OfficeClipboard
    {
        private const int MaxItems = 12;
        private const string RtfFormat = "Rich Text Format";

        public static List<OfficeClipboardItem> Items { get; } = new();

        /// <summary>Raised after the history changes (for menu refresh).</summary>
        public static event Action? Changed;

        /// <summary>Snapshot the current clipboard into the history (call after Copy/Cut).</summary>
        public static void Record()
        {
            string? rtf = null, text = null;
            try
            {
                if (Clipboard.ContainsData(RtfFormat))
                    rtf = Clipboard.GetData(RtfFormat) as string;
            }
            catch { /* clipboard busy */ }
            try
            {
                if (Clipboard.ContainsText())
                    text = Clipboard.GetText();
            }
            catch { /* clipboard busy */ }

            if (rtf is null && text is null) return;
            if (Items.Count > 0 && Items[0].Rtf == rtf && Items[0].Text == text) return;

            var preview = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (preview.Length > 60) preview = preview[..57] + "…";
            if (preview.Length == 0) preview = "(image or object)";

            Items.Insert(0, new OfficeClipboardItem { Preview = preview, Rtf = rtf, Text = text });
            while (Items.Count > MaxItems) Items.RemoveAt(Items.Count - 1);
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
                Clipboard.SetDataObject(data, true);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
