// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class StylesheetOutlineParser
{
    internal static void Parse(string text, OutlineNode root, OutlineFormat format, CancellationToken cancellationToken, int? locatePosition = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = new Stack<OutlineNode>();
        path.Push(root);
        bool less = format == OutlineFormat.Less;
        int remaining = OutlineProtocol.MaxNodes;
        int maxDepth = locatePosition.HasValue ? OutlineProtocol.MaxLocateDepth : OutlineProtocol.MaxDepth;
        int start = -1;
        int end = 0;
        int groups = 0;
        int braces = 0;
        for (int i = 0; i < text.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                continue;
            }

            if (c == '/' && i + 1 < text.Length)
            {
                if (text[i + 1] == '*')
                {
                    int close = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (close < 0)
                    {
                        break;
                    }

                    i = close + 1;
                    continue;
                }

                // Preserve unquoted URLs inside url(...).
                if (groups == 0 && text[i + 1] == '/')
                {
                    while (i + 1 < text.Length && text[i + 1] is not ('\r' or '\n'))
                    {
                        i++;
                    }

                    continue;
                }
            }

            if (start < 0)
            {
                start = i;
            }

            if (c == '\\')
            {
                i++;
            }
            else if (c is '\'' or '"' || (less && c == '`'))
            {
                while (++i < text.Length && text[i] != c)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (text[i] == '\\')
                    {
                        i++;
                    }
                }
            }
            else if (c == '{' && (braces > 0 || (i > 0 && text[i - 1] is '#' or '@' or '$')))
            {
                // Interpolation belongs to the selector or value.
                braces++;
            }
            else if (c == '}' && braces > 0)
            {
                braces--;
            }
            else if (c is '(' or '[')
            {
                groups++;
            }
            else if (groups > 0 && c is ')' or ']')
            {
                groups--;
            }
            else if (braces == 0 && groups == 0 && c is '{' or ';' or '}')
            {
                if (start < i && Describe(text, start, end, less, c == '{') is { } symbol)
                {
                    if ((remaining-- == 0 && !locatePosition.HasValue) || path.Count > maxDepth)
                    {
                        foreach (var ancestor in path)
                        {
                            ancestor.IsTruncated = true;
                        }

                        return;
                    }

                    int length = symbol.End - symbol.Start;
                    int limit = c == '{' ? text.Length : c == ';' ? i + 1 : end;
                    var node = new OutlineNode(
                        text.Substring(symbol.Start, Math.Min(length, 256)),
                        symbol.Kind,
                        new(symbol.Start, length),
                        start,
                        limit)
                    {
                        IsNameTruncated = length > 256
                    };
                    path.Peek().Add(node, locatePosition);
                    if (c == '{')
                    {
                        path.Push(node);
                    }
                }
                else if (c == '{')
                {
                    braces++;
                }

                if (c == '}' && path.Count > 1)
                {
                    path.Pop().EndAt(i + 1);
                }

                start = -1;
                continue;
            }

            end = i + 1;
        }

        // Open rules are navigable, but their definitions are incomplete.
        while (path.Count > 1)
        {
            path.Pop().IsTruncated = true;
        }
    }

    private static (int Start, int End, OutlineKind Kind)? Describe(string text, int start, int end, bool less, bool block)
    {
        int nameEnd = IdentifierEnd(start + 1);
        int next = nameEnd;
        while (next < end && char.IsWhiteSpace(text[next]))
        {
            next++;
        }

        if (text[start] == (less ? '@' : '$') && nameEnd > start + 1 && next < end && text[next] == ':')
        {
            return (start, nameEnd, OutlineKind.Field);
        }

        if (!block)
        {
            return null;
        }

        if (less && text[start] is '.' or '#' && nameEnd > start + 1 && next < end && text[next] == '(')
        {
            return (start, nameEnd, OutlineKind.Function);
        }

        if (text[start] == '@' && next > nameEnd && next < end && nameEnd - start <= "@keyframes".Length)
        {
            string directive = text.Substring(start, nameEnd - start);
            if (directive == "@keyframes" || (!less && directive is "@mixin" or "@function"))
            {
                int stop = IdentifierEnd(next);
                if (stop > next)
                {
                    return (next, stop, directive == "@keyframes" ? OutlineKind.CssRule : OutlineKind.Function);
                }
            }
        }

        return (start, end, OutlineKind.CssRule);

        int IdentifierEnd(int offset)
        {
            while (offset < end && (char.IsLetterOrDigit(text[offset]) || text[offset] is '-' or '_'))
            {
                offset++;
            }

            return offset;
        }
    }
}
