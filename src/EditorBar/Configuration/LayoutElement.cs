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
    bool Enabled,
    LayoutOverflowBehavior OverflowBehavior,
    LayoutElementSettings Settings)
{
    internal LayoutElement(
        string instanceId,
        string elementId,
        bool enabled = true,
        LayoutOverflowBehavior overflowBehavior = LayoutOverflowBehavior.Automatic)
        : this(instanceId, elementId, enabled, overflowBehavior, LayoutElementCatalog.CreateDefaultSettings(elementId))
    {
    }
}
