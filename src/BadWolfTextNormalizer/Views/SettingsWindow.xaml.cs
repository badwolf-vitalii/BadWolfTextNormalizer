using BadWolfTextNormalizer.Services;
using System.Windows;
using BadWolfTextNormalizer.Core;

namespace BadWolfTextNormalizer.Views;

public partial class SettingsWindow : Window
{
    private readonly NormalizationOptions original;
    public AppSettings Settings { get; }
    public Array Themes => Enum.GetValues<AppTheme>();
    public Array Forms => Enum.GetValues<UnicodeForm>();
    public Array LineEndings => Enum.GetValues<LineEndingMode>();
    public Array Indents => Enum.GetValues<IndentStyle>();
    public SettingsWindow(AppSettings settings)
    {
        Settings = settings;
        original = settings.Processing.Normalization with { };
        InitializeComponent();
        ThemeService.TrackWindow(this);
        DataContext = this;
    }
    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Settings.Processing.Normalization != original) Settings.Profile = NormalizationProfile.Custom;
        DialogResult = true;
    }
}
