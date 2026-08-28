// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record SurfaceLayout(
    bool Enabled,
    ImmutableArray<LayoutElement> Leading,
    ImmutableArray<LayoutElement> Trailing);
