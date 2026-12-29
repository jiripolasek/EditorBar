// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace JPSoftworks.EditorBar.Worker;

internal sealed class YamlOutline(string source, int? locatePosition = null)
{
    private readonly List<OutlineRow> _rows = [];
    private readonly List<int>? _ordinals = locatePosition.HasValue ? [] : null;
    private int _truncatedAt = -1;
    private int _rootItems;

    public void Write(BinaryWriter output)
    {
        using var reader = new StringReader(source);
        var scanner = new Scanner(reader);
        var parser = new Parser(scanner);
        try
        {
            // Read events only. Aliases remain leaves and tags never construct objects.
            while (this._truncatedAt < 0 && parser.MoveNext())
            {
                if (parser.Current is DocumentStart && parser.MoveNext())
                {
                    this.ReadValue(parser, 0);
                }
            }
        }
        catch (Exception ex) when (ex is YamlException or InvalidOperationException or InsufficientExecutionStackException)
        {
            // An unclosed flow collection can put YamlDotNet's scanner in an invalid state.
            this._truncatedAt = Math.Min(source.Length, (int)scanner.CurrentPosition.Index);
        }

        OutlineRow.Write(output, this._rows, this._truncatedAt, this._ordinals);
    }

    private int ReadValue(IParser parser, int depth)
    {
        var value = parser.Current!;
        bool mapping = value is MappingStart;
        if (!mapping && value is not SequenceStart)
        {
            return (int)value.End.Index;
        }

        bool flow = value is MappingStart { Style: MappingStyle.Flow } or SequenceStart { Style: SequenceStyle.Flow };
        int cursor = (int)value.End.Index;
        if (value is SequenceStart && !flow && value.Start.Index < source.Length && source[(int)value.Start.Index] == '-')
        {
            cursor = (int)value.Start.Index;
        }

        // The regular outline puts all documents in a stream under one root.
        int ordinal = depth == 0 ? this._rootItems : 0;
        int maxDepth = locatePosition.HasValue ? OutlineProtocol.MaxLocateDepth : OutlineProtocol.MaxDepth;
        if (depth >= maxDepth && locatePosition is { } position)
        {
            // Skip a deep branch without losing the next sibling.
            int nesting = 1;
            while (parser.MoveNext())
            {
                if (parser.Current is MappingStart or SequenceStart)
                {
                    nesting++;
                }
                else if (parser.Current is MappingEnd or SequenceEnd && --nesting == 0)
                {
                    int end = (int)parser.Current.End.Index;
                    if (position >= value.Start.Index && position < end)
                    {
                        this._truncatedAt = position;
                    }

                    return end;
                }
            }

            return source.Length;
        }

        if (depth >= OutlineProtocol.MaxDepth && depth < maxDepth)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        }

        while (this._truncatedAt < 0 && parser.MoveNext())
        {
            var item = parser.Current!;
            int start = (int)item.Start.Index;
            if (item is MappingEnd or SequenceEnd)
            {
                // Implicit mappings in flow sequences end at the comma, without a closing brace.
                return flow && start < source.Length && source[start] == (mapping ? '}' : ']') ? start + 1 : start;
            }

            if (depth >= maxDepth || this._rows.Count == OutlineProtocol.MaxNodes)
            {
                this._truncatedAt = Math.Max(cursor, start);
                break;
            }

            if (depth == 0)
            {
                this._rootItems++;
            }

            int index = this._rows.Count;
            bool implicitPair = !mapping && flow && item is MappingStart { Start.Index: 0 };
            if (mapping)
            {
                int end = (int)item.End.Index;
                if (item is not Scalar || start >= end)
                {
                    this._truncatedAt = start;
                    break;
                }

                this._ordinals?.Add(-1);
                bool quoted = end - start > 2 && source[start] is '\'' or '"' && source[end - 1] == source[start];
                this._rows.Add(new OutlineRow(start, source.Length, quoted ? start + 1 : start, quoted ? end - 1 : end, OutlineKind.Property));
                if (!parser.MoveNext())
                {
                    this._truncatedAt = end;
                    break;
                }
            }
            else
            {
                // A block entry starts at its dash, even when a comment precedes the value.
                if (!flow)
                {
                    start = this.FindDash(cursor, start);
                }
                else if (implicitPair)
                {
                    // YamlDotNet gives a compact pair in [key: value] no opening token.
                    start = cursor + 1;
                }

                if (start >= source.Length || (item is Scalar && start >= item.End.Index))
                {
                    this._truncatedAt = Math.Min(start, source.Length);
                    break;
                }

                this._ordinals?.Add(ordinal++);
                this._rows.Add(new OutlineRow(start, source.Length, start, implicitPair ? source.Length : start + 1, OutlineKind.ArrayItem));
            }

            cursor = this.ReadValue(parser, depth + 1);
            this._rows[index] = implicitPair
                ? new OutlineRow(start, cursor, start, cursor, OutlineKind.ArrayItem)
                : this._rows[index].WithEnd(cursor);
            if (!this._rows[index].IsNear(locatePosition))
            {
                int count = this._rows.Count - index;
                this._rows.RemoveRange(index, count);
                this._ordinals!.RemoveRange(index, count);
            }
        }

        return source.Length;
    }

    private int FindDash(int cursor, int limit)
    {
        while (cursor < limit)
        {
            if (source[cursor] == '#')
            {
                while (cursor < limit && source[cursor] is not ('\r' or '\n'))
                {
                    cursor++;
                }
            }
            else if (char.IsWhiteSpace(source[cursor]))
            {
                cursor++;
            }
            else
            {
                break;
            }
        }

        return cursor;
    }
}
