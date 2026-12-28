// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record PortableConfiguration(
    int SchemaVersion,
    GeneralConfiguration General,
    string DefaultProfileId,
    ImmutableArray<EditorBarProfile> Profiles,
    ImmutableArray<ProfileRule> Rules)
{
    public ContextLabelSettings GitBranch { get; init; } = ContextLabelSettings.Empty;

    public PortableExtras? Extras { get; init; }

    internal bool HasUnknownSettings => this.Extras?.HasUnknownSettings == true || this.Profiles.Any(profile => profile.Extras != null);

    internal PortableConfiguration WithBranchRules(ContextLabelSettings original, ContextLabelSettings updated)
    {
        if (this.GitBranch.Rules.SequenceEqual(updated.Rules))
        {
            return this;
        }

        if (!this.GitBranch.Rules.SequenceEqual(original.Rules))
        {
            throw new ConfigurationConflictException(ConfigurationScope.Portable);
        }

        return this with { GitBranch = updated };
    }

    internal EditorBarProfile GetProfile(string id)
    {
        foreach (var profile in this.Profiles)
        {
            if (string.Equals(profile.Id, id, StringComparison.Ordinal))
            {
                return profile;
            }
        }

        throw new InvalidOperationException("The selected profile is missing from the configuration.");
    }

    internal AppearanceConfiguration GetAppearance(EditorBarProfile profile) =>
        profile.InheritAppearance == AppearanceInheritance.None
            ? profile.Appearance
            : profile.Appearance.WithSectionsFrom(this.GetProfile(this.DefaultProfileId).Appearance, profile.InheritAppearance);
}
