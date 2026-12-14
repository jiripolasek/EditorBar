// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Identifies one row within a profile, independently of its visual order.</summary>
internal readonly record struct LayoutRowKey(EditorBarSurface Surface, string Id);
