// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed record WorktreeViewSettings(WorktreeViewSettings.SortField Sort, WorktreeViewSettings.GroupField Group, bool Descending)
{
    internal enum SortField
    {
        Default,
        Branch,
        Path,
        ChatTitle,
        LastActivity,
        Agent,
        PullRequestNumber,
    }

    internal enum GroupField
    {
        None,
        Agent,
        Activity,
        PullRequestStatus,
        WorktreeType,
    }

    internal static WorktreeViewSettings Default { get; } = new(SortField.Default, GroupField.None, false);

    public ImmutableArray<string> CollapsedGroups { get; init; } = ImmutableArray<string>.Empty;
}
