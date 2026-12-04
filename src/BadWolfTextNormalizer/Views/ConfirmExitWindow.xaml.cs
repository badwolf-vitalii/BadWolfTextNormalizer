using System.Windows;
using BadWolfTextNormalizer.Services;

namespace BadWolfTextNormalizer.Views;

public partial class ConfirmExitWindow : Window
{
    public bool CopyBeforeClosing { get; private set; }

    public ConfirmExitWindow()
    {
        InitializeComponent();
        ThemeService.TrackWindow(this);
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void OnCopyAndClose(object sender, RoutedEventArgs e)
    {
        CopyBeforeClosing = true;
        DialogResult = true;
    }

    private void OnDiscard(object sender, RoutedEventArgs e) => DialogResult = true;
}
