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
    bool Enabled,
    LayoutOverflowBehavior OverflowBehavior,
    bool IsAvailable,
    bool IsSelected)
{
    /// <summary>Gets the concise visibility and responsive status.</summary>
    public string Status => Enabled
        ? GetOverflowLabel(OverflowBehavior)
        : "Hidden";

    /// <summary>Gets the preview opacity for the persisted visibility state.</summary>
    public double Opacity => Enabled ? 1 : 0.45;

    internal static string GetOverflowLabel(LayoutOverflowBehavior behavior) => behavior switch
    {
        LayoutOverflowBehavior.Automatic => "Automatic overflow",
        LayoutOverflowBehavior.KeepVisible => "Keep visible",
        LayoutOverflowBehavior.OverflowFirst => "Overflow first",
        _ => "Unsupported overflow policy",
    };
}
