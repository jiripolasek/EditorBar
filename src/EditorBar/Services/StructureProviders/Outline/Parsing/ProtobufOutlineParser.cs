// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class ProtobufOutlineParser
{
    internal static void Parse(string text, OutlineNode root, CancellationToken cancellationToken, int? locatePosition = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = new Stack<OutlineNode>();
        path.Push(root);
        int remaining = OutlineParser.MaxNodes;
        int maxDepth = locatePosition.HasValue ? OutlineProtocol.MaxLocateDepth : OutlineProtocol.MaxDepth;
        int position = 0;
        AnchorPointTextSpan first = default;
        bool group = false;
        int skipped = 0;
        bool assigned = false;
        OutlineKind? kind = null;
        AnchorPointTextSpan name = default;
        while (Read(text, ref position, cancellationToken) is { IsEmpty: false } token)
        {
            char c = text[token.Start];
            if (skipped > 0 || c == '[' || (assigned && !group && c == '{'))
            {
                // Field options and aggregate values can contain nested messages and semicolons.
                skipped += c is '{' or '[' ? 1 : c is '}' or ']' ? -1 : 0;
                continue;
            }

            // Proto2 groups declare a message body after their field number.
            if (group && assigned && c == '{')
            {
                kind = OutlineKind.Class;
                assigned = false;
            }

            if (c == '=')
            {
                assigned = true;
                continue;
            }

            if (c is not (';' or '{' or '}'))
            {
                var word = text.AsSpan(token.Start, token.Length);
                if (first.IsEmpty)
                {
                    first = token;
                    kind = Describe(word, path.Peek().Kind);
                    group = kind == OutlineKind.Field && word is "group";
                    if (kind == OutlineKind.Constant)
                    {
                        name = token;
                    }
                }
                else if (!assigned && c != '.')
                {
                    if (kind == OutlineKind.Field && name.IsEmpty && word is "group" &&
                        text.AsSpan(first.Start, first.Length) is "optional" or "required" or "repeated")
                    {
                        group = true;
                        continue;
                    }

                    // A field name is the last identifier before '=' even for maps and qualified types.
                    if (name.IsEmpty || kind == OutlineKind.Field)
                    {
                        name = token;
                    }
                    else if (kind == OutlineKind.Namespace)
                    {
                        name = new(name.Start, token.End - name.Start);
                    }
                }

                continue;
            }

            if (c == '}')
            {
                if (path.Count > 1 && path.Peek().Kind != OutlineKind.Namespace)
                {
                    path.Pop().EndAt(position);
                }
            }
            else if (!name.IsEmpty && kind is { } symbol && Complete(symbol, c, assigned))
            {
                if ((remaining-- == 0 && !locatePosition.HasValue) || path.Count > maxDepth)
                {
                    foreach (var ancestor in path)
                    {
                        ancestor.IsTruncated = true;
                    }

                    return;
                }

                string label = text.Substring(name.Start, Math.Min(256, name.Length));
                var node = symbol == OutlineKind.Namespace
                    ? new Package(label, name, first.Start, position, text.Length)
                    : new OutlineNode(label, symbol, name, first.Start, c == '{' ? text.Length : position);
                node.IsNameTruncated = name.Length > label.Length;
                path.Peek().Add(node, locatePosition);
                if (c == '{' || symbol == OutlineKind.Namespace)
                {
                    path.Push(node);
                }
            }
            else if (c == '{')
            {
                skipped = 1;
            }

            first = default;
            group = false;
            assigned = false;
            kind = null;
            name = default;
        }

        while (path.Count > 1 && path.Peek().Kind != OutlineKind.Namespace)
        {
            path.Pop().IsTruncated = true;
        }
    }

    private static OutlineKind? Describe(ReadOnlySpan<char> word, OutlineKind parent)
    {
        bool file = parent is OutlineKind.Section or OutlineKind.Namespace;
        return word switch
        {
            "package" when parent == OutlineKind.Section => OutlineKind.Namespace,
            "message" when file || parent == OutlineKind.Class => OutlineKind.Class,
            "enum" when file || parent == OutlineKind.Class => OutlineKind.Enum,
            "oneof" when parent == OutlineKind.Class => OutlineKind.Struct,
            "service" when file => OutlineKind.Interface,
            "rpc" when parent == OutlineKind.Interface => OutlineKind.Method,
            "option" or "reserved" or "extensions" or "extend" => null,
            _ when parent is OutlineKind.Class or OutlineKind.Struct => OutlineKind.Field,
            _ when parent == OutlineKind.Enum => OutlineKind.Constant,
            _ => null
        };
    }

    private static bool Complete(OutlineKind kind, char delimiter, bool assigned) => kind switch
    {
        OutlineKind.Constant or OutlineKind.Field => assigned && delimiter == ';',
        OutlineKind.Namespace => !assigned && delimiter == ';',
        OutlineKind.Method => !assigned,
        _ => !assigned && delimiter == '{'
    };

    private static AnchorPointTextSpan Read(string text, ref int position, CancellationToken cancellationToken)
    {
        while (position < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = position;
            char c = text[position++];
            if (c == '/' && position < text.Length && text[position] == '/')
            {
                while (position < text.Length && text[position] is not ('\r' or '\n'))
                {
                    position++;
                }
            }
            else if (c == '/' && position < text.Length && text[position] == '*')
            {
                int end = text.IndexOf("*/", position + 1, StringComparison.Ordinal);
                position = end < 0 ? text.Length : end + 2;
            }
            else if (c is '"' or '\'')
            {
                while (position < text.Length && text[position] != c)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    position += text[position] == '\\' ? 2 : 1;
                }

                position++;
            }
            else if (c is ';' or '{' or '}' or '=' or '.' or '[' or ']')
            {
                return new(start, 1);
            }
            else if (c == '_' || char.IsLetter(c))
            {
                while (position < text.Length && (text[position] == '_' || char.IsLetterOrDigit(text[position])))
                {
                    position++;
                }

                return new(start, position - start);
            }
        }

        return default;
    }

    // Package scope runs to EOF, but its definition ends at the semicolon.
    private sealed class Package(string label, AnchorPointTextSpan name, int start, int end, int length)
        : OutlineNode(label, OutlineKind.Namespace, name, start, length)
    {
        internal override AnchorPointTextSpan DefinitionSpan { get; } = new(start, end - start);
    }
}
