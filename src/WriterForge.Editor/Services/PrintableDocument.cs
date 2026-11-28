using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using WriterForge.Editor.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Wraps a FlowDocument's paginated output in a FixedDocument, adding
    /// running header/footer text and page numbers in the margin areas.
    /// Used for printing and print preview.
    /// </summary>
    public static class PrintableDocument
    {
        private const double HeaderHeight = 22;
        private const double FooterHeight = 22;

        public static FixedDocument Compose(FlowDocument source, DocumentMetadata? meta)
        {
            var paginator = ((IDocumentPaginatorSource)source).DocumentPaginator;
            var fixedDocument = new FixedDocument();

            for (var i = 0; i < paginator.PageCount; i++)
            {
                var page = paginator.GetPage(i);
                var fixedPage = new FixedPage
                {
                    Width = page.Size.Width,
                    Height = page.Size.Height,
                };

                var view = new DocumentPageView
                {
                    DocumentPaginator = paginator,
                    PageNumber = i,
                    Width = page.Size.Width,
                    Height = page.Size.Height,
                };
                fixedPage.Children.Add(view);

                var marginLeft = source.PagePadding.Left;
                var marginRight = page.Size.Width - source.PagePadding.Right;
                var contentWidth = marginRight - marginLeft;

                var slot = SlotFor(i, meta);
                var header = SlotText(meta, slot, header: true);
                var footer = SlotText(meta, slot, header: false);
                var pageNumPos = meta?.PageNumberPosition;
                var isFirst = i == 0 && meta?.DifferentFirstPage == true;

                if (!string.IsNullOrWhiteSpace(header) || IsTop(pageNumPos))
                {
                    var headerText = !string.IsNullOrWhiteSpace(header) && IsTop(pageNumPos)
                        ? $"{header}    {PageNumbers.Format(i + 1, meta?.PageNumberFormat ?? "decimal")}"
                        : header ?? PageNumbers.Format(i + 1, meta?.PageNumberFormat ?? "decimal");
                    fixedPage.Children.Add(new TextBlock
                    {
                        Text = headerText,
                        FontSize = 10,
                        Foreground = Brushes.Gray,
                        TextAlignment = AlignOf(pageNumPos),
                        Width = contentWidth,
                        Margin = new Thickness(marginLeft, 4, 0, 0),
                    });
                }

                var footerText = BuildFooterText(footer, i + 1, paginator.PageCount, pageNumPos, meta?.PageNumberFormat, isFirst);
                if (footerText is not null)
                {
                    fixedPage.Children.Add(new TextBlock
                    {
                        Text = footerText,
                        FontSize = 10,
                        Foreground = Brushes.Gray,
                        TextAlignment = AlignOf(pageNumPos),
                        Width = contentWidth,
                        Margin = new Thickness(marginLeft, page.Size.Height - FooterHeight - source.PagePadding.Bottom + 4, 0, 0),
                    });
                }

                var pageContent = new PageContent { Child = fixedPage };
                fixedDocument.Pages.Add(pageContent);
            }

            return fixedDocument;
        }

        private static string SlotFor(int index, DocumentMetadata? meta)
        {
            if (meta is null) return "odd";
            if (index == 0 && meta.DifferentFirstPage) return "first";
            if (index % 2 == 1 && meta.DifferentOddEven) return "even";
            return "odd";
        }

        private static string? SlotText(DocumentMetadata? meta, string slot, bool header)
        {
            if (meta is null) return null;
            return header ? slot switch
            {
                "even" => meta.HeaderEven ?? meta.Header,
                "first" => meta.HeaderFirst ?? meta.Header,
                _ => meta.Header,
            } : slot switch
            {
                "even" => meta.FooterEven ?? meta.Footer,
                "first" => meta.FooterFirst ?? meta.Footer,
                _ => meta.Footer,
            };
        }

        private static string? BuildFooterText(string? footer, int pageNum, int total, string? pos, string? format, bool isFirst)
        {
            var num = PageNumbers.Format(pageNum, format ?? "decimal");
            var legacy = footer is null ? $"Page {num} of {total}" : $"{footer}    —    Page {num} of {total}";
            return pos switch
            {
                null => legacy,
                "top-left" or "top-center" or "top-right" => null, // number lives in the header
                "bottom-left" or "bottom-right" or "bottom-center" =>
                    isFirst ? footer : num,
                _ => legacy,
            };
        }

        private static bool IsTop(string? pos) =>
            pos is "top-left" or "top-center" or "top-right";

        private static TextAlignment AlignOf(string? pos) => pos switch
        {
            "top-left" or "bottom-left" => TextAlignment.Left,
            "top-right" or "bottom-right" => TextAlignment.Right,
            _ => TextAlignment.Center,
        };
    }
}
