// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class OptionsDialogCoordinatorTests
{
    [Fact]
    public async Task ToolboxExpansionSurvivesCancelAndRestartWithoutSavingLayoutEdits()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        await dialog.SetToolboxGroupsExpandedAsync([ToolboxCategory.Navigation], false);
        Assert.False(dialog.IsDirty);
        var unsaved = dialog.ProfilesEditor.CreateProfile();
        await dialog.SetToolboxGroupsExpandedAsync([ToolboxCategory.Git], false);
        await dialog.SetToolboxGroupsExpandedAsync([ToolboxCategory.Navigation], true);
        dialog.Cancel();

        var service = context.CreateService();
        await service.InitializeAsync();
        using var reopened = new OptionsDialogCoordinator(service, context.Reports.Enqueue);
        Assert.Equal(ToolboxCategory.Git, Assert.Single(reopened.CollapsedToolboxGroups));
        Assert.DoesNotContain(reopened.Draft.Portable.Profiles, profile => profile.Id == unsaved);
        Assert.Empty(context.Reports);
    }

    [Fact]
    public async Task ToolboxBulkChangesCommitOnceWithoutChangingTheLayoutDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var categories = Enum.GetValues<ToolboxCategory>();
        await dialog.SetToolboxGroupsExpandedAsync([.. categories], false);
        Assert.True(dialog.CollapsedToolboxGroups.SetEquals(categories));
        Assert.Single(context.Changes);
        await dialog.SetToolboxGroupsExpandedAsync([.. categories], true);
        Assert.Empty(dialog.CollapsedToolboxGroups);
        Assert.Equal(2, context.Changes.Count);
        Assert.False(dialog.IsDirty);
        Assert.Empty(context.Reports);
    }

    [Fact]
    public async Task OpeningFromARowSelectsItsProfileAndDesignerWithoutEditingSettings()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var setup = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profile = setup.ProfilesEditor.CreateProfile();
        var editor = new ProfileLayoutsOptionsEditor(setup.ProfilesEditor);
        var key = editor.DuplicateRow(editor.SelectedRow);
        await setup.ApplyAsync();

        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, new EditorBarRow(profile, key));
        Assert.Equal(OptionsSection.Designer, dialog.SelectedSection);
        Assert.Equal(profile, dialog.ProfilesEditor.SelectedProfileId);
        Assert.Equal(key, dialog.InitialRow);
        Assert.False(dialog.IsDirty);
    }

    [Fact]
    public async Task OpeningFromARemovedRowShowsDefaultLayout()
    {
        var context = await ServiceTestContext.CreateAsync();
        var profile = context.Service.Current.Configuration.Portable.DefaultProfileId;
        var stale = new EditorBarRow(profile, new LayoutRowKey(EditorBarSurface.Bottom, "removed"));
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, stale);
        Assert.Equal(OptionsSection.Designer, dialog.SelectedSection);
        Assert.Equal(profile, dialog.ProfilesEditor.SelectedProfileId);
        Assert.Null(dialog.InitialRow);
        Assert.False(dialog.IsDirty);
    }

    [Fact]
    public async Task NavigationUsesOneOrderedSetOfInternalSectionsAndRetainsTheSharedDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        Assert.Equal(
            new[]
            {
                OptionsSection.Designer, OptionsSection.Profiles, OptionsSection.Matching,
                OptionsSection.General, OptionsSection.Languages, OptionsSection.Integrations, OptionsSection.Advanced
            },
            OptionsDialogCoordinator.Sections);
        Assert.Equal(OptionsSection.Designer, coordinator.SelectedSection);
        Assert.False(coordinator.NavigateToFirstError());
        Assert.Throws<ArgumentOutOfRangeException>(() => coordinator.NavigateTo((OptionsSection)999));
        coordinator.UpdateDraft(draft => draft with { Portable = ServiceTestContext.RenameProfile(draft.Portable, "Edited") });
        var sharedDraft = coordinator.Draft;
        foreach (var section in OptionsDialogCoordinator.Sections)
        {
            coordinator.NavigateTo(section);
            Assert.Same(sharedDraft, coordinator.Draft);
        }

        Assert.Equal(OptionsSection.Advanced, coordinator.SelectedSection);
        Assert.True(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public void SectionDefinitionsMatchNavigationOrderAndHaveDistinctText()
    {
        var definitions = OptionsDialogCoordinator.SectionDefinitions;

        Assert.Equal(OptionsDialogCoordinator.Sections, definitions.Select(static item => item.Section));
        Assert.Equal(definitions.Length, definitions.Select(static item => item.Title).Distinct(StringComparer.Ordinal).Count());
        Assert.All(definitions, static item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Title));
            Assert.False(string.IsNullOrWhiteSpace(item.Description));
        });
    }

    [Fact]
    public void FileAndLayoutToolsStayAtTheTopLevelAndSettingsGroupsGlobalSections()
    {
        Assert.Equal(
            new[] { "Editor bars", "Appearance", "File types", "Settings" },
            OptionsSectionDefinition.MainNavigation.Select(item => item.Title));
        Assert.Equal(
            new[] { "General", "Languages", "External tools", "Advanced" },
            OptionsDialogCoordinator.SectionDefinitions.Where(item => item.IsGlobal).Select(item => item.Title));
    }

    [Fact]
    public void SectionDefinitionLookupRejectsUnknownSection()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OptionsSectionDefinition.Get((OptionsSection)99));
    }

    [Theory]
    [InlineData("general", (int)OptionsSection.General)]
    [InlineData("separator", (int)OptionsSection.Profiles)]
    [InlineData("self-inheritance", (int)OptionsSection.Profiles)]
    [InlineData("breadcrumb-style", (int)OptionsSection.Profiles)]
    [InlineData("profiles", (int)OptionsSection.Profiles)]
    [InlineData("default-profile", (int)OptionsSection.Profiles)]
    [InlineData("layouts", (int)OptionsSection.Designer)]
    [InlineData("rules", (int)OptionsSection.Matching)]
    [InlineData("integrations", (int)OptionsSection.Integrations)]
    [InlineData("advanced", (int)OptionsSection.Advanced)]
    [InlineData("machine-advanced", (int)OptionsSection.Advanced)]
    public async Task FirstValidationErrorRoutesToItsOwningSection(string damage, int expectedValue)
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var expected = (OptionsSection)expectedValue;
        var profile = coordinator.Draft.Portable.Profiles[0];
        coordinator.NavigateTo(expected == OptionsSection.General ? OptionsSection.Advanced : OptionsSection.General);
        coordinator.UpdateDraft(draft => damage switch
        {
            "general" => draft with { Portable = draft.Portable with { General = null! } },
            "separator" => draft with
            {
                Portable = draft.Portable with { Profiles = [profile with { Appearance = profile.Appearance with { BreadcrumbSeparator = "\n" } }] },
            },
            "self-inheritance" => draft with
            {
                Portable = draft.Portable with { Profiles = [profile with { InheritAppearance = AppearanceInheritance.All }] },
            },
            "breadcrumb-style" => draft with
            {
                Portable = draft.Portable with { Profiles = [profile with { Appearance = profile.Appearance with { DefaultBreadcrumbStyle = BreadcrumbStyle.Inherit } }] },
            },
            "profiles" => draft with { Portable = ServiceTestContext.RenameProfile(draft.Portable, string.Empty) },
            "default-profile" => draft with { Portable = draft.Portable with { DefaultProfileId = "missing" } },
            "layouts" => draft with
            {
                Portable = draft.Portable with
                {
                    Profiles = [draft.Portable.Profiles[0] with { Layouts = null! }],
                },
            },
            "rules" => draft with
            {
                Portable = draft.Portable with
                {
                    Rules = [new ProfileRule("rule", ProfileMatchKind.FileExtension, string.Empty, draft.Portable.DefaultProfileId)],
                },
            },
            "integrations" => draft with { Machine = draft.Machine with { TerminalProfile = (TerminalProfile)999 } },
            "advanced" => draft with { Portable = draft.Portable with { SchemaVersion = 999 } },
            _ => draft with { Machine = draft.Machine with { SchemaVersion = 999 } },
        });

        Assert.True(coordinator.NavigateToFirstError());
        Assert.Equal(expected, coordinator.SelectedSection);
        Assert.NotEmpty(coordinator.ValidationErrors);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task InvalidApplySelectsTheOwningSectionWithoutSavingOrDiscardingTheDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        coordinator.UpdateDraft(draft => draft with
        {
            Portable = draft.Portable with
            {
                Rules = [new ProfileRule("rule", ProfileMatchKind.ContentType, string.Empty, draft.Portable.DefaultProfileId)],
            },
        });
        var draft = coordinator.Draft;
        context.Store.Writes.Clear();
        await Assert.ThrowsAsync<ConfigurationValidationException>(() => coordinator.ApplyAsync());
        Assert.Equal(OptionsSection.Matching, coordinator.SelectedSection);
        Assert.Same(draft, coordinator.Draft);
        Assert.True(coordinator.IsDirty);
        Assert.False(coordinator.IsBusy);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ApplyCommitsAllSectionsOnceAndCancelOnlyDiscardsLaterDraftEdits()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var lifecycle = context.Service.Current.Configuration.State;
        coordinator.UpdateDraft(draft => draft with
        {
            Portable = ServiceTestContext.RenameProfile(draft.Portable, "Applied"),
            Machine = draft.Machine with { DebugMode = true },
        });
        var saved = await coordinator.ApplyAsync();
        Assert.Equal("Applied", saved.Configuration.Portable.Profiles[0].Name);
        Assert.True(saved.Configuration.Machine.DebugMode);
        Assert.Equal(lifecycle, saved.Configuration.State);
        Assert.False(coordinator.IsDirty);
        Assert.Single(context.Changes);

        coordinator.UpdateDraft(draft => draft with { Machine = draft.Machine with { DebugMode = false } });
        Assert.True(coordinator.IsDirty);
        coordinator.Cancel();
        Assert.False(coordinator.IsDirty);
        Assert.True(coordinator.Draft.Machine.DebugMode);
        Assert.Equal(saved.Revision, context.Service.Current.Revision);
        Assert.Single(context.Changes);
    }

    [Fact]
    public async Task ChangedNotificationsAreContainedAndDisposedCoordinatorsRejectFurtherUse()
    {
        var context = await ServiceTestContext.CreateAsync();
        var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var notifications = 0;
        coordinator.Changed += (_, _) => throw new InvalidOperationException("UI failed.");
        coordinator.Changed += (_, _) => notifications++;
        coordinator.NavigateTo(OptionsSection.Profiles);
        coordinator.UpdateDraft(draft => draft with { Machine = draft.Machine with { DebugMode = true } });
        Assert.Equal(2, notifications);
        Assert.Equal(2, context.Reports.Count);
        coordinator.Dispose();
        coordinator.Dispose();
        Assert.Throws<ObjectDisposedException>(() => _ = coordinator.Draft);
        Assert.Throws<ObjectDisposedException>(() => coordinator.NavigateTo(OptionsSection.General));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => coordinator.ApplyAsync());
    }
}
