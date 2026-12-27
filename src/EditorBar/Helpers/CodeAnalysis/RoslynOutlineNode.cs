// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace JPSoftworks.EditorBar.Helpers;

// Fields can share a declaration but need distinct caret ranges.
internal sealed class RoslynOutlineNode(
    string name,
    OutlineKind kind,
    TextSpan identifier,
    TextSpan range,
    TextSpan definition,
    string? signature)
    : OutlineNode(name, kind, new(identifier.Start, identifier.Length), range.Start, range.End)
{
    internal override string? Signature { get; } = signature;

    internal override AnchorPointTextSpan DefinitionSpan { get; } = new(definition.Start, definition.Length);

    internal static OutlineNode Locate(
        SyntaxNode syntax,
        int position,
        CancellationToken cancellationToken,
        Func<SyntaxNode, OutlineNode?> describe)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = new OutlineNode(string.Empty, OutlineKind.Section, default, 0, syntax.FullSpan.End) { IsTruncated = true };
        if (syntax.FullSpan.IsEmpty || position < 0 || position > syntax.FullSpan.End)
        {
            return root;
        }

        // Skip unrelated subtrees and keep the full declaration path for Copy Full Name.
        int point = Math.Min(position, syntax.FullSpan.End - 1);
        var path = new Stack<OutlineNode>();
        SyntaxNode? leaf = null;
        for (var node = syntax.FindToken(point).Parent; node != null; node = node.Parent)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (describe(node) is not { } item || !item.FullSpan.Contains(point))
            {
                continue;
            }

            if (path.Count == OutlineProtocol.MaxLocateDepth)
            {
                return root;
            }

            leaf ??= node;
            path.Push(item);
        }

        if (leaf?.Parent == null)
        {
            return root;
        }

        var parent = root;
        while (path.Count > 1)
        {
            var ancestor = path.Pop();
            parent.Add(ancestor);
            parent = ancestor;
        }

        // Syntax lists can contain thousands of entries. Only render the nearest siblings.
        var siblings = leaf.Parent.ChildNodesAndTokens();
        int low = 0;
        int high = siblings.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (siblings[middle].FullSpan.End <= point)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        const int radius = 8;
        var target = path.Pop();
        for (int i = Math.Max(0, low - radius); i <= low + radius && i < siblings.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (i == low)
            {
                parent.Add(target);
            }
            else if (siblings[i].AsNode() is { } sibling && describe(sibling) is { } nearby &&
                     (nearby.FullSpan.End <= target.FullSpan.Start || nearby.FullSpan.Start >= target.FullSpan.End))
            {
                parent.Add(nearby);
            }
        }

        return root;
    }
}
