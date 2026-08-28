// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record EditorBarProfile(
    string Id,
    string Name,
    AppearanceConfiguration Appearance,
    BreadcrumbConfiguration Breadcrumbs,
    FileLabelConfiguration FileLabel,
    MemberListConfiguration MemberList,
    EditorBarLayouts Layouts);
