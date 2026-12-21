// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Chooses the path segments rendered by one Location breadcrumbs element.
/// </summary>
internal sealed record LocationBreadcrumbElementSettings(
    bool ShowSolutionFolders,
    bool ShowProjectFolders,
    bool ShowParentFolder,
    bool ShowSolutionRoot,
    bool ShowProject,
    bool ShowFileName) : BreadcrumbElementSettings;
