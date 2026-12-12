// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Describes one functionality that can be placed on an Editor Bar surface.
/// </summary>
internal sealed record LayoutElementDefinition(
    string ElementId,
    string DisplayName,
    string PreviewName,
    string Description,
    LayoutOverflowBehavior DefaultOverflowBehavior,
    bool IsStructural = false)
{
    /// <summary>Gets a value indicating whether the element is rendered as an icon-only command on the Editor Bar.</summary>
    public bool IsIconButton => LayoutElementCatalog.IsIconButton(this.ElementId);
}
