// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record SurfaceLayout(
    string Id,
    DisplayStyle Density,
    ImmutableArray<LayoutElement> Elements,
    BreadcrumbStyle BreadcrumbStyle = BreadcrumbStyle.Inherit)
{
    internal BreadcrumbStyle ResolveBreadcrumbStyle(AppearanceConfiguration appearance) =>
        this.BreadcrumbStyle == BreadcrumbStyle.Inherit ? appearance.DefaultBreadcrumbStyle : this.BreadcrumbStyle;

    /// <summary>
    /// Gets a value indicating whether this row currently contributes anything visible.
    /// </summary>
    internal bool HasFunctionalElements => ContainsFunctionalElement(this.Elements);

    /// <summary>
    /// Gets a value indicating whether a runtime bar should be created for this row.
    /// Empty and spacer-only rows have no visual presence.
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
