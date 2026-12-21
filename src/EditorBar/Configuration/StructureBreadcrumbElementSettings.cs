// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Member-list behavior owned by one Code structure element.
/// </summary>
internal sealed record StructureBreadcrumbElementSettings(
    bool ShowFilterBoxWhenEmpty,
    MemberTreeSearchResultView SearchResultViewDefault) : BreadcrumbElementSettings;
