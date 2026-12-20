// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.ComponentModel;
using System.Threading;

namespace JPSoftworks.EditorBar.Helpers;

internal sealed class GitWorktreeStatus(GitRepository repository) : INotifyPropertyChanged
{
    private static readonly Func<string?, string?, IPullRequestProvider?>[] Providers =
    [
        GitHubPullRequestProvider.TryCreate,
    ];

    private WorktreeChat[] _chats = [];
    private string _chatQuery = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;

    public GitRepository Repository { get; } = repository;

    public bool IsCurrent { get; internal set; }

    public WorktreeChat[] Chats
    {
        get => this._chats;
        internal set
        {
            this._chats = value;
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.Chats)));
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.DisplayedChat)));
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.MoreChats)));
        }
    }

    public WorktreeChat? DisplayedChat => this._chatQuery.Length == 0 ? this.Chats.FirstOrDefault()
        : this.Chats.FirstOrDefault(chat =>
            chat.Title?.IndexOf(this._chatQuery, StringComparison.OrdinalIgnoreCase) >= 0 ||
            chat.App.IndexOf(this._chatQuery, StringComparison.OrdinalIgnoreCase) >= 0 ||
            chat.StatusText.IndexOf(this._chatQuery, StringComparison.OrdinalIgnoreCase) >= 0);

    public string? MoreChats => this.Chats.Length > 1 ? $"+{this.Chats.Length - 1}" : null;

    public string? Description { get; private set; }

    public PullRequestInfo? PullRequest { get; private set; }

    public bool IsDetached => this.Repository.BranchName == null;

    public string? StatusText { get; private set; }

    public bool DifferentTip { get; private set; }

    internal bool ApplyFilter(string query)
    {
        var matchesWorktree = query.Length == 0 ||
            (this.IsCurrent && "Current".IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
            this.Repository.Root.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            this.Repository.Revision.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            this.PullRequest?.Label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        var chatQuery = matchesWorktree ? string.Empty : query;
        if (this._chatQuery != chatQuery)
        {
            this._chatQuery = chatQuery;
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(this.DisplayedChat)));
        }

        return matchesWorktree || this.DisplayedChat != null;
    }

    internal static Task<(GitWorktreeStatus[] Rows, string Summary)> CheckAsync(
        GitRepository[] worktrees,
        bool forceRefresh,
        CancellationToken token)
    {
        var root = worktrees[0].Root.Replace('\\', '/');
        Task<string?> GitAsync(string arguments) => GitTool.RunAsync("git.exe", $"-C \"{root}\" {arguments}", token);

        return ReadAsync(worktrees, GitAsync, Providers, forceRefresh, token);
    }

    internal static async Task<(GitWorktreeStatus[] Rows, string Summary)> ReadAsync(
        GitRepository[] worktrees,
        Func<string, Task<string?>> git,
        IEnumerable<Func<string?, string?, IPullRequestProvider?>> providers,
        bool forceRefresh,
        CancellationToken token)
    {
        var rows = worktrees.Select(item => new GitWorktreeStatus(item)).ToArray();
        var refs = await git("for-each-ref --format=%(refname)%09%(symref)%09%(objectname) refs/heads refs/remotes/origin/HEAD refs/remotes/upstream/HEAD");
        if (refs == null)
        {
            return (rows, "Cannot read Git refs. Check that Git is installed and the repository is accessible.");
        }

        var heads = refs.Split('\n').Select(line => line.TrimEnd('\r').Split('\t'))
            .Where(fields => fields.Length == 3 && IsCommit(fields[2]))
            .ToDictionary(fields => fields[0], StringComparer.Ordinal);
        if (!heads.TryGetValue("refs/remotes/upstream/HEAD", out var target))
        {
            heads.TryGetValue("refs/remotes/origin/HEAD", out target);
        }

        var origin = await git("config --get remote.origin.url");
        var upstream = await git("config --get remote.upstream.url");
        var provider = providers.Select(create => create(origin, upstream)).FirstOrDefault(candidate => candidate != null);
        string summary;
        var baseName = target?[1];
        if (target == null || baseName == null || !baseName.StartsWith("refs/remotes/", StringComparison.Ordinal))
        {
            summary = "No local remote HEAD.";
            target = null;
        }
        else
        {
            baseName = baseName.Substring("refs/remotes/".Length);
            summary = $"Local {baseName} at {target[2].Substring(0, 8)}";
        }

        var ancestry = new Dictionary<string, bool?>(StringComparer.Ordinal);
        var requests = new Dictionary<(string, string?), (PullRequestInfo? Request, string? Error)>();
        string? failure = null;
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            var item = row.Repository;
            var branch = item.BranchName;
            var commit = item.DetachedCommit;
            if (branch != null && heads.TryGetValue("refs/heads/" + branch, out var head))
            {
                commit = head[2];
            }

            var details = new List<string>();

            // A detached commit can belong to the base branch's history.
            if (branch != null && provider != null)
            {
                var key = (branch, commit);
                if (!requests.TryGetValue(key, out var lookup))
                {
                    lookup = await provider.FindAsync(branch, commit, forceRefresh, token);
                    requests.Add(key, lookup);
                    failure ??= lookup.Error;
                }

                row.PullRequest = lookup.Request;
                row.DifferentTip = lookup.Request is { } pr && commit != null && pr.Head != commit && pr.MergeCommit != commit;
                row.StatusText = lookup.Request == null ? (lookup.Error == null ? "No PR match" : "PR unavailable") : null;
                details.Add(lookup.Request?.Describe(commit) ?? (lookup.Error == null ? "No matching PR" : "PR unavailable"));
            }

            if (target != null && commit != null)
            {
                if (!ancestry.TryGetValue(commit, out var included))
                {
                    var common = await git($"merge-base {commit} {target[2]}");
                    included = common == null ? null : common == commit;
                    ancestry.Add(commit, included);
                }

                var status = included == null ? "Ancestry unknown" : included.Value ? $"Tip in {baseName}" : $"Tip outside {baseName}";
                details.Add(status);
                if (!row.IsDetached && row.PullRequest == null && (row.StatusText == null || included == true))
                {
                    row.StatusText = status;
                }
            }

            row.Description = details.Count == 0 ? null : string.Join("  |  ", details);
        }

        return (rows, failure ?? (provider == null ? summary : $"{provider.DisplayName}  |  {summary}"));
    }

    private static bool IsCommit(string value) => value.Length is 40 or 64 && value.All(Uri.IsHexDigit);
}
