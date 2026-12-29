// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using Microsoft.CodeAnalysis.Text;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class DockerfileOutlineParser
{
    internal static void Parse(string text, OutlineNode root, CancellationToken cancellationToken, int? locatePosition = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var lines = SourceText.From(text).Lines;
        OutlineNode? stage = null;
        int remaining = OutlineParser.MaxNodes;
        char escape = '\\';
        int index = 0;
        while (index < lines.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = lines[index++];
            int start = SkipSpace(text, line.Start, line.End);
            if (start == line.End)
            {
                continue;
            }

            if (text[start] == '#')
            {
                if (remaining == OutlineParser.MaxNodes && line.End - start <= 64 &&
                    text.Substring(start + 1, line.End - start - 1).Replace(" ", string.Empty).Equals("escape=`", StringComparison.OrdinalIgnoreCase))
                {
                    escape = '`';
                }

                continue;
            }

            int word = start;
            while (word < line.End && !char.IsWhiteSpace(text[word]))
            {
                word++;
            }

            string command = word - start > 20 ? string.Empty : text.Substring(start, word - start).ToUpperInvariant();
            OutlineKind? kind = command switch
            {
                "FROM" => OutlineKind.Section,
                "ARG" or "ENV" => OutlineKind.Field,
                "RUN" or "CMD" or "ENTRYPOINT" or "ONBUILD" => OutlineKind.Function,
                "ADD" or "COPY" or "EXPOSE" or "HEALTHCHECK" or "LABEL" or "MAINTAINER" or "SHELL" or
                    "STOPSIGNAL" or "USER" or "VOLUME" or "WORKDIR" => OutlineKind.Property,
                _ => null
            };

            int name = start;
            int end = TrimEnd(line.End, start);
            int nameEnd = Continued(line.Start, end) ? TrimEnd(end - 1, start) : end;
            while (index < lines.Count && Continued(line.Start, end))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var next = lines[index++];
                int first = SkipSpace(text, next.Start, next.End);
                if (first < next.End && text[first] != '#')
                {
                    line = next;
                    end = TrimEnd(line.End, first);
                }
            }

            if (kind == null)
            {
                continue;
            }

            bool incomplete = Continued(line.Start, end);
            if (command == "FROM")
            {
                stage?.EndAt(start);
                stage = null;

                // The last word is the stage alias, or the image when no alias is present.
                nameEnd = name = end;
                while (name > line.Start && !char.IsWhiteSpace(text[name - 1]))
                {
                    name--;
                }
            }
            else if (command is "RUN" or "COPY" or "ADD")
            {
                foreach (var marker in Documents(text, word, line.End, escape))
                {
                    bool closed = false;
                    while (index < lines.Count)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        line = lines[index++];
                        int value = line.Start;
                        while (marker.Tabs && value < line.End && text[value] == '\t')
                        {
                            value++;
                        }

                        if (line.End - value == marker.Length && string.CompareOrdinal(text, value, text, marker.Start, marker.Length) == 0)
                        {
                            closed = true;
                            break;
                        }
                    }

                    if (!closed)
                    {
                        incomplete = true;
                        break;
                    }
                }
            }

            if (remaining-- == 0 && !locatePosition.HasValue)
            {
                root.IsTruncated = true;
                if (stage != null)
                {
                    stage.IsTruncated = true;
                }

                return;
            }

            var span = new AnchorPointTextSpan(name, nameEnd - name);
            int limit = command == "FROM" ? text.Length : line.EndIncludingLineBreak;
            var node = new OutlineNode(text.Substring(name, Math.Min(span.Length, 256)), kind.Value, span, start, limit)
            {
                IsNameTruncated = span.Length > 256,
                IsTruncated = incomplete
            };
            (stage ?? root).Add(node, locatePosition);
            if (command == "FROM")
            {
                stage = node;
            }
        }

        bool Continued(int start, int end) =>
            end > start && text[end - 1] == escape && (end == start + 1 || text[end - 2] != escape);

        int TrimEnd(int end, int start)
        {
            while (end > start && char.IsWhiteSpace(text[end - 1]))
            {
                end--;
            }

            return end;
        }
    }

    private static IEnumerable<(int Start, int Length, bool Tabs)> Documents(string text, int start, int end, char escape)
    {
        char quote = '\0';
        int arithmeticDepth = 0;
        for (int i = start; i + 1 < end; i++)
        {
            char c = text[i];
            if (c == escape && quote != '\'')
            {
                i++;
            }
            else if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '\'' or '"')
            {
                quote = c;
            }
            else if (c == '#' && (i == start || char.IsWhiteSpace(text[i - 1])))
            {
                while (i < end && text[i] is not ('\r' or '\n'))
                {
                    i++;
                }
            }
            else if (c == '(' && (arithmeticDepth > 0 || text[i + 1] == '('))
            {
                arithmeticDepth++;
            }
            else if (c == ')' && arithmeticDepth > 0)
            {
                arithmeticDepth--;
            }
            else if (arithmeticDepth == 0 && c == '<' && text[i + 1] == '<')
            {
                // A heredoc starts a word, optionally after a file descriptor.
                int prefix = i;
                while (prefix > start && char.IsDigit(text[prefix - 1]))
                {
                    prefix--;
                }

                if ((prefix > start && !char.IsWhiteSpace(text[prefix - 1])) || (i + 2 < end && text[i + 2] == '<'))
                {
                    continue;
                }

                i += 2;
                bool tabs = i < end && text[i] == '-';
                i = SkipSpace(text, tabs ? i + 1 : i, end);
                bool quoted = i < end && text[i] is '\'' or '"';
                int marker = quoted ? ++i : i;
                while (i < end && (quoted ? text[i] != text[marker - 1] :
                           !char.IsWhiteSpace(text[i]) && text[i] is not (';' or '>' or '<')))
                {
                    i++;
                }

                if (marker < i)
                {
                    yield return (marker, i - marker, tabs);
                }
            }
        }
    }

    private static int SkipSpace(string text, int position, int end)
    {
        while (position < end && char.IsWhiteSpace(text[position]))
        {
            position++;
        }

        return position;
    }
}
