// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class MarkdownOutlineParser
{
    public static void Parse(string text, OutlineNode root, CancellationToken cancellationToken, int? locatePosition = null)
    {
        var sections = new Stack<(int Level, OutlineNode Node)>();
        sections.Push((0, root));
        int count = 0;
        char fence = '\0';
        int fenceLength = 0;
        AnchorPointTextSpan? previous = null;
        int position = FirstContentPosition(text, cancellationToken);
        while (position < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = position;
            var raw = ReadLine(text, ref position);
            var content = raw.TrimStart(' ');
            int indent = raw.Length - content.Length;
            content = content.TrimEnd();

            var candidate = previous;
            previous = null;
            if (indent > 3 || content.Length == 0 || content[0] == '\t')
            {
                continue;
            }

            char marker = content[0];
            int run = 1;
            while (run < content.Length && content[run] == marker)
            {
                run++;
            }

            if (fenceLength > 0)
            {
                if (marker == fence && run >= fenceLength && run == content.Length)
                {
                    fenceLength = 0;
                }

                continue;
            }

            if (marker is '~' or '`' && run >= 3 && (marker != '`' || content.Slice(run).IndexOf('`') < 0))
            {
                fence = marker;
                fenceLength = run;
                continue;
            }

            int level;
            int nameStart = start + indent;
            string name;
            if (marker == '#' && run <= 6 && (run == content.Length || IsSpace(content[run])))
            {
                level = run;
                name = ReadHeading(content, run, out int offset);
                nameStart += offset;
            }
            else if (marker is '=' or '-' && run == content.Length && candidate is { } title)
            {
                level = marker == '=' ? 1 : 2;
                start = title.Start;
                var titleText = text.AsSpan(start, title.Length);
                nameStart = start + titleText.Length - titleText.TrimStart().Length;
                name = titleText.Trim().ToString();
            }
            else
            {
                if (marker != '>' && !(marker is '-' or '+' or '*' && (run == content.Length || IsSpace(content[1]))))
                {
                    previous = new AnchorPointTextSpan(start, raw.Length);
                }

                continue;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (count == OutlineParser.MaxNodes && !locatePosition.HasValue)
            {
                while (sections.Count > 1)
                {
                    var section = sections.Pop();
                    section.Node.IsTruncated = section.Level < level;
                    section.Node.EndAt(start);
                }

                root.IsTruncated = true;
                break;
            }

            while (sections.Peek().Level >= level)
            {
                sections.Pop().Node.EndAt(start);
            }

            var span = new AnchorPointTextSpan(nameStart, name.Length);
            var heading = new OutlineNode(name, OutlineKind.Heading, span, start, text.Length, level);
            sections.Peek().Node.Add(heading, locatePosition);
            sections.Push((level, heading));
            count++;
        }
    }

    private static ReadOnlySpan<char> ReadLine(string text, ref int position)
    {
        int start = position;
        while (position < text.Length && text[position] is not ('\r' or '\n' or '\u0085' or '\u2028' or '\u2029'))
        {
            position++;
        }

        var line = text.AsSpan(start, position - start);
        if (position < text.Length && text[position++] == '\r' && position < text.Length && text[position] == '\n')
        {
            position++;
        }

        return line;
    }

    private static int FirstContentPosition(string text, CancellationToken cancellationToken)
    {
        int position = 0;
        if (!text.StartsWith("---", StringComparison.Ordinal) || !ReadLine(text, ref position).TrimEnd().SequenceEqual("---".AsSpan()))
        {
            return 0;
        }

        int afterRule = position;
        while (position < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = ReadLine(text, ref position).TrimEnd();
            if (line.SequenceEqual("---".AsSpan()) || line.SequenceEqual("...".AsSpan()))
            {
                return position;
            }
        }

        // A lone opening rule does not start front matter.
        return afterRule;
    }

    private static string ReadHeading(ReadOnlySpan<char> content, int level, out int offset)
    {
        offset = level;
        while (offset < content.Length && IsSpace(content[offset]))
        {
            offset++;
        }

        int end = content.Length;
        while (end > offset && content[end - 1] == '#')
        {
            end--;
        }

        if (end < content.Length && !IsSpace(content[end - 1]))
        {
            end = content.Length;
        }

        return content.Slice(offset, end - offset).TrimEnd().ToString();
    }

    private static bool IsSpace(char c) => c is ' ' or '\t';
}
