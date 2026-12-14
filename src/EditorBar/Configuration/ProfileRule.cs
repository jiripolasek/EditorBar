// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Ordered, first-match-wins profile assignment. No sparse overrides or inheritance in the first schema.
/// </summary>
internal sealed record ProfileRule(
    string Id,
    ProfileMatchKind Kind,
    string Pattern,
    string ProfileId);
