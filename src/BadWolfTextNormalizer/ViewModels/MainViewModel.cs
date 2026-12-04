using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using BadWolfTextNormalizer.Core;
using BadWolfTextNormalizer.Commands;
using BadWolfTextNormalizer.Services;

namespace BadWolfTextNormalizer.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly TextProcessingService processor = new();
    private readonly ThemeService themes = new();
    private readonly SettingsService store = new();
    private CancellationTokenSource? active;
    private CancellationTokenSource? startupLoad;
    private bool startupAttempted;
    private bool disposed;
    private string input = "", output = "", status = "Ready", error = "";
    private bool busy;
    private bool outputCopied;
    private ProcessingResult? result;
    public AppSettings Settings { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? SettingsRequested;
    public event Action? InspectorRequested;
    public event Action? OpenRequested;
    public event Action? SaveRequested;

    public MainViewModel()
    {
        Settings = store.Load(out var warning);
        themes.Changed += () => Notify(nameof(ThemeButtonLabel));
        themes.Apply(Settings.Theme);
        Error = warning ?? "";
        ProcessCommand = new RelayCommand(() => _ = ProcessAsync());
        ProcessCopyCommand = new RelayCommand(() => _ = ProcessAsync(copy: true));
        PasteCommand = new RelayCommand(() => Paste(false));
        PasteProcessCommand = new RelayCommand(() => Paste(true));
        CopyInputCommand = new RelayCommand(() => Copy(Input));
        CopyOutputCommand = new RelayCommand(() => CopyOutput());
        ClearInputCommand = new RelayCommand(() => Input = "");
        ClearOutputCommand = new RelayCommand(() => { Cancel(); Output = ""; });
        ClearAllCommand = new RelayCommand(() => { Input = ""; Cancel(); Output = ""; Error = ""; Status = "Ready"; });
        SwapCommand = new RelayCommand(() => { string previous = Input; Input = Output; Output = previous; });
        UseOutputCommand = new RelayCommand(() => Input = Output);
        CancelCommand = new RelayCommand(Cancel);
        ToggleThemeCommand = new RelayCommand(() => Theme = themes.IsDark ? AppTheme.Light : AppTheme.Dark);
        SettingsCommand = new RelayCommand(() => SettingsRequested?.Invoke());
        InspectorCommand = new RelayCommand(() => InspectorRequested?.Invoke());
        OpenCommand = new RelayCommand(() => OpenRequested?.Invoke());
        SaveCommand = new RelayCommand(() => SaveRequested?.Invoke());
    }

    public string VersionLabel => "v" + (Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0");
    public string Title => "BadWolfTextNormalizer " + VersionLabel;
    public string ThemeButtonLabel => themes.IsDark ? "☀ Light" : "☾ Dark";
    public Array Modes => Enum.GetValues<FormatMode>();
    public Array Profiles => Enum.GetValues<NormalizationProfile>();
    public Array Themes => Enum.GetValues<AppTheme>();
    public string Input
    {
        get => input;
        set => SetInput(value, allowAutomaticProcessing: true);
    }

    private void SetInput(string value, bool allowAutomaticProcessing)
    {
        if (input == value) return;
        input = value;
        Notify(nameof(Input));
        result = null;
        Cancel();
        Status = "Input changed";
        Error = "";
        if (allowAutomaticProcessing && Settings.ProcessOnChange) _ = ProcessAsync(delay: true);
    }

    public string Output
    {
        get => output;
        private set
        {
            if (string.Equals(output, value, StringComparison.Ordinal)) return;
            output = value;
            outputCopied = false;
            Notify();
            Notify(nameof(HasUncopiedOutput));
        }
    }

    public bool HasUncopiedOutput => !string.IsNullOrWhiteSpace(Output) && !outputCopied;
    public string Status { get => status; private set { status = value; Notify(); } }
    public string Error { get => error; private set { error = value; Notify(); } }
    public bool Busy { get => busy; private set { busy = value; Notify(); } }
    public FormatMode Mode { get => Settings.Processing.Mode; set { Settings.Processing.Mode = value; Cancel(); result = null; Notify(); } }
    public bool Minify { get => Settings.Processing.Minify; set { Settings.Processing.Minify = value; Cancel(); result = null; Notify(); } }
    public AppTheme Theme { get => Settings.Theme; set { Settings.Theme = value; themes.Apply(value); Notify(); Persist(); } }
    public NormalizationProfile Profile
    {
        get => Settings.Profile;
        set
        {
            if (value == Settings.Profile) return;
            Settings.Profile = value;
            if (value != NormalizationProfile.Custom) Settings.Processing.Normalization = NormalizationOptions.ForProfile(value);
            Cancel(); result = null;
            Notify();
            Persist();
        }
    }
    public TextWrapping Wrap => Settings.WordWrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
    public double EditorFontSize => Settings.FontSize;
    public ICommand ProcessCommand { get; }
    public ICommand ProcessCopyCommand { get; }
    public ICommand PasteCommand { get; }
    public ICommand PasteProcessCommand { get; }
    public ICommand CopyInputCommand { get; }
    public ICommand CopyOutputCommand { get; }
    public ICommand ClearInputCommand { get; }
    public ICommand ClearOutputCommand { get; }
    public ICommand ClearAllCommand { get; }
    public ICommand SwapCommand { get; }
    public ICommand UseOutputCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand ToggleThemeCommand { get; }
    public ICommand SettingsCommand { get; }
    public ICommand InspectorCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand SaveCommand { get; }

    public async Task<ProcessingResult?> ProcessAsync(bool copy = false, bool delay = false, bool inspectOnly = false)
    {
        Cancel();
        var cts = new CancellationTokenSource();
        active = cts;
        string source = Input;
        var options = Settings.Snapshot().Processing;
        Busy = true;
        try
        {
            if (delay) await Task.Delay(350, cts.Token);
            var processed = await Task.Run(() => processor.Process(source, options, cts.Token, inspectOnly), cts.Token);
            if (active != cts || cts.IsCancellationRequested) return null;
            if (!inspectOnly)
            {
                result = processed;
                Output = processed.Output;
                Error = processed.Error ?? processed.Warning ?? "";
                if (processed.Success && (copy || Settings.CopyAfterProcess))
                {
                    CopyOutput();
                    if (string.IsNullOrEmpty(Error)) Error = processed.Warning ?? "";
                }
            }
            string blockSummary = processed.Format == DetectedFormat.Mixed
                ? $" | JSON: {processed.JsonBlocks} | XML: {processed.XmlBlocks} | Skipped: {processed.SkippedBlocks}"
                : "";
            Status = $"{processed.Format}{blockSummary} | Input: {processed.InputStats.Characters:N0} chars | Output: {processed.OutputStats.Characters:N0} chars | " +
                $"{processed.InputStats.Words:N0} words | {processed.InputStats.Lines:N0} lines | " +
                $"{processed.UnusualCount:N0} found | {processed.Removed:N0} removed | {processed.Replaced:N0} replaced | {processed.Elapsed.TotalMilliseconds:N1} ms";
            return processed;
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception ex) { if (active == cts) Error = ex.Message; return null; }
        finally
        {
            if (active == cts) { active = null; Busy = false; }
            cts.Dispose();
        }
    }

    public Task<ProcessingResult?> InspectAsync() => result is not null
        ? Task.FromResult<ProcessingResult?>(result) : ProcessAsync(inspectOnly: true);

    public async Task LoadStartupClipboardAsync()
    {
        if (startupAttempted || disposed) return;
        startupAttempted = true;
        if (!Settings.LoadClipboardOnStartup) return;

        var cts = new CancellationTokenSource();
        startupLoad = cts;
        bool process = Settings.ProcessClipboardOnStartup;
        try
        {
            // Access the clipboard on the UI's STA thread. File probing and reading
            // are asynchronous and must not overwrite edits made while loading.
            var content = await new StartupClipboardService().ReadAsync(cts.Token);
            if (disposed || cts.IsCancellationRequested || startupLoad != cts || content is null) return;
            startupLoad = null;
            SetInput(content.Text, allowAutomaticProcessing: false);
            if (content.FilePath is not null)
            {
                Settings.LastFolder = System.IO.Path.GetDirectoryName(content.FilePath) ?? "";
                Persist();
            }
            Status = content.FilePath is null ? "Clipboard text loaded" : "Clipboard file loaded";
            if (process) await ProcessAsync();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!disposed && !cts.IsCancellationRequested && startupLoad == cts)
                Error = "Startup clipboard: " + ex.Message;
        }
        finally
        {
            if (startupLoad == cts) startupLoad = null;
            cts.Dispose();
        }
    }

    public void Paste(bool force)
    {
        try
        {
            if (!Clipboard.ContainsText()) return;
            Input = Clipboard.GetText();
            if (force || Settings.ProcessOnPaste) _ = ProcessAsync();
        }
        catch (Exception ex) { Error = "Clipboard: " + ex.Message; }
    }

    public bool CopyOutput()
    {
        if (!Copy(Output)) return false;
        outputCopied = true;
        Notify(nameof(HasUncopiedOutput));
        return true;
    }

    public bool Copy(string value)
    {
        try
        {
            if (value.Length == 0) Clipboard.Clear();
            else Clipboard.SetText(value);
            return true;
        }
        catch (Exception ex)
        {
            Error = "Clipboard: " + ex.Message;
            return false;
        }
    }

    public async Task OpenFileAsync(string path, TextEncoding encoding)
    {
        try
        {
            Input = await new FileService().ReadAsync(path, encoding);
            Settings.LastFolder = System.IO.Path.GetDirectoryName(path) ?? "";
            if (Settings.ProcessOnOpen) await ProcessAsync();
            Persist();
        }
        catch (Exception ex) { Error = "Open file: " + ex.Message; }
    }
    public async Task SaveFileAsync(string path, TextEncoding encoding)
    {
        try
        {
            await new FileService().WriteAsync(path, Output, encoding);
            Settings.LastFolder = System.IO.Path.GetDirectoryName(path) ?? "";
            Settings.SaveEncoding = encoding;
            Persist();
        }
        catch (Exception ex) { Error = "Save file: " + ex.Message; }
    }
    public void ReplaceSettings(AppSettings settings)
    {
        Cancel();
        Settings = settings;
        result = null;
        themes.Apply(Settings.Theme);
        Notify(nameof(Theme)); Notify(nameof(Profile)); Notify(nameof(Mode));
        Notify(nameof(Minify)); Notify(nameof(Wrap)); Notify(nameof(EditorFontSize));
        Persist();
    }
    public void Persist()
    {
        try { store.Save(Settings); }
        catch (Exception ex) { Error = "Save settings: " + ex.Message; }
    }
    public void Cancel()
    {
        startupLoad?.Cancel();
        startupLoad = null;
        active?.Cancel();
        active = null;
        Busy = false;
    }
    private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    public void Dispose() { disposed = true; Cancel(); themes.Dispose(); }
}
