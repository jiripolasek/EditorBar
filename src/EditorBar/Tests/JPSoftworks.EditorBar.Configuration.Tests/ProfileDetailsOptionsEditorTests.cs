// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using System.Reflection;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class ProfileDetailsOptionsEditorTests
{
    [Fact]
    public void ColorFieldContractCoversTheCompletePaletteSchema()
    {
        var schemaProperties = typeof(EditorBarColorSet)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal);
        var colorFields = Enum.GetNames<ProfileColorField>().Order(StringComparer.Ordinal);

        Assert.Equal(schemaProperties, colorFields);
    }

    [Fact]
    public async Task BehaviorEditsOnlyTheSelectedCompleteProfile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator, () => "secondary");
        profiles.CreateProfile();
        var editor = new ProfileDetailsOptionsEditor(profiles);
        var before = coordinator.Draft;
        var unchangedProfile = before.Portable.Profiles[0];
        var selected = profiles.SelectedProfile!;

        editor.DisplayStyle = Other(editor.DisplayStyle);
        editor.VisualStyle = Other(editor.VisualStyle);
        editor.ShowSolutionFolders = !editor.ShowSolutionFolders;
        editor.ShowProjectFolders = !editor.ShowProjectFolders;
        editor.ShowParentFolder = !editor.ShowParentFolder;
        editor.ShowSolutionRoot = !editor.ShowSolutionRoot;
        editor.ShowProject = !editor.ShowProject;
        editor.ShowFileNameBreadcrumb = !editor.ShowFileNameBreadcrumb;
        editor.FileLabelStyle = Other(editor.FileLabelStyle);
        editor.ShowPathRelativeToSolutionRoot = !editor.ShowPathRelativeToSolutionRoot;
        editor.FileLabelAction = Other(editor.FileLabelAction);
        editor.AlternateFileLabelAction = Other(editor.AlternateFileLabelAction);
        editor.ShowMemberListFilterBoxWhenEmpty = !editor.ShowMemberListFilterBoxWhenEmpty;
        editor.MemberTreeSearchResultViewDefault = Other(editor.MemberTreeSearchResultViewDefault);

        var after = coordinator.Draft;
        var edited = after.Portable.Profiles.Single(profile => profile.Id == selected.Id);
        Assert.Same(unchangedProfile, after.Portable.Profiles[0]);
        Assert.Equal(Other(selected.Appearance.DisplayStyle), edited.Appearance.DisplayStyle);
        Assert.Equal(Other(selected.Appearance.VisualStyle), edited.Appearance.VisualStyle);
        Assert.Equal(!selected.Breadcrumbs.ShowSolutionFolders, edited.Breadcrumbs.ShowSolutionFolders);
        Assert.Equal(!selected.Breadcrumbs.ShowProjectFolders, edited.Breadcrumbs.ShowProjectFolders);
        Assert.Equal(!selected.Breadcrumbs.ShowParentFolder, edited.Breadcrumbs.ShowParentFolder);
        Assert.Equal(!selected.Breadcrumbs.ShowSolutionRoot, edited.Breadcrumbs.ShowSolutionRoot);
        Assert.Equal(!selected.Breadcrumbs.ShowProject, edited.Breadcrumbs.ShowProject);
        Assert.Equal(!selected.Breadcrumbs.ShowFileNameBreadcrumb, edited.Breadcrumbs.ShowFileNameBreadcrumb);
        Assert.Equal(Other(selected.FileLabel.Style), edited.FileLabel.Style);
        Assert.Equal(!selected.FileLabel.ShowPathRelativeToSolutionRoot, edited.FileLabel.ShowPathRelativeToSolutionRoot);
        Assert.Equal(Other(selected.FileLabel.Action), edited.FileLabel.Action);
        Assert.Equal(Other(selected.FileLabel.AlternateAction), edited.FileLabel.AlternateAction);
        Assert.Equal(!selected.MemberList.ShowFilterBoxWhenEmpty, edited.MemberList.ShowFilterBoxWhenEmpty);
        Assert.Equal(Other(selected.MemberList.SearchResultViewDefault), edited.MemberList.SearchResultViewDefault);
        Assert.Equal(selected.Id, edited.Id);
        Assert.Equal(selected.Name, edited.Name);
        Assert.Same(selected.Layouts, edited.Layouts);
        Assert.Equal(before.Portable.General, after.Portable.General);
        Assert.Equal(before.Portable.DefaultProfileId, after.Portable.DefaultProfileId);
        Assert.Equal(before.Portable.Rules, after.Portable.Rules);
        Assert.Same(before.Machine, after.Machine);
        Assert.Empty(ConfigurationValidator.GetErrors(after.Portable));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task EveryColorInBothPalettesUsesIndependentImmutableReplacement()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileDetailsOptionsEditor(profiles);
        var original = profiles.SelectedProfile!;
        var sequence = 1;

        foreach (var mode in Enum.GetValues<EditorColorMode>())
        {
            foreach (var field in Enum.GetValues<ProfileColorField>())
            {
                var color = Color.FromArgb(127, sequence, sequence + 1, sequence + 2);
                editor.SetColor(mode, field, color);
                Assert.Equal(color, editor.GetColor(mode, field));
                sequence += 3;
            }
        }

        var edited = profiles.SelectedProfile!;
        Assert.NotSame(original.Appearance.DarkColors, edited.Appearance.DarkColors);
        Assert.NotSame(original.Appearance.LightColors, edited.Appearance.LightColors);
        Assert.Equal(original.Id, edited.Id);
        Assert.Equal(original.Layouts, edited.Layouts);
        Assert.Empty(ConfigurationValidator.GetErrors(coordinator.Draft.Portable));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ColorCopyAndResetArePaletteScopedAndPreserveColorIdentity()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileDetailsOptionsEditor(profiles);
        var namedColor = Color.FromName("EditorBarBrandColor");
        var originalDark = profiles.SelectedProfile!.Appearance.DarkColors;

        editor.SetColor(EditorColorMode.Dark, ProfileColorField.ProjectBackground, namedColor);
        editor.CopyColors(EditorColorMode.Dark, EditorColorMode.Light);

        var copied = profiles.SelectedProfile!;
        Assert.True(ProfileColorPalette.ContentEquals(copied.Appearance.DarkColors, copied.Appearance.LightColors));
        Assert.NotSame(copied.Appearance.DarkColors, copied.Appearance.LightColors);
        var actualNamed = copied.Appearance.LightColors.ProjectBackground;
        Assert.Equal(namedColor, actualNamed);
        Assert.True(actualNamed.IsNamedColor);
        Assert.Equal(namedColor.Name, actualNamed.Name);

        editor.ResetColors(EditorColorMode.Light);

        var reset = profiles.SelectedProfile!;
        var defaults = ConfigurationDefaults.CreatePortable().Profiles[0];
        Assert.True(ProfileColorPalette.ContentEquals(defaults.Appearance.LightColors, reset.Appearance.LightColors));
        Assert.False(ProfileColorPalette.ContentEquals(originalDark, reset.Appearance.DarkColors));
        Assert.Equal(namedColor, reset.Appearance.DarkColors.ProjectBackground);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task NoOpDetailAssignmentsDoNotInvalidateTheSharedSession()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileDetailsOptionsEditor(profiles);
        var notifications = 0;
        coordinator.Changed += (_, _) => notifications++;

        editor.DisplayStyle = editor.DisplayStyle;
        editor.VisualStyle = editor.VisualStyle;
        editor.ShowSolutionFolders = editor.ShowSolutionFolders;
        editor.ShowProjectFolders = editor.ShowProjectFolders;
        editor.ShowParentFolder = editor.ShowParentFolder;
        editor.ShowSolutionRoot = editor.ShowSolutionRoot;
        editor.ShowProject = editor.ShowProject;
        editor.ShowFileNameBreadcrumb = editor.ShowFileNameBreadcrumb;
        editor.FileLabelStyle = editor.FileLabelStyle;
        editor.ShowPathRelativeToSolutionRoot = editor.ShowPathRelativeToSolutionRoot;
        editor.FileLabelAction = editor.FileLabelAction;
        editor.AlternateFileLabelAction = editor.AlternateFileLabelAction;
        editor.ShowMemberListFilterBoxWhenEmpty = editor.ShowMemberListFilterBoxWhenEmpty;
        editor.MemberTreeSearchResultViewDefault = editor.MemberTreeSearchResultViewDefault;
        editor.SetColor(
            EditorColorMode.Dark,
            ProfileColorField.SolutionBackground,
            editor.GetColor(EditorColorMode.Dark, ProfileColorField.SolutionBackground));
        editor.CopyColors(EditorColorMode.Dark, EditorColorMode.Dark);

        Assert.Equal(0, notifications);
        Assert.False(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    private static T Other<T>(T value)
        where T : struct, Enum => Enum.GetValues<T>().First(candidate => !EqualityComparer<T>.Default.Equals(candidate, value));
}
