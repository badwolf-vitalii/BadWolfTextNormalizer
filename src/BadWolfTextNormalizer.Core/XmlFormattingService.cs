using System.IO;
using System.Text;
using System.Xml;

namespace BadWolfTextNormalizer.Core;

public sealed class XmlFormattingService
{
    private sealed class Node(int start, int end, bool element = false)
    {
        public int Start { get; } = start;
        public int End { get; set; } = end;
        public int OpenEnd { get; set; } = end;
        public int CloseStart { get; set; } = end;
        public bool Element { get; } = element;
        public bool Text { get; init; }
        public bool CData { get; init; }
        public bool Preserve { get; init; }
        public List<Node> Children { get; } = new();
    }

    public string Format(string text, IndentStyle style, bool minify, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var preserve = new Queue<bool>();
        using (var sr = new StringReader(text))
        using (var reader = XmlReader.Create(sr, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreWhitespace = false,
            CheckCharacters = true,
            ConformanceLevel = ConformanceLevel.Document
        }))
        {
            while (reader.Read())
            {
                token.ThrowIfCancellationRequested();
                if (reader.Depth > 256) throw new XmlException("XML nesting exceeds 256 levels.");
                if (reader.NodeType == XmlNodeType.Element)
                    preserve.Enqueue(reader.XmlSpace == XmlSpace.Preserve);
            }
        }

        var root = new Node(0, text.Length);
        var stack = new Stack<Node>();
        stack.Push(root);
        for (int i = 0; i < text.Length;)
        {
            token.ThrowIfCancellationRequested();
            int end;
            if (text[i] != '<')
            {
                end = text.IndexOf('<', i);
                if (end < 0) end = text.Length;
                stack.Peek().Children.Add(new Node(i, end) { Text = true });
            }
            else if (text.AsSpan(i).StartsWith("<!--", StringComparison.Ordinal))
            {
                end = text.IndexOf("-->", i + 4, StringComparison.Ordinal) + 3;
                stack.Peek().Children.Add(new Node(i, end));
            }
            else if (text.AsSpan(i).StartsWith("<![CDATA[", StringComparison.Ordinal))
            {
                end = text.IndexOf("]]>", i + 9, StringComparison.Ordinal) + 3;
                stack.Peek().Children.Add(new Node(i, end) { CData = true });
            }
            else if (text.AsSpan(i).StartsWith("<?", StringComparison.Ordinal))
            {
                end = text.IndexOf("?>", i + 2, StringComparison.Ordinal) + 2;
                stack.Peek().Children.Add(new Node(i, end));
            }
            else
            {
                end = TagEnd(text, i, token);
                if (text[i + 1] == '/')
                {
                    Node node = stack.Pop();
                    node.CloseStart = i;
                    node.End = end;
                }
                else
                {
                    var node = new Node(i, end, true) { Preserve = preserve.Dequeue() };
                    stack.Peek().Children.Add(node);
                    if (text[end - 2] != '/') stack.Push(node);
                }
            }
            i = end;
        }

        var output = new StringBuilder(text.Length);
        string indentation = ProcessingOptions.Indentation(style);
        bool first = true;
        foreach (var node in root.Children)
        {
            if (node.Text && IsXmlWhitespace(text.AsSpan(node.Start, node.End - node.Start))) continue;
            if (!first && !minify) output.Append('\n');
            Render(node, 0);
            first = false;
        }
        return output.ToString();

        void AppendRaw(Node node) => output.Append(text.AsSpan(node.Start, node.End - node.Start));
        void Indent(int depth)
        {
            if (minify) return;
            output.Append('\n');
            for (int j = 0; j < depth; j++) output.Append(indentation);
        }
        void Render(Node node, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (!node.Element || node.Preserve || node.Children.Count == 0)
            {
                AppendRaw(node);
                return;
            }

            // Preserve mixed content, CDATA, whitespace-only leaf values, and inline
            // spaces between nodes. Only reflow conventional multiline indentation.
            bool hasElement = node.Children.Any(c => c.Element);
            bool unsafeContent = node.Children.Any(c => c.CData || c.Text &&
                (!IsXmlWhitespace(text.AsSpan(c.Start, c.End - c.Start)) ||
                 !ContainsLineBreak(text.AsSpan(c.Start, c.End - c.Start))));
            if (!hasElement || unsafeContent)
            {
                AppendRaw(node);
                return;
            }

            output.Append(text.AsSpan(node.Start, node.OpenEnd - node.Start));
            foreach (var child in node.Children)
            {
                if (child.Text) continue;
                Indent(depth + 1);
                Render(child, depth + 1);
            }
            Indent(depth);
            output.Append(text.AsSpan(node.CloseStart, node.End - node.CloseStart));
        }
    }

    private static int TagEnd(string text, int start, CancellationToken token)
    {
        char quote = '\0';
        for (int i = start + 1; i < text.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            char c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '\'' or '"') quote = c;
            else if (c == '>') return i + 1;
        }
        throw new XmlException("Unterminated markup.");
    }
    private static bool IsXmlWhitespace(ReadOnlySpan<char> value)
    {
        foreach (char c in value) if (c is not (' ' or '\t' or '\r' or '\n')) return false;
        return true;
    }
    private static bool ContainsLineBreak(ReadOnlySpan<char> value) =>
        value.IndexOf('\n') >= 0 || value.IndexOf('\r') >= 0;
}
