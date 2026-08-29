// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record SurfaceLayout(
    bool Enabled,
    ImmutableArray<LayoutElement> Leading,
    ImmutableArray<LayoutElement> Trailing)
{
    /// <summary>
    /// Gets a value indicating whether this surface currently contributes anything visible.
    /// </summary>
    internal bool HasEnabledElements => ContainsEnabledElement(this.Leading) || ContainsEnabledElement(this.Trailing);

    /// <summary>
    /// Gets a value indicating whether a runtime bar should be created for this surface.
    /// An enabled but empty surface has no visual presence.
    /// </summary>
    internal bool IsDisplayed => this.Enabled && this.HasEnabledElements;

    private static bool ContainsEnabledElement(ImmutableArray<LayoutElement> elements)
    {
        if (elements.IsDefaultOrEmpty)
        {
            return false;
        }

        foreach (var element in elements)
        {
            if (element?.Enabled == true)
            {
                return true;
            }
        }

        return false;
    }
}
