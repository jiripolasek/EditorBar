// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

internal enum StatusBarPlacement
{
    Left,
    Center,
    Right,
}

internal sealed record StatusBarLayout(
    string Id,
    DisplayStyle Density,
    ImmutableArray<LayoutElement> Elements,
    StatusBarPlacement Placement)
    : SurfaceLayout(Id, Density, Elements)
{
    internal static StatusBarLayout Empty { get; } =
        new("status-bar", DisplayStyle.Compact, ImmutableArray<LayoutElement>.Empty, StatusBarPlacement.Right);
}
