using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>
    /// Block Authors manager (Developer tab): named authors for comments
    /// and tracked changes. The default author stamps new annotations.
    /// </summary>
    public partial class AuthorsWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly IReadOnlyList<string> _commentAuthors;

        /// <param name="commentAuthors">Authors already used in this document's comments.</param>
        public AuthorsWindow(AppSettings settings, IReadOnlyList<string> commentAuthors)
        {
            InitializeComponent();
            _settings = settings;
            _commentAuthors = commentAuthors;
            Reload();
        }

        private void Reload()
        {
            AuthorList.Items.Clear();
            foreach (var a in _settings.Authors)
                AuthorList.Items.Add(_settings.DefaultAuthor == a ? $"{a}  (default)" : a);
            foreach (var a in _commentAuthors.Where(c => !_settings.Authors.Contains(c, StringComparer.OrdinalIgnoreCase)).Distinct())
                AuthorList.Items.Add($"{a}  (in document)");
            if (AuthorList.Items.Count == 0)
                AuthorList.Items.Add("(no authors defined)");
        }

        private string? SelectedName()
        {
            var item = AuthorList.SelectedItem as string;
            if (item is null) return null;
            var name = item.Replace("  (default)", "").Replace("  (in document)", "").Trim();
            return name.StartsWith("(") ? null : name;
        }

        private void Add_Click(object sender, RoutedEventArgs e) => Add();

        private void NameBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { Add(); e.Handled = true; }
        }

        private void Add()
        {
            var name = NameBox.Text.Trim();
            if (name.Length == 0) return;
            if (!_settings.Authors.Contains(name, StringComparer.OrdinalIgnoreCase))
                _settings.Authors.Add(name);
            if (_settings.DefaultAuthor.Length == 0) _settings.DefaultAuthor = name;
            _settings.Save();
            NameBox.Clear();
            Reload();
        }

        private void AuthorList_DoubleClick(object sender, MouseButtonEventArgs e) => SetDefault();

        private void Default_Click(object sender, RoutedEventArgs e) => SetDefault();

        private void SetDefault()
        {
            var name = SelectedName();
            if (name is null) return;
            if (!_settings.Authors.Contains(name, StringComparer.OrdinalIgnoreCase))
                _settings.Authors.Add(name);
            _settings.DefaultAuthor = name;
            _settings.Save();
            Reload();
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            var name = SelectedName();
            if (name is null) return;
            _settings.Authors.RemoveAll(a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (_settings.DefaultAuthor == name) _settings.DefaultAuthor = "";
            _settings.Save();
            Reload();
        }
    }
}
