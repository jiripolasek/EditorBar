// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Helpers;

internal sealed class PullRequestInfo(
    int number,
    PullRequestInfo.Status state,
    string url,
    string head,
    string target,
    string? mergeCommit)
{
    public enum Status
    {
        Draft,
        Open,
        Merged,
        Closed,
    }

    public string Url { get; } = url;

    public string Label => $"PR #{this.Number} - {this.State}";

    public int Number { get; } = number;

    public Status State { get; } = state;

    internal string Head { get; } = head;

    internal string? MergeCommit { get; } = mergeCommit;

    internal string Describe(string? commit)
    {
        var match = commit == null ? "Tip unknown"
            : this.Head == commit ? "Matches PR tip"
            : this.MergeCommit == commit ? "Merge commit"
            : "Different tip";
        return $"{match} - Target {target}";
    }
}
