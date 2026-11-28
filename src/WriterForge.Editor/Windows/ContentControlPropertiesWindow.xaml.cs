using System.Windows;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Windows
{
    /// <summary>Edit Title/Tag/List-items of the content control at the caret.</summary>
    public partial class ContentControlPropertiesWindow : Window
    {
        private readonly ControlProps _props;
        private readonly FrameworkElement _root;

        public ContentControlPropertiesWindow(FrameworkElement root, ControlProps props)
        {
            InitializeComponent();
            _root = root;
            _props = props;
            Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;

            KindText.Text = $"Type: {props.Kind}";
            TitleBox.Text = props.Title;
            TagBox.Text = props.Tag;
            ItemsBox.Text = props.Items;
            var isList = props.Kind is ControlKind.ComboBox or ControlKind.DropDown;
            ItemsPanel.Visibility = isList ? Visibility.Visible : Visibility.Collapsed;
            HintText.Text = isList
                ? "Combo Box lets users type their own value; Drop-Down List restricts them to the items above."
                : props.Kind is ControlKind.Picture
                    ? "Picture controls let the reader insert an image when filling in the form."
                    : "";
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            _props.Title = TitleBox.Text.Trim();
            _props.Tag = TagBox.Text.Trim();
            if (_props.Kind is ControlKind.ComboBox or ControlKind.DropDown)
                ContentControlService.SetItems(_root, ItemsBox.Text.Trim());
            DialogResult = true;
            Close();
        }
    }
}
