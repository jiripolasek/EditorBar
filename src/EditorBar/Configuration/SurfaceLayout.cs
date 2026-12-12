// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record SurfaceLayout(
    DisplayStyle Density,
    ImmutableArray<LayoutElement> Elements)
{
    /// <summary>
    /// Gets a value indicating whether this surface currently contributes anything visible.
    /// </summary>
    internal bool HasFunctionalElements => ContainsFunctionalElement(this.Elements);

    /// <summary>
    /// Gets a value indicating whether a runtime bar should be created for this surface.
    /// Empty surfaces and spacer-only surfaces have no visual presence.
    /// </summary>
    internal bool IsDisplayed => this.HasFunctionalElements;

    /// <summary>
    /// Gets a value indicating whether the row contains configured elements.
    /// </summary>
    internal bool HasElements => !this.Elements.IsDefaultOrEmpty;

    private static bool ContainsFunctionalElement(ImmutableArray<LayoutElement> elements)
    {
        if (elements.IsDefaultOrEmpty)
        {
            return false;
        }

        foreach (var element in elements)
        {
            if (element != null && !LayoutElementCatalog.IsStructural(element.ElementId))
            {
                return true;
            }
        }

        return false;
    }
}
