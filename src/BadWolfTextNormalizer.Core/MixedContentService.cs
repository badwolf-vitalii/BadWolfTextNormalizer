using System.Text;
using System.Text.Json;
using System.Xml;

namespace BadWolfTextNormalizer.Core;

internal sealed record StructuredBlock(int Start, int End, FormatMode Mode, string? Formatted, string? Error)
{
    public bool Valid => Error is null;
}

internal sealed class MixedContentService
{
    private readonly JsonFormattingService json = new();
    private readonly XmlFormattingService xml = new();

    // Locate complete lexical regions before validating them. A valid outer block owns
    // everything inside it, including braces in strings and XML markup in CDATA.
    internal IReadOnlyList<StructuredBlock> Scan(string input, ProcessingOptions options, CancellationToken token)
    {
        var blocks = new List<StructuredBlock>();
        int leading = SkipWhitespace(input, 0, token);
        if (leading < input.Length && input[leading] == '\uFEFF') leading = SkipWhitespace(input, leading + 1, token);

        for (int i = 0; i < input.Length;)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            char c = input[i];
            FormatMode mode;
            int end;
            bool complete;
            if (c is '{' or '[' && LooksLikeJson(input, i, token))
            {
                mode = FormatMode.Json;
                (end, complete) = ReadJsonRegion(input, i, token);
            }
            else if (c == '<' && LooksLikeXml(input, i))
            {
                mode = FormatMode.Xml;
                (end, complete) = ReadXmlRegion(input, i, token);
            }
            else
            {
                i++;
                continue;
            }

            string? formatted = null, error = null;
            if (!complete)
            {
                error = $"Unterminated or malformed {mode.ToString().ToUpperInvariant()} block.";
            }
            else
            {
                string candidate = input.Substring(i, end - i);
                try
                {
                    formatted = mode == FormatMode.Json
                        ? json.Format(candidate, options.JsonIndent, options.Minify, token)
                        : xml.Format(candidate, options.XmlIndent, options.Minify, token);
                }
                catch (JsonException ex) { error = ex.Message; }
                catch (XmlException ex) { error = ex.Message; }
            }

            // Numeric bracketed log prefixes (timestamps, thread identifiers, etc.)
            // are ordinary text unless they have recognizable JSON syntax.
            if (mode == FormatMode.Json && c == '[' && error is not null &&
                IsAmbiguousArray(input, i, end, complete, token))
            {
                // For an ambiguous unterminated bracket, continue scanning after the
                // opening character so later independent structured blocks are found.
                i = complete ? end : i + 1;
                continue;
            }

            // An isolated comment or PI is not a document. Keep it protected rather
            // than applying text rules to markup; a complete XML document needs a root.
            blocks.Add(new(i, end, mode, formatted, error));
            i = end;
        }

        // Preserve the established invalid-document behavior for a leading object
        // with malformed keys (e.g. {bad:1}), while ordinary brace placeholders in
        // the middle of prose are not automatically treated as JSON.
        if (blocks.Count == 0 && leading < input.Length && input[leading] == '{' &&
            input.AsSpan(leading).IndexOf(':') >= 0)
        {
            var (end, _) = ReadJsonRegion(input, leading, token);
            blocks.Add(new(leading, end, FormatMode.Json, null, "Invalid JSON object."));
        }
        return blocks;
    }

    private static bool LooksLikeJson(string text, int start, CancellationToken token)
    {
        int p = SkipWhitespace(text, start + 1, token);
        if (p == text.Length) return true;
        char c = text[p];
        if (text[start] == '{')
            return c is '"' or '}' or '\'' or '\u201C' or '\u201D';
        if (c is '"' or '[' or '{' or ']' or '-' or '\'' or '\u201C' or '\u201D' || char.IsAsciiDigit(c)) return true;
        return text.AsSpan(p).StartsWith("true", StringComparison.Ordinal) ||
               text.AsSpan(p).StartsWith("false", StringComparison.Ordinal) ||
               text.AsSpan(p).StartsWith("null", StringComparison.Ordinal);
    }

    private static bool IsAmbiguousArray(string text, int start, int end, bool complete, CancellationToken token)
    {
        int p = SkipWhitespace(text, start + 1, token);
        if (p >= end || p >= text.Length) return false;
        if (text[p] is not '-' && !char.IsAsciiDigit(text[p])) return false;
        // A date/time label must not suppress a later valid block. Delimiters,
        // quoted elements, or nested containers indicate actual JSON intent.
        for (int i = p; i < end; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            if (text[i] is ',' or '"' or '\'' or '{' or '[') return false;
        }
        return complete || (start > 0 && !OnlyWhitespace(text, 0, start, token));
    }

    private static (int End, bool Complete) ReadJsonRegion(string text, int start, CancellationToken token)
    {
        int depth = 0;
        bool quoted = false, escaped = false;
        for (int i = start; i < text.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            char c = text[i];
            if (quoted)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') quoted = false;
                continue;
            }
            if (c == '"') quoted = true;
            else if (c is '{' or '[') depth++;
            else if (c is '}' or ']')
            {
                if (--depth == 0) return (i + 1, true);
            }
        }
        return (text.Length, false);
    }

    private static bool LooksLikeXml(string text, int start)
    {
        if (start + 1 >= text.Length) return false;
        char c = text[start + 1];
        return IsNameStart(c) || c == '?' ||
               text.AsSpan(start).StartsWith("<!--", StringComparison.Ordinal) ||
               text.AsSpan(start).StartsWith("<!DOCTYPE", StringComparison.Ordinal) ||
               text.AsSpan(start).StartsWith("<![CDATA[", StringComparison.Ordinal);
    }

    private static bool IsNameStart(char c) => char.IsLetter(c) || char.IsHighSurrogate(c) || c is '_' or ':';

    private static (int End, bool Complete) ReadXmlRegion(string text, int start, CancellationToken token)
    {
        int p = start;
        int depth = 0;
        bool rootStarted = false;
        // Lexically skip prolog and nested markup. XML validation is always done
        // by the secure XmlReader in XmlFormattingService, never by this scanner.
        while (p < text.Length)
        {
            token.ThrowIfCancellationRequested();
            if (text[p] != '<')
            {
                if (!rootStarted)
                {
                    int next = SkipWhitespace(text, p, token);
                    if (next == text.Length || text[next] != '<') return (p, true);
                    p = next;
                    continue;
                }
                int nextTag = text.IndexOf('<', p);
                if (nextTag < 0) return (text.Length, false);
                p = nextTag;
            }

            var span = text.AsSpan(p);
            if (span.StartsWith("<!--", StringComparison.Ordinal))
            {
                int end = text.IndexOf("-->", p + 4, StringComparison.Ordinal);
                if (end < 0) return (text.Length, false);
                p = end + 3;
                continue;
            }
            if (span.StartsWith("<![CDATA[", StringComparison.Ordinal))
            {
                int end = text.IndexOf("]]>", p + 9, StringComparison.Ordinal);
                if (end < 0) return (text.Length, false);
                p = end + 3;
                if (!rootStarted) return (p, true);
                continue;
            }
            if (span.StartsWith("<?", StringComparison.Ordinal))
            {
                int end = text.IndexOf("?>", p + 2, StringComparison.Ordinal);
                if (end < 0) return (text.Length, false);
                p = end + 2;
                continue;
            }
            if (span.StartsWith("<!DOCTYPE", StringComparison.Ordinal))
            {
                int end = ReadTagEnd(text, p, true, token);
                if (end < 0) return (text.Length, false);
                p = end;
                continue;
            }
            if (p + 1 >= text.Length) return (text.Length, false);
            bool closing = text[p + 1] == '/';
            int name = p + (closing ? 2 : 1);
            if (name >= text.Length || !IsNameStart(text[name]))
                return (!rootStarted && p > start ? p : text.Length, false);
            int tagEnd = ReadTagEnd(text, p, false, token);
            if (tagEnd < 0) return (text.Length, false);
            if (closing)
            {
                if (!rootStarted) return (tagEnd, true);
                depth--;
            }
            else
            {
                rootStarted = true;
                if (text[tagEnd - 2] != '/') depth++;
            }
            p = tagEnd;
            if (rootStarted && depth == 0)
            {
                // Consume trailing comments and PIs belonging to this document,
                // but never the declaration or root of an adjacent document.
                while (p < text.Length)
                {
                    int q = SkipWhitespace(text, p, token);
                    var tail = text.AsSpan(q);
                    int end;
                    if (tail.StartsWith("<!--", StringComparison.Ordinal))
                    {
                        end = text.IndexOf("-->", q + 4, StringComparison.Ordinal);
                        if (end < 0) return (text.Length, false);
                        p = end + 3;
                    }
                    else if (tail.StartsWith("<?", StringComparison.Ordinal) &&
                             !tail.StartsWith("<?xml", StringComparison.Ordinal))
                    {
                        end = text.IndexOf("?>", q + 2, StringComparison.Ordinal);
                        if (end < 0) return (text.Length, false);
                        p = end + 2;
                    }
                    else break;
                }
                return (p, true);
            }
        }
        return (p, !rootStarted || depth == 0);
    }

    private static int ReadTagEnd(string text, int start, bool doctype, CancellationToken token)
    {
        char quote = '\0';
        int brackets = 0;
        for (int i = start + 1; i < text.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            char c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') { quote = c; continue; }
            if (doctype && text.AsSpan(i).StartsWith("<!--", StringComparison.Ordinal))
            {
                int commentEnd = text.IndexOf("-->", i + 4, StringComparison.Ordinal);
                if (commentEnd < 0) return -1;
                i = commentEnd + 2;
                continue;
            }
            if (doctype && c == '[') brackets++;
            else if (doctype && c == ']' && brackets > 0) brackets--;
            else if (c == '>' && brackets == 0) return i + 1;
        }
        return -1;
    }

    internal static int SkipWhitespace(string text, int start, CancellationToken token)
    {
        while (start < text.Length && char.IsWhiteSpace(text[start]))
        {
            if ((start & 4095) == 0) token.ThrowIfCancellationRequested();
            start++;
        }
        return start;
    }

    internal static bool OnlyWhitespace(string text, int start, int end, CancellationToken token, bool allowBom = false)
    {
        for (int i = start; i < end; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            if (!char.IsWhiteSpace(text[i]) && !(allowBom && i == 0 && text[i] == '\uFEFF')) return false;
        }
        return true;
    }

    internal static string Render(string input, IReadOnlyList<StructuredBlock> blocks, ProcessingOptions options,
        TextNormalizationService normalization, CharacterAudit audit, CancellationToken token)
    {
        var output = new StringBuilder(input.Length);
        int start = 0;
        foreach (var block in blocks)
        {
            token.ThrowIfCancellationRequested();
            if (block.Start > start)
                output.Append(normalization.Normalize(input.Substring(start, block.Start - start), options.Normalization,
                    audit, token, startsMidLine: start > 0, endsMidLine: true));
            if (block.Valid) output.Append(block.Formatted);
            else output.Append(input.AsSpan(block.Start, block.End - block.Start));
            start = block.End;
        }
        if (start < input.Length)
            output.Append(normalization.Normalize(input[start..], options.Normalization, audit, token, startsMidLine: start > 0));
        return output.ToString();
    }
}
