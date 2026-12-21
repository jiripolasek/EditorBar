// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

internal enum BreadcrumbIconMode
{
    StyleDefault,
    All,
    None,
    Last,
    Location,
    Custom,
}

internal enum BreadcrumbIconKind
{
    SolutionRoot,
    NonSolutionRoot,
    SolutionFolder,
    Project,
    ProjectFolder,
    ParentFolder,
    File,
    Type,
    Member,
}

internal readonly record struct BreadcrumbIconSettings(BreadcrumbIconMode Mode, ImmutableArray<BreadcrumbIconKind> Custom)
{
    internal static BreadcrumbIconSettings Default { get; } = new(
        BreadcrumbIconMode.StyleDefault,
        ImmutableArray.Create(BreadcrumbIconKind.File, BreadcrumbIconKind.Type, BreadcrumbIconKind.Member));

    internal bool ShouldShow(BreadcrumbIconKind kind, bool isLast, bool styleDefault) => this.Mode switch
    {
        BreadcrumbIconMode.All => true,
        BreadcrumbIconMode.None => false,
        BreadcrumbIconMode.Last => isLast,
        BreadcrumbIconMode.Location => kind is not (BreadcrumbIconKind.Type or BreadcrumbIconKind.Member),
        BreadcrumbIconMode.Custom => this.Custom.Contains(kind),
        _ => styleDefault,
    };

    internal BreadcrumbIconSettings WithIcon(BreadcrumbIconKind kind, bool show) =>
        this.Custom.Contains(kind) == show ? this : this with { Custom = show ? this.Custom.Add(kind).Sort() : this.Custom.Remove(kind) };
}
