// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Presents one ordered matching rule without changing its persisted identity or contract.
/// </summary>
internal sealed record MatchingRuleSummary(
    string Id,
    string Pattern,
    string KindLabel,
    string ProfileName)
{
    /// <summary>Gets a value indicating whether this is the permanent last rule.</summary>
    public bool IsFallback => this.Id == MatchingOptionsSectionEditor.FallbackId;

    /// <inheritdoc/>
    public override string ToString() => this.IsFallback ? $"All other files, layout {this.ProfileName}" : $"{this.KindLabel} {this.Pattern}, layout {this.ProfileName}";
}
