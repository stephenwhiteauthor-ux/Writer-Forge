using System.Collections.Generic;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Attached property recording which built-in paragraph style a paragraph
    /// uses ("Heading1", "Quote", ...). Set when a style is applied from the
    /// toolbar; read by the DOCX exporter/importer.
    /// </summary>
    public static class EditorTags
    {
        public static readonly DependencyProperty StyleKeyProperty =
            DependencyProperty.RegisterAttached(
                "StyleKey",
                typeof(string),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

        public static void SetStyleKey(DependencyObject element, string? value) =>
            element.SetValue(StyleKeyProperty, value);

        public static string? GetStyleKey(DependencyObject element) =>
            element.GetValue(StyleKeyProperty) as string;

        /// <summary>
        /// Attached property recording which character style a run uses
        /// ("Custom7", ...). Set when a character style is applied to a
        /// selection; read by the styles pane/inspector and docx export.
        /// </summary>
        public static readonly DependencyProperty CharacterStyleKeyProperty =
            DependencyProperty.RegisterAttached(
                "CharacterStyleKey",
                typeof(string),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

        public static void SetCharacterStyleKey(DependencyObject element, string? value) =>
            element.SetValue(CharacterStyleKeyProperty, value);

        public static string? GetCharacterStyleKey(DependencyObject element) =>
            element.GetValue(CharacterStyleKeyProperty) as string;

        /// <summary>Attached property recording which table style a Table uses.</summary>
        public static readonly DependencyProperty TableStyleKeyProperty =
            DependencyProperty.RegisterAttached(
                "TableStyleKey",
                typeof(string),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(null));

        public static void SetTableStyleKey(DependencyObject element, string? value) =>
            element.SetValue(TableStyleKeyProperty, value);

        public static string? GetTableStyleKey(DependencyObject element) =>
            element.GetValue(TableStyleKeyProperty) as string;

        /// <summary>Alternating-row shading flag for banded tables.</summary>
        public static readonly DependencyProperty TableBandedProperty =
            DependencyProperty.RegisterAttached(
                "TableBanded",
                typeof(bool),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetTableBanded(DependencyObject element, bool value) =>
            element.SetValue(TableBandedProperty, value);

        public static bool GetTableBanded(DependencyObject element) =>
            element.GetValue(TableBandedProperty) is true;

        /// <summary>
        /// Per-cell background snapshot taken before banding was applied, so
        /// toggling banding off restores the original shading. Stored as
        /// <see cref="Dictionary{TableCell, Brush}"/> on the Table.
        /// </summary>
        public static readonly DependencyProperty TableBandingOriginalsProperty =
            DependencyProperty.RegisterAttached(
                "TableBandingOriginals",
                typeof(object),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(null));

        public static void SetTableBandingOriginals(DependencyObject element, object? value) =>
            element.SetValue(TableBandingOriginalsProperty, value);

        public static object? GetTableBandingOriginals(DependencyObject element) =>
            element.GetValue(TableBandingOriginalsProperty);

        /// <summary>Attached property linking a footnote marker run or note paragraph to a footnote id.</summary>
        public static readonly DependencyProperty FootnoteIdProperty =
            DependencyProperty.RegisterAttached(
                "FootnoteId",
                typeof(int),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(0));

        public static void SetFootnoteId(DependencyObject element, int value) =>
            element.SetValue(FootnoteIdProperty, value);

        public static int GetFootnoteId(DependencyObject element) =>
            element.GetValue(FootnoteIdProperty) is int id ? id : 0;

        /// <summary>
        /// Attached property marking a page-view slice paragraph with the ordinal
        /// of its source paragraph (index into BlockTree.AllParagraphs order).
        /// Used to merge edited page slices back into the master document.
        /// </summary>
        public static readonly DependencyProperty SourceOrdinalProperty =
            DependencyProperty.RegisterAttached(
                "SourceOrdinal",
                typeof(int),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(-1));

        public static void SetSourceOrdinal(DependencyObject element, int value) =>
            element.SetValue(SourceOrdinalProperty, value);

        public static int GetSourceOrdinal(DependencyObject element) =>
            element.GetValue(SourceOrdinalProperty) is int id ? id : -1;

        /// <summary>
        /// Marks a paragraph as part of a generated table of contents:
        /// 1 = entry, 2 = title. Used by Update/Remove Table of Contents.
        /// </summary>
        public static readonly DependencyProperty TocEntryProperty =
            DependencyProperty.RegisterAttached(
                "TocEntry",
                typeof(int),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(0));

        public static void SetTocEntry(DependencyObject element, int value) =>
            element.SetValue(TocEntryProperty, value);

        public static int GetTocEntry(DependencyObject element) =>
            element.GetValue(TocEntryProperty) is int id ? id : 0;

        /// <summary>
        /// TOC level for a body paragraph that should appear in the TOC without
        /// a Heading style (0 = not included, 1–3 = level). Persisted per paragraph.
        /// </summary>
        public static readonly DependencyProperty TocLevelProperty =
            DependencyProperty.RegisterAttached(
                "TocLevel",
                typeof(int),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(0));

        public static void SetTocLevel(DependencyObject element, int value) =>
            element.SetValue(TocLevelProperty, value);

        public static int GetTocLevel(DependencyObject element) =>
            element.GetValue(TocLevelProperty) is int id ? id : 0;

        /// <summary>
        /// Marks a table as a drop-cap layout (letter cell + text cell) so the
        /// drop cap can be removed or detected later.
        /// </summary>
        public static readonly DependencyProperty DropCapProperty =
            DependencyProperty.RegisterAttached(
                "DropCap",
                typeof(bool),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetDropCap(DependencyObject element, bool value) =>
            element.SetValue(DropCapProperty, value);

        public static bool GetDropCap(DependencyObject element) =>
            element.GetValue(DropCapProperty) is true;

        /// <summary>
        /// Marks a paragraph as a section-break marker. Value = index into
        /// <c>DocumentMetadata.Sections</c> + 1 (0 = no break).
        /// </summary>
        public static readonly DependencyProperty SectionBreakProperty =
            DependencyProperty.RegisterAttached(
                "SectionBreak",
                typeof(int),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(0));

        public static void SetSectionBreak(DependencyObject element, int value) =>
            element.SetValue(SectionBreakProperty, value);

        public static int GetSectionBreak(DependencyObject element) =>
            element.GetValue(SectionBreakProperty) is int id ? id : 0;

        /// <summary>Widow/orphan control flag for the Paragraph dialog (default on).</summary>
        public static readonly DependencyProperty WidowOrphanProperty =
            DependencyProperty.RegisterAttached(
                "WidowOrphan", typeof(bool), typeof(EditorTags),
                new FrameworkPropertyMetadata(true));

        public static void SetWidowOrphan(DependencyObject element, bool value) =>
            element.SetValue(WidowOrphanProperty, value);

        public static bool GetWidowOrphan(DependencyObject element) =>
            element.GetValue(WidowOrphanProperty) is true;

        /// <summary>Suppress line numbers for this paragraph (legal documents).</summary>
        public static readonly DependencyProperty SuppressLineNumbersProperty =
            DependencyProperty.RegisterAttached(
                "SuppressLineNumbers", typeof(bool), typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetSuppressLineNumbers(DependencyObject element, bool value) =>
            element.SetValue(SuppressLineNumbersProperty, value);

        public static bool GetSuppressLineNumbers(DependencyObject element) =>
            element.GetValue(SuppressLineNumbersProperty) is true;

        /// <summary>Don't hyphenate flag for this paragraph.</summary>
        public static readonly DependencyProperty NoHyphenateProperty =
            DependencyProperty.RegisterAttached(
                "NoHyphenate", typeof(bool), typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetNoHyphenate(DependencyObject element, bool value) =>
            element.SetValue(NoHyphenateProperty, value);

        public static bool GetNoHyphenate(DependencyObject element) =>
            element.GetValue(NoHyphenateProperty) is true;

        /// <summary>
        /// Mirror indents: swap this paragraph's left/right margins on
        /// even-numbered pages (duplex/facing-page layout).
        /// </summary>
        public static readonly DependencyProperty MirrorIndentsProperty =
            DependencyProperty.RegisterAttached(
                "MirrorIndents", typeof(bool), typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetMirrorIndents(DependencyObject element, bool value) =>
            element.SetValue(MirrorIndentsProperty, value);

        public static bool GetMirrorIndents(DependencyObject element) =>
            element.GetValue(MirrorIndentsProperty) is true;

        /// <summary>
        /// Transient marker on page-slice copies whose margins were swapped for
        /// mirror indents — lets <see cref="PageMerger"/> restore the source
        /// margin on merge-back. Never copied by <see cref="DocumentCopier"/>.
        /// </summary>
        public static readonly DependencyProperty MarginMirroredProperty =
            DependencyProperty.RegisterAttached(
                "MarginMirrored", typeof(bool), typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetMarginMirrored(DependencyObject element, bool value) =>
            element.SetValue(MarginMirroredProperty, value);

        public static bool GetMarginMirrored(DependencyObject element) =>
            element.GetValue(MarginMirroredProperty) is true;

        /// <summary>
        /// Contextual spacing: don't stack space-before + space-after between
        /// adjacent paragraphs that share the same style — the gap becomes the
        /// larger of the two instead of the sum.
        /// </summary>
        public static readonly DependencyProperty ContextualSpacingProperty =
            DependencyProperty.RegisterAttached(
                "ContextualSpacing", typeof(bool), typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetContextualSpacing(DependencyObject element, bool value) =>
            element.SetValue(ContextualSpacingProperty, value);

        public static bool GetContextualSpacing(DependencyObject element) =>
            element.GetValue(ContextualSpacingProperty) is true;

        /// <summary>Keep this paragraph on the same page as the next one (headings).</summary>
        public static readonly DependencyProperty KeepWithNextProperty =
            DependencyProperty.RegisterAttached(
                "KeepWithNext", typeof(bool), typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetKeepWithNext(DependencyObject element, bool value) =>
            element.SetValue(KeepWithNextProperty, value);

        public static bool GetKeepWithNext(DependencyObject element) =>
            element.GetValue(KeepWithNextProperty) is true;

        /// <summary>Keep all lines of this paragraph together on one page.</summary>
        public static readonly DependencyProperty KeepLinesTogetherProperty =
            DependencyProperty.RegisterAttached(
                "KeepLinesTogether", typeof(bool), typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetKeepLinesTogether(DependencyObject element, bool value) =>
            element.SetValue(KeepLinesTogetherProperty, value);

        public static bool GetKeepLinesTogether(DependencyObject element) =>
            element.GetValue(KeepLinesTogetherProperty) is true;

        /// <summary>Force this paragraph to start on a new page.</summary>
        public static readonly DependencyProperty PageBreakBeforeProperty =
            DependencyProperty.RegisterAttached(
                "PageBreakBefore", typeof(bool), typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetPageBreakBefore(DependencyObject element, bool value) =>
            element.SetValue(PageBreakBeforeProperty, value);

        public static bool GetPageBreakBefore(DependencyObject element) =>
            element.GetValue(PageBreakBeforeProperty) is true;

        /// <summary>
        /// Line spacing rule: 0 = multiple (LineHeight is a factor of font size),
        /// 1 = at least, 2 = exactly (LineHeight is absolute DIPs).
        /// </summary>
        public static readonly DependencyProperty LineHeightRuleProperty =
            DependencyProperty.RegisterAttached(
                "LineHeightRule", typeof(int), typeof(EditorTags),
                new FrameworkPropertyMetadata(0));

        public static void SetLineHeightRule(DependencyObject element, int value) =>
            element.SetValue(LineHeightRuleProperty, value);

        public static int GetLineHeightRule(DependencyObject element) =>
            element.GetValue(LineHeightRuleProperty) is int i ? i : 0;

        /// <summary>
        /// Custom tab stops for this paragraph (Word's Tabs dialog). Stored as a
        /// <see cref="List{TabStop}"/>; always copied on set so callers can't
        /// alias the stored list.
        /// </summary>
        public static readonly DependencyProperty TabStopsProperty =
            DependencyProperty.RegisterAttached(
                "TabStops", typeof(List<TabStop>), typeof(EditorTags),
                new FrameworkPropertyMetadata(null));

        public static void SetTabStops(DependencyObject element, IEnumerable<TabStop>? stops) =>
            element.SetValue(TabStopsProperty,
                stops is null ? null : new List<TabStop>(stops));

        public static IReadOnlyList<TabStop>? GetTabStops(DependencyObject element) =>
            element.GetValue(TabStopsProperty) as List<TabStop>;

        // ---------- Embedded-object metadata (images today; tables/equations later) ----------

        /// <summary>
        /// Accessibility description for an embedded object — stored on the
        /// object's container (<see cref="InlineUIContainer"/> /
        /// <see cref="BlockUIContainer"/>). Empty/null = undescribed.
        /// </summary>
        public static readonly DependencyProperty ObjectAltTextProperty =
            DependencyProperty.RegisterAttached(
                "ObjectAltText",
                typeof(string),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(null));

        public static void SetObjectAltText(DependencyObject element, string? value) =>
            element.SetValue(ObjectAltTextProperty, value);

        public static string? GetObjectAltText(DependencyObject element) =>
            element.GetValue(ObjectAltTextProperty) as string;

        /// <summary>
        /// Marks an embedded object as decorative: screen readers skip it and
        /// any alt text is ignored. Default false.
        /// </summary>
        public static readonly DependencyProperty ObjectDecorativeProperty =
            DependencyProperty.RegisterAttached(
                "ObjectDecorative",
                typeof(bool),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(false));

        public static void SetObjectDecorative(DependencyObject element, bool value) =>
            element.SetValue(ObjectDecorativeProperty, value);

        public static bool GetObjectDecorative(DependencyObject element) =>
            element.GetValue(ObjectDecorativeProperty) is true;

        /// <summary>
        /// Stable identifier for an embedded object, used by object-anchored
        /// features (comments, captions, cross-references). Assigned lazily —
        /// null means "not yet identified".
        /// </summary>
        public static readonly DependencyProperty ObjectIdProperty =
            DependencyProperty.RegisterAttached(
                "ObjectId",
                typeof(string),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(null));

        public static void SetObjectId(DependencyObject element, string? value) =>
            element.SetValue(ObjectIdProperty, value);

        public static string? GetObjectId(DependencyObject element) =>
            element.GetValue(ObjectIdProperty) as string;

        /// <summary>Ensure the object has an id, assigning one when missing.</summary>
        public static string EnsureObjectId(DependencyObject element)
        {
            var id = GetObjectId(element);
            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString("N");
                SetObjectId(element, id);
            }
            return id;
        }

        /// <summary>Copy the object-metadata tags from one container to another.</summary>
        public static void CopyObjectMeta(DependencyObject src, DependencyObject dst)
        {
            SetObjectAltText(dst, GetObjectAltText(src));
            SetObjectDecorative(dst, GetObjectDecorative(src));
            var id = GetObjectId(src);
            if (id is not null) SetObjectId(dst, id);
        }

        /// <summary>
        /// Field kind for live reference fields ("cite" | "bibentry"), stored
        /// on a Run (in-text citation) or Paragraph (bibliography entry).
        /// The rendered text is regenerated from Metadata.Sources + style.
        /// </summary>
        public static readonly DependencyProperty FieldKindProperty =
            DependencyProperty.RegisterAttached(
                "FieldKind",
                typeof(string),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(null));

        public static void SetFieldKind(DependencyObject element, string? value) =>
            element.SetValue(FieldKindProperty, value);

        public static string? GetFieldKind(DependencyObject element) =>
            element.GetValue(FieldKindProperty) as string;

        /// <summary>Field argument — the source tag for cite/bibentry fields.</summary>
        public static readonly DependencyProperty FieldArgProperty =
            DependencyProperty.RegisterAttached(
                "FieldArg",
                typeof(string),
                typeof(EditorTags),
                new FrameworkPropertyMetadata(null));

        public static void SetFieldArg(DependencyObject element, string? value) =>
            element.SetValue(FieldArgProperty, value);

        public static string? GetFieldArg(DependencyObject element) =>
            element.GetValue(FieldArgProperty) as string;
    }

    /// <summary>Shared brushes/decoration helpers for spell and grammar proof underlines.</summary>
    internal static class ProofDecorations
    {
        public static readonly SolidColorBrush SpellBrush = CreateBrush(0xB0, 0x00, 0x00);
        public static readonly SolidColorBrush GrammarBrush = CreateBrush(0x1A, 0x66, 0xCC);

        private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public static bool IsProof(TextDecoration decoration, SolidColorBrush brush) =>
            decoration.Pen is not null && ReferenceEquals(decoration.Pen.Brush, brush);

        public static bool IsProof(TextDecoration decoration) =>
            IsProof(decoration, SpellBrush) || IsProof(decoration, GrammarBrush);
    }
}
