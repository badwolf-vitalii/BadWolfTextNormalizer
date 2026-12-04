using System.IO;
using System.Text;
using BadWolfTextNormalizer.Core;

namespace BadWolfTextNormalizer.Services;

public sealed class FileService
{
    static FileService() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static Encoding ResolveEncoding(TextEncoding value) => value switch
    {
        TextEncoding.Utf8Bom => new UTF8Encoding(true, true),
        TextEncoding.Utf16LE => new UnicodeEncoding(false, true, true),
        TextEncoding.Utf16BE => new UnicodeEncoding(true, true, true),
        TextEncoding.Windows1252 => Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
        TextEncoding.Windows1251 => Encoding.GetEncoding(1251, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
        _ => new UTF8Encoding(false, true)
    };

    public async Task<string> ReadAsync(string path, TextEncoding selected, CancellationToken token = default)
    {
        byte[] bytes = await File.ReadAllBytesAsync(path, token);
        Encoding encoding = ResolveEncoding(selected);
        int offset = 0;
        if (selected == TextEncoding.Auto)
        {
            if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE, 0, 0 }) ||
                bytes.AsSpan().StartsWith(new byte[] { 0, 0, 0xFE, 0xFF }))
                throw new InvalidDataException("UTF-32 is not supported. Convert the file to UTF-8 first.");
            if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            { encoding = ResolveEncoding(TextEncoding.Utf8Bom); offset = 3; }
            else if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }))
            { encoding = ResolveEncoding(TextEncoding.Utf16LE); offset = 2; }
            else if (bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF }))
            { encoding = ResolveEncoding(TextEncoding.Utf16BE); offset = 2; }
        }
        else
        {
            byte[] preamble = encoding.GetPreamble();
            if (preamble.Length != 0 && bytes.AsSpan().StartsWith(preamble)) offset = preamble.Length;
            else if (selected == TextEncoding.Utf8 && bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) offset = 3;
        }
        token.ThrowIfCancellationRequested();
        return await Task.Run(() => encoding.GetString(bytes, offset, bytes.Length - offset), token);
    }

    public Task WriteAsync(string path, string value, TextEncoding encoding, CancellationToken token = default) =>
        File.WriteAllTextAsync(path, value, ResolveEncoding(encoding), token);
}
