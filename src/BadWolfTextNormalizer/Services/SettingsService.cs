using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using BadWolfTextNormalizer.Core;

namespace BadWolfTextNormalizer.Services;

public sealed class SettingsService
{
    private readonly string path;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public SettingsService(string? path = null) => this.path = path ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BadWolf", "BadWolfTextNormalizer", "settings.json");

    public AppSettings Load(out string? warning)
    {
        warning = null;
        try
        {
            if (!File.Exists(path)) return new();
            var value = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions)
                ?? throw new JsonException("Empty settings.");
            if (value.Processing is null || value.Processing.Normalization is null ||
                !double.IsFinite(value.Width) || !double.IsFinite(value.Height) ||
                !double.IsFinite(value.FontSize) || !double.IsFinite(value.SplitRatio))
                throw new JsonException("Invalid settings.");
            value.Width = Math.Max(780, value.Width);
            value.Height = Math.Max(480, value.Height);
            value.FontSize = Math.Clamp(value.FontSize, 10, 32);
            value.SplitRatio = Math.Clamp(value.SplitRatio, .15, .85);
            value.LastFolder ??= "";
            return value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            warning = "Settings could not be loaded. Defaults are being used. " + ex.Message;
            return new();
        }
    }

    public void Save(AppSettings settings)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
