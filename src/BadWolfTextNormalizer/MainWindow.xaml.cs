using BadWolfTextNormalizer.Services;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using BadWolfTextNormalizer.Core;
using BadWolfTextNormalizer.ViewModels;
using BadWolfTextNormalizer.Views;

namespace BadWolfTextNormalizer;

public partial class MainWindow : Window
{
    private readonly MainViewModel vm;
    private bool closingPromptOpen;

    public MainWindow()
    {
        InitializeComponent();
        ThemeService.TrackWindow(this);
        vm = new MainViewModel();
        DataContext = vm;
        vm.SettingsRequested += ShowSettings;
        vm.InspectorRequested += ShowInspector;
        vm.OpenRequested += OpenFile;
        vm.SaveRequested += SaveFile;
        Width = vm.Settings.Width; Height = vm.Settings.Height;
        if (vm.Settings.Left is double left && vm.Settings.Top is double top &&
            left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80 &&
            top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80 &&
            left + Width > SystemParameters.VirtualScreenLeft + 80 &&
            top + Height > SystemParameters.VirtualScreenTop + 80)
        {
            Left = left; Top = top;
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        InputColumn.Width = new GridLength(vm.Settings.SplitRatio, GridUnitType.Star);
        OutputColumn.Width = new GridLength(1 - vm.Settings.SplitRatio, GridUnitType.Star);
        if (vm.Settings.Maximized) WindowState = WindowState.Maximized;
        Loaded += OnLoaded;
        DataObject.AddPastingHandler(InputEditor, OnEditorPaste);
        CommandManager.AddPreviewExecutedHandler(OutputEditor, OnOutputPreviewExecuted);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        InputEditor.Focus();
        await vm.LoadStartupClipboardAsync();
    }

    private void OnEditorPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (vm.Settings.ProcessOnPaste && e.DataObject.GetDataPresent(DataFormats.UnicodeText))
            Dispatcher.BeginInvoke(new Action(() => vm.ProcessCommand.Execute(null)), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void ShowSettings()
    {
        var dialog = new SettingsWindow(vm.Settings.Snapshot()) { Owner = this };
        if (dialog.ShowDialog() == true) vm.ReplaceSettings(dialog.Settings);
    }

    private async void ShowInspector()
    {
        var result = await vm.InspectAsync();
        if (result is null) return;
        var dialog = new InspectorWindow(result.Findings) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.SelectedFinding is CharacterFinding f)
        {
            InputEditor.Focus();
            InputEditor.Select(f.FirstOffset, f.Length);
            InputEditor.ScrollToLine(InputEditor.GetLineIndexFromCharacterIndex(f.FirstOffset));
        }
    }

    private async void OpenFile()
    {
        var picker = new OpenFileDialog
        {
            Filter = "Text files|*.txt;*.json;*.xml;*.log;*.csv;*.md;*.config|All files|*.*",
            InitialDirectory = Directory.Exists(vm.Settings.LastFolder) ? vm.Settings.LastFolder : "",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) == true) await OpenPath(picker.FileName);
    }

    private async Task OpenPath(string path)
    {
        var encoding = new EncodingWindow(true, TextEncoding.Auto) { Owner = this };
        if (encoding.ShowDialog() == true) await vm.OpenFileAsync(path, encoding.Selection);
    }

    private async void SaveFile()
    {
        var picker = new SaveFileDialog { Filter = "Text files|*.txt|JSON|*.json|XML|*.xml|All files|*.*",
            InitialDirectory = Directory.Exists(vm.Settings.LastFolder) ? vm.Settings.LastFolder : "", AddExtension = true };
        if (picker.ShowDialog(this) != true) return;
        var encoding = new EncodingWindow(false, vm.Settings.SaveEncoding) { Owner = this };
        if (encoding.ShowDialog() == true) await vm.SaveFileAsync(picker.FileName, encoding.Selection);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
        { e.Handled = true; await OpenPath(files[0]); }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape && modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            if (!e.IsRepeat) Close();
            return;
        }
        if (key == Key.C && modifiers == ModifierKeys.Control && TryCopyOutputWithoutSelection())
        {
            e.Handled = true;
            return;
        }
        var command = (key, modifiers) switch
        {
            (Key.Enter, ModifierKeys.Control) or (Key.F5, ModifierKeys.None) => vm.ProcessCommand,
            (Key.Enter, ModifierKeys.Control | ModifierKeys.Shift) => vm.ProcessCopyCommand,
            (Key.V, ModifierKeys.Control | ModifierKeys.Shift) => vm.PasteProcessCommand,
            (Key.C, ModifierKeys.Control | ModifierKeys.Shift) => vm.CopyOutputCommand,
            (Key.O, ModifierKeys.Control) => vm.OpenCommand,
            (Key.S, ModifierKeys.Control) => vm.SaveCommand,
            (Key.Delete, ModifierKeys.Control | ModifierKeys.Shift) => vm.ClearAllCommand,
            (Key.OemComma, ModifierKeys.Control) or (Key.F10, ModifierKeys.None) => vm.SettingsCommand,
            (Key.F6, ModifierKeys.None) => vm.InspectorCommand,
            _ => null
        };
        if (command is null) return;
        e.Handled = true;
        command.Execute(null);
    }

    private bool TryCopyOutputWithoutSelection()
    {
        if (InputEditor.SelectionLength != 0 || OutputEditor.SelectionLength != 0 ||
            string.IsNullOrWhiteSpace(vm.Output))
            return false;

        vm.CopyOutputCommand.Execute(null);
        return true;
    }

    private void OnOutputPreviewExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        // A complete selection copied by the native TextBox command (including its
        // context menu) counts as copying the current output. Partial selections
        // keep the standard WPF behavior and do not clear the exit warning.
        if (e.Command != ApplicationCommands.Copy || OutputEditor.SelectionLength == 0 ||
            OutputEditor.SelectionStart != 0 || OutputEditor.SelectionLength != OutputEditor.Text.Length)
            return;

        e.Handled = true;
        vm.CopyOutput();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (closingPromptOpen)
        {
            e.Cancel = true;
            return;
        }
        if (vm.Settings.ConfirmCloseWithUncopiedOutput && vm.HasUncopiedOutput)
        {
            closingPromptOpen = true;
            try
            {
                var dialog = new ConfirmExitWindow { Owner = this };
                if (dialog.ShowDialog() != true ||
                    (dialog.CopyBeforeClosing && !vm.CopyOutput()))
                {
                    e.Cancel = true;
                    return;
                }
            }
            finally
            {
                closingPromptOpen = false;
            }
        }

        var bounds = RestoreBounds;
        if (!bounds.IsEmpty)
        {
            vm.Settings.Width = bounds.Width; vm.Settings.Height = bounds.Height;
            vm.Settings.Left = bounds.Left; vm.Settings.Top = bounds.Top;
        }
        vm.Settings.Maximized = WindowState == WindowState.Maximized;
        double total = InputColumn.ActualWidth + OutputColumn.ActualWidth;
        if (total > 0) vm.Settings.SplitRatio = InputColumn.ActualWidth / total;
        vm.Persist();
        vm.Dispose();
    }
}
