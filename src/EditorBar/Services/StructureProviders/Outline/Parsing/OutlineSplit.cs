// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal sealed class OutlineSplit
{
    private readonly OutlineNode _root;
    private readonly OutlineFormat _format;
    private readonly OutlineNode[] _containers;

    private OutlineSplit(OutlineNode root, OutlineFormat format)
    {
        this._root = root;
        this._format = format;
        this._containers = root.Children.Where(this.IsContainer).ToArray();
    }

    internal bool HasFileMembers => this._containers.Length != this._root.Children.Count;

    internal static OutlineSplit? TryCreate(OutlineNode root, OutlineFormat format)
    {
        if (format is not (OutlineFormat.PowerShell or OutlineFormat.FSharp or OutlineFormat.Protobuf or
            OutlineFormat.Bicep or OutlineFormat.Blood) &&
            !format.UsesRoslyn() && !format.UsesTreeSitter() && !format.IsSql())
        {
            return null;
        }

        var split = new OutlineSplit(root, format);
        return split._containers.Length == 0 ? null : split;
    }

    internal bool IsContainer(OutlineNode node) => node.Kind switch
    {
        OutlineKind.Namespace or OutlineKind.Class or OutlineKind.Struct or OutlineKind.Interface or
            OutlineKind.Enum or OutlineKind.Delegate or OutlineKind.TypeAlias => true,
        OutlineKind.Table or OutlineKind.View or OutlineKind.Procedure or OutlineKind.Function => this._format.IsSql(),
        _ => false,
    };

    internal IReadOnlyList<OutlineNode> Containers(OutlineNode parent) =>
        parent == this._root ? this._containers : parent.Children.Where(this.IsContainer).ToArray();

    internal IReadOnlyList<OutlineNode> Members(OutlineNode parent) =>
        parent.Children.Where(child => !this.IsContainer(child)).ToArray();

    internal (OutlineNode Container, OutlineNode? Member) At(int position, OutlineNode? target = null)
    {
        var scope = this._root;
        OutlineNode? member = null;
        foreach (var node in this._root.PathAt(position))
        {
            // Local declarations belong to their enclosing member's subtree.
            if (member == null && this.IsContainer(node))
            {
                scope = node;
            }
            else
            {
                member = node;
            }

            if (node == target)
            {
                break;
            }
        }

        if (scope == this._root && !this.HasFileMembers)
        {
            // Start with a useful type when the caret is above all declarations.
            scope = this._containers[0];
            while (scope.Kind == OutlineKind.Namespace && scope.Children.FirstOrDefault() is { } first && this.IsContainer(first))
            {
                scope = first;
            }
        }

        return (scope, member);
    }
}
