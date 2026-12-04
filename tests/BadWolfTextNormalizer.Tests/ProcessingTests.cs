using BadWolfTextNormalizer.Core;
using Xunit;

namespace BadWolfTextNormalizer.Tests;

public sealed class ProcessingTests
{
    private readonly TextProcessingService processor = new();

    [Fact]
    public void SafeProfilePreservesLanguagesAndEmoji()
    {
        const string input = "і\u00a0ї\u200bє\u00adґ à è é ì ò ù ä ö ü ß 👩‍💻";
        var result = processor.Process(input, new());
        Assert.True(result.Success);
        Assert.Equal("і їєґ à è é ì ò ù ä ö ü ß 👩‍💻", result.Output);
        Assert.Equal(2, result.Removed);
        Assert.Equal(1, result.Replaced);
        Assert.Contains(result.Findings, f => f.CodePoint == "U+200D" && f.Action == "Preserved");
    }

    [Fact]
    public void StandardProfileReplacesTypography()
    {
        var options = new ProcessingOptions { Normalization = NormalizationOptions.ForProfile(NormalizationProfile.Standard) };
        Assert.Equal("\"hello\" - fi...", processor.Process("“hello” — ﬁ…", options).Output);
    }

    [Theory]
    [InlineData(UnicodeForm.NFC, "e\u0301", "\u00e9")]
    [InlineData(UnicodeForm.NFD, "\u00e9", "e\u0301")]
    [InlineData(UnicodeForm.NFKC, "\u2460", "1")]
    [InlineData(UnicodeForm.NFKD, "\u2460", "1")]
    public void SupportsUnicodeForms(UnicodeForm form, string input, string output)
    {
        var options = new ProcessingOptions { Normalization = new() { UnicodeForm = form } };
        Assert.Equal(output, processor.Process(input, options).Output);
    }

    [Theory]
    [InlineData(LineEndingMode.Windows, "a\r\nb\r\nc\r\n")]
    [InlineData(LineEndingMode.Unix, "a\nb\nc\n")]
    [InlineData(LineEndingMode.PreserveOriginal, "a\r\nb\nc\r")]
    public void PreservesOrConvertsLineEndings(LineEndingMode mode, string expected)
    {
        var options = new ProcessingOptions { Normalization = new() { LineEndings = mode } };
        Assert.Equal(expected, processor.Process("a\r\nb\nc\r", options).Output);
    }

    [Fact]
    public void JsonKeepsDuplicatesAndOriginalTokens()
    {
        const string source = "{\"x\":1e+02,\"x\":\"\\u0061\\u00a0\",\"items\":[2,1]}";
        var options = new ProcessingOptions();
        var result = processor.Process(source, options);
        Assert.True(result.Success);
        Assert.Equal(DetectedFormat.Json, result.Format);
        Assert.Contains("\n  \"x\": 1e+02,", result.Output);
        Assert.Contains("\"x\": \"\\u0061\\u00a0\"", result.Output);
        Assert.Equal(source, processor.Process(result.Output, options with { Minify = true }).Output);
        Assert.Equal(result.Output, processor.Process(result.Output, options).Output);
    }

    [Theory]
    [InlineData("[1,", DetectedFormat.InvalidJson)]
    [InlineData("<root>", DetectedFormat.InvalidXml)]
    [InlineData("<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///secret'>]><x>&e;</x>", DetectedFormat.InvalidXml)]
    public void InvalidStructuredTextIsPreserved(string source, DetectedFormat format)
    {
        var result = processor.Process(source, new());
        Assert.False(result.Success);
        Assert.Equal(format, result.Format);
        Assert.Equal(source, result.Output);
    }

    [Fact]
    public void ForcedJsonAcceptsScalar()
    {
        var result = processor.Process("  true ", new() { Mode = FormatMode.Json });
        Assert.True(result.Success);
        Assert.Equal("true", result.Output);
    }

    [Fact]
    public void XmlFormattingPreservesLexicalData()
    {
        const string source = "<?xml version='1.0'?><r xmlns:x='urn:test'><x:a a='&amp;'/><!-- note --><?x a?><b><![CDATA[ < & > ]]></b></r>";
        var result = processor.Process(source, new());
        Assert.True(result.Success);
        Assert.Equal(DetectedFormat.Xml, result.Format);
        Assert.Contains("\n  <x:a a='&amp;'/>", result.Output);
        Assert.Contains("<!-- note -->", result.Output);
        Assert.Contains("<?x a?>", result.Output);
        Assert.Contains("<b><![CDATA[ < & > ]]></b>", result.Output);
        Assert.Equal(source, processor.Process(result.Output, new() { Minify = true }).Output);
    }

    [Theory]
    [InlineData("<r>before <b/> after</r>")]
    [InlineData("<r xml:space='preserve'><a/> \n <b/></r>")]
    [InlineData("<r> \t </r>")]
    [InlineData("<r><a/> <b/></r>")]
    public void XmlPreservesMixedOrSignificantContent(string source)
    {
        Assert.Equal(source, processor.Process(source, new()).Output);
        Assert.Equal(source, processor.Process(source, new() { Minify = true }).Output);
    }

    [Fact]
    public void InspectionDoesNotModifyText()
    {
        const string source = "A\u200bB\u00a0C";
        var result = processor.Process(source, new(), inspectOnly: true);
        Assert.Equal(source, result.Output);
        Assert.Equal(0, result.Removed);
        Assert.Equal(1, result.Findings.First(f => f.CodePoint == "U+200B").FirstOffset);
    }

    [Fact]
    public void InvalidSurrogateIsNotSilentlyReplaced()
    {
        const string input = "bad\uD800";
        var result = processor.Process(input, new());
        Assert.False(result.Success);
        Assert.Equal(input, result.Output);
    }

    [Fact]
    public void EmptyAndLargeInputsAreIdempotent()
    {
        Assert.Equal("", processor.Process("", new()).Output);
        var source = string.Concat(Enumerable.Repeat("a\u00a0b\u200b\n", 100_000));
        var first = processor.Process(source, new());
        Assert.True(first.Success);
        Assert.Equal(100_000, first.Removed);
        Assert.Equal(first.Output, processor.Process(first.Output, new()).Output);
    }
}
