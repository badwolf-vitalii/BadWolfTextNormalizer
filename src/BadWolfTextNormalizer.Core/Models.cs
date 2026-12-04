using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace BadWolfTextNormalizer.Core;

public enum FormatMode { Auto, PlainText, Json, Xml, Mixed }
public enum DetectedFormat { PlainText, Json, Xml, InvalidJson, InvalidXml, Mixed }
public enum NormalizationProfile { Safe, Standard, Strict, Custom }
public enum UnicodeForm { None, NFC, NFD, NFKC, NFKD }
public enum LineEndingMode { PreserveOriginal, Windows, Unix }
public enum IndentStyle { TwoSpaces, FourSpaces, EightSpaces, Tab }
public enum AppTheme { System, Light, Dark }
public enum TextEncoding { Auto, Utf8, Utf8Bom, Utf16LE, Utf16BE, Windows1252, Windows1251 }

public sealed record NormalizationOptions
{
    public UnicodeForm UnicodeForm { get; set; } = UnicodeForm.NFC;
    public LineEndingMode LineEndings { get; set; } = LineEndingMode.PreserveOriginal;
    public bool ReplaceSpaces { get; set; } = true;
    public bool RemoveSoftHyphen { get; set; } = true;
    public bool RemoveZeroWidthSpace { get; set; } = true;
    public bool RemoveBom { get; set; } = true;
    public bool ReplaceQuotes { get; set; }
    public bool ReplaceDashes { get; set; }
    public bool ReplaceEllipsis { get; set; }
    public bool ReplaceLigatures { get; set; }
    public bool RemoveOtherInvisible { get; set; }
    public bool RemoveBidiControls { get; set; }
    public bool RemoveJoiners { get; set; }
    public bool CollapseSpaces { get; set; }
    public bool TrimLeading { get; set; }
    public bool TrimTrailing { get; set; }
    public bool ReplaceTabs { get; set; }
    public int TabWidth { get; set; } = 4;
    public bool CollapseBlankLines { get; set; }

    public static NormalizationOptions ForProfile(NormalizationProfile profile)
    {
        var o = new NormalizationOptions();
        if (profile is NormalizationProfile.Standard or NormalizationProfile.Strict)
            o.ReplaceQuotes = o.ReplaceDashes = o.ReplaceEllipsis = o.ReplaceLigatures = true;
        if (profile == NormalizationProfile.Strict)
            o.RemoveOtherInvisible = o.RemoveBidiControls = o.RemoveJoiners =
                o.CollapseSpaces = o.TrimTrailing = true;
        return o;
    }
}

public sealed record ProcessingOptions
{
    public FormatMode Mode { get; set; } = FormatMode.Auto;
    public NormalizationOptions Normalization { get; set; } = new();
    public IndentStyle JsonIndent { get; set; } = IndentStyle.TwoSpaces;
    public IndentStyle XmlIndent { get; set; } = IndentStyle.TwoSpaces;
    public bool Minify { get; set; }
    public bool AutoDetect { get; set; } = true;

    public static string Indentation(IndentStyle style) => style switch
    {
        IndentStyle.FourSpaces => "    ",
        IndentStyle.EightSpaces => "        ",
        IndentStyle.Tab => "\t",
        _ => "  "
    };
}

public sealed record AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;
    public NormalizationProfile Profile { get; set; } = NormalizationProfile.Safe;
    public ProcessingOptions Processing { get; set; } = new();
    public bool LoadClipboardOnStartup { get; set; }
    public bool ProcessClipboardOnStartup { get; set; }
    public bool ProcessOnPaste { get; set; }
    public bool ProcessOnOpen { get; set; }
    public bool ProcessOnChange { get; set; }
    public bool CopyAfterProcess { get; set; }
    public bool ConfirmCloseWithUncopiedOutput { get; set; }
    public bool WordWrap { get; set; }
    public double FontSize { get; set; } = 14;
    public double Width { get; set; } = 1180;
    public double Height { get; set; } = 760;
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool Maximized { get; set; }
    public double SplitRatio { get; set; } = .5;
    public string LastFolder { get; set; } = "";
    public TextEncoding SaveEncoding { get; set; } = TextEncoding.Utf8;

    public AppSettings Snapshot() => this with
    {
        Processing = Processing with { Normalization = Processing.Normalization with { } }
    };
}

public sealed record CharacterFinding(string Character, string CodePoint, string Name,
    string Category, int Count, int FirstOffset, string Action, string Replacement, int Length)
{
    public int Position => FirstOffset + 1;
}

public sealed record TextStatistics(int Characters, int Words, int Lines)
{
    public static TextStatistics Measure(string text, CancellationToken token = default)
    {
        int chars = 0, words = 0, lines = text.Length == 0 ? 0 : 1;
        bool inWord = false, previousCr = false;
        int offset = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if ((offset++ & 4095) == 0) token.ThrowIfCancellationRequested();
            chars++;
            bool white = Rune.IsWhiteSpace(rune);
            if (!white && !inWord) words++;
            inWord = !white;
            if (rune.Value == '\r' || (rune.Value == '\n' && !previousCr)) lines++;
            previousCr = rune.Value == '\r';
        }
        return new(chars, words, lines);
    }
}

public sealed record ProcessingResult(string Output, DetectedFormat Format, string? Error,
    IReadOnlyList<CharacterFinding> Findings, TextStatistics InputStats, TextStatistics OutputStats,
    int Removed, int Replaced, TimeSpan Elapsed)
{
    public bool Success => Error is null;
    public int JsonBlocks { get; init; }
    public int XmlBlocks { get; init; }
    public int SkippedBlocks { get; init; }
    public string? Warning { get; init; }
    public int UnusualCount => Findings.Where(f => f.Category != UnicodeCategory.SpaceSeparator.ToString()
        || f.CodePoint != "U+0020").Sum(f => f.Count);
}
