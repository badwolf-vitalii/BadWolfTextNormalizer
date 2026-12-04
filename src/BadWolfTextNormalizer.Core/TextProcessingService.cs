using System.Diagnostics;
using System.Text.Json;
using System.Xml;

namespace BadWolfTextNormalizer.Core;

public sealed class TextFormatDetectionService
{
    private readonly MixedContentService mixed = new();

    public FormatMode DetectCandidate(string input) => Resolve(input, new ProcessingOptions());

    public FormatMode Resolve(string text, ProcessingOptions options)
    {
        if (options.Mode != FormatMode.Auto) return options.Mode;
        if (!options.AutoDetect) return FormatMode.PlainText;
        var blocks = mixed.Scan(text, options, CancellationToken.None);
        return Classify(text, blocks, CancellationToken.None);
    }

    internal static FormatMode Classify(string text, IReadOnlyList<StructuredBlock> blocks, CancellationToken token)
    {
        if (blocks.Count == 0) return FormatMode.PlainText;
        if (blocks.Count == 1 && MixedContentService.OnlyWhitespace(text, 0, blocks[0].Start, token, allowBom: true) &&
            MixedContentService.OnlyWhitespace(text, blocks[0].End, text.Length, token))
            return blocks[0].Mode;
        return FormatMode.Mixed;
    }
}

public sealed class TextProcessingService
{
    private readonly TextNormalizationService normalization = new();
    private readonly JsonFormattingService json = new();
    private readonly XmlFormattingService xml = new();
    private readonly MixedContentService mixed = new();

    public ProcessingResult Process(string input, ProcessingOptions options, CancellationToken token = default,
        bool inspectOnly = false)
    {
        var sw = Stopwatch.StartNew();
        FormatMode mode = options.Mode;
        var format = DetectedFormat.PlainText;
        var inputStats = TextStatistics.Measure(input, token);
        CharacterAudit? audit = null;
        string output = input;
        string? error = null, warning = null;
        int jsonBlocks = 0, xmlBlocks = 0, skipped = 0;
        try
        {
            UnicodeInspectionService.Validate(input, token);
            audit = new CharacterAudit(input, token);
            IReadOnlyList<StructuredBlock>? blocks = null;
            if (mode == FormatMode.Mixed || mode == FormatMode.Auto && options.AutoDetect)
            {
                blocks = mixed.Scan(input, options, token);
                if (mode == FormatMode.Auto)
                    mode = TextFormatDetectionService.Classify(input, blocks, token);
            }
            else if (mode == FormatMode.Auto) mode = FormatMode.PlainText;

            format = mode switch
            {
                FormatMode.Json => DetectedFormat.Json,
                FormatMode.Xml => DetectedFormat.Xml,
                FormatMode.Mixed => DetectedFormat.Mixed,
                _ => DetectedFormat.PlainText
            };

            if (mode == FormatMode.Mixed)
            {
                blocks ??= mixed.Scan(input, options, token);
                jsonBlocks = blocks.Count(b => b.Valid && b.Mode == FormatMode.Json);
                xmlBlocks = blocks.Count(b => b.Valid && b.Mode == FormatMode.Xml);
                skipped = blocks.Count(b => !b.Valid);
                if (skipped > 0)
                {
                    var first = blocks.First(b => !b.Valid);
                    warning = $"{skipped} malformed structured block(s) preserved unchanged. First at position {first.Start + 1} ({first.Mode}): {first.Error}";
                }
                if (!inspectOnly)
                    output = MixedContentService.Render(input, blocks, options, normalization, audit, token);
            }
            else if (mode is FormatMode.Json or FormatMode.Xml)
            {
                if (blocks is { Count: 1 })
                {
                    var block = blocks[0];
                    if (!block.Valid)
                    {
                        format = mode == FormatMode.Json ? DetectedFormat.InvalidJson : DetectedFormat.InvalidXml;
                        error = $"Invalid {mode.ToString().ToUpperInvariant()}: {block.Error}";
                    }
                    else if (!inspectOnly) output = block.Formatted!;
                }
                else
                {
                    string formatted = mode == FormatMode.Json
                        ? json.Format(input, options.JsonIndent, options.Minify, token)
                        : xml.Format(input, options.XmlIndent, options.Minify, token);
                    if (!inspectOnly) output = formatted;
                }
                if (error is null)
                {
                    jsonBlocks = mode == FormatMode.Json ? 1 : 0;
                    xmlBlocks = mode == FormatMode.Xml ? 1 : 0;
                }
            }
            else if (!inspectOnly)
            {
                output = normalization.Normalize(input, options.Normalization, audit, token);
            }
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
            error is null && !inspectOnly ? audit?.Replaced ?? 0 : 0, sw.Elapsed)
        {
            JsonBlocks = jsonBlocks, XmlBlocks = xmlBlocks, SkippedBlocks = skipped, Warning = warning
        };
    }
}
