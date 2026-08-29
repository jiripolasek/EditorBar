// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// A stable semantic element kind and a distinct instance identity; no WPF types are persisted.
/// </summary>
internal sealed record LayoutElement(
    string InstanceId,
    string ElementId,
    bool Enabled = true,
    LayoutOverflowBehavior OverflowBehavior = LayoutOverflowBehavior.Automatic);
