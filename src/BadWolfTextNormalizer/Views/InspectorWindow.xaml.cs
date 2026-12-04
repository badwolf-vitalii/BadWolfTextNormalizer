using BadWolfTextNormalizer.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Data;
using BadWolfTextNormalizer.Core;

namespace BadWolfTextNormalizer.Views;

public partial class InspectorWindow : Window
{
    public CharacterFinding? SelectedFinding { get; private set; }
    private readonly IReadOnlyList<CharacterFinding> findings;
    public InspectorWindow(IReadOnlyList<CharacterFinding> findings)
    {
        this.findings = findings;
        InitializeComponent();
        ThemeService.TrackWindow(this);
        FindingsGrid.ItemsSource = findings;
    }
    private void OnFilterChanged(object sender, TextChangedEventArgs e)
    {
        if (FindingsGrid is null || Filter is null) return;
        string value = Filter.Text.Trim();
        var view = CollectionViewSource.GetDefaultView(findings);
        view.Filter = item => item is CharacterFinding f &&
            $"{f.Character} {f.Name} {f.CodePoint} {f.Category} {f.Action}".Contains(value, StringComparison.OrdinalIgnoreCase);
    }
    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            var rows = FindingsGrid.Items.Cast<CharacterFinding>().Select(f =>
                $"{f.Character}\t{f.CodePoint}\t{f.Name}\t{f.Category}\t{f.Count}\t{f.Position}\t{f.Action}\t{f.Replacement}");
            Clipboard.SetText("Character\tCode point\tName\tCategory\tCount\tFirst position\tAction\tReplacement\n" + string.Join("\n", rows));
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Clipboard", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void OnGoTo(object sender, RoutedEventArgs e)
    {
        if (FindingsGrid.SelectedItem is CharacterFinding f) { SelectedFinding = f; DialogResult = true; }
    }
    private void OnDoubleClick(object sender, MouseButtonEventArgs e) => OnGoTo(sender, e);
}
