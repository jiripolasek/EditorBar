// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Member-list behavior owned by one Code structure element.
/// </summary>
internal sealed record StructureBreadcrumbElementSettings : BreadcrumbElementSettings
{
    // 5.0 stores this choice on Code structure even when the row has no Location.
    public MemberTreeSearchResultView StandaloneSearchResultView { get; init; } = MemberTreeSearchResultView.Tree;
}
