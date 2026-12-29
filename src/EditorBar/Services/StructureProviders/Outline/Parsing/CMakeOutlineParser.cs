// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class CMakeOutlineParser
{
    internal static void Parse(string text, OutlineNode root, CancellationToken cancellationToken, int? locatePosition = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var blocks = new Stack<(OutlineNode Node, string Close)>();
        blocks.Push((root, string.Empty));
        int remaining = OutlineParser.MaxNodes;
        int maxDepth = locatePosition.HasValue ? OutlineProtocol.MaxLocateDepth : OutlineProtocol.MaxDepth;
        int start = 0;
        string command = string.Empty;
        using var tokens = ReadTokens(text, cancellationToken).GetEnumerator();
        while (tokens.MoveNext())
        {
            var token = tokens.Current;
            if (token.Kind != '(')
            {
                start = token.Start;
                int length = token.End - start;
                command = token.Kind == 'w' && length <= 24 ? text.Substring(start, length).ToLowerInvariant() : string.Empty;
                continue;
            }

            // Consume even unrecognized calls so nested parentheses never become commands.
            int depth = 1;
            int name = 0;
            int nameEnd = 0;
            bool testKeyword = command == "add_test";
            while (depth > 0 && tokens.MoveNext())
            {
                token = tokens.Current;
                if (token.Kind == '(')
                {
                    depth++;
                }
                else if (token.Kind == ')')
                {
                    depth--;
                }
                else if (depth == 1 && nameEnd == 0)
                {
                    if (!testKeyword || token.End - token.Start != 4 ||
                        string.Compare(text, token.Start, "NAME", 0, 4, StringComparison.OrdinalIgnoreCase) != 0)
                    {
                        name = token.Start;
                        nameEnd = token.End;
                    }

                    testKeyword = false;
                }
            }

            int end = depth == 0 ? token.End : text.Length;
            string current = command;
            command = string.Empty;
            if (depth == 0 && blocks.Count > 1 && blocks.Peek().Close == current)
            {
                blocks.Pop().Node.EndAt(end);
                continue;
            }

            OutlineKind? kind = current switch
            {
                "function" or "macro" => OutlineKind.Function,
                "project" => OutlineKind.Namespace,
                "add_library" or "add_executable" or "add_custom_target" => OutlineKind.Class,
                "add_test" => OutlineKind.Method,
                "option" => OutlineKind.Constant,
                "add_subdirectory" => OutlineKind.Section,
                _ => null
            };
            if (kind == null || nameEnd <= name)
            {
                continue;
            }

            if ((remaining-- == 0 && !locatePosition.HasValue) || blocks.Count > maxDepth)
            {
                foreach (var block in blocks)
                {
                    block.Node.IsTruncated = true;
                }

                return;
            }

            var span = new AnchorPointTextSpan(name, nameEnd - name);
            bool opens = kind == OutlineKind.Function;
            var node = new OutlineNode(text.Substring(name, Math.Min(256, span.Length)), kind.Value, span, start, opens ? text.Length : end)
            {
                IsNameTruncated = span.Length > 256,
                IsTruncated = depth != 0
            };
            blocks.Peek().Node.Add(node, locatePosition);
            if (opens)
            {
                blocks.Push((node, "end" + current));
            }
        }

        while (blocks.Count > 1)
        {
            blocks.Pop().Node.IsTruncated = true;
        }
    }

    private static IEnumerable<(char Kind, int Start, int End)> ReadTokens(string text, CancellationToken cancellationToken)
    {
        for (int i = 0; i < text.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            int start = i;
            if (c is '(' or ')')
            {
                yield return (c, start, ++i);
                continue;
            }

            if (c == '#')
            {
                i++;
            }

            // Bracket arguments and comments close with the same number of '=' characters.
            if (i < text.Length && text[i] == '[')
            {
                int marker = i + 1;
                while (marker < text.Length && text[marker] == '=')
                {
                    marker++;
                }

                if (marker < text.Length && text[marker] == '[')
                {
                    string close = "]" + new string('=', marker - i - 1) + "]";
                    int end = text.IndexOf(close, marker + 1, StringComparison.Ordinal);
                    i = end < 0 ? text.Length : end + close.Length;
                    if (c != '#')
                    {
                        yield return ('q', marker + 1, end < 0 ? text.Length : end);
                    }

                    continue;
                }
            }

            if (c == '#')
            {
                while (i < text.Length && text[i] is not ('\r' or '\n'))
                {
                    i++;
                }

                continue;
            }

            bool quoted = c == '"';
            if (quoted)
            {
                start = ++i;
            }

            bool inString = quoted;
            while (i < text.Length)
            {
                if (text[i] == '"')
                {
                    if (quoted)
                    {
                        break;
                    }

                    inString = !inString;
                }
                else if (!inString && (char.IsWhiteSpace(text[i]) || text[i] is '(' or ')' or '#'))
                {
                    break;
                }

                i += text[i] == '\\' && i + 1 < text.Length ? 2 : 1;
            }

            yield return (quoted ? 'q' : 'w', start, i);
            if (quoted && i < text.Length)
            {
                i++;
            }
        }
    }
}
