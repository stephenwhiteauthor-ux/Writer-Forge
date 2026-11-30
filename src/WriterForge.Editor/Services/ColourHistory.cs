namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Session-scoped history of recently picked colours, shown in the
    /// ribbon colour menus (Word's "Recent Colours" section).
    /// </summary>
    public static class ColourHistory
    {
        private const int MaxItems = 10;
        private static readonly List<string> _items = new();

        public static IReadOnlyList<string> Items => _items;

        /// <summary>Record a picked colour (most-recent first, deduplicated).</summary>
        public static void Record(string hex)
        {
            _items.RemoveAll(h => string.Equals(h, hex, StringComparison.OrdinalIgnoreCase));
            _items.Insert(0, hex);
            if (_items.Count > MaxItems) _items.RemoveRange(MaxItems, _items.Count - MaxItems);
        }
    }
}
