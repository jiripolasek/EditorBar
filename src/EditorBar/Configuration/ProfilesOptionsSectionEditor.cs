// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Owns dialog-local profile selection and edits the complete profile collection in the shared draft.
/// </summary>
internal sealed class ProfilesOptionsSectionEditor
{
    private const int MaximumIdentityAttempts = 32;

    private readonly OptionsDialogCoordinator _coordinator;
    private readonly Func<string> _createProfileId;
    private ImmutableList<ProfileChoice> _profileChoices = ImmutableList<ProfileChoice>.Empty;
    private string? _selectedProfileId;

    internal ProfilesOptionsSectionEditor(
        OptionsDialogCoordinator coordinator,
        Func<string>? createProfileId = null)
    {
        this._coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        this._createProfileId = createProfileId ?? (() => Guid.NewGuid().ToString("N"));
    }

    internal ImmutableArray<EditorBarProfile> Profiles
    {
        get => GetProfiles(this._coordinator.Draft.Portable);
    }

    // Keep the combo box items stable when only layout or appearance changes.
    internal ImmutableList<ProfileChoice> ProfileChoices
    {
        get
        {
            var profiles = this.Profiles;
            if (profiles.Length != this._profileChoices.Count ||
                profiles.Where((profile, index) => !this._profileChoices[index].Matches(profile)).Any())
            {
                this._profileChoices = profiles.Select(profile => new ProfileChoice(profile.Id, profile.Name)).ToImmutableList();
            }

            return this._profileChoices;
        }
    }

    internal string? SelectedProfileId => this.ResolveSelectedProfileId(this._coordinator.Draft.Portable);

    internal EditorBarProfile? SelectedProfile
    {
        get
        {
            var portable = this._coordinator.Draft.Portable;
            var profiles = GetProfiles(portable);
            var index = FindProfileIndex(profiles, this.ResolveSelectedProfileId(portable));
            return index >= 0 ? profiles[index] : null;
        }
    }

    internal string SelectedProfileName
    {
        get => this.SelectedProfile?.Name ?? string.Empty;
        set => this.RenameSelectedProfile(value ?? string.Empty);
    }

    internal bool HasSelectedProfile => this.SelectedProfile != null;

    internal EditorBarProfile DefaultProfile
    {
        get
        {
            var portable = this._coordinator.Draft.Portable;
            return portable.GetProfile(portable.DefaultProfileId);
        }
    }

    internal AppearanceConfiguration SelectedAppearance =>
        this._coordinator.Draft.Portable.GetAppearance(this.RequireSelectedProfile());

    internal bool SelectedProfileIsDefault
    {
        get
        {
            var portable = this._coordinator.Draft.Portable;
            var selectedProfileId = this.ResolveSelectedProfileId(portable);
            return selectedProfileId != null &&
                string.Equals(selectedProfileId, portable.DefaultProfileId, StringComparison.Ordinal);
        }
    }

    internal bool CanDuplicateSelectedProfile => this.HasSelectedProfile;

    internal bool CanSetSelectedProfileAsDefault => this.HasSelectedProfile && !this.SelectedProfileIsDefault;

    internal ProfileDeletionBlockReason DeletionBlockReason
    {
        get
        {
            var portable = this._coordinator.Draft.Portable;
            return GetDeletionBlockReason(portable, this.ResolveSelectedProfileId(portable));
        }
    }

    internal bool CanDeleteSelectedProfile => this.DeletionBlockReason == ProfileDeletionBlockReason.None;

    internal string DeleteHelpText => GetDeleteHelpText(this.DeletionBlockReason);

    internal bool TrySelectProfile(string? profileId)
    {
        var profiles = GetProfiles(this._coordinator.Draft.Portable);
        if (FindProfileIndex(profiles, profileId) < 0 || string.Equals(this._selectedProfileId, profileId, StringComparison.Ordinal))
        {
            return false;
        }

        this._selectedProfileId = profileId;
        return true;
    }

    internal string CreateProfile()
    {
        var profileId = this.CreateUniqueProfileId(this.Profiles);
        var template = ConfigurationDefaults.CreatePortable().Profiles[0];
        this.UpdatePortableAndSelection(
            profileId,
            portable =>
            {
                var profiles = GetProfiles(portable);
                RequireUniqueProfileId(profiles, profileId);
                var profile = template with
                {
                    Id = profileId,
                    Name = CreateUniqueProfileName(profiles, "New layout"),
                    InheritAppearance = AppearanceInheritance.All,
                };
                return portable with { Profiles = profiles.Add(profile) };
            });
        return profileId;
    }

    internal string DuplicateSelectedProfile() => this.CopyProfile(this.RequireSelectedProfile().Id);

    internal string CopyProfile(
        string sourceId,
        string? name = null,
        Func<PortableConfiguration, string, PortableConfiguration>? assign = null)
    {
        var profileId = this.CreateUniqueProfileId(this.Profiles);
        this.UpdatePortableAndSelection(
            profileId,
            portable =>
            {
                var latestProfiles = GetProfiles(portable);
                var sourceIndex = FindProfileIndex(latestProfiles, sourceId);
                if (sourceIndex < 0)
                {
                    throw new InvalidOperationException("The selected layout no longer exists.");
                }

                RequireUniqueProfileId(latestProfiles, profileId);
                var latestSource = latestProfiles[sourceIndex];
                var sourceName = string.IsNullOrWhiteSpace(latestSource.Name) ? "Layout" : latestSource.Name.Trim();
                var duplicate = latestSource with
                {
                    Id = profileId,
                    Name = CreateUniqueProfileName(latestProfiles, name ?? sourceName + " copy"),
                    InheritAppearance = sourceId == portable.DefaultProfileId ? AppearanceInheritance.All : latestSource.InheritAppearance,
                    Appearance = latestSource.Appearance.Copy(),
                    Extras = null,
                };
                var result = portable with { Profiles = latestProfiles.Insert(sourceIndex + 1, duplicate) };
                return assign == null ? result : assign(result, profileId);
            });
        return profileId;
    }

    internal void RenameSelectedProfile(string name)
    {
        var selected = this.RequireSelectedProfile();
        if (string.Equals(selected.Name, name, StringComparison.Ordinal))
        {
            return;
        }

        this.UpdateProfile(selected.Id, profile => profile with { Name = name });
    }

    internal void UpdateSelectedProfile(Func<EditorBarProfile, EditorBarProfile> update)
    {
        if (update == null)
        {
            throw new ArgumentNullException(nameof(update));
        }

        this.UpdateProfile(this.RequireSelectedProfile().Id, update);
    }

    internal void SetSelectedProfileAsDefault() => this.SetDefaultProfile(this.RequireSelectedProfile().Id);

    internal void SetDefaultProfile(string profileId)
    {
        if (string.Equals(profileId, this._coordinator.Draft.Portable.DefaultProfileId, StringComparison.Ordinal))
        {
            return;
        }

        this._coordinator.UpdateDraft(
            draft =>
            {
                var portable = draft.Portable;
                var profiles = GetProfiles(portable);
                var index = FindProfileIndex(profiles, profileId);
                if (index < 0)
                {
                    throw new InvalidOperationException("The selected layout no longer exists.");
                }

                var selected = profiles[index];
                if (selected.InheritAppearance != AppearanceInheritance.None)
                {
                    // A promoted layout must own its current appearance before becoming the source.
                    profiles = profiles.SetItem(index, selected with
                    {
                        Appearance = portable.GetAppearance(selected).Copy(),
                        InheritAppearance = AppearanceInheritance.None,
                    });
                }

                return draft with
                {
                    Portable = portable with { DefaultProfileId = profileId, Profiles = profiles },
                };
            });
    }

    internal void DeleteSelectedProfile()
    {
        var blockReason = this.DeletionBlockReason;
        if (blockReason != ProfileDeletionBlockReason.None)
        {
            throw new InvalidOperationException(GetDeleteHelpText(blockReason));
        }

        var selected = this.RequireSelectedProfile();
        var profiles = this.Profiles;
        var selectedIndex = FindProfileIndex(profiles, selected.Id);
        var remainingProfiles = profiles.RemoveAt(selectedIndex);
        var nextSelection = remainingProfiles[Math.Min(selectedIndex, remainingProfiles.Length - 1)].Id;
        this.UpdatePortableAndSelection(
            nextSelection,
            portable =>
            {
                var latestBlockReason = GetDeletionBlockReason(portable, selected.Id);
                if (latestBlockReason != ProfileDeletionBlockReason.None)
                {
                    throw new InvalidOperationException(GetDeleteHelpText(latestBlockReason));
                }

                var latestProfiles = GetProfiles(portable);
                return portable with { Profiles = latestProfiles.RemoveAt(FindProfileIndex(latestProfiles, selected.Id)) };
            });
    }

    private static ImmutableArray<EditorBarProfile> GetProfiles(PortableConfiguration portable) =>
        portable.Profiles.IsDefault ? ImmutableArray<EditorBarProfile>.Empty : portable.Profiles;

    private static int FindProfileIndex(ImmutableArray<EditorBarProfile> profiles, string? profileId)
    {
        if (profileId == null)
        {
            return -1;
        }

        for (var index = 0; index < profiles.Length; index++)
        {
            var profile = profiles[index];
            if (profile != null && string.Equals(profile.Id, profileId, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private static string CreateUniqueProfileName(ImmutableArray<EditorBarProfile> profiles, string preferredName)
    {
        if (!ContainsProfileName(profiles, preferredName))
        {
            return preferredName;
        }

        for (var suffix = 2; suffix <= profiles.Length + 2; suffix++)
        {
            var candidate = preferredName + " " + suffix.ToString(CultureInfo.InvariantCulture);
            if (!ContainsProfileName(profiles, candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("A unique layout name could not be created.");
    }

    private static bool ContainsProfileName(ImmutableArray<EditorBarProfile> profiles, string name)
    {
        foreach (var profile in profiles)
        {
            if (profile != null && string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string GetDeleteHelpText(ProfileDeletionBlockReason reason) => reason switch
    {
        ProfileDeletionBlockReason.None => "Delete the selected layout.",
        ProfileDeletionBlockReason.NoSelection => "Select a layout to delete.",
        ProfileDeletionBlockReason.LastRemainingProfile => "At least one layout is required.",
        ProfileDeletionBlockReason.DefaultProfile => "Choose another layout for All other files before deleting this one.",
        ProfileDeletionBlockReason.BuiltInProfile => "The built-in layout is always available.",
        ProfileDeletionBlockReason.ReferencedByMatchingRule => "Reassign its file types before deleting this layout.",
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    private static ProfileDeletionBlockReason GetDeletionBlockReason(
        PortableConfiguration portable,
        string? selectedProfileId)
    {
        var profiles = GetProfiles(portable);
        if (FindProfileIndex(profiles, selectedProfileId) < 0)
        {
            return ProfileDeletionBlockReason.NoSelection;
        }

        if (profiles.Length <= 1)
        {
            return ProfileDeletionBlockReason.LastRemainingProfile;
        }

        if (string.Equals(selectedProfileId, portable.DefaultProfileId, StringComparison.Ordinal))
        {
            return ProfileDeletionBlockReason.DefaultProfile;
        }

        if (!portable.Rules.IsDefault)
        {
            foreach (var rule in portable.Rules)
            {
                if (rule != null && string.Equals(rule.ProfileId, selectedProfileId, StringComparison.Ordinal))
                {
                    return ProfileDeletionBlockReason.ReferencedByMatchingRule;
                }
            }
        }

        return selectedProfileId == ConfigurationDefaults.BuiltInProfileId
            ? ProfileDeletionBlockReason.BuiltInProfile
            : ProfileDeletionBlockReason.None;
    }

    private static void RequireUniqueProfileId(ImmutableArray<EditorBarProfile> profiles, string profileId)
    {
        if (FindProfileIndex(profiles, profileId) >= 0)
        {
            throw new InvalidOperationException("The generated layout identity is already in use.");
        }
    }

    private string? ResolveSelectedProfileId(PortableConfiguration portable)
    {
        var profiles = GetProfiles(portable);
        if (FindProfileIndex(profiles, this._selectedProfileId) >= 0)
        {
            return this._selectedProfileId;
        }

        if (FindProfileIndex(profiles, portable.DefaultProfileId) >= 0)
        {
            this._selectedProfileId = portable.DefaultProfileId;
        }
        else
        {
            this._selectedProfileId = profiles.IsEmpty ? null : profiles[0]?.Id;
        }

        return this._selectedProfileId;
    }

    private EditorBarProfile RequireSelectedProfile() =>
        this.SelectedProfile ?? throw new InvalidOperationException("Select an existing layout first.");

    private string CreateUniqueProfileId(ImmutableArray<EditorBarProfile> profiles)
    {
        for (var attempt = 0; attempt < MaximumIdentityAttempts; attempt++)
        {
            var candidate = this._createProfileId();
            if (!string.IsNullOrWhiteSpace(candidate) && FindProfileIndex(profiles, candidate) < 0)
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("A unique layout identity could not be created.");
    }

    private void UpdateProfile(string profileId, Func<EditorBarProfile, EditorBarProfile> update)
    {
        this._coordinator.UpdateDraft(draft =>
        {
            var profiles = draft.Portable.Profiles;
            var profileIndex = FindProfileIndex(profiles, profileId);
            if (profileIndex < 0)
            {
                throw new InvalidOperationException("The selected layout no longer exists.");
            }

            return draft with
            {
                Portable = draft.Portable with
                {
                    Profiles = profiles.SetItem(profileIndex, update(profiles[profileIndex])),
                },
            };
        });
    }

    private void UpdatePortableAndSelection(
        string selectedProfileId,
        Func<PortableConfiguration, PortableConfiguration> update)
    {
        var previousSelection = this._selectedProfileId;
        this._selectedProfileId = selectedProfileId;
        try
        {
            this._coordinator.UpdateDraft(draft => draft with
            {
                Portable = update(draft.Portable),
            });
        }
        catch (Exception)
        {
            this._selectedProfileId = previousSelection;
            throw;
        }
    }

    internal sealed record ProfileChoice(string Id, string Name)
    {
        /// <inheritdoc/>
        public override string ToString() => this.Name;

        internal bool Matches(EditorBarProfile profile) => this.Id == profile.Id && this.Name == profile.Name;
    }
}
