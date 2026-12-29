// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using TreeSitter;

namespace JPSoftworks.EditorBar.Worker;

internal sealed class DocumentParser : IDisposable
{
    private readonly Language _language;
    private readonly Parser _parser;
    private readonly Query _query;
    private readonly SymbolOutline _outline;
    private string _source = string.Empty;
    private Tree? _tree;

    public OutlineFormat Format { get; }

    public DocumentParser(OutlineFormat format, bool componentScript = false)
    {
        this.Format = format;
        var (language, patterns) = SymbolQueries.For(format);
        if (componentScript)
        {
            patterns += "\n(variable_declarator name: (identifier) @name) @binding";
        }

        this._language = new Language(language);
        this._parser = new Parser(this._language);
        this._query = new Query(this._language, patterns);
        this._outline = new SymbolOutline(this._query, format, this._parser);
    }

    public void Dispose()
    {
        this._outline.Dispose();
        this._tree?.Dispose();
        this._query.Dispose();
        this._parser.Dispose();
        this._language.Dispose();
    }

    public void Update(int start, int end, string replacement)
    {
        string source = replacement;
        if (start >= 0)
        {
            if (this._tree == null || end < start || end > this._source.Length)
            {
                throw new InvalidDataException();
            }

            source = this._source;
            if (end > start)
            {
                source = source.Remove(start, end - start);
            }

            if (replacement.Length > 0)
            {
                source = source.Insert(start, replacement);
            }

            var position = Advance(default, this._source, 0, start);
            this._tree.Edit(new Edit
            {
                StartIndex = start,
                OldEndIndex = end,
                NewEndIndex = start + replacement.Length,
                StartPosition = position,
                OldEndPosition = Advance(position, this._source, start, end),
                NewEndPosition = Advance(position, replacement, 0, replacement.Length)
            });
        }

        if (source.Length > OutlineProtocol.MaxCharacters)
        {
            throw new InvalidDataException();
        }

        using var previous = this._tree;
        var baseline = start < 0 ? null : previous;
        this._tree = this._parser.Parse(source, baseline) ?? throw new InvalidDataException();
        this._source = source;
        this._outline.Update(baseline, this._tree, start, end, start + replacement.Length);
    }

    internal int AddEmbedded(string body, int offset, List<OutlineRow> rows, int? locatePosition = null)
    {
        if (locatePosition is { } position)
        {
            var (focused, truncatedAt) = this.Locate(position, body);
            return SymbolOutline.AppendTo(rows, offset, focused, truncatedAt);
        }

        if (this._tree == null || this._source != body)
        {
            this.Update(-1, 0, body);
        }

        return this._outline.AppendTo(rows, offset);
    }

    public void WriteOutline(BinaryWriter output) => this._outline.Write(output);

    public void WriteLocation(BinaryWriter output, int position, string? source = null)
    {
        var (rows, truncatedAt) = this.Locate(position, source);
        OutlineRow.Write(output, rows, truncatedAt);
    }

    private (List<OutlineRow> Rows, int TruncatedAt) Locate(int position, string? source)
    {
        if (source is { Length: > OutlineProtocol.MaxCharacters } || position < 0 || position > (source ?? this._source).Length)
        {
            throw new InvalidDataException();
        }

        // A temporary parse must not replace the baseline used by incremental edits.
        using var temporary = source != null && (this._tree == null || this._source != source)
            ? this._parser.Parse(source) ?? throw new InvalidDataException()
            : null;
        var tree = temporary ?? this._tree ?? throw new InvalidDataException();
        var rows = new List<OutlineRow>();
        int truncatedAt = this._outline.CollectTree(tree, rows, position);
        return (rows, truncatedAt);
    }

    private static Point Advance(Point origin, string source, int start, int end)
    {
        int row = origin.Row;
        int lineStart = start - origin.Column;
        for (int i = start; i < end; i++)
        {
            if (source[i] == '\n')
            {
                row++;
                lineStart = i + 1;
            }
        }

        return new Point(row, end - lineStart);
    }
}
