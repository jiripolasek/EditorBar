// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Helpers;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class GitWorktreeStatusTests
{
    private const string Project = "team/project";
    private const string Fork = "contributor/project";
    private const string Branch = "feature/search";
    private const string Commit = "a65744017fa7357dd4c7c92ef1746ff7bdfb9f1f";

    [Theory]
    [InlineData("https://github.com/team/project.git")]
    [InlineData("https://github.com/team/project/")]
    [InlineData("git@github.com:team/project.git")]
    [InlineData("ssh://git@github.com/team/project")]
    public void ReadsGitHubRemote(string remote) =>
        Assert.Equal(Project, GitHubPullRequestProvider.RepositoryName(remote));

    [Theory]
    [InlineData("https://github.com.example.com/team/project")]
    [InlineData("https://github.com/team/project --repo another/repo")]
    [InlineData("https://github.com/team/..")]
    [InlineData("https://user@github.com/team/project")]
    [InlineData("git@gitlab.com:team/project.git")]
    [InlineData(null)]
    public void RejectsUnsupportedOrMalformedRemotes(string? remote) =>
        Assert.Null(GitHubPullRequestProvider.RepositoryName(remote));

    [Fact]
    public void ForkUsesUpstreamAndEscapesHeadFilter()
    {
        var provider = Provider(Fork);
        Assert.Equal("repos/team/project/pulls?state=all&head=contributor%3Afeature%2Fsearch%26more&sort=created&direction=desc&per_page=100",
            provider.Endpoint(Branch + "&more"));
        Assert.Null(GitHubPullRequestProvider.TryCreate("git@gitlab.com:team/project.git", null));
    }

    [Fact]
    public void MatchesBranchCaseAndSourceRepositoryEvenWhenForksShareTheSameCommit()
    {
        var json = List(Request(1, Project), Request(2, Fork));

        Assert.Equal("https://github.com/team/project/pull/2", Provider(Fork).Match(json, Branch, Commit)?.Url);
        Assert.Equal("PR #1 - Merged", Provider("TEAM/project").Match(json, Branch, Commit)?.Label);
        Assert.Null(Provider(Project).Match(json, "feature/Search", Commit));
        Assert.Null(Provider("other/project").Match(json, Branch, Commit));
    }

    [Fact]
    public void DistinguishesMergedPullRequestFromChangedLocalTip()
    {
        var json = List(Request(42, Project));
        var match = Provider(Project).Match(json, Branch, "different");

        Assert.NotNull(match);
        Assert.Equal("PR #42 - Merged", match.Label);
        Assert.Equal("Different tip - Target main", match.Describe("different"));
        Assert.StartsWith("Matches PR tip", match.Describe(Commit));
    }

    [Fact]
    public void ExactTipWinsOverReusedBranchAndOpenWinsOverOlderHistory()
    {
        var json = List(Request(1, Project, "draft"), Request(2, Project, "closed"), Request(3, Project, "merged", "other"));

        Assert.Equal("PR #1 - Draft", Provider(Project).Match(json, Branch, Commit)?.Label);
        Assert.Equal("PR #3 - Merged", Provider(Project).Match(json, Branch, "other")?.Label);
        Assert.Equal("PR #1 - Draft", Provider(Project).Match(json, Branch, "new")?.Label);
    }

    [Fact]
    public void BaseBranchDoesNotInheritThePullRequestFromItsMergeCommit()
    {
        var provider = Provider(Project);
        var json = List(Request(190, Project));
        Assert.Null(provider.Match(json, "main", "merge"));
        Assert.Null(provider.Match(json, "main", Commit));
        Assert.Equal("PR #190 - Merged", provider.Match(json, Branch, Commit)?.Label);
    }

    private static GitHubPullRequestProvider Provider(string source) =>
        Assert.IsType<GitHubPullRequestProvider>(GitHubPullRequestProvider.TryCreate(
            "https://github.com/" + source, "https://github.com/" + Project));

    private static string List(params string[] rows) => "[" + string.Join(",", rows) + "]";

    private static string Request(int number, string source, string state = "merged", string commit = Commit)
    {
        var merged = state == "merged" ? "\"2026-01-01T00:00:00Z\"" : "null";
        var draft = state == "draft" ? "true" : "false";
        var status = state is "draft" or "open" ? "open" : "closed";
        return $$$"""
            {"number":{{{number}}},"head":{"repo":{"full_name":"{{{source}}}"},"ref":"{{{Branch}}}","sha":"{{{commit}}}"},
             "base":{"ref":"main"},"state":"{{{status}}}","merged_at":{{{merged}}},"merge_commit_sha":"merge","draft":{{{draft}}}}
            """;
    }
}
