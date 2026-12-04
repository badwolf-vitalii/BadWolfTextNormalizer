using BadWolfTextNormalizer.Core;
using Xunit;

namespace BadWolfTextNormalizer.Tests;

public sealed class MixedContentTests
{
    private readonly TextProcessingService processor = new();

    [Theory]
    [InlineData(FormatMode.Auto)]
    [InlineData(FormatMode.Mixed)]
    public void NormalizesProseButNotStructuredValues(FormatMode mode)
    {
        const string input = "“Request”\u00a0— {\"value\":\"a\u00a0b\u200b—\",\"x\":1e+02,\"x\":2}\n" +
            "“Response” <r a='a\u00a0b'><x>“Keep”—\u200b</x><y/></r>";
        var options = new ProcessingOptions
        {
            Mode = mode, Normalization = NormalizationOptions.ForProfile(NormalizationProfile.Strict)
        };
        var result = processor.Process(input, options);
        Assert.True(result.Success, result.Error);
        Assert.Null(result.Warning);
        Assert.Equal(DetectedFormat.Mixed, result.Format);
        Assert.Equal(1, result.JsonBlocks);
        Assert.Equal(1, result.XmlBlocks);
        Assert.Contains("\"Request\" - {\n", result.Output);
        Assert.Contains("\"value\": \"a\u00a0b\u200b—\"", result.Output);
        Assert.Contains("\"x\": 1e+02,\n  \"x\": 2", result.Output);
        Assert.Contains("\"Response\" <r a='a\u00a0b'>", result.Output);
        Assert.Contains("<x>“Keep”—\u200b</x>", result.Output);
        Assert.Equal(result.Output, processor.Process(result.Output, options).Output);
    }

    [Fact]
    public void MultipleAdjacentBlocksAreMixedEvenWithoutProse()
    {
        const string source = "{\"x\":1}[2,3]<a/><b/>";
        var result = processor.Process(source, new());
        Assert.True(result.Success);
        Assert.Equal(DetectedFormat.Mixed, result.Format);
        Assert.Equal(2, result.JsonBlocks);
        Assert.Equal(2, result.XmlBlocks);
    }

    [Fact]
    public void MinifiesOnlyTheStructuredRegions()
    {
        const string source = "Request: { \"x\" : [ 1, 2 ] } | Response: <r>\n  <a/>\n</r> done";
        var result = processor.Process(source, new() { Minify = true });
        Assert.Equal("Request: {\"x\":[1,2]} | Response: <r><a/></r> done", result.Output);
    }

    [Fact]
    public void WholeDocumentsRetainTheirOwnDetectedFormats()
    {
        Assert.Equal(DetectedFormat.Json, processor.Process(" \n {\"x\":1} \t ", new()).Format);
        Assert.Equal(DetectedFormat.Xml, processor.Process("\n<r><a/></r>\n", new()).Format);
        Assert.Equal(DetectedFormat.Mixed, processor.Process("{\"x\":1}", new() { Mode = FormatMode.Mixed }).Format);
    }

    [Theory]
    [InlineData("[INFO] [DEBUG] [2026-12-04 12:00:00] [123abc] text")]
    [InlineData("a < 5 and b > 3")]
    [InlineData("{Name} is a placeholder")]
    public void OrdinaryLogMarkersAndComparisonsStayPlain(string source)
    {
        var result = processor.Process(source, new());
        Assert.Equal(DetectedFormat.PlainText, result.Format);
        Assert.Equal(source, result.Output);
        Assert.Null(result.Warning);
    }

    [Fact]
    public void TimestampDoesNotPreventEmbeddedJson()
    {
        var result = processor.Process("[2026-12-04 12:00:00] [INFO] {\"x\":1}", new());
        Assert.Equal(DetectedFormat.Mixed, result.Format);
        Assert.Equal(1, result.JsonBlocks);
        Assert.Null(result.Warning);
        Assert.StartsWith("[2026-12-04 12:00:00] [INFO] {\n", result.Output);
    }

    [Fact]
    public void QuotesBracesAndMarkupInsideValuesAreNotSeparateBlocks()
    {
        const string source = "JSON {\"x\":\"} [ \\\" <x/>\"} XML <r a='>'><![CDATA[{\"x\":1} <x/>]]><!-- </r> --></r>";
        var result = processor.Process(source, new());
        Assert.True(result.Success);
        Assert.Null(result.Warning);
        Assert.Equal(1, result.JsonBlocks);
        Assert.Equal(1, result.XmlBlocks);
        Assert.Contains("<![CDATA[{\"x\":1} <x/>]]>", result.Output);
    }

    [Fact]
    public void XmlDeclarationNamespacesAndMixedContentArePreserved()
    {
        const string xml = "<?xml version='1.0'?><r xmlns:n='urn:x' xml:space='preserve'><n:x/> text  </r>";
        var result = processor.Process("begin " + xml + " end", new() { Minify = true });
        Assert.True(result.Success);
        Assert.Null(result.Warning);
        Assert.Equal(1, result.XmlBlocks);
        Assert.Contains(xml, result.Output);
    }

    [Fact]
    public void InvalidEmbeddedBlocksArePreservedAndReported()
    {
        const string invalid = "{\"bad\":\"\u00a0—\",\"x\":}";
        var result = processor.Process("“start” " + invalid + " then <r><a/></r>", new()
        {
            Normalization = NormalizationOptions.ForProfile(NormalizationProfile.Strict)
        });
        Assert.True(result.Success);
        Assert.Equal(DetectedFormat.Mixed, result.Format);
        Assert.Equal(1, result.SkippedBlocks);
        Assert.NotNull(result.Warning);
        Assert.Contains(invalid, result.Output);
        Assert.Contains("\"start\" ", result.Output);
        Assert.Equal(1, result.XmlBlocks);
    }

    [Fact]
    public void DtdIsNeverExpandedInMixedContent()
    {
        const string invalid = "<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///secret'>]><x>&e;</x>";
        var result = processor.Process("start " + invalid + " {\"ok\":true}", new());
        Assert.True(result.Success);
        Assert.Equal(1, result.SkippedBlocks);
        Assert.Equal(1, result.JsonBlocks);
        Assert.Contains(invalid, result.Output);
    }

    [Fact]
    public void UnclosedStructuredTailIsNotNormalized()
    {
        const string invalid = "{\"x\":\"\u200b—";
        var result = processor.Process("“start” " + invalid, new()
        {
            Normalization = NormalizationOptions.ForProfile(NormalizationProfile.Strict)
        });
        Assert.Equal("\"start\" " + invalid, result.Output);
        Assert.NotNull(result.Warning);
        Assert.Equal(1, result.SkippedBlocks);
    }

    [Fact]
    public void PartialLineWhitespaceIsNotAccidentallyTrimmed()
    {
        var result = processor.Process("  before  {\"x\":1}  after  \n  <a/>  \n", new()
        {
            Minify = true,
            Normalization = new() { TrimLeading = true, TrimTrailing = true, CollapseSpaces = true }
        });
        Assert.Equal("before {\"x\":1} after\n<a/>\n", result.Output);
    }

    [Fact]
    public void AutoDetectCanBeDisabledAndPlainModeCanBeForced()
    {
        const string source = "before { \"a\": 1 }";
        Assert.Equal(DetectedFormat.PlainText, processor.Process(source, new() { AutoDetect = false }).Format);
        Assert.Equal(source, processor.Process(source, new() { Mode = FormatMode.PlainText }).Output);
        Assert.Equal(DetectedFormat.Mixed, processor.Process(source, new() { AutoDetect = false, Mode = FormatMode.Mixed }).Format);
    }

    [Fact]
    public void InspectionReportsOriginalOffsetsWithoutChangingText()
    {
        const string input = "a\u200b {\"x\":\"\u200b\"}";
        var options = new ProcessingOptions { Mode = FormatMode.Mixed };
        var result = processor.Process(input, options);
        var finding = Assert.Single(result.Findings.Where(f => f.CodePoint == "U+200B"));
        Assert.Equal(2, finding.Count);
        Assert.Equal(1, finding.FirstOffset);
        Assert.Equal("Partly removed", finding.Action);
        Assert.Equal(1, result.Removed);
        var inspect = processor.Process(input, options, inspectOnly: true);
        Assert.Equal(input, inspect.Output);
        Assert.Equal("Preserved", Assert.Single(inspect.Findings.Where(f => f.CodePoint == "U+200B")).Action);
    }

    [Fact]
    public void CancellationIsHonored()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => processor.Process("prefix {\"x\":1}", new(), cts.Token));
    }
}
