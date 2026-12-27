// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal sealed class BloodOutlineParser(string text, CancellationToken cancellationToken, int? locatePosition = null)
{
    private readonly int _maxDepth = locatePosition.HasValue ? OutlineProtocol.MaxLocateDepth : OutlineProtocol.MaxDepth;
    private int _remaining = OutlineParser.MaxNodes;
    private int _start;
    private int _end;
    private int _previousEnd;
    private bool _newLine;
    private bool _truncated;

    private ReadOnlySpan<char> Token => text.AsSpan(this._start, this._end - this._start);

    private bool Identifier => this._start < this._end && (text[this._start] == '_' || char.IsLetter(text[this._start]));

    internal void Parse(OutlineNode root)
    {
        this.Next();
        this.ReadItems(root, 0);
    }

    private void ReadItems(OutlineNode owner, int depth)
    {
        var parent = owner;
        while (!this.Token.IsEmpty && !this._truncated)
        {
            int start = this._start;
            this.ReadModifiers(depth);
            var keyword = this.Token;
            if (depth > 0 && keyword is "}")
            {
                break;
            }

            bool manifest = depth == 0 && keyword is "Package" or "Workspace";
            OutlineKind? kind = keyword switch
            {
                "namespace" when depth == 0 => OutlineKind.Namespace,
                "fn" => depth == 0 ? OutlineKind.Function : OutlineKind.Method,
                "test" => OutlineKind.Function,
                "struct" => OutlineKind.Struct,
                "enum" => OutlineKind.Enum,
                "trait" or "service" => OutlineKind.Interface,
                "layer" or "impl" or "bundle" => OutlineKind.Class,
                "type" => OutlineKind.TypeAlias,
                "const" => OutlineKind.Constant,
                _ when manifest => OutlineKind.Section,
                _ => null
            };
            if (kind == null)
            {
                this.Skip(depth);
                continue;
            }

            if (!manifest)
            {
                this.Next();
            }

            int name = this._start;
            bool quoted = keyword is "test" && this.Token.Length > 2 && this.Token[0] == '"';
            if (quoted)
            {
                this.Next();
                name++;
            }
            else if (keyword is "impl")
            {
                while (!this.Token.IsEmpty && this.Token is not ("{" or "}" or ";") && !this.IsDeclaration())
                {
                    this.Skip(depth);
                }
            }
            else if (this.Identifier && !(this._newLine && this.IsDeclaration()))
            {
                this.ReadPath();
            }
            else
            {
                continue;
            }

            int nameEnd = this._previousEnd - (quoted ? 1 : 0);
            if (nameEnd <= name)
            {
                continue;
            }

            if (kind == OutlineKind.Namespace && parent != owner)
            {
                parent.EndAt(start);
                parent = owner;
            }

            if (kind == OutlineKind.Function && keyword is "fn" && text.AsSpan(name, nameEnd - name).IndexOf('.') >= 0)
            {
                kind = OutlineKind.Method;
            }

            var node = this.Add(parent, kind.Value, start, name, nameEnd);
            if (node == null)
            {
                break;
            }

            if (kind == OutlineKind.Namespace)
            {
                node.EndAt(text.Length);
                parent = node;
                continue;
            }

            int parentDepth = parent == owner ? depth : depth + 1;
            bool fieldsOnly = manifest || kind is OutlineKind.Struct or OutlineKind.Enum;
            this.ReadBody(node, parentDepth, fieldsOnly, allowSignature: parent.Kind == OutlineKind.Interface);
            node.EndAt(this._truncated ? text.Length : this._previousEnd);
            node.IsTruncated |= this._truncated;
        }

        parent.IsTruncated |= this._truncated;
        owner.IsTruncated |= this._truncated;
    }

    private void ReadBody(OutlineNode node, int depth, bool fieldsOnly, bool allowSignature = false)
    {
        while (!this.Token.IsEmpty && this.Token is not ("{" or "}" or ";") && !this.IsDeclaration())
        {
            // Effect lists and postconditions look like the start of the function body.
            bool clause = this.Token is "needs" or "fails" or "from" or "ensures" or "requires";
            this.Skip(depth);
            if (clause && this.Token is "{")
            {
                this.Skip(depth);
            }
        }

        if (this.Token is not "{")
        {
            if (this.Token is ";")
            {
                this.Next();
            }
            else if (!allowSignature && node.Kind is not (OutlineKind.TypeAlias or OutlineKind.Constant))
            {
                node.IsTruncated = true;
            }

            return;
        }

        if (!fieldsOnly && node.Kind is OutlineKind.Function or OutlineKind.Method or OutlineKind.Constant or OutlineKind.TypeAlias)
        {
            this.Skip(depth);
            return;
        }

        if (this.AtDepthLimit(depth + 1))
        {
            this.Stop();
            return;
        }

        this.Next();
        if (fieldsOnly)
        {
            this.ReadFields(node, depth + 1);
        }
        else
        {
            this.ReadItems(node, depth + 1);
        }

        if (this.Token is "}")
        {
            this.Next();
        }
        else
        {
            this.Stop();
        }
    }

    private void ReadFields(OutlineNode parent, int depth)
    {
        bool variant = parent.Kind == OutlineKind.Enum;
        while (!this.Token.IsEmpty && this.Token is not "}" && !this._truncated)
        {
            int start = this._start;
            this.ReadModifiers(depth);
            if (!this.Identifier)
            {
                if (this.Token is not "}")
                {
                    this.Skip(depth);
                }

                continue;
            }

            int name = this._start;
            int end = this._end;
            this.Next();
            if (!variant && this.Token is not ":")
            {
                continue;
            }

            var field = this.Add(parent, variant ? OutlineKind.Constant : OutlineKind.Field, start, name, end);
            if (field == null)
            {
                return;
            }

            if (variant && this.Token is "{")
            {
                this.ReadBody(field, depth, fieldsOnly: true);
            }
            else
            {
                int generic = 0;
                while (!this.Token.IsEmpty && this.Token is not "}" &&
                    !(generic == 0 && (this.Token is "," || (this._newLine && this.Identifier))))
                {
                    if (this.Token is "<")
                    {
                        generic++;
                    }
                    else if (this.Token is ">" && generic > 0)
                    {
                        generic--;
                    }

                    this.Skip(depth);
                }
            }

            field.EndAt(this._truncated ? text.Length : this._previousEnd);
            field.IsTruncated = this._truncated;
        }
    }

    private OutlineNode? Add(OutlineNode parent, OutlineKind kind, int start, int name, int nameEnd)
    {
        if (this._remaining-- == 0 && !locatePosition.HasValue)
        {
            this.Stop();
            return null;
        }

        var span = new AnchorPointTextSpan(name, nameEnd - name);
        string label = text.Substring(name, Math.Min(span.Length, 256));
        var node = new OutlineNode(label, kind, span, start, nameEnd)
        {
            IsNameTruncated = label.Length < span.Length
        };
        parent.Add(node, locatePosition);
        return node;
    }

    private bool IsDeclaration()
    {
        if (this.Token is "fn")
        {
            // A stored closure type starts with fn(...), without a name.
            var next = text.AsSpan(this._end).TrimStart();
            return next.IsEmpty || next[0] != '(';
        }

        return this.Token is "@" or "pub" or "priv" or "linear" or "extern" or "namespace" or "struct" or
            "enum" or "impl" or "trait" or "layer" or "service" or "bundle" or "const" or "type" or "test";
    }

    private void ReadModifiers(int depth)
    {
        while (this.Token is "pub" or "priv" or "linear" or "extern" or "@")
        {
            bool annotation = this.Token is "@";
            this.Next();
            if (annotation && this.Identifier)
            {
                this.ReadPath();
                if (this.Token is "(")
                {
                    this.Skip(depth);
                }
            }
        }
    }

    private void ReadPath()
    {
        this.Next();
        while (this.Token is ".")
        {
            this.Next();
            if (!this.Identifier)
            {
                break;
            }

            this.Next();
        }
    }

    private void Skip(int depth)
    {
        char close = this.Token switch { "{" => '}', "(" => ')', "[" => ']', _ => '\0' };
        this.Next();
        if (close == '\0')
        {
            return;
        }

        if (this.AtDepthLimit(depth))
        {
            this.Stop();
            return;
        }

        while (!this.Token.IsEmpty && this.Token is not ("}" or "]" or ")"))
        {
            this.Skip(depth + 1);
        }

        if (this.Token.IsEmpty || text[this._start] != close)
        {
            this.Stop();
            return;
        }

        this.Next();
    }

    private bool AtDepthLimit(int depth)
    {
        if (depth < OutlineProtocol.MaxDepth)
        {
            return false;
        }

        if (depth >= this._maxDepth)
        {
            return true;
        }

        try
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            return false;
        }
        catch (InsufficientExecutionStackException)
        {
            return true;
        }
    }

    private void Stop()
    {
        this._truncated = true;
        this._start = this._end = text.Length;
    }

    private void Next()
    {
        cancellationToken.ThrowIfCancellationRequested();
        this._previousEnd = this._end;
        this._newLine = false;
        int i = this._end;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                this._newLine |= text[i] is '\r' or '\n';
                i++;
            }
            else if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] is not ('\r' or '\n'))
                {
                    i++;
                }
            }
            else
            {
                break;
            }
        }

        this._start = i;
        if (i < text.Length)
        {
            char c = text[i++];
            if (c == 'r' && i + 1 < text.Length && text[i] == '#' && text[i + 1] == '"')
            {
                int end = text.IndexOf("\"#", i + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    this.Stop();
                    return;
                }

                i = end + 2;
            }
            else if (c == '"')
            {
                i = this.AfterString(i);
            }
            else if (c == '_' || char.IsLetterOrDigit(c))
            {
                while (i < text.Length && (text[i] == '_' || char.IsLetterOrDigit(text[i])))
                {
                    i++;
                }
            }
        }

        this._end = i;
    }

    private int AfterString(int i, int depth = 0)
    {
        if (depth < OutlineProtocol.MaxDepth)
        {
            while (i < text.Length)
            {
                char c = text[i++];
                if (c == '"')
                {
                    return i;
                }

                if (c == '\\' && i < text.Length)
                {
                    i++;
                }
                else if (c == '$' && i < text.Length && text[i] == '$')
                {
                    i++;
                }
                else if (c == '$' && i < text.Length && text[i] == '{')
                {
                    // An interpolated expression may contain more strings and object literals.
                    int braces = 1;
                    i++;
                    while (braces > 0 && i < text.Length)
                    {
                        char inner = text[i++];
                        if (inner == '"')
                        {
                            i = this.AfterString(i, depth + 1);
                        }
                        else if (inner is '{' or '}')
                        {
                            braces += inner == '{' ? 1 : -1;
                        }
                    }
                }
            }
        }

        this.Stop();
        return text.Length;
    }
}
