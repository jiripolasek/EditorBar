// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Expresses when a placed element should move into the responsive overflow surface.
/// </summary>
internal enum LayoutOverflowBehavior
{
    Automatic,
    KeepVisible,
    OverflowFirst,
}
