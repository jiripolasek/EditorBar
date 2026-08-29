// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Presents one ordered matching rule without changing its persisted identity or contract.
/// </summary>
internal sealed record MatchingRuleSummary(
    string Id,
    string Pattern,
    string KindLabel,
    string ProfileName);
