// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record MemberListConfiguration(
    bool ShowFilterBoxWhenEmpty,
    MemberTreeSearchResultView SearchResultViewDefault);
