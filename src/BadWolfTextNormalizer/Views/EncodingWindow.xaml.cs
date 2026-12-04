using BadWolfTextNormalizer.Services;
using System.Windows;
using BadWolfTextNormalizer.Core;

namespace BadWolfTextNormalizer.Views;

public partial class EncodingWindow : Window
{
    public TextEncoding Selection => (TextEncoding)(Options.SelectedItem ?? TextEncoding.Utf8);
    public EncodingWindow(bool opening, TextEncoding selection)
    {
        InitializeComponent();
        ThemeService.TrackWindow(this);
        Options.ItemsSource = Enum.GetValues<TextEncoding>().Where(x => opening || x != TextEncoding.Auto);
        Options.SelectedItem = !opening && selection == TextEncoding.Auto ? TextEncoding.Utf8 : selection;
    }
    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
