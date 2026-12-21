// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

internal abstract record BreadcrumbElementSettings : LayoutElementSettings
{
    public BreadcrumbStyle BreadcrumbStyle { get; init; } = BreadcrumbStyle.Inherit;

    public bool ShowFilterBoxWhenEmpty { get; init; }
}
