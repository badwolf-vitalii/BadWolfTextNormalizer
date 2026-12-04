using System.Windows;
using Microsoft.Win32;
using BadWolfTextNormalizer.Core;

namespace BadWolfTextNormalizer.Services;

public sealed class ThemeService : IDisposable
{
    public AppTheme Current { get; private set; }
    public ThemeService()
    {
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    public void Apply(AppTheme theme)
    {
        Current = theme;
        bool dark = theme == AppTheme.Dark || theme == AppTheme.System &&
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        var dictionaries = System.Windows.Application.Current.Resources.MergedDictionaries;
        dictionaries[0] = new ResourceDictionary
        {
            Source = new Uri(dark ? "Themes/Dark.xaml" : "Themes/Light.xaml", UriKind.Relative)
        };
    }

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (Current == AppTheme.System)
            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() => Apply(Current)));
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
}
