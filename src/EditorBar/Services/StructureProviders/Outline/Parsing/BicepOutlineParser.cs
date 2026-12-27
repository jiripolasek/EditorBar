// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class BicepOutlineParser
{
    internal static void Parse(string text, OutlineNode root, CancellationToken cancellationToken, int? locatePosition = null)
    {
        var path = new Stack<(int Depth, OutlineNode Node)>();
        path.Push((-1, root));
        var delimiters = new Stack<char>();
        int remaining = OutlineParser.MaxNodes;
        int maxDepth = locatePosition.HasValue ? OutlineProtocol.MaxLocateDepth : OutlineProtocol.MaxDepth;
        int decorator = -1;
        bool first = true;
        for (int i = 0; i < text.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            char c = text[i];
            if (c is '\r' or '\n')
            {
                first = true;
                i++;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '#' || (c == '/' && i + 1 < text.Length && text[i + 1] == '/'))
            {
                while (i < text.Length && text[i] is not ('\r' or '\n'))
                {
                    i++;
                }

                continue;
            }

            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    break;
                }

                i = end + 2;
                continue;
            }

            int depth = delimiters.Count;
            if (c is '{' or '[' or '(')
            {
                if (depth == maxDepth)
                {
                    Truncate();
                    return;
                }

                delimiters.Push(c);
                first = c == '{';
                i++;
                continue;
            }

            if (c is '}' or ']' or ')')
            {
                if (depth > 0)
                {
                    Close(depth, i);
                    delimiters.Pop();
                }

                first = false;
                i++;
                continue;
            }

            bool inObject = depth > 0 && delimiters.Peek() == '{';
            if (first && c == '@' && depth == 0)
            {
                Close(depth, i);
                if (decorator < 0)
                {
                    decorator = i;
                }
            }

            if (first && (depth == 0 || (inObject && decorator < 0)) && Describe(text, i, inObject) is { } symbol)
            {
                Close(depth, i);
                if ((remaining-- == 0 && !locatePosition.HasValue) || path.Count > maxDepth)
                {
                    Truncate();
                    return;
                }

                var (kind, span) = symbol;
                var label = text.Substring(span.Start, Math.Min(span.Length, 256));
                var item = new OutlineNode(label, kind, span, decorator >= 0 ? decorator : i, text.Length)
                {
                    IsNameTruncated = label.Length < span.Length
                };
                path.Peek().Node.Add(item, locatePosition);
                path.Push((depth, item));
                decorator = -1;
            }

            first = c == ',' && inObject;
            i = c == '\'' ? SkipString(text, i) : i + 1;
        }

        if (delimiters.Count > 0)
        {
            Truncate();
        }

        void Close(int depth, int position)
        {
            while (path.Peek().Depth >= depth)
            {
                path.Pop().Node.EndAt(position);
            }
        }

        void Truncate()
        {
            foreach (var item in path)
            {
                item.Node.IsTruncated = true;
            }
        }
    }

    private static (OutlineKind Kind, AnchorPointTextSpan Name)? Describe(string text, int start, bool inObject)
    {
        int end = start;
        if (inObject && text[start] == '\'')
        {
            end = SkipString(text, start);
            if (end > start + 2 && text[end - 1] == '\'' && AtColon(text, end))
            {
                return (OutlineKind.Property, new AnchorPointTextSpan(start + 1, end - start - 2));
            }

            return null;
        }

        end = IdentifierEnd(text, start);
        if (end == start)
        {
            return null;
        }

        if (inObject && AtColon(text, end))
        {
            return (OutlineKind.Property, new AnchorPointTextSpan(start, end - start));
        }

        OutlineKind? kind = text.AsSpan(start, end - start) switch
        {
            "resource" => OutlineKind.Class,
            "module" => OutlineKind.Namespace,
            "param" => OutlineKind.Parameter,
            "type" => OutlineKind.TypeAlias,
            "func" => OutlineKind.Function,
            "var" or "metadata" => OutlineKind.Field,
            "output" or "assert" => OutlineKind.Property,
            _ => null
        };
        if (kind == null || (inObject && kind != OutlineKind.Class))
        {
            return null;
        }

        int nameStart = SkipSpace(text, end);
        int nameEnd = IdentifierEnd(text, nameStart);
        return nameEnd == nameStart ? null : (kind.Value, new AnchorPointTextSpan(nameStart, nameEnd - nameStart));
    }

    private static bool AtColon(string text, int position)
    {
        int i = SkipSpace(text, position);
        return i < text.Length && text[i] == ':';
    }

    private static int SkipSpace(string text, int position)
    {
        while (position < text.Length && text[position] is ' ' or '\t')
        {
            position++;
        }

        return position;
    }

    private static int IdentifierEnd(string text, int position)
    {
        while (position < text.Length && (text[position] == '_' || char.IsLetterOrDigit(text[position])))
        {
            position++;
        }

        return position;
    }

    private static int SkipString(string text, int start)
    {
        if (text.AsSpan(start).StartsWith("'''".AsSpan()))
        {
            int end = text.IndexOf("'''", start + 3, StringComparison.Ordinal);
            return end < 0 ? text.Length : end + 3;
        }

        // An interpolated expression can contain another quoted string.
        int depth = 0;
        bool quoted = true;
        int i = start + 1;
        while (i < text.Length && text[i] is not ('\r' or '\n'))
        {
            char c = text[i++];
            if (c == '\\' && quoted && i < text.Length)
            {
                i++;
            }
            else if (c == '\'')
            {
                if (depth == 0)
                {
                    break;
                }

                quoted = !quoted;
            }
            else if (quoted && c == '$' && i < text.Length && text[i] == '{')
            {
                i++;
                depth++;
                quoted = false;
            }
            else if (!quoted && c == '}')
            {
                depth--;
                quoted = true;
            }
        }

        return i;
    }
}
