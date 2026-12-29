// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using TreeSitter;

namespace JPSoftworks.EditorBar.Worker;

internal sealed class SymbolOutline(Query query, OutlineFormat format, Parser parser) : IDisposable
{
    private const int LocationRadius = 256;

    internal static readonly HashSet<string> VoidHtmlElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr"
    };

    private readonly ComponentSymbols? _component = format is OutlineFormat.Vue or OutlineFormat.Svelte ? new() : null;
    private readonly List<OutlineRow> _rows = [];
    private int _truncatedAt = -1;

    public void Dispose() => this._component?.Dispose();

    internal int AppendTo(List<OutlineRow> rows, int offset) => AppendTo(rows, offset, this._rows, this._truncatedAt);

    internal static int AppendTo(List<OutlineRow> rows, int offset, List<OutlineRow> source, int truncatedAt)
    {
        foreach (var row in source)
        {
            if (rows.Count == OutlineProtocol.MaxNodes)
            {
                return offset + row.Start;
            }

            rows.Add(row.Shift(offset));
        }

        return truncatedAt < 0 ? -1 : offset + truncatedAt;
    }

    public void Update(Tree? previous, Tree current, int start, int oldEnd, int newEnd)
    {
        if (this._component == null && previous != null && this._truncatedAt < 0 && current.Source.Length > 0 &&
            !previous.RootNode.HasError && !current.RootNode.HasError &&
            this.TryUpdateRange(previous, current, start, newEnd, newEnd - oldEnd))
        {
            return;
        }

        this._rows.Clear();
        this._truncatedAt = this.CollectTree(current, this._rows);
    }

    internal int CollectTree(Tree current, List<OutlineRow> rows, int? locatePosition = null)
    {
        using var recovered = format == OutlineFormat.Razor && current.RootNode.HasError
            ? RazorSymbols.Recover(parser, current.Source)
            : null;
        var root = (recovered ?? current).RootNode;
        using var cursor = query.Execute(root);
        int blocksTruncatedAt = -1;
        if (locatePosition is { } position && current.Source.Length > 0)
        {
            // Intersecting declarations include ancestors whose names precede this window.
            int start = Math.Max(0, position - LocationRadius);
            int end = Math.Min(current.Source.Length, position + LocationRadius);
            cursor.SetRange(start, end);
            if (format == OutlineFormat.Svelte)
            {
                blocksTruncatedAt = new SvelteBlocks().Locate(root, current.Source, start, end, rows);
            }
        }

        int truncatedAt = this.Collect(cursor, current.Source, rows, locatePosition);
        return blocksTruncatedAt >= 0 ? blocksTruncatedAt : truncatedAt;
    }

    public void Write(BinaryWriter output) => OutlineRow.Write(output, this._rows, this._truncatedAt);

    private bool TryUpdateRange(Tree previous, Tree current, int start, int end, int delta)
    {
        // Renames may leave the syntax unchanged. Always include the text edit.
        var changes = previous.GetChangedRanges(current);
        using var ranges = changes as IDisposable;
        foreach (var change in changes)
        {
            start = Math.Min(start, change.StartIndex);
            end = Math.Max(end, change.EndIndex);
        }

        // Include both sides of a boundary edit and the entire enclosing statements.
        start = Math.Max(0, start - 1);
        end = Math.Min(current.Source.Length, end + 1);
        var scope = this.FindScope(current.RootNode, start, end);
        var oldScope = this.FindScope(previous.RootNode, start, end);
        if (scope.StartIndex != oldScope.StartIndex || scope.EndIndex != oldScope.EndIndex || scope.TypeId != oldScope.TypeId)
        {
            scope = current.RootNode;
            oldScope = previous.RootNode;
        }

        var first = scope.GetFirstChildForIndex(start);
        var last = scope.GetFirstChildForIndex(end - 1);
        if (first != null && first.StartIndex < start)
        {
            start = first.StartIndex;
        }

        if (last != null && last.StartIndex < end)
        {
            end = Math.Max(end, last.EndIndex);
        }

        // Tree.Edit has already moved the previous tree into the new coordinates.
        if ((start == 0 && end == current.Source.Length) || CutsStatement(oldScope, start) || CutsStatement(oldScope, end))
        {
            return false;
        }

        using var cursor = query.Execute(scope);
        cursor.SetRange(start, end);
        var changed = new List<OutlineRow>();
        return this.Collect(cursor, current.Source, changed) < 0 && this.TryReplaceRows(start, end - delta, delta, changed);
    }

    private Node FindScope(Node root, int start, int end)
    {
        // Only descend into statement lists that have no captures of their own.
        var node = root.GetNamedDescendantForRange(start, end);
        for (int i = 0; node != null && i < OutlineProtocol.MaxDepth; i++, node = node.Parent)
        {
            if (node.Type is "class_body" or "interface_body" or "statement_block" or "block" ||
                (format is OutlineFormat.C or OutlineFormat.Cpp && node.Type is "field_declaration_list" or "declaration_list" or "compound_statement"))
            {
                return node;
            }
        }

        return root;
    }

    private bool TryReplaceRows(int start, int oldEnd, int delta, List<OutlineRow> changed)
    {
        int prefix = 0;
        while (prefix < this._rows.Count && this._rows[prefix].Start < start)
        {
            var row = this._rows[prefix];
            if (row.End > start && (row.NameEnd > start || row.End < oldEnd))
            {
                return false;
            }

            prefix++;
        }

        int suffix = prefix;
        while (suffix < this._rows.Count && this._rows[suffix].Start < oldEnd)
        {
            if (this._rows[suffix].End > oldEnd)
            {
                return false;
            }

            suffix++;
        }

        if (this._rows.Count - (suffix - prefix) + changed.Count > OutlineProtocol.MaxNodes)
        {
            return false;
        }

        if (suffix - prefix == changed.Count)
        {
            for (int i = 0; i < changed.Count; i++)
            {
                this._rows[prefix + i] = changed[i];
            }
        }
        else
        {
            this._rows.RemoveRange(prefix, suffix - prefix);
            this._rows.InsertRange(prefix, changed);
        }

        if (delta != 0)
        {
            for (int i = 0; i < prefix; i++)
            {
                if (this._rows[i].End > start)
                {
                    this._rows[i] = this._rows[i].WithEnd(this._rows[i].End + delta);
                }
            }

            for (int i = prefix + changed.Count; i < this._rows.Count; i++)
            {
                this._rows[i] = this._rows[i].Shift(delta);
            }
        }

        return true;
    }

    private static bool CutsStatement(Node root, int index) =>
        root.GetFirstChildForIndex(index) is { } child && child.StartIndex < index && child.EndIndex > index;

    private int Collect(QueryCursor cursor, string source, List<OutlineRow> rows, int? locatePosition = null)
    {
        int truncatedAt = -1;
        int embedded = 0;
        var blocks = format == OutlineFormat.Svelte && !locatePosition.HasValue ? new SvelteBlocks() : null;
        foreach (var match in cursor.Matches)
        {
            if (rows.Count == OutlineProtocol.MaxNodes)
            {
                truncatedAt = match.Captures[0].Node.StartIndex;
                break;
            }

            var symbol = match.Captures[0];
            if (format == OutlineFormat.Razor)
            {
                if (RazorSymbols.Create(symbol.Node, source) is { } razorRow)
                {
                    rows.Add(razorRow);
                }

                continue;
            }

            if (symbol.Name == "block")
            {
                truncatedAt = blocks?.Add(symbol.Node, source, rows) ?? -1;
                if (truncatedAt >= 0)
                {
                    break;
                }

                continue;
            }

            var target = match.Captures[1];
            if (symbol.Name == "binding" && !ComponentSymbols.IsTopLevelBinding(symbol.Node))
            {
                continue;
            }

            var kind = symbol.Name == "binding" ? OutlineKind.Field : SymbolQueries.GetKind(symbol.Name);
            if (format is OutlineFormat.C or OutlineFormat.Cpp)
            {
                // A single declaration intersecting the range can contain many separate fields.
                if (CFamilySymbols.Create(symbol.Node, target.Node, kind) is { } row &&
                    (locatePosition is not { } caret || (row.Start < caret + LocationRadius && row.End > caret - LocationRadius)))
                {
                    rows.Add(row);
                }

                continue;
            }

            var declaration = symbol.Node;
            var name = target.Node;
            if (format == OutlineFormat.Html || this._component != null)
            {
                // Tree-sitter can attach following text to a void element.
                if (VoidHtmlElements.Contains(name.Text))
                {
                    declaration = name.Parent!;
                }

                name = GetHtmlName(name);
            }

            int nameStart = name.StartIndex;
            int nameEnd = name.EndIndex;
            if (format == OutlineFormat.Css && target.Name == "body")
            {
                // A media or supports header can span several query nodes.
                nameStart = symbol.Node.StartIndex;
                nameEnd = name.StartIndex;
                while (nameEnd > nameStart && char.IsWhiteSpace(source[nameEnd - 1]))
                {
                    nameEnd--;
                }
            }

            if (name.IsMissing || name.IsError || nameStart >= nameEnd)
            {
                continue;
            }

            var parent = declaration.Parent;
            if (format == OutlineFormat.Go && declaration.Type == "type_spec")
            {
                kind = declaration.GetChildForField("type")?.Type switch
                {
                    "struct_type" => OutlineKind.Struct,
                    "interface_type" => OutlineKind.Interface,
                    _ => kind
                };
            }

            if (parent?.Type is "lexical_declaration" or "variable_declaration" or "type_declaration")
            {
                if (kind == OutlineKind.Function && parent.GetChildForField("kind")?.Type == "const")
                {
                    kind = OutlineKind.Constant;
                }

                if (parent.NamedChildren.Count == 1)
                {
                    declaration = parent;
                    parent = declaration.Parent;
                }
            }

            if (parent?.Type is "export_statement" or "decorated_definition")
            {
                declaration = parent;
            }

            if (kind == OutlineKind.Function &&
                ((format == OutlineFormat.Python && declaration.Parent?.Parent?.Type == "class_definition") ||
                 (format == OutlineFormat.Rust && parent?.Parent?.Type is "impl_item" or "trait_item")))
            {
                kind = OutlineKind.Method;
            }

            int end = format == OutlineFormat.JavaScript && kind == OutlineKind.Method
                ? GetMethodEnd(declaration)
                : declaration.EndIndex;
            rows.Add(new OutlineRow(declaration.StartIndex, end, nameStart, nameEnd, kind));
            if (this._component != null && declaration.Type is "script_element" or "style_element")
            {
                if (locatePosition is { } position && (position < declaration.StartIndex || position >= declaration.EndIndex))
                {
                    continue;
                }

                truncatedAt = ++embedded > 16 ? declaration.StartIndex : this._component.Add(declaration, target.Node, rows, locatePosition);
                if (truncatedAt >= 0)
                {
                    break;
                }
            }
        }

        rows.Sort(static (a, b) => a.Start == b.Start ? b.End.CompareTo(a.End) : a.Start.CompareTo(b.Start));
        return cursor.IsMatchLimitExceeded ? 0 : truncatedAt;
    }

    private static Node GetHtmlName(Node tag)
    {
        Node? cssClass = null;
        for (var attribute = tag.NextNamedSibling; attribute != null; attribute = attribute.NextNamedSibling)
        {
            if (attribute.Type != "attribute" || attribute.FirstNamedChild is not { } key)
            {
                continue;
            }

            var attributeName = key.Text;
            bool id = attributeName.Equals("id", StringComparison.OrdinalIgnoreCase);
            if (!id && !attributeName.Equals("class", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = attribute.LastNamedChild;
            if (value?.Type == "quoted_attribute_value")
            {
                value = value.FirstNamedChild;
            }

            if (value?.Type != "attribute_value" || string.IsNullOrWhiteSpace(value.Text))
            {
                continue;
            }

            if (id)
            {
                return value;
            }

            cssClass ??= value;
        }

        return cssClass ?? tag;
    }

    private static int GetMethodEnd(Node declaration)
    {
        // Incremental JS parses can attach trailing comments to the statement block.
        var last = declaration.GetChildForField("body")?.LastChild;
        while (last?.IsExtra == true)
        {
            last = last.PreviousSibling;
        }

        return last is { Type: "}", IsMissing: false } ? last.EndIndex : declaration.EndIndex;
    }
}
