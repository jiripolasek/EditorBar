// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed class SolutionBranchMarks
{
    private const int Version = 1;
    private const string RegexPrefix = "regex:";

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(50);

    private readonly string _repository;
    private readonly SolutionSettingsFile _file;
    private readonly Document _document;

    private SolutionBranchMarks(string path, string repository)
    {
        this._file = new SolutionSettingsFile(path);
        this._repository = repository;
        this._document = this._file.Original == null
            ? new Document(Version, ImmutableArray<Mark>.Empty)
            : ConfigurationJsonSerializer.Deserialize<Document>(this._file.Original, Version, Validate);
        this.Settings = new ContextLabelSettings(this._document.Marks
            .Where(this.IsCurrentRepository)
            .Select(mark => new LabelStyleRule(mark.Branch, mark.Accent, mark.Icon))
            .ToImmutableArray());
    }

    internal string FilePath => this._file.FilePath;

    internal ContextLabelSettings Settings { get; }

    internal static string? GetFilePath(string? solutionPath) => SolutionSettingsFile.GetPath(solutionPath, "branches");

    internal static SolutionBranchMarks Load(string solutionPath, string repository) =>
        new(GetFilePath(solutionPath) ?? throw new ArgumentException("Expected a solution file.", nameof(solutionPath)), repository);

    internal LabelStyleRule? Find(string? branch) => Resolve(this.Settings, branch).Style;

    internal static BranchStyleMatch Resolve(ContextLabelSettings settings, string? branch, ContextLabelSettings? globalRules = null)
    {
        if (string.IsNullOrEmpty(branch))
        {
            return default;
        }

        var exact = settings.Rules.FirstOrDefault(rule => rule.Pattern == branch);
        var match = new BranchStyleMatch(exact);
        match.Apply(settings.Rules.Where(rule => rule != exact && Matches(rule.Pattern, branch!)), isGlobal: false);
        return globalRules?.ResolveBranch(branch!, match) ?? match;
    }

    internal static bool IsRegex(string pattern) => pattern.StartsWith(RegexPrefix, StringComparison.Ordinal);

    internal static bool Matches(string pattern, string branch)
    {
        if (!IsRegex(pattern))
        {
            return ProfileResolver.MatchesWildcard(pattern, branch, ignoreCase: false);
        }

        try
        {
            return Regex.IsMatch(branch, pattern.Substring(RegexPrefix.Length), RegexOptions.CultureInvariant, MatchTimeout);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    internal void Save(ContextLabelSettings settings)
    {
        if (!settings.Rules.SequenceEqual(this.Settings.Rules))
        {
            this._file.Save(this.Serialize(settings));
        }
    }

    internal Task SaveWithGlobalAsync(ContextLabelSettings settings, Func<Task> saveGlobal) =>
        settings.Rules.SequenceEqual(this.Settings.Rules)
            ? saveGlobal()
            : this._file.SaveAsync(this.Serialize(settings), saveGlobal);

    private string Serialize(ContextLabelSettings settings)
    {
        var marks = this._document.Marks.Where(mark => !this.IsCurrentRepository(mark))
            .Concat(settings.Rules.Select(rule => new Mark(this._repository, rule.Pattern, rule.Accent, rule.Icon)))
            .ToImmutableArray();
        var updated = new Document(Version, marks);
        Validate(updated);
        return ConfigurationJsonSerializer.Serialize(updated);
    }

    internal static string? PatternError(string? pattern)
    {
        if (pattern == null || string.IsNullOrWhiteSpace(pattern) || pattern.Any(char.IsControl))
        {
            return "Enter a branch name or pattern for each solution rule.";
        }

        if (!IsRegex(pattern))
        {
            return pattern.Contains(' ') ? "Branch names and wildcard patterns cannot contain spaces." : null;
        }

        var expression = pattern.Substring(RegexPrefix.Length);
        if (string.IsNullOrWhiteSpace(expression))
        {
            return "The regular expression is empty.";
        }

        try
        {
            _ = new Regex(expression, RegexOptions.CultureInvariant, MatchTimeout);
            return null;
        }
        catch (ArgumentException)
        {
            return "The regular expression is invalid.";
        }
    }

    private static void Validate(Document document)
    {
        var seen = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var mark in document.Marks)
        {
            if (mark == null || string.IsNullOrWhiteSpace(mark.Repository) || PatternError(mark.Branch) != null ||
                !LabelStyleRule.IsValidIcon(mark.Icon))
            {
                throw new InvalidDataException("Invalid solution rule.");
            }

            if (!seen.TryGetValue(mark.Repository, out var branches))
            {
                seen.Add(mark.Repository, branches = new HashSet<string>(StringComparer.Ordinal));
            }

            if (!branches.Add(mark.Branch))
            {
                throw new InvalidDataException("Duplicate solution rule.");
            }
        }
    }

    private bool IsCurrentRepository(Mark mark) => string.Equals(mark.Repository, this._repository, StringComparison.OrdinalIgnoreCase);

    private sealed record Document(int SchemaVersion, ImmutableArray<Mark> Marks);

    private sealed record Mark(string Repository, string Branch, Color Accent, string? Icon);
}
