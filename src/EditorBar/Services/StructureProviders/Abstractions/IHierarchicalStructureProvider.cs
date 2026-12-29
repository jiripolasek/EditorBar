// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Services.StructureProviders;

internal interface IHierarchicalStructureProvider : IStructureProvider
{
    bool SupportsHierarchy { get; }

    StructureHierarchy? GetHierarchy(BaseStructureModel parent);
}

internal sealed record StructureHierarchy(
    OutlineNode Root,
    OutlineNode DocumentRoot,
    OutlineFormat Format,
    int CaretPosition,
    Func<bool> IsCurrent,
    Action<int> Navigate);
