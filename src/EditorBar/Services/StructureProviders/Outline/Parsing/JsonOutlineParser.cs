// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Threading;
using Newtonsoft.Json;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal sealed class JsonOutlineParser
{
    private const int MaxDepth = 64;

    private readonly string _text;
    private readonly CancellationToken _cancellationToken;
    private readonly int? _locatePosition;
    private int _position;

    private char Current => this._position < this._text.Length ? this._text[this._position] : '\0';

    public JsonOutlineParser(string text, CancellationToken cancellationToken, int? locatePosition = null)
    {
        this._text = text;
        this._cancellationToken = cancellationToken;
        this._locatePosition = locatePosition;
    }

    public void Parse(OutlineNode root)
    {
        this.SkipTrivia();
        if (this.Current is '{' or '[')
        {
            this.ReadContainer(root);
        }
    }

    private void ReadContainer(OutlineNode parent)
    {
        // A focused lookup can descend past the ordinary limit without using the call stack.
        var parents = new Stack<(OutlineNode Node, bool Array, int Ordinal)>();
        int maxDepth = this._locatePosition.HasValue ? OutlineProtocol.MaxLocateDepth - 1 : MaxDepth;
        int through = this._locatePosition ?? int.MaxValue;
        int count = 0;
        int ordinal = 0;
        bool array = this.Current == '[';
        this._position++;
        while (true)
        {
            this._cancellationToken.ThrowIfCancellationRequested();
            this.SkipTrivia();
            if (this._position == this._text.Length)
            {
                break;
            }

            if (this.Current is '}' or ']')
            {
                this._position++;
                if (parents.Count == 0)
                {
                    return;
                }

                Close();
                continue;
            }

            if (this.Current == ',')
            {
                this._position++;
                continue;
            }

            if (count >= OutlineParser.MaxNodes && !this._locatePosition.HasValue)
            {
                parent.IsTruncated = true;
                break;
            }

            int start = this._position;
            OutlineNode child;
            if (array)
            {
                child = new OutlineNode(
                    $"[{ordinal}]", OutlineKind.ArrayItem, new AnchorPointTextSpan(start, 1), start, start);
                ordinal++;
            }
            else
            {
                if (this.Current != '"')
                {
                    this.SkipValue();
                    continue;
                }

                if (!this.ReadString())
                {
                    continue;
                }

                var span = new AnchorPointTextSpan(start + 1, this._position - start - 2);
                this.SkipTrivia();
                if (this.Current != ':')
                {
                    continue;
                }

                child = new OutlineNode(this.GetName(span), OutlineKind.Property, span, start, this._position);
                this._position++;
                this.SkipTrivia();
            }

            parent.Add(child, this._locatePosition);
            count++;
            bool container = this.Current is '{' or '[';
            if (container && parents.Count < maxDepth && this._position <= through)
            {
                parents.Push((parent, array, ordinal));
                parent = child;
                array = this.Current == '[';
                ordinal = 0;
                this._position++;
                continue;
            }

            child.IsTruncated = container && parents.Count >= maxDepth;
            this.SkipValue();
            parent.IsTruncated |= child.IsTruncated;
            child.EndAt(this._position);
        }

        while (parents.Count > 0)
        {
            Close();
        }

        void Close()
        {
            var child = parent;
            (parent, array, ordinal) = parents.Pop();
            child.EndAt(this._position);
            parent.IsTruncated |= child.IsTruncated;
        }
    }

    private string GetName(AnchorPointTextSpan span)
    {
        string raw = this._text.Substring(span.Start, span.Length);
        if (raw.IndexOf('\\') >= 0)
        {
            // Decode escaped keys without losing their original UTF-16 positions.
            try
            {
                using var reader = new JsonTextReader(new StringReader("\"" + raw + "\""));
                string? decoded = reader.ReadAsString();
                if (decoded != null && !string.IsNullOrWhiteSpace(decoded) && !decoded.Any(char.IsControl))
                {
                    return decoded;
                }
            }
            catch (JsonReaderException)
            {
                // Keep the source spelling while an escape is incomplete.
            }
        }

        return string.IsNullOrWhiteSpace(raw) ? "\"" + raw + "\"" : raw;
    }

    private void SkipValue()
    {
        if (this.Current == '"')
        {
            this.ReadString();
            return;
        }

        if (this.Current is '{' or '[')
        {
            int depth = 0;
            do
            {
                this._cancellationToken.ThrowIfCancellationRequested();
                this.SkipTrivia();
                if (this.Current == '"')
                {
                    this.ReadString();
                    continue;
                }

                if (this._position == this._text.Length)
                {
                    return;
                }

                depth += this.Current switch { '{' or '[' => 1, '}' or ']' => -1, _ => 0 };
                this._position++;
            }
            while (depth > 0 && this._position < this._text.Length);

            return;
        }

        // Skip a stray slash, leaving actual comments to SkipTrivia.
        if (this.Current == '/')
        {
            this._position++;
            return;
        }

        while (this._position < this._text.Length && !char.IsWhiteSpace(this.Current)
               && this.Current is not (',' or '}' or ']' or '"' or '[' or '{' or '/'))
        {
            this._position++;
        }
    }

    private bool ReadString()
    {
        this._position++;
        while (this._position < this._text.Length && this.Current is not ('\r' or '\n'))
        {
            char c = this._text[this._position++];
            if (c == '"')
            {
                return true;
            }

            if (c == '\\' && this._position < this._text.Length)
            {
                this._position++;
            }
        }

        return false;
    }

    private void SkipTrivia()
    {
        while (this._position < this._text.Length)
        {
            if (char.IsWhiteSpace(this.Current))
            {
                this._position++;
            }
            else if (this.Current == '/' && this._position + 1 < this._text.Length && this._text[this._position + 1] == '/')
            {
                int end = this._text.IndexOfAny(['\r', '\n'], this._position + 2);
                this._position = end < 0 ? this._text.Length : end;
            }
            else if (this.Current == '/' && this._position + 1 < this._text.Length && this._text[this._position + 1] == '*')
            {
                int end = this._text.IndexOf("*/", this._position + 2, StringComparison.Ordinal);
                this._position = end < 0 ? this._text.Length : end + 2;
            }
            else
            {
                return;
            }
        }
    }
}
