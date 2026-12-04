using System.IO;
using System.Text;
using System.Windows;
using BadWolfTextNormalizer.Core;

namespace BadWolfTextNormalizer.Services;

public sealed record StartupClipboardContent(string Text, string? FilePath);

public sealed class StartupClipboardService
{
    private readonly FileService files = new();

    // Call on an STA thread. Capture data before handing file operations off.
    public Task<StartupClipboardContent?> ReadAsync(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var data = Clipboard.GetDataObject();
        if (data is null) return Task.FromResult<StartupClipboardContent?>(null);

        var paths = data.GetData(DataFormats.FileDrop, false) as string[];
        string? text = paths is { Length: > 0 } ? null :
            data.GetData(DataFormats.UnicodeText, true) as string;

        return ResolveAsync(text, paths, token);
    }

    public Task<StartupClipboardContent?> ResolveAsync(string? text, IReadOnlyList<string>? paths,
        CancellationToken token = default)
    {
        // Even checking a path may block; keep it off the dispatcher.
        return Task.Run(async () =>
        {
            token.ThrowIfCancellationRequested();
            string? path = null;
            if (paths is { Count: > 0 })
            {
                if (paths.Count != 1)
                    throw new InvalidDataException("Copy a single text file to load it at startup.");

                path = GetLocalPath(paths[0]);
                if (path is null)
                    throw new InvalidDataException("Only local text files are supported at startup.");
                if (!File.Exists(path))
                    throw new FileNotFoundException("The copied file is missing or inaccessible.", path);
            }
            else if (!string.IsNullOrEmpty(text))
            {
                path = GetLocalPath(text);
                if (path is null || !File.Exists(path))
                    return new StartupClipboardContent(text, null);
            }
            else return null;

            // Do not guess a legacy code page: a wrong guess can silently corrupt text.
            string value;
            try
            {
                value = await files.ReadAsync(path, TextEncoding.Auto, token).ConfigureAwait(false);
            }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException(
                    "The copied file could not be decoded as Unicode text. Use Open file to select its encoding.", ex);
            }

            // Binary data may happen to be valid UTF-8. A NUL after decoding is a
            // strong indication that the selected file is not an ordinary text file.
            if (value.Contains('\0'))
                throw new InvalidDataException("The copied file appears to be binary and was not loaded.");

            token.ThrowIfCancellationRequested();
            return new StartupClipboardContent(value, path);
        }, token);
    }

    private static string? GetLocalPath(string value)
    {
        var candidate = value.Trim();
        if (candidate.Length == 0 || candidate.IndexOfAny(['\r', '\n', '\0']) >= 0)
            return null;

        if (candidate.Length >= 2 && candidate[0] == '"' && candidate[^1] == '"')
            candidate = candidate[1..^1];

        if (candidate.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) || !uri.IsFile ||
                uri.IsUnc || (!string.IsNullOrEmpty(uri.Host) &&
                !string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)))
                return null;
            candidate = uri.LocalPath;
        }

        // Do not dereference URLs, UNC shares, device paths or relative paths.
        if (candidate.Length < 3 || !char.IsAsciiLetter(candidate[0]) ||
            candidate[1] != ':' || candidate[2] is not ('\\' or '/') ||
            candidate.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            return null;

        try
        {
            string full = Path.GetFullPath(candidate);
            string? root = Path.GetPathRoot(full);
            if (root is null || new DriveInfo(root).DriveType is not
                (DriveType.Fixed or DriveType.Removable or DriveType.CDRom or DriveType.Ram))
                return null;
            return full;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }
}
