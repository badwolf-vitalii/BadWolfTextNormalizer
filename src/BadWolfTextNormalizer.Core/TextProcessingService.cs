using System.Diagnostics;
using System.Text.Json;
using System.Xml;

namespace BadWolfTextNormalizer.Core;

public sealed class TextFormatDetectionService
{
    public FormatMode DetectCandidate(string input)
    {
        var span = input.AsSpan().TrimStart();
        if (span.Length > 0 && span[0] == '\uFEFF') span = span[1..].TrimStart();
        return span.Length == 0 ? FormatMode.PlainText : span[0] switch
        {
            '{' or '[' => FormatMode.Json,
            '<' => FormatMode.Xml,
            _ => FormatMode.PlainText
        };
    }

    public FormatMode Resolve(string text, ProcessingOptions options) =>
        options.Mode != FormatMode.Auto ? options.Mode :
        options.AutoDetect ? DetectCandidate(text) : FormatMode.PlainText;
}

public sealed class TextProcessingService
{
    private readonly TextFormatDetectionService detection = new();
    private readonly TextNormalizationService normalization = new();
    private readonly JsonFormattingService json = new();
    private readonly XmlFormattingService xml = new();

    public ProcessingResult Process(string input, ProcessingOptions options, CancellationToken token = default,
        bool inspectOnly = false)
    {
        var sw = Stopwatch.StartNew();
        FormatMode mode = detection.Resolve(input, options);
        var format = mode switch { FormatMode.Json => DetectedFormat.Json, FormatMode.Xml => DetectedFormat.Xml, _ => DetectedFormat.PlainText };
        var inputStats = TextStatistics.Measure(input, token);
        CharacterAudit? audit = null;
        string output = input;
        string? error = null;
        try
        {
            UnicodeInspectionService.Validate(input, token);
            audit = new CharacterAudit(input, token);
            output = mode switch
            {
                FormatMode.Json => json.Format(input, options.JsonIndent, options.Minify, token),
                FormatMode.Xml => xml.Format(input, options.XmlIndent, options.Minify, token),
                _ => inspectOnly ? input : normalization.Normalize(input, options.Normalization, audit, token)
            };
            if (inspectOnly) output = input;
        }
        catch (JsonException ex)
        {
            format = DetectedFormat.InvalidJson;
            error = $"Invalid JSON: {ex.Message}";
        }
        catch (XmlException ex)
        {
            format = DetectedFormat.InvalidXml;
            error = $"Invalid XML: {ex.Message}";
        }
        catch (FormatException ex)
        {
            format = mode == FormatMode.Json ? DetectedFormat.InvalidJson :
                mode == FormatMode.Xml ? DetectedFormat.InvalidXml : format;
            error = ex.Message;
        }
        token.ThrowIfCancellationRequested();
        if (error is not null) output = input;
        var outputStats = ReferenceEquals(output, input) ? inputStats : TextStatistics.Measure(output, token);
        var findings = audit?.Findings() ?? Array.Empty<CharacterFinding>();
        sw.Stop();
        return new(output, format, error, findings, inputStats, outputStats,
            error is null && !inspectOnly ? audit?.Removed ?? 0 : 0,
            error is null && !inspectOnly ? audit?.Replaced ?? 0 : 0, sw.Elapsed);
    }
}
