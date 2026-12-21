// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

internal readonly record struct AppearanceInheritance(bool Breadcrumbs, bool RowBackground, bool BreadcrumbColors)
{
    internal static AppearanceInheritance All => new(true, true, true);

    internal static AppearanceInheritance None => default;
}
