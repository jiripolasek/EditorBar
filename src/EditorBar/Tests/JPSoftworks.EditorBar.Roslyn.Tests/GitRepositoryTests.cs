// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Helpers;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class GitRepositoryTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public async Task UsesNearestWorkingTreeAndReadsBranchAgainOnNextRequest()
    {
        WriteHead(Path.Combine(this._root, ".git"), "ref: refs/heads/outer");
        var inner = Path.Combine(this._root, "inner");
        var metadata = Path.Combine(inner, ".git");
        WriteHead(metadata, "ref: refs/heads/feature/a&b");
        var file = Path.Combine(inner, "src", "name #1.cs");

        var repository = await GitRepository.FindAsync(file);

        Assert.NotNull(repository);
        Assert.Equal(inner, repository.Root);
        Assert.Equal("src/name #1.cs", repository.RelativePath);
        Assert.Equal("feature/a&b", repository.BranchName);
        WriteHead(metadata, "ref: refs/heads/main");
        Assert.Equal("main", (await GitRepository.FindAsync(file))?.BranchName);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GitDirectoryPointerKeepsTheWorkingTreeRoot(bool relative)
    {
        var metadata = Path.Combine(this._root, "shared metadata");
        WriteHead(metadata, "ref: refs/heads/topic");
        var worktree = Directory.CreateDirectory(Path.Combine(this._root, "working tree")).FullName;
        var target = relative ? "../shared metadata" : metadata.Replace('\\', '/');
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {target}\n");

        var repository = await GitRepository.FindAsync(Path.Combine(worktree, "file.txt"));

        Assert.NotNull(repository);
        Assert.Equal(worktree, repository.Root);
        Assert.Equal("file.txt", repository.RelativePath);
        Assert.Equal("topic", repository.BranchName);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(64)]
    public async Task DetachedHeadStillAllowsRepositoryActions(int length)
    {
        WriteHead(Path.Combine(this._root, ".git"), new string('a', length));

        var repository = await GitRepository.FindAsync(Path.Combine(this._root, "file.txt"));

        Assert.NotNull(repository);
        Assert.Null(repository.BranchName);
        Assert.Equal(this._root, repository.Root);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ref: refs/heads/")]
    [InlineData("ref: refs/heads/topic\nsecond line")]
    [InlineData("not a commit")]
    public async Task InvalidNestedHeadDoesNotFallBackToOuterRepository(string head)
    {
        WriteHead(Path.Combine(this._root, ".git"), "ref: refs/heads/outer");
        var inner = Path.Combine(this._root, "inner");
        WriteHead(Path.Combine(inner, ".git"), head);

        Assert.Null(await GitRepository.FindAsync(Path.Combine(inner, "file.txt")));
    }

    [Fact]
    public async Task MissingOrMalformedGitDirectoryIsIgnored()
    {
        var marker = Path.Combine(this._root, ".git");
        var file = Path.Combine(this._root, "file.txt");
        Assert.Null(await GitRepository.FindAsync(file));
        File.WriteAllText(marker, "gitdir: missing");
        Assert.Null(await GitRepository.FindAsync(file));
        File.WriteAllText(marker, "invalid");
        Assert.Null(await GitRepository.FindAsync(file));
        Assert.Null(await GitRepository.FindAsync("untitled.cs"));
    }

    [Fact]
    public async Task WorkspaceModeUsesRootsWithoutInventingMissingFiles()
    {
        WriteHead(Path.Combine(this._root, ".git"), "ref: refs/heads/main");
        var feature = this.AddWorktree("feature one", "ref: refs/heads/feature/one", relative: true);
        var workspace = await GitRepository.FindWorkspaceAsync(Path.Combine(this._root, "src", "Test.slnx"));
        Assert.NotNull(workspace);
        Assert.Equal(this._root, workspace.FilePath);
        Assert.Empty(workspace.RelativePath);
        Assert.False(workspace.IsFileMissing);
        var peer = Assert.Single(await workspace.GetOtherWorktreesAsync());
        Assert.Equal(feature, peer.FilePath);
        Assert.False(peer.IsFileMissing);
        Assert.False(peer.HasFile);
        Assert.Equal("feature/one", (await GitRepository.FindAsync(peer.FilePath))?.BranchName);
        Assert.Equal(this._root, (await GitRepository.FindWorkspaceAsync(this._root))?.Root);
    }

    [Fact]
    public async Task WorktreePickerResolvesPeersFromMainAndLinkedCheckouts()
    {
        WriteHead(Path.Combine(this._root, ".git"), "ref: refs/heads/main");
        var feature = this.AddWorktree("feature one", "ref: refs/heads/feature/one", relative: true);
        var detached = this.AddWorktree("review", new string('b', 40), relative: false);
        var relativePath = Path.Combine("src", "File #1.cs");
        Directory.CreateDirectory(Path.Combine(feature, "src"));
        File.WriteAllText(Path.Combine(feature, relativePath), "feature");

        var main = await GitRepository.FindAsync(Path.Combine(this._root, relativePath));
        Assert.NotNull(main);
        var peers = await main.GetOtherWorktreesAsync();
        Assert.Equal(2, peers.Count);
        var branch = Assert.Single(peers, item => item.Root == feature);
        Assert.Equal("feature/one", branch.BranchName);
        Assert.Equal(main.GetCommonDirectory(), branch.GetCommonDirectory());
        Assert.True(branch.HasFile);
        Assert.Equal(Path.Combine(feature, relativePath), branch.FilePath);
        var review = Assert.Single(peers, item => item.Root == detached);
        Assert.Equal("Detached HEAD (bbbbbbbb)", review.Revision);
        Assert.Equal(main.GetCommonDirectory(), review.GetCommonDirectory());
        Assert.False(review.HasFile);

        var fromFeature = await branch.GetOtherWorktreesAsync();
        Assert.Equal(new[] { this._root, detached }, fromFeature.Select(item => item.Root));
        Assert.True(fromFeature[0].IsMain);
        Assert.False(fromFeature[1].IsMain);
        var fromDetached = await review.GetOtherWorktreesAsync();
        Assert.Equal(new[] { this._root, feature }, fromDetached.Select(item => item.Root));
    }

    [Fact]
    public async Task IgnoresStaleAndUnrelatedWorktreesAndRefreshesBetweenRequests()
    {
        var common = Path.Combine(this._root, ".git");
        WriteHead(common, "ref: refs/heads/main");
        var main = await GitRepository.FindAsync(Path.Combine(this._root, "note.txt"));
        Assert.NotNull(main);
        Assert.Empty(await main.GetOtherWorktreesAsync());

        var stale = this.AddWorktree("stale", "ref: refs/heads/stale", relative: true);
        File.Delete(Path.Combine(stale, ".git"));
        WriteHead(Path.Combine(stale, ".git"), "ref: refs/heads/unrelated");
        Directory.CreateDirectory(Path.Combine(common, "worktrees", "broken"));
        var valid = this.AddWorktree("valid", "ref: refs/heads/valid", relative: true);

        Assert.Equal(valid, Assert.Single(await main.GetOtherWorktreesAsync()).Root);
    }

    [Fact]
    public async Task WatcherTracksHeadReplacementInTheLinkedWorktree()
    {
        WriteHead(Path.Combine(this._root, ".git"), "ref: refs/heads/main");
        var linked = this.AddWorktree("review", "ref: refs/heads/start", relative: true);
        var metadata = Path.Combine(this._root, ".git", "worktrees", "review");
        var first = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var changed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var restored = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = GitBranchMonitor.Observe(Path.Combine(linked, "a.txt")).Subscribe(repository =>
        {
            if (repository != null && !first.TrySetResult(repository.Revision) && !changed.TrySetResult(repository.Revision))
            {
                restored.TrySetResult(repository.Revision);
            }
        });

        var timeout = Task.Delay(TimeSpan.FromSeconds(10));
        Assert.Same(first.Task, await Task.WhenAny(first.Task, timeout));
        Assert.Equal("start", await first.Task);
        var temporary = Path.Combine(metadata, "HEAD.lock");
        File.WriteAllText(temporary, new string('a', 40));
        File.Replace(temporary, Path.Combine(metadata, "HEAD"), null);
        Assert.Same(changed.Task, await Task.WhenAny(changed.Task, timeout));
        Assert.Equal("Detached HEAD (aaaaaaaa)", await changed.Task);
        WriteHead(metadata, "ref: refs/heads/topic");
        Assert.Same(restored.Task, await Task.WhenAny(restored.Task, timeout));
        Assert.Equal("topic", await restored.Task);
    }

    public void Dispose() => Directory.Delete(this._root, recursive: true);

    private string AddWorktree(string name, string head, bool relative)
    {
        var registration = Path.Combine(this._root, ".git", "worktrees", name);
        var root = Directory.CreateDirectory(Path.Combine(this._root, name)).FullName;
        var marker = Path.Combine(root, ".git");
        WriteHead(registration, head);
        File.WriteAllText(Path.Combine(registration, "commondir"), relative ? "../.." : Path.Combine(this._root, ".git"));
        File.WriteAllText(Path.Combine(registration, "gitdir"), relative ? $"../../../{name}/.git" : marker);
        File.WriteAllText(marker, relative ? $"gitdir: ../.git/worktrees/{name}" : $"gitdir: {registration}");
        return root;
    }

    private static void WriteHead(string directory, string head)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "HEAD"), head + "\n");
    }
}
