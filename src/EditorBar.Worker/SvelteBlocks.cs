// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using TreeSitter;

namespace JPSoftworks.EditorBar.Worker;

internal sealed class SvelteBlocks
{
    private readonly Stack<(string Kind, int Start, int NameEnd)> _open = new();

    // Opening and closing directives can occupy separate text nodes outside the query range.
    internal int Locate(Node root, string source, int start, int end, List<OutlineRow> rows)
    {
        int index = source.IndexOf("{#", StringComparison.Ordinal);
        while (index >= 0 && index + 1 < source.Length && (index < end || this._open.Count > 0))
        {
            if (source[index + 1] is '#' or '/' && root.GetNamedDescendantForRange(index, index + 2) is { Type: "text" } text)
            {
                int truncatedAt = this.Add(text, source, rows, start, end);
                if (truncatedAt >= 0)
                {
                    return truncatedAt;
                }

                index = text.EndIndex;
            }
            else
            {
                index++;
            }

            index = source.IndexOf('{', index);
        }

        return -1;
    }

    // Only scan HTML text nodes, excluding attributes, scripts, styles and comments.
    internal int Add(Node text, string source, List<OutlineRow> rows, int? rangeStart = null, int rangeEnd = 0)
    {
        int end = text.EndIndex;
        for (int i = text.StartIndex; i + 3 < end; i++)
        {
            if (source[i] != '{' || source[i + 1] is not ('#' or '/'))
            {
                continue;
            }

            int start = i;
            int word = i + 2;
            i = word;
            while (i < end && char.IsLetter(source[i]))
            {
                i++;
            }

            if (i - word is < 2 or > 7 || i == end)
            {
                continue;
            }

            string kind = source.Substring(word, i - word);
            if (source[start + 1] == '/')
            {
                if (source[i] == '}' && this._open.Count > 0 && this._open.Peek().Kind == kind)
                {
                    var block = this._open.Pop();
                    if (rangeStart is { } first && (block.Start >= rangeEnd || i < first))
                    {
                        continue;
                    }

                    if (rows.Count == OutlineProtocol.MaxNodes)
                    {
                        return block.Start;
                    }

                    rows.Add(new OutlineRow(block.Start, i + 1, block.Start + 1, block.NameEnd, OutlineKind.Element));
                }

                continue;
            }

            if (!char.IsWhiteSpace(source[i]) || kind is not ("if" or "each" or "await" or "key" or "snippet"))
            {
                continue;
            }

            if (this._open.Count == (rangeStart.HasValue ? OutlineProtocol.MaxLocateDepth : OutlineProtocol.MaxDepth))
            {
                return start;
            }

            // A comparison operator can split the HTML text node inside a block header.
            int nameEnd = i;
            while (i < source.Length && source[i] is not ('}' or '{' or '\r' or '\n'))
            {
                if (!char.IsWhiteSpace(source[i]))
                {
                    nameEnd = i + 1;
                }

                i++;
            }

            this._open.Push((kind, start, nameEnd));
        }

        return -1;
    }
}
