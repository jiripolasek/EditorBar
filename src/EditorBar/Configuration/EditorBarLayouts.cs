// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Permanent surface identities, not mutually exclusive positions.
/// </summary>
internal sealed record EditorBarLayouts(
    SurfaceLayout Top,
    SurfaceLayout Bottom,
    SurfaceLayout BottomControl);
