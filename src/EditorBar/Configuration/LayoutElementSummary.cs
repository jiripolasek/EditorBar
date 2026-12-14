// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Presents one persisted layout element without replacing its stable identity.
/// </summary>
internal sealed record LayoutElementSummary(
    string InstanceId,
    string ElementId,
    string DisplayName,
    string PreviewName,
    LayoutOverflowBehavior OverflowBehavior,
    bool IsAvailable,
    bool IsSelected,
    bool IsStructural)
{
    /// <summary>Gets a value indicating whether the element is rendered as an icon-only command on the Editor Bar.</summary>
    public bool IsIconButton => LayoutElementCatalog.IsIconButton(this.ElementId);

    /// <summary>Gets the concise visibility and responsive status.</summary>
    public string Status => IsStructural
        ? "Fills available width"
        : GetOverflowLabel(OverflowBehavior);

    internal static string GetOverflowLabel(LayoutOverflowBehavior behavior) => behavior switch
    {
        LayoutOverflowBehavior.Automatic => "Automatic overflow",
        LayoutOverflowBehavior.KeepVisible => "Keep visible",
        LayoutOverflowBehavior.OverflowFirst => "Overflow first",
        _ => "Unsupported overflow policy",
    };
}
