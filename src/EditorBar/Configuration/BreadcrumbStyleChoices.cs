// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

using System;
using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

internal static class BreadcrumbStyleChoices
{
    internal static ImmutableArray<BreadcrumbStyle> ForSegments { get; } =
        ImmutableArray.CreateRange((BreadcrumbStyle[])Enum.GetValues(typeof(BreadcrumbStyle)));

    internal static ImmutableArray<BreadcrumbStyle> ForLayouts { get; } = ForSegments.Remove(BreadcrumbStyle.Inherit);
}
