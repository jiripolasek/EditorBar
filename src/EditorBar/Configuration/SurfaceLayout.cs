// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record SurfaceLayout(
    DisplayStyle Density,
    ImmutableArray<LayoutElement> Leading,
    ImmutableArray<LayoutElement> Trailing)
{
    /// <summary>
    /// Gets a value indicating whether this surface currently contributes anything visible.
    /// </summary>
    internal bool HasEnabledElements => ContainsEnabledElement(this.Leading) || ContainsEnabledElement(this.Trailing);

    /// <summary>
    /// Gets a value indicating whether a runtime bar should be created for this surface.
    /// Empty surfaces and surfaces whose elements are all hidden have no visual presence.
    /// </summary>
    internal bool IsDisplayed => this.HasEnabledElements;

    /// <summary>
    /// Gets a value indicating whether the row contains configured elements, including hidden elements.
    /// </summary>
    internal bool HasElements => !this.Leading.IsDefaultOrEmpty || !this.Trailing.IsDefaultOrEmpty;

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
