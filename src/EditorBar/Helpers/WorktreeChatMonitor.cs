// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Reactive.Linq;
using System.Threading;

namespace JPSoftworks.EditorBar.Helpers;

internal sealed class WorktreeChatMonitor(
    Func<GitRepository, CancellationToken, WorktreeChat[]> discover,
    Func<Dictionary<string, WorktreeChat[]>, CancellationToken, Dictionary<string, WorktreeChat[]>> refresh)
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DiscoveryInterval = TimeSpan.FromMinutes(1);
    private static readonly WorktreeChatMonitor Shared = new(Discover, (known, token) => WorktreeChats.Refresh(known, token));

    private readonly Dictionary<string, (DateTimeOffset Found, DateTimeOffset Checked, WorktreeChat[] Chats)> _cache =
        new(StringComparer.OrdinalIgnoreCase);

    internal static IObservable<WorktreeChat?> Observe(GitRepository repository) =>
        Observable.FromAsync(token => Task.Run(() => Shared.Read(repository, DateTimeOffset.UtcNow, token), token))
            .Concat(Observable.Empty<WorktreeChat?>().Delay(Interval))
            .Repeat();

    internal WorktreeChat? Read(GitRepository repository, DateTimeOffset now, CancellationToken token)
    {
        // Split views and tab switches share recent results. All file access runs on a worker.
        lock (this._cache)
        {
            token.ThrowIfCancellationRequested();
            var root = repository.Root;
            foreach (var key in this._cache.Where(pair => now - pair.Value.Found >= DiscoveryInterval).Select(pair => pair.Key).ToArray())
            {
                this._cache.Remove(key);
            }

            if (!this._cache.TryGetValue(root, out var entry))
            {
                entry = (now, now, discover(repository, token));
            }
            else if (now - entry.Checked >= Interval)
            {
                entry = (entry.Found, now, refresh(new Dictionary<string, WorktreeChat[]> { [root] = entry.Chats }, token)[root]);
            }

            token.ThrowIfCancellationRequested();
            this._cache[root] = entry;
            return entry.Chats.FirstOrDefault();
        }
    }

    private static WorktreeChat[] Discover(GitRepository repository, CancellationToken token)
    {
        // Nested worktrees own their chats even when a file in the parent is active.
        var nested = repository.GetOtherWorktrees()
            .Where(other => other.Root.StartsWith(repository.Root + "\\", StringComparison.OrdinalIgnoreCase));
        return WorktreeChats.Find([repository, .. nested], token)[repository.Root];
    }
}
