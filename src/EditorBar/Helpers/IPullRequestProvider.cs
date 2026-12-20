// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;

namespace JPSoftworks.EditorBar.Helpers;

// One provider instance per repository status check.
internal interface IPullRequestProvider
{
    string DisplayName { get; }

    Task<(PullRequestInfo? Request, string? Error)> FindAsync(
        string branch,
        string? commit,
        bool forceRefresh,
        CancellationToken token);
}
