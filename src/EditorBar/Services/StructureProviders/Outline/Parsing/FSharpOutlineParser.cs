// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using Microsoft.CodeAnalysis.Text;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class FSharpOutlineParser
{
    internal static void Parse(string text, OutlineNode root, CancellationToken cancellationToken, int? locatePosition = null)
    {
        // Keep source offsets intact, including in files with mixed line endings.
        var code = text.ToCharArray();
        MaskLiteralsAndComments(code, cancellationToken);
        var scopes = new Stack<(int Indent, OutlineNode Node)>();
        scopes.Push((-2, root));
        int count = 0;
        int maxDepth = locatePosition.HasValue ? OutlineProtocol.MaxLocateDepth : OutlineProtocol.MaxDepth;
        OutlineNode? record = null;
        foreach (var line in SourceText.From(text).Lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = new ReadOnlySpan<char>(code, line.Start, line.Span.Length).TrimStart();
            if (content.IsEmpty || content[0] == '#')
            {
                continue;
            }

            int indent = line.Span.Length - content.Length;
            bool newNamespace = content.StartsWith("namespace ".AsSpan());
            bool unionCase = content[0] == '|';
            OutlineKind? previous = null;
            while (scopes.Count > 1)
            {
                var (level, node) = scopes.Peek();
                if (!newNamespace && (level < indent || (unionCase && level == indent && node.Kind == OutlineKind.Class)))
                {
                    break;
                }

                previous = node.Kind;
                scopes.Pop().Node.EndAt(line.Start);
            }

            var parent = scopes.Peek().Node;
            if (parent.Kind == OutlineKind.Class && (content[0] == '{' || parent == record))
            {
                AddFields(content, line.Start + indent);
                continue;
            }

            var declaration = Describe(content, parent.Kind, previous);
            if (declaration == null)
            {
                continue;
            }

            if (!CanAdd())
            {
                break;
            }

            var (kind, start, end, fileScope) = declaration.Value;
            int offset = line.Start + indent;
            var item = Add(kind, offset + start, end - start, offset, text.Length);
            scopes.Push((fileScope ? -1 : indent, item));

            int equals = kind == OutlineKind.Class ? content.IndexOf('=') : -1;
            if (equals >= 0)
            {
                var body = content.Slice(equals + 1).TrimStart();
                if (!body.IsEmpty && body[0] == '{')
                {
                    AddFields(body, line.End - body.Length);
                }
            }
        }

        bool CanAdd()
        {
            if ((locatePosition.HasValue || count < OutlineParser.MaxNodes) && scopes.Count <= maxDepth)
            {
                return true;
            }

            foreach (var scope in scopes)
            {
                scope.Node.IsTruncated = true;
            }

            return false;
        }

        OutlineNode Add(OutlineKind kind, int nameStart, int length, int start, int end)
        {
            var label = text.Substring(nameStart, Math.Min(256, length));
            var item = new OutlineNode(label, kind, new(nameStart, length), start, end)
            {
                IsNameTruncated = label.Length < length
            };
            scopes.Peek().Node.Add(item, locatePosition);
            count++;
            return item;
        }

        void AddFields(ReadOnlySpan<char> fields, int offset)
        {
            int close = fields.IndexOf('}');
            record = close < 0 ? scopes.Peek().Node : null;
            if (close >= 0)
            {
                fields = fields.Slice(0, close);
            }

            int position = !fields.IsEmpty && fields[0] == '{' ? 1 : 0;
            while (position < fields.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int separator = fields.Slice(position).IndexOf(';');
                int end = separator < 0 ? fields.Length : position + separator;
                var field = fields.Slice(position, end - position);
                int start = 0;
                SkipSpace(field, ref start);
                int declarationStart = start;
                SkipAttributes(field, ref start);
                int nameStart = start;
                var name = Word(field, ref start);
                if (name is "mutable")
                {
                    nameStart = start;
                    name = Word(field, ref start);
                }

                if (!name.IsEmpty && start < field.Length && field[start] == ':')
                {
                    if (!CanAdd())
                    {
                        return;
                    }

                    int fieldStart = offset + position;
                    Add(OutlineKind.Field, fieldStart + nameStart, name.Length, fieldStart + declarationStart, offset + end);
                }

                position = end + 1;
            }
        }
    }

    private static (OutlineKind Kind, int Start, int End, bool FileScope)? Describe(
        ReadOnlySpan<char> line,
        OutlineKind parent,
        OutlineKind? previous)
    {
        int position = 0;
        SkipAttributes(line, ref position);
        var word = Word(line, ref position);
        if (word is "static" or "abstract")
        {
            if (line.Slice(position).StartsWith("member ".AsSpan()) || word is "static")
            {
                word = Word(line, ref position);
            }
        }

        bool member = word is "member" or "override" or "default" or "abstract";
        bool binding = word is "let" or "val" || (word is "and" && previous != OutlineKind.Class);
        bool scope = word is "namespace" or "module";
        bool caseLabel = line[0] == '|' && parent == OutlineKind.Class;
        if (caseLabel)
        {
            position = 1;
            SkipSpace(line, ref position);
            SkipAttributes(line, ref position);
        }
        else if (!scope && !member && !binding && word is not ("type" or "exception" or "and"))
        {
            return null;
        }

        int start;
        ReadOnlySpan<char> name;
        do
        {
            start = position;
            name = Word(line, ref position);
        }
        while (name is "private" or "public" or "internal" or "inline" or "mutable" or "rec" or "val");

        if (name.IsEmpty)
        {
            return null;
        }

        int end = start + name.Length;
        while ((member || scope) && position < line.Length && line[position] == '.')
        {
            position++;
            SkipSpace(line, ref position);
            int next = position;
            name = Word(line, ref position);
            if (name.IsEmpty)
            {
                return null;
            }

            if (member)
            {
                start = next;
            }

            end = next + name.Length;
        }

        var rest = line.Slice(position);
        bool fileScope = scope && rest.IndexOf('=') < 0;
        bool parameters = !rest.IsEmpty && rest[0] is not ('=' or ':' or ';' or '}');
        var kind = word switch
        {
            _ when scope => OutlineKind.Namespace,
            _ when caseLabel => OutlineKind.Constant,
            _ when member => parameters ? OutlineKind.Method : OutlineKind.Property,
            _ when binding && (parameters || rest.StartsWith("= fun".AsSpan())) => OutlineKind.Function,
            _ when binding => OutlineKind.Field,
            _ => OutlineKind.Class
        };
        return (kind, start, end, fileScope);
    }

    private static ReadOnlySpan<char> Word(ReadOnlySpan<char> line, scoped ref int position)
    {
        int start = position;
        if (line.Slice(start).StartsWith("``".AsSpan()))
        {
            int end = line.Slice(start + 2).IndexOf("``".AsSpan());
            if (end < 0)
            {
                return default;
            }

            position += end + 4;
        }
        else
        {
            while (position < line.Length && (line[position] is '_' or '\'' || char.IsLetterOrDigit(line[position])))
            {
                position++;
            }
        }

        var token = line.Slice(start, position - start);
        SkipSpace(line, ref position);
        return token;
    }

    private static void SkipSpace(ReadOnlySpan<char> line, ref int position)
    {
        while (position < line.Length && char.IsWhiteSpace(line[position]))
        {
            position++;
        }
    }

    private static void SkipAttributes(ReadOnlySpan<char> line, ref int position)
    {
        while (line.Slice(position).StartsWith("[<".AsSpan()))
        {
            int end = line.Slice(position + 2).IndexOf(">]".AsSpan());
            if (end < 0)
            {
                break;
            }

            position += end + 4;
            SkipSpace(line, ref position);
        }
    }

    private static void MaskLiteralsAndComments(char[] code, CancellationToken cancellationToken)
    {
        int commentDepth = 0;
        bool lineComment = false;
        int quotes = 0;
        bool verbatim = false;
        for (int i = 0; i < code.Length; i++)
        {
            if ((i & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            char c = code[i];
            char next = i + 1 < code.Length ? code[i + 1] : '\0';
            if (c is '\r' or '\n')
            {
                lineComment = false;
                continue;
            }

            if (lineComment)
            {
                code[i] = ' ';
                continue;
            }

            if (quotes > 0)
            {
                code[i] = ' ';
                if (quotes == 3)
                {
                    if (c == '"' && next == '"' && i + 2 < code.Length && code[i + 2] == '"')
                    {
                        code[++i] = ' ';
                        code[++i] = ' ';
                        quotes = 0;
                    }
                }
                else if ((!verbatim && c == '\\' && next is not ('\0' or '\n' or '\r')) ||
                    (verbatim && c == '"' && next == '"'))
                {
                    code[++i] = ' ';
                }
                else if (c == '"')
                {
                    quotes = 0;
                }

                continue;
            }

            if (c == '(' && next == '*' && (i + 2 == code.Length || code[i + 2] != ')'))
            {
                commentDepth++;
                code[i] = ' ';
                code[++i] = ' ';
            }
            else if (commentDepth > 0)
            {
                code[i] = ' ';
                if (c == '*' && next == ')')
                {
                    code[++i] = ' ';
                    commentDepth--;
                }
            }
            else if (c == '/' && next == '/')
            {
                lineComment = true;
                code[i] = ' ';
            }
            else if (c == '\'' && next == '"' && i + 2 < code.Length && code[i + 2] == '\'')
            {
                i += 2;
            }
            else if (c == '"')
            {
                verbatim = i > 0 && code[i - 1] == '@';
                quotes = next == '"' && i + 2 < code.Length && code[i + 2] == '"' ? 3 : 1;
                code[i] = ' ';
                if (quotes == 3)
                {
                    code[++i] = ' ';
                    code[++i] = ' ';
                }
            }
        }
    }
}
