// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Helpers;

internal sealed class GitHubPullRequestProvider : IPullRequestProvider
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        BaseAddress = new Uri("https://api.github.com/"),
        DefaultRequestHeaders = { { "User-Agent", "EditorBar" }, { "Accept", "application/vnd.github+json" } },
        Timeout = TimeSpan.FromSeconds(8),
    };

    private static readonly Dictionary<(string Project, string Source, string Branch, string? Commit), (DateTime Expires, PullRequestInfo? Request)> Cache = [];

    private readonly string _project;
    private readonly string _source;
    private bool _useCli;
    private string? _unavailable;

    private GitHubPullRequestProvider(string project, string source)
    {
        this._project = project;
        this._source = source;
    }

    public string DisplayName => $"GitHub - {this._project}";

    internal static IPullRequestProvider? TryCreate(string? origin, string? upstream)
    {
        var fork = RepositoryName(origin);
        var project = RepositoryName(upstream) ?? fork;
        return project == null ? null : new GitHubPullRequestProvider(project, fork ?? project);
    }

    internal static string? RepositoryName(string? remote)
    {
        var match = Regex.Match(
            remote ?? string.Empty,
            @"\A(?:https://github\.com/|git@github\.com:|ssh://git@github\.com/)([a-z0-9-]+/[a-z0-9_.-]+?)(?:\.git)?/?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success && match.Groups[1].Value.Split('/')[1] is not ("." or "..") ? match.Groups[1].Value : null;
    }

    internal string Endpoint(string branch)
    {
        var path = $"repos/{this._project}";
        var head = Uri.EscapeDataString(this._source.Split('/')[0] + ":" + branch);
        return $"{path}/pulls?state=all&head={head}&sort=created&direction=desc&per_page=100";
    }

    public async Task<(PullRequestInfo? Request, string? Error)> FindAsync(
        string branch,
        string? commit,
        bool forceRefresh,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var key = (this._project, this._source, branch, commit);
        lock (Cache)
        {
            if (!forceRefresh && Cache.TryGetValue(key, out var cached) && cached.Expires > DateTime.UtcNow)
            {
                return (cached.Request, null);
            }
        }

        var result = await this.FetchAsync(branch, commit, token).ConfigureAwait(false);
        if (result.Error == null)
        {
            var merged = result.Request?.State == PullRequestInfo.Status.Merged &&
                (result.Request.Head == commit || result.Request.MergeCommit == commit);
            lock (Cache)
            {
                if (Cache.Count >= 512)
                {
                    Cache.Clear();
                }

                Cache[key] = (DateTime.UtcNow.AddMinutes(merged ? 30 : 5), result.Request);
            }
        }

        return result;
    }

    private async Task<(PullRequestInfo? Request, string? Error)> FetchAsync(
        string branch,
        string? commit,
        CancellationToken token)
    {
        if (this._unavailable != null)
        {
            return (null, this._unavailable);
        }

        var endpoint = this.Endpoint(branch);
        try
        {
            if (!this._useCli)
            {
                using var response = await Client.GetAsync(endpoint, token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return (this.Match(json, branch, commit), null);
                }

                if (response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Forbidden) && (int)response.StatusCode != 429)
                {
                    return (null, $"GitHub returned HTTP {(int)response.StatusCode}.");
                }

                this._useCli = true;
            }

            // Optional authenticated fallback. The CLI handles sign-in and keeps the token.
            var result = await GitTool.RunAsync("gh.exe", $"api --hostname github.com \"{endpoint}\"", token);
            if (result != null)
            {
                return (this.Match(result, branch, commit), null);
            }

            this._unavailable = "GitHub access unavailable or rate limited. Check GitHub CLI sign-in for private repositories.";
            return (null, this._unavailable);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or FormatException or InvalidCastException ||
            (ex is OperationCanceledException && !token.IsCancellationRequested))
        {
            this._unavailable = "GitHub lookup unavailable. Try again later.";
            return (null, this._unavailable);
        }
    }

    internal PullRequestInfo? Match(string json, string branch, string? commit)
    {
        var matches = new List<PullRequestInfo>();
        foreach (var data in JArray.Parse(json).OfType<JObject>())
        {
            var name = (string?)data["head"]?["ref"];
            var head = (string?)data["head"]?["sha"];
            var target = (string?)data["base"]?["ref"];
            var source = (string?)data["head"]?["repo"]?["full_name"];
            var merged = data["merged_at"]?.Type is not (null or JTokenType.Null);
            var mergeCommit = merged ? (string?)data["merge_commit_sha"] : null;
            var number = (int?)data["number"] ?? 0;
            if (number <= 0 || name == null || head == null || target == null)
            {
                continue;
            }

            if (name != branch || !string.Equals(source, this._source, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var state = merged ? PullRequestInfo.Status.Merged
                : (string?)data["state"] == "closed" ? PullRequestInfo.Status.Closed
                : (bool?)data["draft"] == true ? PullRequestInfo.Status.Draft
                : PullRequestInfo.Status.Open;
            matches.Add(new PullRequestInfo(number, state, $"https://github.com/{this._project}/pull/{number}", head, target, mergeCommit));
        }

        return matches.OrderByDescending(pr => pr.Head == commit)
            .ThenByDescending(pr => pr.State is PullRequestInfo.Status.Open or PullRequestInfo.Status.Draft)
            .ThenByDescending(pr => pr.Number)
            .FirstOrDefault();
    }
}
