// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record EditorBarProfile(
    string Id,
    string Name,
    AppearanceConfiguration Appearance,
    EditorBarLayouts Layouts,
    AppearanceInheritance InheritAppearance = default)
{
    public PortableExtras? Extras { get; init; }
}
