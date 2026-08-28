// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Options for the location-breadcrumb element. Structure visibility is represented by its layout entry.
/// </summary>
internal sealed record BreadcrumbConfiguration(
    bool ShowSolutionFolders,
    bool ShowProjectFolders,
    bool ShowParentFolder,
    bool ShowSolutionRoot,
    bool ShowProject,
    bool ShowFileNameBreadcrumb);
