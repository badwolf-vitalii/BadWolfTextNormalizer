using System.Text;
using System.Text.Json;

namespace BadWolfTextNormalizer.Core;

public sealed class JsonFormattingService
{
    public string Format(string text, IndentStyle style, bool minify, CancellationToken token = default)
    {
        // Validation is separate from formatting: never serialize values back from a DOM.
        token.ThrowIfCancellationRequested();
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 256 });
        token.ThrowIfCancellationRequested();
        var output = new StringBuilder(text.Length);
        string indent = ProcessingOptions.Indentation(style);
        int depth = 0;
        bool quoted = false, escaped = false;
        char previous = '\0';
        void NewLine()
        {
            if (minify) return;
            output.Append('\n');
            for (int i = 0; i < depth; i++) output.Append(indent);
        }
        for (int i = 0; i < text.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            char c = text[i];
            if (quoted)
            {
                output.Append(c);
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') { quoted = false; previous = '"'; }
                continue;
            }
            if (c is ' ' or '\t' or '\r' or '\n') continue;
            if (c is '}' or ']')
            {
                depth--;
                if (previous is not ('{' or '[')) NewLine();
                output.Append(c);
            }
            else
            {
                if (previous is '{' or '[' or ',') NewLine();
                output.Append(c);
                if (c is '{' or '[') depth++;
                else if (c == ':' && !minify) output.Append(' ');
                else if (c == '"') quoted = true;
            }
            previous = c;
        }
        return output.ToString();
    }
}
