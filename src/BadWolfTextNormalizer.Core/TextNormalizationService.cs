using System.Globalization;
using System.Text;

namespace BadWolfTextNormalizer.Core;

public sealed class TextNormalizationService
{
    public string Normalize(string input, NormalizationOptions options, CancellationToken token = default)
    {
        UnicodeInspectionService.Validate(input, token);
        return Normalize(input, options, new CharacterAudit(input, token), token);
    }

    internal string Normalize(string input, NormalizationOptions o, CharacterAudit audit, CancellationToken token,
        bool startsMidLine = false, bool endsMidLine = false)
    {
        var sb = new StringBuilder(input.Length);
        int offset = 0;
        foreach (Rune rune in input.EnumerateRunes())
        {
            if ((offset & 4095) < 2) token.ThrowIfCancellationRequested();
            string? replacement = Replacement(rune, o);
            if (replacement is null)
                sb.Append(input.AsSpan(offset, rune.Utf16SequenceLength));
            else
            {
                audit.Change(rune, replacement);
                sb.Append(replacement);
            }
            offset += rune.Utf16SequenceLength;
        }

        string result = sb.ToString();
        if (o.UnicodeForm != UnicodeForm.None)
        {
            NormalizationForm form = o.UnicodeForm switch
            {
                UnicodeForm.NFD => NormalizationForm.FormD,
                UnicodeForm.NFKC => NormalizationForm.FormKC,
                UnicodeForm.NFKD => NormalizationForm.FormKD,
                _ => NormalizationForm.FormC
            };
            string normalized = result.Normalize(form);
            if (!string.Equals(result, normalized, StringComparison.Ordinal))
            {
                // Report changed source grapheme clusters without counting unchanged text.
                for (int i = 0; i < result.Length;)
                {
                    if ((i & 4095) < 8) token.ThrowIfCancellationRequested();
                    int length = StringInfo.GetNextTextElementLength(result.AsSpan(i));
                    string cluster = result.Substring(i, length);
                    string after = cluster.Normalize(form);
                    if (cluster != after)
                        foreach (var rune in cluster.EnumerateRunes()) audit.Change(rune, after);
                    i += length;
                }
                result = normalized;
                // Compatibility normalization can introduce characters covered by the selected rules.
                sb.Clear();
                foreach (Rune rune in result.EnumerateRunes())
                {
                    string? replacement = Replacement(rune, o);
                    if (replacement is not null) audit.Change(rune, replacement);
                    sb.Append(replacement ?? rune.ToString());
                }
                result = sb.ToString();
            }
        }
        if (o.CollapseSpaces || o.TrimLeading || o.TrimTrailing || o.CollapseBlankLines || o.LineEndings != LineEndingMode.PreserveOriginal)
            result = ProcessLines(result, o, audit, token, startsMidLine, endsMidLine);
        token.ThrowIfCancellationRequested();
        return result;
    }

    private static string? Replacement(Rune rune, NormalizationOptions o)
    {
        int n = rune.Value;
        if (o.ReplaceSpaces && n is 0x00A0 or 0x1680 or >= 0x2000 and <= 0x200A or 0x202F or 0x205F or 0x3000)
            return " ";
        if (o.RemoveSoftHyphen && n == 0x00AD || o.RemoveZeroWidthSpace && n == 0x200B ||
            o.RemoveBom && n == 0xFEFF || o.RemoveBidiControls && UnicodeInspectionService.IsBidi(n) ||
            o.RemoveJoiners && n is 0x200C or 0x200D or 0x034F)
            return "";
        // Do not remove all Format characters: many have semantic or shaping functions.
        if (o.RemoveOtherInvisible && (n is 0x2060 or 0x180E or 0x2061 or 0x2062 or 0x2063 or 0x2064
            || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control && n is not (9 or 10 or 13)))
            return "";
        if (o.ReplaceQuotes)
        {
            if (n is 0x201C or 0x201D or 0x201E or 0x00AB or 0x00BB) return "\"";
            if (n is 0x2018 or 0x2019 or 0x201A or 0x2039 or 0x203A) return "'";
        }
        if (o.ReplaceDashes && n is >= 0x2010 and <= 0x2015 or 0x2212) return "-";
        if (o.ReplaceEllipsis && n == 0x2026) return "...";
        if (o.ReplaceLigatures)
        {
            string? ligature = n switch { 0xFB00 => "ff", 0xFB01 => "fi", 0xFB02 => "fl", 0xFB03 => "ffi", 0xFB04 => "ffl", _ => null };
            if (ligature is not null) return ligature;
        }
        if (o.ReplaceTabs && n == '\t') return new string(' ', Math.Clamp(o.TabWidth, 1, 16));
        return null;
    }

    private static string ProcessLines(string value, NormalizationOptions o, CharacterAudit audit, CancellationToken token,
        bool startsMidLine, bool endsMidLine)
    {
        var output = new StringBuilder(value.Length);
        bool previousBlank = false;
        int start = 0;
        while (start < value.Length)
        {
            token.ThrowIfCancellationRequested();
            int end = start;
            while (end < value.Length && value[end] is not ('\r' or '\n'))
            {
                if ((end & 4095) == 0) token.ThrowIfCancellationRequested();
                end++;
            }
            int next = end;
            if (next < value.Length && value[next++] == '\r' && next < value.Length && value[next] == '\n') next++;
            int left = start, right = end;
            if (o.TrimLeading && !(start == 0 && startsMidLine))
                while (left < right && value[left] == ' ') { audit.Change(new Rune(' '), ""); left++; }
            if (o.TrimTrailing && !(end == value.Length && endsMidLine))
                while (right > left && value[right - 1] == ' ') { audit.Change(new Rune(' '), ""); right--; }
            bool blank = !(start == 0 && startsMidLine) && !(end == value.Length && endsMidLine);
            for (int i = left; i < right; i++)
                if (value[i] is not (' ' or '\t')) { blank = false; break; }
            if (o.CollapseBlankLines && blank && previousBlank && next > end)
            {
                for (int i = left; i < next; i++) audit.Change(new Rune(value[i]), "");
            }
            else
            {
                bool previousSpace = false;
                for (int i = left; i < right; i++)
                {
                    if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                    char c = value[i];
                    if (o.CollapseSpaces && c == ' ' && previousSpace) audit.Change(new Rune(' '), "");
                    else output.Append(c);
                    previousSpace = c == ' ';
                }
                if (next > end)
                {
                    string ending = value.Substring(end, next - end);
                    string target = o.LineEndings switch
                    {
                        LineEndingMode.Windows => "\r\n",
                        LineEndingMode.Unix => "\n",
                        _ => ending
                    };
                    if (ending != target)
                    {
                        if (ending == "\r\n" && target == "\n") audit.Change(new Rune('\r'), "");
                        else audit.Change(new Rune(ending[0]), target);
                    }
                    output.Append(target);
                }
            }
            previousBlank = blank;
            start = next;
        }
        return output.ToString();
    }
}
