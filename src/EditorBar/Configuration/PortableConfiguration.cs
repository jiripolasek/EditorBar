// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record PortableConfiguration(
    int SchemaVersion,
    GeneralConfiguration General,
    string DefaultProfileId,
    ImmutableArray<EditorBarProfile> Profiles,
    ImmutableArray<ProfileRule> Rules)
{
    public PortableExtras? Extras { get; init; }

    internal bool HasExtras => this.Extras != null || this.Profiles.Any(profile => profile.Extras != null);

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
