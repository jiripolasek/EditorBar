// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Local lifecycle state, excluded from roaming, settings export, and ordinary preference resets.
/// </summary>
internal sealed record ApplicationState(
    int SchemaVersion,
    bool WelcomeCompleted,
    string? LastAcknowledgedReleaseVersion,
    int RatingRequests,
    bool LastUsedMemberTreeSearchResultViewIsList)
{
    public ImmutableHashSet<ToolboxCategory> CollapsedToolboxGroups { get; init; } = ImmutableHashSet<ToolboxCategory>.Empty;
}
