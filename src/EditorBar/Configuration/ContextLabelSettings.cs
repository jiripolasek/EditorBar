// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record ContextLabelSettings(ImmutableArray<LabelStyleRule> Rules) : LayoutElementSettings
{
    internal LabelStyleRule? Match(string name) => this.MatchingRules(name).FirstOrDefault();

    internal LabelStyleRule? MatchBranch(string name, LabelStyleRule? localMark = null) =>
        LabelStyleRule.Resolve(this.MatchingRules(name), localMark);

    private IEnumerable<LabelStyleRule> MatchingRules(string name) =>
        this.Rules.Where(rule => ProfileResolver.MatchesFileName(rule.Pattern.Trim(), name));
}
