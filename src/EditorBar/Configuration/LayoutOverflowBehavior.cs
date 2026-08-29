// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Expresses when an enabled element should move into the responsive overflow surface.
/// </summary>
internal enum LayoutOverflowBehavior
{
    Automatic,
    KeepVisible,
    OverflowFirst,
}
