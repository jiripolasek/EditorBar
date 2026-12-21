// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record AppearanceConfiguration(
    RowAppearance Row,
    EditorBarColorSet DarkColors,
    EditorBarColorSet LightColors,
    BreadcrumbStyle DefaultBreadcrumbStyle = BreadcrumbStyle.Chevrons,
    string BreadcrumbSeparator = ConfigurationDefaults.BreadcrumbSeparator)
{
    public BreadcrumbIconSettings BreadcrumbIcons { get; init; } = BreadcrumbIconSettings.Default;

    internal AppearanceConfiguration Copy() => this with
    {
        DarkColors = ProfileColorPalette.Clone(this.DarkColors),
        LightColors = ProfileColorPalette.Clone(this.LightColors),
    };

    internal AppearanceConfiguration WithSectionsFrom(AppearanceConfiguration source, AppearanceInheritance sections)
    {
        if (sections == AppearanceInheritance.None)
        {
            return this;
        }

        return sections == AppearanceInheritance.All ? source : this with
        {
            DefaultBreadcrumbStyle = sections.Breadcrumbs ? source.DefaultBreadcrumbStyle : this.DefaultBreadcrumbStyle,
            BreadcrumbSeparator = sections.Breadcrumbs ? source.BreadcrumbSeparator : this.BreadcrumbSeparator,
            BreadcrumbIcons = sections.Breadcrumbs ? source.BreadcrumbIcons : this.BreadcrumbIcons,
            Row = sections.RowBackground ? source.Row : this.Row,
            DarkColors = sections.BreadcrumbColors ? source.DarkColors : this.DarkColors,
            LightColors = sections.BreadcrumbColors ? source.LightColors : this.LightColors,
        };
    }

    internal EditorBarColorSet GetColorSet(EditorColorMode mode) =>
        mode == EditorColorMode.Light ? this.LightColors : this.DarkColors;
}
