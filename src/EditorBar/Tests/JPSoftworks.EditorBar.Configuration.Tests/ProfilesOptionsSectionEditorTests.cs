// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class ProfilesOptionsSectionEditorTests
{
    [Fact]
    public async Task ProfilePickersKeepTheirItemsAcrossLayoutChangesAndRefreshWhenRenamed()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = coordinator.ProfilesEditor;
        var original = Assert.Single(profiles.ProfileChoices);
        var second = profiles.CreateProfile();
        var choices = profiles.ProfileChoices;
        var designer = new ProfileLayoutsOptionsEditor(profiles);
        designer.DuplicateRow(designer.SelectedRow);
        designer.SetRowDensity(designer.SelectedRow, DisplayStyle.Compact);
        await coordinator.ApplyAsync();

        Assert.Same(choices, profiles.ProfileChoices);
        Assert.Equal([original.Id, second], choices.Select(choice => choice.Id));
        profiles.SelectedProfileName = "Source files";
        Assert.Equal("Source files", profiles.ProfileChoices[1].Name);
        Assert.Equal(second, profiles.ProfileChoices[1].Id);
    }

    [Fact]
    public async Task AppearanceAndDesignerEditTheSameProfileAcrossNavigation()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        coordinator.NavigateTo(OptionsSection.Designer);
        var designer = new ProfileLayoutsOptionsEditor(coordinator.ProfilesEditor);
        var original = coordinator.ProfilesEditor.SelectedProfile!;

        coordinator.NavigateTo(OptionsSection.Profiles);
        var appearance = coordinator.ProfilesEditor;
        var createdId = appearance.CreateProfile();
        coordinator.NavigateTo(OptionsSection.Designer);
        designer.SetRowDensity(designer.SelectedRow, DisplayStyle.Compact);

        Assert.Equal(createdId, appearance.SelectedProfileId);
        Assert.Equal(DisplayStyle.Compact, appearance.SelectedProfile!.Layouts.Top[0].Density);
        Assert.Same(original, coordinator.Draft.Portable.Profiles.Single(profile => profile.Id == original.Id));

        var draft = coordinator.Draft;
        Assert.True(coordinator.ProfilesEditor.TrySelectProfile(original.Id));
        coordinator.NavigateTo(OptionsSection.Profiles);
        Assert.Equal(original.Id, appearance.SelectedProfileId);
        Assert.Same(draft, coordinator.Draft);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task SelectionStartsAtTheDefaultAndUsesStableProfileIdentities()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var identities = new Queue<string>(["profile-two"]);
        var editor = new ProfilesOptionsSectionEditor(coordinator, identities.Dequeue);
        var defaultProfileId = coordinator.Draft.Portable.DefaultProfileId;

        Assert.Equal(defaultProfileId, editor.SelectedProfileId);
        var secondProfileId = editor.CreateProfile();
        Assert.Equal(secondProfileId, editor.SelectedProfileId);
        Assert.False(editor.TrySelectProfile("missing"));
        Assert.Equal(secondProfileId, editor.SelectedProfileId);
        Assert.True(editor.TrySelectProfile(defaultProfileId));

        editor.SelectedProfileName = "Renamed default";

        Assert.Equal(defaultProfileId, editor.SelectedProfileId);
        Assert.Equal("Renamed default", editor.SelectedProfileName);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task CreateUsesCurrentProductDefaultsAndUniqueIdentityAndName()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var identities = new Queue<string>([" ", "default", "created", "created-two"]);
        var editor = new ProfilesOptionsSectionEditor(coordinator, identities.Dequeue);
        var before = coordinator.Draft;

        var createdId = editor.CreateProfile();
        var secondCreatedId = editor.CreateProfile();

        var after = coordinator.Draft;
        var created = after.Portable.Profiles.Single(profile => profile.Id == createdId);
        var secondCreated = after.Portable.Profiles.Single(profile => profile.Id == secondCreatedId);
        var expected = ConfigurationDefaults.CreatePortable().Profiles[0] with
        {
            Id = createdId,
            Name = "New profile",
        };
        AssertProfilesEquivalent(after.Portable, expected, created);
        Assert.Equal("New profile 2", secondCreated.Name);
        Assert.Equal(secondCreatedId, editor.SelectedProfileId);
        Assert.Equal(before.Portable.General, after.Portable.General);
        Assert.Equal(before.Portable.DefaultProfileId, after.Portable.DefaultProfileId);
        Assert.Equal(before.Portable.Rules, after.Portable.Rules);
        Assert.Same(before.Machine, after.Machine);
        Assert.True(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task DuplicateCopiesTheCompleteSelectedProfileWithoutChangingReferences()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfilesOptionsSectionEditor(coordinator, () => "duplicate");
        var before = coordinator.Draft;
        var source = editor.SelectedProfile!;

        var duplicateId = editor.DuplicateSelectedProfile();

        var after = coordinator.Draft;
        var duplicate = after.Portable.Profiles.Single(profile => profile.Id == duplicateId);
        Assert.Equal(source.Name + " copy", duplicate.Name);
        AssertProfilesEquivalent(after.Portable, source, duplicate with { Id = source.Id, Name = source.Name });
        Assert.NotSame(source.Appearance.DarkColors, duplicate.Appearance.DarkColors);
        Assert.NotSame(source.Appearance.LightColors, duplicate.Appearance.LightColors);
        Assert.Equal(1, after.Portable.Profiles.IndexOf(duplicate));
        Assert.Equal(before.Portable.DefaultProfileId, after.Portable.DefaultProfileId);
        Assert.Equal(before.Portable.Rules, after.Portable.Rules);
        Assert.Same(before.Machine, after.Machine);
        Assert.Equal(duplicateId, editor.SelectedProfileId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RenameKeepsIdentityAndReferencesAndCanRemainInvalidForCorrection()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfilesOptionsSectionEditor(coordinator);
        var original = editor.SelectedProfile!;
        var before = coordinator.Draft;

        editor.SelectedProfileName = " ";

        var invalid = coordinator.Draft;
        Assert.Equal(original.Id, invalid.Portable.Profiles[0].Id);
        Assert.Equal(before.Portable.DefaultProfileId, invalid.Portable.DefaultProfileId);
        Assert.Equal(before.Portable.Rules, invalid.Portable.Rules);
        Assert.Contains(
            coordinator.ValidationErrors,
            error => error.Scope == ConfigurationScope.Portable && error.Path == "Profiles[0].Name");
        Assert.False(coordinator.CanApply);
        Assert.Empty(context.Store.Writes);

        editor.SelectedProfileName = original.Name;

        Assert.False(coordinator.IsDirty);
        Assert.Empty(coordinator.ValidationErrors);
    }

    [Fact]
    public async Task DefaultOperationChangesOnlyTheFallbackIdentity()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfilesOptionsSectionEditor(coordinator, () => "secondary");
        editor.CreateProfile();
        var before = coordinator.Draft;
        var notifications = 0;
        coordinator.Changed += (_, _) => notifications++;

        editor.SetSelectedProfileAsDefault();
        editor.SetSelectedProfileAsDefault();

        var after = coordinator.Draft;
        Assert.Equal("secondary", after.Portable.DefaultProfileId);
        Assert.Equal(before.Portable.Profiles, after.Portable.Profiles);
        Assert.Equal(before.Portable.Rules, after.Portable.Rules);
        Assert.Equal(before.Portable.General, after.Portable.General);
        Assert.Same(before.Machine, after.Machine);
        Assert.Equal(1, notifications);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task DeleteIsBlockedForLastDefaultAndReferencedProfiles()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var identities = new Queue<string>(["secondary"]);
        var editor = new ProfilesOptionsSectionEditor(coordinator, identities.Dequeue);

        Assert.Equal(ProfileDeletionBlockReason.LastRemainingProfile, editor.DeletionBlockReason);
        Assert.Throws<InvalidOperationException>(editor.DeleteSelectedProfile);

        var secondaryId = editor.CreateProfile();
        editor.SetSelectedProfileAsDefault();
        Assert.Equal(ProfileDeletionBlockReason.DefaultProfile, editor.DeletionBlockReason);
        Assert.Throws<InvalidOperationException>(editor.DeleteSelectedProfile);

        Assert.True(editor.TrySelectProfile("default"));
        coordinator.UpdateDraft(draft => draft with
        {
            Portable = draft.Portable with
            {
                Rules = [new ProfileRule("rule", ProfileMatchKind.FileExtension, ".cs", "default")],
            },
        });
        Assert.Equal(ProfileDeletionBlockReason.ReferencedByMatchingRule, editor.DeletionBlockReason);
        Assert.Throws<InvalidOperationException>(editor.DeleteSelectedProfile);
        Assert.Equal(2, coordinator.Draft.Portable.Profiles.Length);
        Assert.Equal(secondaryId, coordinator.Draft.Portable.DefaultProfileId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task SafeDeleteSelectsAnAdjacentSurvivorAndCanRestoreTheCleanDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfilesOptionsSectionEditor(coordinator, () => "temporary");
        var baseline = coordinator.Draft;
        editor.CreateProfile();

        Assert.Equal(ProfileDeletionBlockReason.None, editor.DeletionBlockReason);
        editor.DeleteSelectedProfile();

        Assert.Equal(
            ConfigurationJsonSerializer.SerializePortable(baseline.Portable),
            ConfigurationJsonSerializer.SerializePortable(coordinator.Draft.Portable));
        Assert.Same(baseline.Machine, coordinator.Draft.Machine);
        Assert.Equal(baseline.Portable.DefaultProfileId, editor.SelectedProfileId);
        Assert.False(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task SelectionReconcilesWhenAnotherDraftEditorRemovesTheProfile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfilesOptionsSectionEditor(coordinator, () => "temporary");
        editor.CreateProfile();

        coordinator.UpdateDraft(draft => draft with
        {
            Portable = draft.Portable with
            {
                Profiles = draft.Portable.Profiles.RemoveAt(1),
            },
        });

        Assert.Equal("default", editor.SelectedProfileId);
        Assert.Equal("Default", editor.SelectedProfileName);
    }

    [Fact]
    public async Task IdentityGenerationFailureDoesNotChangeTheDraftOrSelection()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfilesOptionsSectionEditor(coordinator, () => "default");
        var before = coordinator.Draft;

        Assert.Throws<InvalidOperationException>(editor.CreateProfile);

        Assert.Equal(before, coordinator.Draft);
        Assert.Equal("default", editor.SelectedProfileId);
        Assert.False(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task CollectionOperationsTransformTheLatestSharedDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var injectedUpdate = false;
        var editor = new ProfilesOptionsSectionEditor(
            coordinator,
            () =>
            {
                if (!injectedUpdate)
                {
                    injectedUpdate = true;
                    coordinator.UpdateDraft(draft => draft with
                    {
                        Portable = ServiceTestContext.RenameProfile(draft.Portable, "Updated by another section"),
                    });
                }

                return "created";
            });

        editor.CreateProfile();

        Assert.Equal("Updated by another section", coordinator.Draft.Portable.Profiles[0].Name);
        Assert.Contains(coordinator.Draft.Portable.Profiles, profile => profile.Id == "created");
        Assert.Empty(context.Store.Writes);
    }

    private static void AssertProfilesEquivalent(
        PortableConfiguration portable,
        EditorBarProfile expected,
        EditorBarProfile actual)
    {
        var expectedDocument = portable with
        {
            DefaultProfileId = expected.Id,
            Profiles = ImmutableArray.Create(expected),
            Rules = ImmutableArray<ProfileRule>.Empty,
        };
        var actualDocument = portable with
        {
            DefaultProfileId = actual.Id,
            Profiles = ImmutableArray.Create(actual),
            Rules = ImmutableArray<ProfileRule>.Empty,
        };
        Assert.Equal(
            ConfigurationJsonSerializer.SerializePortable(expectedDocument),
            ConfigurationJsonSerializer.SerializePortable(actualDocument));
    }
}
