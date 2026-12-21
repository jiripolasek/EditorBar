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
    public async Task FileLayoutFollowsTheDefaultAppearanceButKeepsItsOwnRowsAfterReload()
    {
        var context = await ServiceTestContext.CreateAsync();
        var file = new EditorFileContext("Sample.cs", "CSharp", _ => false);
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: file);
        var profiles = dialog.ProfilesEditor;
        var details = new ProfileDetailsOptionsEditor(profiles);
        var rows = new ProfileLayoutsOptionsEditor(profiles);
        var original = profiles.SelectedProfile!;
        dialog.MatchingEditor.CustomizeExtension();
        var child = profiles.SelectedProfile!;
        Assert.Equal(AppearanceInheritance.All, details.InheritAppearance);
        var top = rows.SelectedRow;
        var second = rows.DuplicateRow(top);
        rows.SelectedBreadcrumbStyle = BreadcrumbStyle.Chevrons;
        profiles.TrySelectProfile(original.Id);
        details.VisualStyle = VisualStyle.FullRowToolWindow;
        details.DefaultBreadcrumbStyle = BreadcrumbStyle.Underline;
        details.BreadcrumbSeparator = "::";
        details.SetColor(EditorColorMode.Dark, ProfileColorField.ProjectBackground, Color.OrangeRed);
        details.SetColor(EditorColorMode.Light, ProfileColorField.FileBreadcrumbForeground, Color.MidnightBlue);
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        var portable = service.Current.Configuration.Portable;
        var resolved = ProfileResolver.Resolve(portable, "Other.cs", _ => false);
        Assert.Equal(child.Id, resolved.Id);
        Assert.Single(portable.GetProfile(original.Id).Layouts.Top);
        Assert.Equal(2, resolved.Layouts.Top.Length);
        Assert.Equal(VisualStyle.FullRowToolWindow, resolved.Appearance.Row.Background);
        Assert.Equal(Color.OrangeRed, resolved.Appearance.DarkColors.ProjectBackground);
        Assert.Equal(Color.MidnightBlue, resolved.Appearance.LightColors.FileBreadcrumbForeground);
        Assert.Equal("::", resolved.Appearance.BreadcrumbSeparator);
        Assert.Equal(BreadcrumbStyle.Underline, RowItem.At(resolved.Layouts.GetRow(top).Elements, 0).ResolveBreadcrumbStyle(resolved.Appearance));
        Assert.Equal(BreadcrumbStyle.Chevrons, RowItem.At(resolved.Layouts.GetRow(second).Elements, 0).ResolveBreadcrumbStyle(resolved.Appearance));
    }

    [Fact]
    public void IconPresetsDistinguishTheFileFromCodeAndRespectTheCombinedTrail()
    {
        var settings = BreadcrumbIconSettings.Default;
        foreach (var kind in Enum.GetValues<BreadcrumbIconKind>())
        {
            foreach (var last in new[] { false, true })
            {
                Assert.True(settings.ShouldShow(kind, last, true));
                Assert.False(settings.ShouldShow(kind, last, false));
                Assert.True((settings with { Mode = BreadcrumbIconMode.All }).ShouldShow(kind, last, false));
                Assert.False((settings with { Mode = BreadcrumbIconMode.None }).ShouldShow(kind, last, true));
                Assert.Equal(last, (settings with { Mode = BreadcrumbIconMode.Last }).ShouldShow(kind, last, !last));
                var location = kind is not (BreadcrumbIconKind.Type or BreadcrumbIconKind.Member);
                Assert.Equal(location, (settings with { Mode = BreadcrumbIconMode.Location }).ShouldShow(kind, last, false));
            }
        }
    }

    [Fact]
    public async Task CustomIconsFollowTheBreadcrumbOverrideAndSurvivePresetChangesAndReload()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = dialog.ProfilesEditor;
        var details = new ProfileDetailsOptionsEditor(profiles);
        var source = profiles.DefaultProfile.Id;
        var child = profiles.CreateProfile();
        profiles.TrySelectProfile(source);
        details.BreadcrumbIcons = details.BreadcrumbIcons with { Mode = BreadcrumbIconMode.Location };
        profiles.TrySelectProfile(child);
        Assert.Equal(BreadcrumbIconMode.Location, details.BreadcrumbIcons.Mode);

        details.BreadcrumbIcons = details.BreadcrumbIcons with { Mode = BreadcrumbIconMode.Custom };
        details.BreadcrumbIcons = details.BreadcrumbIcons.WithIcon(BreadcrumbIconKind.Project, true).WithIcon(BreadcrumbIconKind.Member, false);
        details.BreadcrumbIcons = details.BreadcrumbIcons with { Mode = BreadcrumbIconMode.None };
        profiles.TrySelectProfile(source);
        details.BreadcrumbIcons = details.BreadcrumbIcons with { Mode = BreadcrumbIconMode.All };
        profiles.TrySelectProfile(child);
        Assert.Equal(BreadcrumbIconMode.None, details.BreadcrumbIcons.Mode);
        Assert.Equal(AppearanceInheritance.All with { Breadcrumbs = false }, details.InheritAppearance);
        details.BreadcrumbIcons = details.BreadcrumbIcons with { Mode = BreadcrumbIconMode.Custom };
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        var portable = service.Current.Configuration.Portable;
        var icons = portable.GetAppearance(portable.GetProfile(child)).BreadcrumbIcons;
        Assert.Equal(BreadcrumbIconMode.Custom, icons.Mode);
        Assert.True(icons.ShouldShow(BreadcrumbIconKind.Project, false, false));
        Assert.True(icons.ShouldShow(BreadcrumbIconKind.Type, false, false));
        Assert.False(icons.ShouldShow(BreadcrumbIconKind.Member, true, true));
        Assert.False(icons.ShouldShow(BreadcrumbIconKind.ProjectFolder, true, true));
        Assert.Equal(BreadcrumbIconMode.All, portable.GetProfile(source).Appearance.BreadcrumbIcons.Mode);
    }

    [Fact]
    public async Task BreadcrumbOverrideCopiesStyleAndSeparatorWhileOtherSectionsKeepFollowing()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = dialog.ProfilesEditor;
        var details = new ProfileDetailsOptionsEditor(profiles);
        var source = profiles.SelectedProfileId;
        var child = profiles.CreateProfile();
        Assert.Equal(AppearanceInheritance.All, details.InheritAppearance);
        profiles.TrySelectProfile(source);
        details.BreadcrumbSeparator = ">";
        details.DefaultBreadcrumbStyle = BreadcrumbStyle.Underline;
        details.SetColor(EditorColorMode.Light, ProfileColorField.ProjectBackground, Color.Red);
        profiles.TrySelectProfile(child);
        Assert.Equal(">", details.BreadcrumbSeparator);
        var links = AppearanceInheritance.All with { Breadcrumbs = false };
        details.InheritAppearance = links;
        details.BreadcrumbSeparator = "/";
        var duplicate = profiles.DuplicateSelectedProfile();
        Assert.Equal(links, details.InheritAppearance);
        Assert.Equal("/", details.BreadcrumbSeparator);
        profiles.TrySelectProfile(source);
        Assert.Equal(">", details.BreadcrumbSeparator);
        details.BreadcrumbSeparator = ".";
        details.DefaultBreadcrumbStyle = BreadcrumbStyle.Chevrons;
        details.VisualStyle = VisualStyle.FullRowCommandBar;
        details.SetColor(EditorColorMode.Light, ProfileColorField.ProjectBackground, Color.Green);

        profiles.TrySelectProfile(child);
        Assert.Equal("/", details.BreadcrumbSeparator);
        Assert.Equal(BreadcrumbStyle.Underline, details.DefaultBreadcrumbStyle);
        Assert.Equal(VisualStyle.FullRowCommandBar, details.VisualStyle);
        Assert.Equal(Color.Green, details.GetColor(EditorColorMode.Light, ProfileColorField.ProjectBackground));
        details.InheritAppearance = AppearanceInheritance.All;
        Assert.Equal(".", details.BreadcrumbSeparator);
        Assert.Equal(BreadcrumbStyle.Chevrons, details.DefaultBreadcrumbStyle);
        Assert.Equal(Color.Green, details.GetColor(EditorColorMode.Light, ProfileColorField.ProjectBackground));
        profiles.TrySelectProfile(duplicate);
        Assert.Equal("/", details.BreadcrumbSeparator);
        Assert.Equal(links, details.InheritAppearance);
    }

    [Fact]
    public async Task ColorOverrideKeepsBothPalettesAndCanBeRelinkedWithoutChangingTheBackground()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = dialog.ProfilesEditor;
        var details = new ProfileDetailsOptionsEditor(profiles);
        var source = profiles.SelectedProfileId;
        var child = profiles.CreateProfile();
        profiles.TrySelectProfile(source);
        details.SetColor(EditorColorMode.Light, ProfileColorField.ProjectBackground, Color.Red);
        profiles.TrySelectProfile(child);
        details.InheritAppearance = details.InheritAppearance with { BreadcrumbColors = false };
        details.SetColor(EditorColorMode.Dark, ProfileColorField.ProjectBackground, Color.Gold);
        Assert.Equal(AppearanceInheritance.All with { BreadcrumbColors = false }, details.InheritAppearance);
        details.VisualStyle = VisualStyle.FullRowToolWindow;
        profiles.TrySelectProfile(source);
        details.SetColor(EditorColorMode.Light, ProfileColorField.ProjectBackground, Color.Green);
        details.SetColor(EditorColorMode.Dark, ProfileColorField.ProjectBackground, Color.Blue);
        details.BreadcrumbSeparator = "+";
        details.VisualStyle = VisualStyle.FullRowCommandBar;

        profiles.TrySelectProfile(child);
        Assert.Equal(Color.Red, details.GetColor(EditorColorMode.Light, ProfileColorField.ProjectBackground));
        Assert.Equal(Color.Gold, details.GetColor(EditorColorMode.Dark, ProfileColorField.ProjectBackground));
        Assert.Equal("+", details.BreadcrumbSeparator);
        details.InheritAppearance = details.InheritAppearance with { BreadcrumbColors = true };
        Assert.Equal(VisualStyle.FullRowToolWindow, details.VisualStyle);
        Assert.Equal(Color.Green, details.GetColor(EditorColorMode.Light, ProfileColorField.ProjectBackground));
        Assert.Equal(Color.Blue, details.GetColor(EditorColorMode.Dark, ProfileColorField.ProjectBackground));
        Assert.Equal(Color.Gold, profiles.SelectedProfile!.Appearance.DarkColors.ProjectBackground);
    }

    [Fact]
    public async Task BackgroundOnlyOverrideSurvivesSavingAndResolvesForMatchingFiles()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue,
            file: new EditorFileContext("Example.cs", "CSharp", _ => false));
        var profiles = dialog.ProfilesEditor;
        var details = new ProfileDetailsOptionsEditor(profiles);
        var source = profiles.SelectedProfileId;
        dialog.MatchingEditor.CustomizeExtension();
        details.VisualStyle = VisualStyle.FullRowToolWindow;
        profiles.TrySelectProfile(source);
        details.DefaultBreadcrumbStyle = BreadcrumbStyle.Underline;
        details.BreadcrumbSeparator = "::";
        details.SetColor(EditorColorMode.Dark, ProfileColorField.ProjectBackground, Color.Gold);
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        var portable = service.Current.Configuration.Portable;
        var resolved = ProfileResolver.Resolve(portable, "Example.cs", _ => false);
        Assert.Equal(AppearanceInheritance.All with { RowBackground = false }, resolved.InheritAppearance);
        Assert.Equal(VisualStyle.FullRowToolWindow, resolved.Appearance.Row.Background);
        Assert.Equal(BreadcrumbStyle.Underline, resolved.Appearance.DefaultBreadcrumbStyle);
        Assert.Equal("::", resolved.Appearance.BreadcrumbSeparator);
        Assert.Equal(Color.Gold, resolved.Appearance.DarkColors.ProjectBackground);
    }

    [Fact]
    public async Task TopRowColorsAndEdgeFollowTheRowBackgroundOverrideOnly()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = dialog.ProfilesEditor;
        var details = new ProfileDetailsOptionsEditor(profiles);
        var source = profiles.SelectedProfileId;
        var custom = details.Row with
        {
            Background = VisualStyle.FullRowCustom,
            DarkBackground = Color.MidnightBlue,
            LightBackground = Color.AliceBlue,
            UseCustomEdgeColor = true,
            DarkEdge = Color.Gold,
            LightEdge = Color.DarkOrange,
        };
        details.Row = custom;
        var child = profiles.CreateProfile();
        Assert.Equal(custom, details.Row);
        details.InheritAppearance = details.InheritAppearance with { RowBackground = false };
        Assert.Equal(custom, details.Row);
        details.Row = details.Row with { ShowEdge = false };
        profiles.TrySelectProfile(source);
        details.Row = RowAppearance.Default;
        details.DefaultBreadcrumbStyle = BreadcrumbStyle.Text;
        details.SetColor(EditorColorMode.Dark, ProfileColorField.ProjectForeground, Color.Red);
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        using var reopened = new OptionsDialogCoordinator(service, context.Reports.Enqueue);
        reopened.ProfilesEditor.TrySelectProfile(child);
        var saved = new ProfileDetailsOptionsEditor(reopened.ProfilesEditor);
        Assert.Equal(custom with { ShowEdge = false }, saved.Row);
        Assert.Equal(BreadcrumbStyle.Text, saved.DefaultBreadcrumbStyle);
        Assert.Equal(Color.Red, saved.GetColor(EditorColorMode.Dark, ProfileColorField.ProjectForeground));
        Assert.Equal(AppearanceInheritance.All with { RowBackground = false }, saved.InheritAppearance);
        saved.InheritAppearance = AppearanceInheritance.All;
        Assert.Equal(RowAppearance.Default, saved.Row);
    }

    [Fact]
    public async Task PromotingAnInheritingLayoutKeepsItsLookAndRedirectsFollowers()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = dialog.ProfilesEditor;
        var details = new ProfileDetailsOptionsEditor(profiles);
        var original = profiles.SelectedProfileId;
        var promoted = profiles.CreateProfile();
        details.VisualStyle = VisualStyle.FullRowToolWindow;
        var follower = profiles.CreateProfile();
        profiles.TrySelectProfile(original);
        details.BreadcrumbSeparator = "::";
        profiles.SetDefaultProfile(promoted);
        profiles.TrySelectProfile(promoted);
        Assert.Equal(AppearanceInheritance.None, details.InheritAppearance);
        Assert.Equal("::", details.BreadcrumbSeparator);
        Assert.Equal(VisualStyle.FullRowToolWindow, details.VisualStyle);
        details.InheritAppearance = AppearanceInheritance.All;
        Assert.Equal(AppearanceInheritance.None, details.InheritAppearance);
        details.BreadcrumbSeparator = "+";
        profiles.TrySelectProfile(follower);
        Assert.Equal(AppearanceInheritance.All, details.InheritAppearance);
        Assert.Equal("+", details.BreadcrumbSeparator);
        Assert.Equal(VisualStyle.FullRowToolWindow, details.VisualStyle);
        profiles.TrySelectProfile(original);
        Assert.Equal("::", details.BreadcrumbSeparator);
        Assert.Empty(dialog.ValidationErrors);
    }

    [Fact]
    public async Task SharedAppearanceEditsOnlyTheSelectedCompleteProfile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator, () => "secondary");
        profiles.CreateProfile();
        var editor = new ProfileDetailsOptionsEditor(profiles);
        var before = coordinator.Draft;
        var unchangedProfile = before.Portable.Profiles[0];
        var selected = profiles.SelectedProfile!;

        editor.VisualStyle = Other(editor.VisualStyle);

        var after = coordinator.Draft;
        var edited = after.Portable.Profiles.Single(profile => profile.Id == selected.Id);
        Assert.Same(unchangedProfile, after.Portable.Profiles[0]);
        Assert.Equal(Other(selected.Appearance.Row.Background), edited.Appearance.Row.Background);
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

        editor.VisualStyle = editor.VisualStyle;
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
