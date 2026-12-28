// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal class OutlineNode
{
    private List<OutlineNode>? _children;

    public string Name { get; }

    internal virtual string? Signature => null;

    internal virtual AnchorPointTextSpan DefinitionSpan => this.FullSpan;

    public OutlineKind Kind { get; }

    public int HeadingLevel { get; }

    public AnchorPointTextSpan NameSpan { get; }

    public AnchorPointTextSpan FullSpan { get; private set; }

    public bool IsNameTruncated { get; internal set; }

    public bool IsTruncated { get; internal set; }

    public IReadOnlyList<OutlineNode> Children => this._children is null ? Array.Empty<OutlineNode>() : this._children;

    public OutlineNode(string name, OutlineKind kind, AnchorPointTextSpan nameSpan, int start, int end, int headingLevel = 0)
    {
        this.Name = name;
        this.Kind = kind;
        this.HeadingLevel = headingLevel;
        this.NameSpan = nameSpan;
        this.FullSpan = new AnchorPointTextSpan(start, end - start);
    }

    public void Add(OutlineNode child) => (this._children ??= []).Add(child);

    internal void Add(OutlineNode child, int? locatePosition)
    {
        if (locatePosition is not { } position)
        {
            this.Add(child);
            return;
        }

        // Parsers emit siblings in source order. Only the path at the target needs descendants.
        const int radius = 8;
        if (this.FullSpan.Start > position)
        {
            return;
        }

        if (this._children is { Count: > 0 } children)
        {
            if (child.FullSpan.Start <= position)
            {
                children[children.Count - 1]._children = null;
                if (children.Count > radius)
                {
                    children.RemoveAt(0);
                }
            }
            else if (children.Count >= (2 * radius) + 1)
            {
                return;
            }
        }

        this.Add(child);
    }

    public void EndAt(int end) => this.FullSpan = new AnchorPointTextSpan(this.FullSpan.Start, end - this.FullSpan.Start);

    public IEnumerable<OutlineNode> PathAt(int position)
    {
        var node = this;
        int index;
        while ((index = node.FindChildIndex(position)) >= 0)
        {
            var child = node.Children[index];
            if (!child.FullSpan.Contains(position) && (position != this.FullSpan.End || child.FullSpan.End != position))
            {
                yield break;
            }

            yield return child;
            node = child;
        }
    }

    public OutlineNode? Find(AnchorPointTextSpan nameSpan) =>
        this.PathAt(nameSpan.Start).FirstOrDefault(node => node.NameSpan == nameSpan);

    internal OutlineNode? FindDeclaration(AnchorPointTextSpan span)
    {
        // Breadcrumbs can point at an identifier, a declaration or an XML opening tag.
        OutlineNode? match = null;
        foreach (var node in this.PathAt(span.Start))
        {
            if (node.NameSpan == span || node.FullSpan == span)
            {
                return node;
            }

            if (node.FullSpan.Start == span.Start || node.NameSpan.Start == span.Start)
            {
                match = node;
            }
        }

        return match;
    }

    internal OutlineNode PageFor(OutlineNode target, int maxDepth)
    {
        // Keep the full document path for Copy Full Name, but reveal only one visual page.
        var path = this.PathAt(target.NameSpan.Start).TakeWhile(node => node != target).ToArray();
        return path.Length < maxDepth ? this : path[path.Length - maxDepth];
    }

    internal int FindChildIndex(int position)
    {
        // Siblings are ordered and never overlap.
        var children = this.Children;
        int low = 0;
        int high = children.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (children[middle].FullSpan.Start <= position)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low - 1;
    }
}
