using System.Buffers;
using System.Globalization;
using System.Text;

namespace BadWolfTextNormalizer.Core;

public sealed class UnicodeInspectionService
{
    internal static readonly Dictionary<int, string> Names = new()
    {
        [0x00A0]="No-Break Space", [0x00AD]="Soft Hyphen", [0x034F]="Combining Grapheme Joiner",
        [0x0600]="Arabic Number Sign", [0x0601]="Arabic Sign Sanah", [0x0602]="Arabic Footnote Marker",
        [0x0603]="Arabic Sign Safha", [0x0604]="Arabic Sign Samvat", [0x0605]="Arabic Number Mark Above",
        [0x061C]="Arabic Letter Mark", [0x06DD]="Arabic End of Ayah", [0x070F]="Syriac Abbreviation Mark",
        [0x0890]="Arabic Pound Mark Above", [0x0891]="Arabic Piastre Mark Above",
        [0x08E2]="Arabic Disputed End of Ayah", [0x1680]="Ogham Space Mark",
        [0x180E]="Mongolian Vowel Separator", [0x2000]="En Quad", [0x2001]="Em Quad",
        [0x2002]="En Space", [0x2003]="Em Space", [0x2004]="Three-Per-Em Space",
        [0x2005]="Four-Per-Em Space", [0x2006]="Six-Per-Em Space", [0x2007]="Figure Space",
        [0x2008]="Punctuation Space", [0x2009]="Thin Space", [0x200A]="Hair Space",
        [0x200B]="Zero Width Space", [0x200C]="Zero Width Non-Joiner", [0x200D]="Zero Width Joiner",
        [0x200E]="Left-to-Right Mark", [0x200F]="Right-to-Left Mark",
        [0x2010]="Hyphen", [0x2011]="Non-Breaking Hyphen", [0x2012]="Figure Dash",
        [0x2013]="En Dash", [0x2014]="Em Dash", [0x2015]="Horizontal Bar",
        [0x2018]="Left Single Quotation Mark", [0x2019]="Right Single Quotation Mark",
        [0x201A]="Single Low-9 Quotation Mark", [0x201C]="Left Double Quotation Mark",
        [0x201D]="Right Double Quotation Mark", [0x201E]="Double Low-9 Quotation Mark",
        [0x2026]="Horizontal Ellipsis", [0x2028]="Line Separator", [0x2029]="Paragraph Separator",
        [0x202A]="Left-to-Right Embedding", [0x202B]="Right-to-Left Embedding",
        [0x202C]="Pop Directional Formatting", [0x202D]="Left-to-Right Override",
        [0x202E]="Right-to-Left Override", [0x202F]="Narrow No-Break Space",
        [0x2039]="Single Left-Pointing Angle Quotation Mark", [0x203A]="Single Right-Pointing Angle Quotation Mark",
        [0x205F]="Medium Mathematical Space", [0x2060]="Word Joiner", [0x2061]="Function Application",
        [0x2062]="Invisible Times", [0x2063]="Invisible Separator", [0x2064]="Invisible Plus",
        [0x2066]="Left-to-Right Isolate", [0x2067]="Right-to-Left Isolate",
        [0x2068]="First Strong Isolate", [0x2069]="Pop Directional Isolate",
        [0x206A]="Inhibit Symmetric Swapping", [0x206B]="Activate Symmetric Swapping",
        [0x206C]="Inhibit Arabic Form Shaping", [0x206D]="Activate Arabic Form Shaping",
        [0x206E]="National Digit Shapes", [0x206F]="Nominal Digit Shapes",
        [0x2212]="Minus Sign", [0x3000]="Ideographic Space", [0xFEFF]="Zero Width No-Break Space / BOM",
        [0xFB00]="Latin Small Ligature FF", [0xFB01]="Latin Small Ligature FI",
        [0xFB02]="Latin Small Ligature FL", [0xFB03]="Latin Small Ligature FFI",
        [0xFB04]="Latin Small Ligature FFL", [0xFFF9]="Interlinear Annotation Anchor",
        [0xFFFA]="Interlinear Annotation Separator", [0xFFFB]="Interlinear Annotation Terminator",
        [0x00AB]="Left-Pointing Double Angle Quotation Mark", [0x00BB]="Right-Pointing Double Angle Quotation Mark",
        [0x0020]="Space", [0x0009]="Character Tabulation", [0x000A]="Line Feed", [0x000D]="Carriage Return",
        [0xFFFD]="Replacement Character", [0xE0001]="Language Tag", [0xE007F]="Cancel Tag",
        [0x110BD]="Kaithi Number Sign", [0x110CD]="Kaithi Number Sign Above"
    };

    private static readonly string[] C0Names =
    [
        "Null", "Start of Heading", "Start of Text", "End of Text", "End of Transmission",
        "Enquiry", "Acknowledge", "Bell", "Backspace", "Character Tabulation", "Line Feed",
        "Line Tabulation", "Form Feed", "Carriage Return", "Shift Out", "Shift In",
        "Data Link Escape", "Device Control One", "Device Control Two", "Device Control Three",
        "Device Control Four", "Negative Acknowledge", "Synchronous Idle", "End of Transmission Block",
        "Cancel", "End of Medium", "Substitute", "Escape", "Information Separator Four",
        "Information Separator Three", "Information Separator Two", "Information Separator One"
    ];
    private static readonly string[] C1Names =
    [
        "Padding Character", "High Octet Preset", "Break Permitted Here", "No Break Here",
        "Index", "Next Line", "Start of Selected Area", "End of Selected Area",
        "Character Tabulation Set", "Character Tabulation with Justification", "Line Tabulation Set",
        "Partial Line Forward", "Partial Line Backward", "Reverse Line Feed", "Single Shift Two",
        "Single Shift Three", "Device Control String", "Private Use One", "Private Use Two",
        "Set Transmit State", "Cancel Character", "Message Waiting", "Start of Guarded Area",
        "End of Guarded Area", "Start of String", "Single Graphic Character Introducer",
        "Single Character Introducer", "Control Sequence Introducer", "String Terminator",
        "Operating System Command", "Privacy Message", "Application Program Command"
    ];

    public static string NameOf(Rune rune)
    {
        int n = rune.Value;
        if (Names.TryGetValue(n, out var name)) return name;
        if (n < 32) return C0Names[n];
        if (n == 127) return "Delete";
        if (n is >= 128 and <= 159) return C1Names[n - 128];
        if (n is >= 0xFE00 and <= 0xFE0F) return $"Variation Selector-{n - 0xFE00 + 1}";
        if (n is >= 0xE0100 and <= 0xE01EF) return $"Variation Selector-{n - 0xE0100 + 17}";
        if (n is >= 0xE0020 and <= 0xE007E) return $"Tag {(char)(n - 0xE0000)}";
        return $"Unicode {Rune.GetUnicodeCategory(rune)} (U+{n:X4})";
    }

    internal static bool IsUnusual(Rune rune)
    {
        int n = rune.Value;
        if (n is 0x20 or 9 or 10 or 13) return false;
        return Names.ContainsKey(n) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format
            or UnicodeCategory.Control or UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse
            or UnicodeCategory.OtherNotAssigned ||
            n is >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF;
    }

    public IReadOnlyList<CharacterFinding> Analyze(string text, CancellationToken token = default)
        => new CharacterAudit(text, token).Findings();

    internal static bool IsBidi(int n) => n is 0x061C or 0x200E or 0x200F
        or >= 0x202A and <= 0x202E or >= 0x2066 and <= 0x206F;

    internal static void Validate(string text, CancellationToken token)
    {
        for (int i = 0; i < text.Length;)
        {
            if ((i & 4095) < 2) token.ThrowIfCancellationRequested();
            if (Rune.DecodeFromUtf16(text.AsSpan(i), out _, out int consumed) != OperationStatus.Done)
                throw new FormatException($"Invalid UTF-16 sequence at position {i + 1}.");
            i += consumed;
        }
    }

    internal static string Display(Rune rune) => rune.Value switch
    {
        0x20 => "[SPACE]", 9 => "[TAB]", 10 => "[LF]", 13 => "[CR]",
        _ when Rune.IsWhiteSpace(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format or UnicodeCategory.Control
            || rune.Value is 0x034F or >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF
            => $"[U+{rune.Value:X4}]",
        _ => rune.ToString()
    };
}

internal sealed class CharacterAudit
{
    private sealed class Entry(Rune rune, int first)
    {
        public Rune Rune { get; } = rune;
        public int First { get; } = first;
        public int Count { get; set; }
        public int Removed { get; set; }
        public int Replaced { get; set; }
        public HashSet<string> Replacements { get; } = new();
    }
    private readonly Dictionary<int, Entry> entries = new();
    private readonly string original;
    private readonly CancellationToken token;
    public int Removed { get; private set; }
    public int Replaced { get; private set; }

    public CharacterAudit(string text, CancellationToken token)
    {
        original = text;
        this.token = token;
        int offset = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if ((offset & 4095) < 2) token.ThrowIfCancellationRequested();
            if (UnicodeInspectionService.IsUnusual(rune))
            {
                if (!entries.TryGetValue(rune.Value, out var entry))
                    entries[rune.Value] = entry = new(rune, offset);
                entry.Count++;
            }
            offset += rune.Utf16SequenceLength;
        }
    }

    public void Change(Rune rune, string replacement)
    {
        if (replacement.Length == 0) Removed++; else Replaced++;
        if (!entries.TryGetValue(rune.Value, out var entry))
        {
            string value = rune.ToString();
            int first = original.IndexOf(value, StringComparison.Ordinal);
            if (first < 0) return; // A prior operation generated this scalar.
            entries[rune.Value] = entry = new(rune, first);
            for (int i = first; i >= 0; i = original.IndexOf(value, i + value.Length, StringComparison.Ordinal))
            {
                if ((entry.Count & 4095) == 0) token.ThrowIfCancellationRequested();
                entry.Count++;
            }
        }
        if (replacement.Length == 0) entry.Removed++;
        else
        {
            entry.Replaced++;
            if (entry.Replacements.Count < 8)
                entry.Replacements.Add(string.Concat(replacement.EnumerateRunes().Select(UnicodeInspectionService.Display)));
        }
    }

    public IReadOnlyList<CharacterFinding> Findings() => entries.Values.OrderBy(e => e.First)
        .Select(e => new CharacterFinding(UnicodeInspectionService.Display(e.Rune), $"U+{e.Rune.Value:X4}",
            UnicodeInspectionService.NameOf(e.Rune), Rune.GetUnicodeCategory(e.Rune).ToString(),
            e.Count, e.First, e.Removed > 0 && e.Replaced > 0 ? "Removed / replaced"
                : e.Removed > 0 ? (e.Removed < e.Count ? "Partly removed" : "Removed")
                : e.Replaced > 0 ? (e.Replaced < e.Count ? "Partly replaced" : "Replaced") : "Preserved",
            string.Join(" / ", e.Replacements), e.Rune.Utf16SequenceLength)).ToArray();
}
