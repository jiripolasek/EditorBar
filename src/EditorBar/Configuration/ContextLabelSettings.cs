// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record ContextLabelSettings(ImmutableArray<LabelStyleRule> Rules) : LayoutElementSettings
{
    internal static readonly ContextLabelSettings Empty = new(ImmutableArray<LabelStyleRule>.Empty);

    internal LabelStyleRule? Match(string name) => this.MatchingRules(name).FirstOrDefault();

    internal LabelStyleRule? MatchBranch(string name, LabelStyleRule? localMark = null) =>
        this.ResolveBranch(name, new BranchStyleMatch(localMark)).Style;

    internal BranchStyleMatch ResolveBranch(string name, BranchStyleMatch match = default)
    {
        match.Apply(this.MatchingRules(name), isGlobal: true);
        return match;
    }

    private IEnumerable<LabelStyleRule> MatchingRules(string name) =>
        this.Rules.Where(rule => ProfileResolver.MatchesFileName(rule.Pattern.Trim(), name));
}
