namespace WriterForge.Editor.Documents
{
    /// <summary>How text aligns against a tab stop.</summary>
    public enum TabAlignment
    {
        Left = 0,
        Center = 1,
        Right = 2,
        Decimal = 3,
        Bar = 4,
    }

    /// <summary>Leader glyphs drawn between text and a tab stop.</summary>
    public enum TabLeader
    {
        None = 0,
        Dots = 1,
        Dashes = 2,
        Underline = 3,
    }

    /// <summary>
    /// A single tab stop on a paragraph. <see cref="Position"/> is measured in
    /// DIPs from the paragraph's left indent (Word measures from the left
    /// margin/indent edge).
    /// </summary>
    public sealed class TabStop : IEquatable<TabStop>
    {
        public double Position { get; set; }
        public TabAlignment Alignment { get; set; } = TabAlignment.Left;
        public TabLeader Leader { get; set; } = TabLeader.None;

        public TabStop() { }

        public TabStop(double position, TabAlignment alignment = TabAlignment.Left, TabLeader leader = TabLeader.None)
        {
            Position = position;
            Alignment = alignment;
            Leader = leader;
        }

        public TabStop Clone() => new(Position, Alignment, Leader);

        public bool Equals(TabStop? other) =>
            other is not null && Position == other.Position &&
            Alignment == other.Alignment && Leader == other.Leader;

        public override bool Equals(object? obj) => Equals(obj as TabStop);

        public override int GetHashCode() => HashCode.Combine(Position, Alignment, Leader);
    }
}
