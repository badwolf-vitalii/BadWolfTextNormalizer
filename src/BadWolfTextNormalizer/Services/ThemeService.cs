using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using BadWolfTextNormalizer.Core;

namespace BadWolfTextNormalizer.Services;

public sealed class ThemeService : IDisposable
{
    public AppTheme Current { get; private set; }
    public bool IsDark { get; private set; }
    private static bool darkChrome;
    private bool disposed;
    public event Action? Changed;

    public ThemeService() => SystemEvents.UserPreferenceChanged += OnPreferenceChanged;

    public void Apply(AppTheme theme)
    {
        if (disposed) return;
        Current = theme;
        IsDark = theme == AppTheme.Dark || theme == AppTheme.System &&
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        darkChrome = IsDark;
        var app = System.Windows.Application.Current;
        ReplacePalette(app.Resources);
        foreach (Window window in app.Windows.Cast<Window>().ToArray())
        {
            ReplacePalette(window.Resources);
            ApplyChrome(window);
        }
        Changed?.Invoke();
    }

    private void ReplacePalette(ResourceDictionary resources)
    {
        var dictionaries = resources.MergedDictionaries;
        var uri = new Uri($"pack://application:,,,/BadWolfTextNormalizer;component/Themes/{(IsDark ? "Dark" : "Light")}.xaml", UriKind.Absolute);
        var next = new ResourceDictionary { Source = uri };
        for (int i = dictionaries.Count - 1; i >= 0; i--)
        {
            string? source = dictionaries[i].Source?.OriginalString.Replace('\\', '/');
            if (source is null || (!source.EndsWith("Themes/Light.xaml", StringComparison.OrdinalIgnoreCase) &&
                !source.EndsWith("Themes/Dark.xaml", StringComparison.OrdinalIgnoreCase))) continue;
            dictionaries[i] = next;
            return;
        }
        dictionaries.Add(next);
    }

    public static void TrackWindow(Window window)
    {
        window.SourceInitialized += (_, _) => ApplyChrome(window);
        ApplyChrome(window);
    }

    private static void ApplyChrome(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)) return;
        int value = darkChrome ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, 20, ref value, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, 19, ref value, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (!disposed && Current == AppTheme.System)
            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() => Apply(Current)));
    }

    public void Dispose()
    {
        disposed = true;
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
    }
}
