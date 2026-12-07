using System.Windows;
using System.Windows.Controls;

namespace WriterForge.Editor.Windows
{
    /// <summary>Print range picker: all pages, current page, selection, or a page range.</summary>
    public partial class PrintOptionsWindow : Window
    {
        private readonly int _pageCount;
        private readonly bool _hasSelection;

        public enum PrintRange { All, CurrentPage, Selection, Pages }

        public PrintRange Range { get; private set; } = PrintRange.All;
        public int FromPage { get; private set; } = 1;
        public int ToPage { get; private set; } = 1;

        public PrintOptionsWindow(int pageCount, bool hasSelection)
        {
            InitializeComponent();
            _pageCount = Math.Max(1, pageCount);
            _hasSelection = hasSelection;
            ToBox.Text = _pageCount.ToString();
            SelectionRadio.IsEnabled = hasSelection;
            InfoText.Text = $"Document has {_pageCount} page{(_pageCount == 1 ? "" : "s")}.";
        }

        private void Pages_TextChanged(object sender, TextChangedEventArgs e) => ValidatePages();

        private bool ValidatePages()
        {
            var fromOk = int.TryParse(FromBox.Text, out var from);
            var toOk = int.TryParse(ToBox.Text, out var to);
            var ok = fromOk && toOk && from >= 1 && to >= from && to <= _pageCount;
            if (ok)
            {
                FromPage = from;
                ToPage = to;
            }
            return ok;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (AllRadio.IsChecked == true) Range = PrintRange.All;
            else if (CurrentRadio.IsChecked == true) Range = PrintRange.CurrentPage;
            else if (SelectionRadio.IsChecked == true && _hasSelection) Range = PrintRange.Selection;
            else if (PagesRadio.IsChecked == true && ValidatePages()) Range = PrintRange.Pages;
            else return;
            DialogResult = true;
            Close();
        }
    }
}
