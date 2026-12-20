// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Helpers;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class WorktreeChatTests : IDisposable
{
    private readonly string _home = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public void MatchesLocalDescendantsWithDirectoryBoundaries()
    {
        string[] roots = [@"X:\repo\linked", @"X:\repo"];
        Assert.Equal(roots[0], WorktreeChats.Match(roots, @"\\?\x:\REPO\linked\src\project"));
        Assert.Equal(roots[1], WorktreeChats.Match(roots, "x:/Repo/"));
        Assert.Null(WorktreeChats.Match(roots, @"X:\repo-other"));
        Assert.Null(WorktreeChats.Match(roots, @"X:\repo\..\other"));
        Assert.Null(WorktreeChats.Match(roots, @"\\server\repo"));
        Assert.Null(WorktreeChats.Match(roots, "src"));
    }

    [Fact]
    public void UsesOnlyValidatedAppLinksAndMatchesTheDeepestWorktree()
    {
        var main = Path.Combine(this._home, "main");
        var nested = Path.Combine(main, "nested");
        var cli = Guid.NewGuid();
        var desktop = Guid.NewGuid();
        this.WriteClaude(desktop, nested, false);
        this.WriteClaude(Guid.NewGuid(), main, true);
        this.WriteClaude(Guid.NewGuid(), main, false, "local_injected?query");
        this.WriteCopilot(cli, Path.Combine(nested, "src"));
        this.WriteCopilot(Guid.NewGuid(), main, Guid.NewGuid().ToString());
        File.WriteAllText(Path.Combine(this._home, "account", "org", $"local_{Guid.NewGuid():D}.json"), "{");
        var matches = WorktreeChats.Read([main, nested], this._home, this._home, this._home, CancellationToken.None);

        Assert.Empty(matches[main]);
        Assert.Collection(matches[nested],
            chat => Assert.Equal($"ghapp://sessions/{cli:D}", chat.Link),
            chat => Assert.Equal($"claude://claude.ai/epitaxy/local_{desktop:D}", chat.Link));
        var codex = new WorktreeChat(WorktreeChat.Agent.Codex, cli, DateTimeOffset.UtcNow);
        Assert.Equal($"codex://threads/{cli:D}", codex.Link);
    }

    [Fact]
    public void TitleSearchTargetsTheMatchingChatAndResetsAfterClearingTheFilter()
    {
        Directory.CreateDirectory(Path.Combine(this._home, ".git"));
        File.WriteAllText(Path.Combine(this._home, ".git", "HEAD"), new string('a', 40));
        var first = new WorktreeChat(WorktreeChat.Agent.Codex, Guid.NewGuid(), DateTimeOffset.UtcNow, "Add Git commands");
        var other = new WorktreeChat(WorktreeChat.Agent.Codex, Guid.NewGuid(), DateTimeOffset.UtcNow, "Review\nchanges");
        var row = new GitWorktreeStatus(GitRepository.Find(this._home)!) { Chats = [first, other] };
        Assert.True(row.ApplyFilter("REVIEW changes"));
        Assert.Same(other, row.DisplayedChat);
        Assert.Equal("+1", row.MoreChats);
        var refreshed = other.Snapshot();
        row.Chats = [first, refreshed];
        Assert.Same(refreshed, row.DisplayedChat);
        Assert.True(row.ApplyFilter("Detached HEAD"));
        Assert.Same(first, row.DisplayedChat);
        Assert.False(row.ApplyFilter("Unrelated title"));
        Assert.True(row.ApplyFilter(string.Empty));
        Assert.Same(first, row.DisplayedChat);
    }

    [Fact]
    public void UnnamedChatsDoNotUseTheirIdAsARowTitle()
    {
        var chat = new WorktreeChat(WorktreeChat.Agent.Codex, Guid.NewGuid(), DateTimeOffset.UtcNow, "  ");
        Assert.Null(chat.Title);
        Assert.Equal(chat.Id.ToString("D").Substring(0, 8), chat.DisplayTitle);
    }

    [Fact]
    public void MissingOrUnavailableIndexesDoNotPreventOtherProviders()
    {
        File.WriteAllText(Path.Combine(this._home, "state_5.sqlite"), "broken");
        this.WriteCopilot(Guid.NewGuid(), this._home);
        var matches = WorktreeChats.Read([this._home], this._home, Path.Combine(this._home, "missing"), this._home, CancellationToken.None);
        Assert.Equal("Copilot", Assert.Single(matches[this._home]).Name);
    }

    [Fact]
    public void AgentMonitorSharesReadsAcrossFilesAndRediscoversChats()
    {
        var git = Directory.CreateDirectory(Path.Combine(this._home, ".git")).FullName;
        File.WriteAllText(Path.Combine(git, "HEAD"), "ref: refs/heads/main");
        var first = GitRepository.Find(Path.Combine(this._home, "first.cs"))!;
        var second = GitRepository.Find(Path.Combine(this._home, "second.cs"))!;
        var now = DateTimeOffset.UtcNow;
        var previous = new WorktreeChat(WorktreeChat.Agent.Codex, Guid.NewGuid(), now);
        var active = new WorktreeChat(WorktreeChat.Agent.Copilot, Guid.NewGuid(), now);
        var discoveries = 0;
        var refreshes = 0;
        var monitor = new WorktreeChatMonitor(
            (_, _) => ++discoveries == 1 ? [previous] : [active],
            (known, _) =>
            {
                refreshes++;
                var chat = Assert.Single(known[first.Root]).Snapshot();
                chat.State = WorktreeChat.Activity.Waiting;
                known[first.Root] = [chat];
                return known;
            });
        Assert.Same(previous, monitor.Read(first, now, CancellationToken.None));
        Assert.Same(previous, monitor.Read(second, now.AddSeconds(1), CancellationToken.None));
        Assert.Equal("Waiting for input", monitor.Read(first, now.AddSeconds(10), CancellationToken.None)?.StatusText);
        Assert.Same(active, monitor.Read(second, now.AddMinutes(1), CancellationToken.None));
        Assert.Throws<OperationCanceledException>(() => monitor.Read(second, now.AddMinutes(2), new CancellationToken(true)));
        Assert.Equal(2, discoveries);
        Assert.Equal(1, refreshes);
    }

    [Fact]
    public void CancellationStopsDiscovery()
    {
        this.WriteCopilot(Guid.NewGuid(), this._home);
        Assert.Throws<OperationCanceledException>(() =>
            WorktreeChats.Read([this._home], this._home, this._home, this._home, new CancellationToken(true)));
    }

    public void Dispose() => Directory.Delete(this._home, recursive: true);

    [Fact]
    public void CodexUsesLastTurnAndOnlyWaitsForOutstandingSynchronousRequests()
    {
        var path = Path.Combine(this._home, "events.jsonl");
        var now = DateTimeOffset.UtcNow;
        var old = now.AddHours(-1);
        File.WriteAllText(path, """
            {"type":"response_item","payload":{"type":"function_call","name":"request_user_input_async","call_id":"a"}}
            """ + "\n");
        Assert.Equal(WorktreeChat.Activity.Working, ChatActivity.Codex("inProgress", now, path));
        Assert.Equal(WorktreeChat.Activity.Unknown, ChatActivity.Codex("inProgress", old, path));
        File.AppendAllText(path, """
            {"type":"response_item","payload":{"type":"function_call","name":"request_user_input","call_id":"b"}}
            {"type":"response_item","payload":{"type":"function_call_output","call_id":"a"}}
            """ + "\n");
        Assert.Equal(WorktreeChat.Activity.Waiting, ChatActivity.Codex("inProgress", now, path));
        Assert.Equal(WorktreeChat.Activity.Finished, ChatActivity.Codex("completed", old, path));
        Assert.Equal(WorktreeChat.Activity.Interrupted, ChatActivity.Codex("interrupted", old, path));
        Assert.Equal(WorktreeChat.Activity.Failed, ChatActivity.Codex("failed", old, path));
        File.AppendAllText(path, """{"type":"response_item","payload":{"type":"function_call_output","call_id":"b"}}""");
        Assert.Equal(WorktreeChat.Activity.Working, ChatActivity.Codex("inProgress", now, path));
    }

    [Fact]
    public void RefreshPrioritizesWaitingThenWorkingWithoutMutatingDisplayedChats()
    {
        var claude = Guid.NewGuid();
        var copilot = Guid.NewGuid();
        this.WriteClaude(claude, this._home, false);
        this.WriteCopilot(copilot, this._home);
        var path = Path.Combine(this._home, copilot.ToString("D"), "events.jsonl");
        var now = DateTimeOffset.UtcNow;
        void Append(string type, object data) => File.AppendAllText(path,
            Newtonsoft.Json.JsonConvert.SerializeObject(new { type, data, timestamp = now }) + "\n");
        var session = Path.Combine(this._home, "account", "org", $"local_{claude:D}.json");
        var metadata = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(session));
        metadata["latestUserFrameAt"] = now.ToUnixTimeMilliseconds() - 10;
        metadata["lastTurnEdgeAt"] = now.ToUnixTimeMilliseconds();
        metadata["completedTurns"] = 1;
        metadata["interruptedAwaitingPerson"] = true;
        File.WriteAllText(session, metadata.ToString());
        Append("assistant.message", new { toolRequests = new[] { "build" } });
        Append("assistant.turn_end", new { });
        var known = WorktreeChats.Read([this._home], this._home, this._home, this._home, CancellationToken.None);
        WorktreeChat[] Refresh() => WorktreeChats.Refresh(known, CancellationToken.None, this._home)[this._home];
        Assert.Equal("Waiting for input", known[this._home][0].StatusText);
        Assert.Equal("Working", known[this._home][1].StatusText);
        metadata["interruptedAwaitingPerson"] = false;
        File.WriteAllText(session, metadata.ToString());
        Append("permission.requested", new { requestId = "1" });
        Append("user_input.requested", new { requestId = "2" });
        Append("permission.completed", new { requestId = "1" });
        var refreshed = Refresh();
        Assert.Equal("Copilot", refreshed[0].Name);
        Assert.Equal("Waiting for input", refreshed[0].StatusText);
        Assert.Equal("Finished", refreshed[1].StatusText);
        Assert.Equal("Waiting for input", known[this._home][0].StatusText);
        Append("user_input.completed", new { requestId = "2" });
        Assert.Equal("Working", Refresh()[0].StatusText);
        Append("assistant.message", new { });
        Append("assistant.turn_end", new { });
        Append("session.shutdown", new { });
        Assert.All(Refresh(), chat => Assert.Equal("Finished", chat.StatusText));
        Append("abort", new { });
        Assert.Equal("Interrupted", Refresh()[0].StatusText);
        File.AppendAllText(path, "{\"type\":");
        Assert.Equal("Unknown", Refresh()[0].StatusText);
    }

    private void WriteClaude(Guid id, string cwd, bool archived, string? session = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(this._home, "account", "org")).FullName;
        var json = Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            sessionId = session ?? $"local_{id:D}",
            cwd,
            isArchived = archived,
            lastActivityAt = 1700000000000L,
        });
        File.WriteAllText(Path.Combine(folder, $"local_{id:D}.json"), json);
    }

    private void WriteCopilot(Guid id, string cwd, string? session = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(this._home, id.ToString("D"))).FullName;
        File.WriteAllText(Path.Combine(folder, "workspace.yaml"),
            $"id: {session ?? id.ToString()}\ncwd: {cwd}\nupdated_at: 2026-03-05T12:00:00Z\n");
    }
}
