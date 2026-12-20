// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

using System;
using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

internal static class BreadcrumbStyleChoices
{
    internal static ImmutableArray<BreadcrumbStyle> ForRows { get; } =
        ImmutableArray.CreateRange((BreadcrumbStyle[])Enum.GetValues(typeof(BreadcrumbStyle)));

    internal static ImmutableArray<BreadcrumbStyle> ForLayouts { get; } = ForRows.Remove(BreadcrumbStyle.Inherit);
}
