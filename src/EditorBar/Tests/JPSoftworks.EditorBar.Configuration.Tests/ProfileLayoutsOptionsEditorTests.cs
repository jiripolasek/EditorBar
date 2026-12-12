// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class ProfileLayoutsOptionsEditorTests
{
    [Fact]
    public void ElementCatalogCoversEveryBuiltInWithAnExplicitResponsiveDefault()
    {
        Assert.Equal(
            [
                BuiltInElementIds.LocationBreadcrumbs,
                BuiltInElementIds.StructureBreadcrumbs,
                BuiltInElementIds.FileLabel,
                BuiltInElementIds.LocateInSolutionExplorer,
                BuiltInElementIds.DebugInformation,
                BuiltInElementIds.OpenDefaultEditor,
                BuiltInElementIds.OpenExternalEditor,
                BuiltInElementIds.OpenContainingFolder,
                BuiltInElementIds.OpenTerminal,
                BuiltInElementIds.Options,
            ],
            LayoutElementCatalog.All.Select(definition => definition.ElementId));
        Assert.Equal(
            LayoutOverflowBehavior.KeepVisible,
            LayoutElementCatalog.GetDefaultOverflowBehavior(BuiltInElementIds.LocationBreadcrumbs));
        Assert.Equal(
            LayoutOverflowBehavior.OverflowFirst,
            LayoutElementCatalog.GetDefaultOverflowBehavior(BuiltInElementIds.FileLabel));
        Assert.Equal(
            LayoutOverflowBehavior.Automatic,
            LayoutElementCatalog.GetDefaultOverflowBehavior("future-element"));
    }

    [Fact]
    public async Task AllThreePopulatedSurfacesCanBeDisplayedSimultaneously()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var identities = new Queue<string>(["bottom-location", "bottom-control-options"]);
        var editor = new ProfileLayoutsOptionsEditor(profiles, identities.Dequeue);
        var before = profiles.SelectedProfile!;

        editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, EditorBarSurface.Bottom, LayoutAlignment.Leading, 0);
        editor.AddElement(BuiltInElementIds.Options, EditorBarSurface.BottomControl, LayoutAlignment.Trailing, 0);

        var after = profiles.SelectedProfile!;
        Assert.True(after.Layouts.Top.HasElements);
        Assert.True(after.Layouts.Bottom.HasElements);
        Assert.True(after.Layouts.BottomControl.HasElements);
        Assert.True(after.Layouts.Top.IsDisplayed);
        Assert.True(after.Layouts.Bottom.IsDisplayed);
        Assert.True(after.Layouts.BottomControl.IsDisplayed);
        Assert.Equal(before.Appearance, after.Appearance);
        Assert.Equal(before.Layouts.Top, after.Layouts.Top);
        Assert.IsType<LocationBreadcrumbElementSettings>(after.Layouts.Bottom.Leading.Single().Settings);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task DensityBelongsToOnePhysicalRow()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var appearance = profiles.SelectedProfile!.Appearance;

        editor.SetSurfaceDensity(EditorBarSurface.Bottom, DisplayStyle.Compact);

        var layouts = profiles.SelectedProfile!.Layouts;
        Assert.Equal(DisplayStyle.Normal, layouts.Top.Density);
        Assert.Equal(DisplayStyle.Compact, layouts.Bottom.Density);
        Assert.Equal(DisplayStyle.Normal, layouts.BottomControl.Density);
        Assert.Equal(appearance, profiles.SelectedProfile.Appearance);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task MoveSwapAndClearKeepDensityWithThePhysicalRow()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "top-extra");
        var originalTop = profiles.SelectedProfile!.Layouts.Top;
        var selectedId = editor.SelectedElementInstanceId;
        editor.SetSurfaceDensity(EditorBarSurface.Bottom, DisplayStyle.Compact);

        editor.MoveSurfaceContents(EditorBarSurface.Top, EditorBarSurface.Bottom);

        var moved = profiles.SelectedProfile!.Layouts;
        Assert.False(moved.Top.HasElements);
        Assert.Equal(originalTop.Leading, moved.Bottom.Leading);
        Assert.Equal(originalTop.Trailing, moved.Bottom.Trailing);
        Assert.Equal(DisplayStyle.Normal, moved.Top.Density);
        Assert.Equal(DisplayStyle.Compact, moved.Bottom.Density);
        Assert.Equal(EditorBarSurface.Bottom, editor.SelectedSurface);
        Assert.Equal(selectedId, editor.SelectedElementInstanceId);

        var extraId = editor.AddElement(
            BuiltInElementIds.Options,
            EditorBarSurface.Top,
            LayoutAlignment.Trailing,
            0);
        editor.SwapSurfaceContents(EditorBarSurface.Top, EditorBarSurface.Bottom);

        var swapped = profiles.SelectedProfile!.Layouts;
        Assert.Equal(originalTop.Leading, swapped.Top.Leading);
        Assert.Equal(originalTop.Trailing, swapped.Top.Trailing);
        Assert.Equal(extraId, swapped.Bottom.Trailing.Single().InstanceId);
        Assert.Equal(DisplayStyle.Normal, swapped.Top.Density);
        Assert.Equal(DisplayStyle.Compact, swapped.Bottom.Density);
        Assert.Equal(EditorBarSurface.Bottom, editor.SelectedSurface);
        Assert.Equal(extraId, editor.SelectedElementInstanceId);

        editor.ClearSurface(EditorBarSurface.Bottom);

        Assert.False(profiles.SelectedProfile.Layouts.Bottom.HasElements);
        Assert.Equal(DisplayStyle.Compact, profiles.SelectedProfile.Layouts.Bottom.Density);
        Assert.Null(editor.SelectedElementInstanceId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RemovedElementCanBeAddedToEitherAnchoredSideWithANewIdentity()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "replacement-instance");
        var removedType = editor.LeadingElements[0].ElementId;

        editor.RemoveSelectedElement();

        Assert.Contains(editor.AvailableElements, definition => definition.ElementId == removedType);
        Assert.True(editor.TrySelectAvailableElement(removedType));
        var instanceId = editor.AddSelectedElement(LayoutAlignment.Trailing);

        var surface = profiles.SelectedProfile!.Layouts.Top;
        Assert.Equal("replacement-instance", instanceId);
        Assert.DoesNotContain(surface.Leading, element => element.ElementId == removedType);
        var added = surface.Trailing[^1];
        Assert.Equal(instanceId, added.InstanceId);
        Assert.Equal(removedType, added.ElementId);
        Assert.True(added.Enabled);
        Assert.Equal(LayoutElementCatalog.GetDefaultOverflowBehavior(removedType), added.OverflowBehavior);
        Assert.Equal(instanceId, editor.SelectedElementInstanceId);
        Assert.DoesNotContain(editor.AvailableElements, definition => definition.ElementId == removedType);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ReorderAndAlignmentChangesPreserveTheSelectedInstance()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var selectedId = editor.SelectedElementInstanceId;
        var secondId = editor.LeadingElements[1].InstanceId;

        editor.MoveSelectedElementLater();

        Assert.Equal([secondId, selectedId], editor.LeadingElements.Take(2).Select(element => element.InstanceId));
        Assert.True(editor.CanMoveSelectedElementEarlier);

        editor.MoveSelectedElementToTrailing();

        Assert.DoesNotContain(editor.LeadingElements, element => element.InstanceId == selectedId);
        Assert.Equal(selectedId, editor.TrailingElements[^1].InstanceId);
        Assert.Equal(selectedId, editor.SelectedElementInstanceId);
        Assert.True(editor.CanMoveSelectedElementToLeading);
        Assert.False(editor.CanMoveSelectedElementToTrailing);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task DragStyleMovePreservesIdentityAcrossSurfacesAndDisplaysTheTarget()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var moved = editor.LeadingElements[0];

        editor.MoveElement(moved.InstanceId, EditorBarSurface.Bottom, LayoutAlignment.Trailing, 0);

        var layouts = profiles.SelectedProfile!.Layouts;
        Assert.DoesNotContain(layouts.Top.Leading, element => element.InstanceId == moved.InstanceId);
        Assert.Equal(moved.InstanceId, layouts.Bottom.Trailing.Single().InstanceId);
        Assert.True(layouts.Bottom.IsDisplayed);
        Assert.Equal(EditorBarSurface.Bottom, editor.SelectedSurface);
        Assert.Equal(moved.InstanceId, editor.SelectedElementInstanceId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RemovingTheLastVisibleElementRemovesTheSurfaceFromEffectiveDisplay()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "only-bottom-element");
        var instanceId = editor.AddElement(
            BuiltInElementIds.OpenTerminal,
            EditorBarSurface.Bottom,
            LayoutAlignment.Trailing,
            0);

        Assert.True(profiles.SelectedProfile!.Layouts.Bottom.IsDisplayed);

        editor.RemoveElement(instanceId);

        Assert.False(profiles.SelectedProfile!.Layouts.Bottom.HasElements);
        Assert.False(profiles.SelectedProfile.Layouts.Bottom.IsDisplayed);
        Assert.Equal("Empty · hidden in editor", editor.GetSurfaceStatus(EditorBarSurface.Bottom));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ATypeCannotBeDuplicatedWithinOneSurfaceButCanAppearOnAllThree()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var identities = new Queue<string>(["bottom-options", "bottom-control-options"]);
        var editor = new ProfileLayoutsOptionsEditor(profiles, identities.Dequeue);

        Assert.False(editor.CanPlaceElement(BuiltInElementIds.Options, EditorBarSurface.Top));
        Assert.True(editor.CanPlaceElement(BuiltInElementIds.Options, EditorBarSurface.Bottom));
        editor.AddElement(BuiltInElementIds.Options, EditorBarSurface.Bottom, LayoutAlignment.Trailing, 0);
        editor.AddElement(BuiltInElementIds.Options, EditorBarSurface.BottomControl, LayoutAlignment.Trailing, 0);

        Assert.False(editor.CanPlaceElement(BuiltInElementIds.Options, EditorBarSurface.Bottom));
        Assert.Single(profiles.SelectedProfile!.Layouts.Top.Trailing, element => element.ElementId == BuiltInElementIds.Options);
        Assert.Single(profiles.SelectedProfile.Layouts.Bottom.Trailing, element => element.ElementId == BuiltInElementIds.Options);
        Assert.Single(profiles.SelectedProfile.Layouts.BottomControl.Trailing, element => element.ElementId == BuiltInElementIds.Options);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task VisibilityAndOverflowPolicyEditOnlyTheSelectedElement()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var selectedId = editor.SelectedElementInstanceId;
        var untouched = editor.LeadingElements[1];

        editor.SelectedElementEnabled = false;
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.OverflowFirst;

        var selected = profiles.SelectedProfile!.Layouts.Top.Leading.Single(element => element.InstanceId == selectedId);
        var actualUntouched = profiles.SelectedProfile.Layouts.Top.Leading.Single(element => element.InstanceId == untouched.InstanceId);
        Assert.False(selected.Enabled);
        Assert.Equal(LayoutOverflowBehavior.OverflowFirst, selected.OverflowBehavior);
        Assert.Equal(untouched.Enabled, actualUntouched.Enabled);
        Assert.Equal(untouched.OverflowBehavior, actualUntouched.OverflowBehavior);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ElementSettingsBelongToTheSelectedInstanceAndMoveWithIt()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "bottom-location");
        var topLocationBefore = LayoutElementTestData.Settings<LocationBreadcrumbElementSettings>(
            profiles.SelectedProfile!,
            BuiltInElementIds.LocationBreadcrumbs,
            EditorBarSurface.Top);

        var instanceId = editor.AddElement(
            BuiltInElementIds.LocationBreadcrumbs,
            EditorBarSurface.Bottom,
            LayoutAlignment.Leading,
            0);
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(
            settings => settings with { ShowProjectFolders = false, ShowFileName = false });

        var bottomLocation = profiles.SelectedProfile!.Layouts.Bottom.Leading.Single();
        Assert.Equal(instanceId, bottomLocation.InstanceId);
        var bottomSettings = Assert.IsType<LocationBreadcrumbElementSettings>(bottomLocation.Settings);
        Assert.False(bottomSettings.ShowProjectFolders);
        Assert.False(bottomSettings.ShowFileName);
        Assert.Equal(
            topLocationBefore,
            LayoutElementTestData.Settings<LocationBreadcrumbElementSettings>(
                profiles.SelectedProfile,
                BuiltInElementIds.LocationBreadcrumbs,
                EditorBarSurface.Top));
        Assert.Throws<InvalidOperationException>(
            () => editor.UpdateSelectedElementSettings<FileLabelElementSettings>(settings => settings));

        editor.MoveElement(instanceId, EditorBarSurface.BottomControl, LayoutAlignment.Trailing, 0);

        var moved = profiles.SelectedProfile.Layouts.BottomControl.Trailing.Single();
        Assert.Equal(bottomSettings, moved.Settings);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task FileLabelContentChangesTheCanvasPreviewWithoutChangingElementIdentity()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var fileLabel = editor.LeadingElements.Single(element => element.ElementId == BuiltInElementIds.FileLabel);
        Assert.True(editor.TrySelectElement(fileLabel.InstanceId));

        var cases = new[]
        {
            (FileLabelDisplay.FileName, "SampleDocument.cs"),
            (FileLabelDisplay.RelativePathInProject, @"Views\SampleDocument.cs"),
            (FileLabelDisplay.RelativePathInSolution, @"SampleProject\Views\SampleDocument.cs"),
            (FileLabelDisplay.AbsolutePath, @"C:\src\SampleProject\Views\SampleDocument.cs"),
        };
        foreach (var (content, preview) in cases)
        {
            editor.UpdateSelectedElementSettings<FileLabelElementSettings>(settings => settings with { Display = content });
            var summary = editor.LeadingElements.Single(element => element.InstanceId == fileLabel.InstanceId);
            Assert.Equal(preview, summary.PreviewName);
            Assert.Equal(fileLabel.InstanceId, summary.InstanceId);
        }

        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task UnavailableElementsStayEditableAndPreservedByStableIdentity()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        profiles.UpdateSelectedProfile(profile => profile with
        {
            Layouts = profile.Layouts with
            {
                BottomControl = profile.Layouts.BottomControl with
                {
                    Leading = profile.Layouts.BottomControl.Leading.Add(
                        new LayoutElement("future-instance", "future-element", true, LayoutOverflowBehavior.KeepVisible)),
                },
            },
        });
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        editor.TrySelectSurface(EditorBarSurface.BottomControl);

        Assert.True(editor.TrySelectElement("future-instance"));
        Assert.False(editor.LeadingElements.Single(element => element.InstanceId == "future-instance").IsAvailable);
        Assert.Contains("Unavailable", editor.SelectedElementDisplayName);

        editor.SelectedElementEnabled = false;
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.Automatic;

        var preserved = profiles.SelectedProfile!.Layouts.BottomControl.Leading.Single(element => element.InstanceId == "future-instance");
        Assert.Equal("future-element", preserved.ElementId);
        Assert.False(preserved.Enabled);
        Assert.Equal(LayoutOverflowBehavior.Automatic, preserved.OverflowBehavior);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task LayoutEditsApplyOnlyToTheCurrentlySelectedProfile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator, () => "second");
        var original = profiles.SelectedProfile!;
        profiles.CreateProfile();
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "second-bottom-location");

        editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, EditorBarSurface.Bottom, LayoutAlignment.Leading, 0);
        editor.SelectedElementEnabled = false;

        var allProfiles = coordinator.Draft.Portable.Profiles;
        Assert.Equal(original.Layouts, allProfiles.Single(profile => profile.Id == original.Id).Layouts);
        Assert.True(allProfiles.Single(profile => profile.Id == "second").Layouts.Bottom.HasElements);
        Assert.False(allProfiles.Single(profile => profile.Id == "second").Layouts.Bottom.Leading.Single().Enabled);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task NoOpLayoutOperationsDoNotInvalidateTheDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var notifications = 0;
        coordinator.Changed += (_, _) => notifications++;

        editor.SetSurfaceDensity(EditorBarSurface.Top, editor.GetSurfaceDensity(EditorBarSurface.Top));
        editor.SelectedElementEnabled = editor.SelectedElementEnabled;
        editor.SelectedElementOverflowBehavior = editor.SelectedElementOverflowBehavior;
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(settings => settings);
        editor.MoveSelectedElementEarlier();
        editor.MoveSelectedElementToLeading();

        Assert.Equal(0, notifications);
        Assert.False(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task IdentityFailureLeavesTheLayoutAndSelectionsUntouched()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var existingId = profiles.SelectedProfile!.Layouts.Top.Leading[1].InstanceId;
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => existingId);
        editor.RemoveSelectedElement();
        var before = profiles.SelectedProfile!.Layouts;
        var selectedBefore = editor.SelectedElementInstanceId;
        var availableBefore = editor.SelectedAvailableElementId;

        Assert.Throws<InvalidOperationException>(() => editor.AddSelectedElement(LayoutAlignment.Leading));

        Assert.Equal(before, profiles.SelectedProfile!.Layouts);
        Assert.Equal(selectedBefore, editor.SelectedElementInstanceId);
        Assert.Equal(availableBefore, editor.SelectedAvailableElementId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task AddTransformsTheLatestSelectedProfile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var injected = false;
        var editor = new ProfileLayoutsOptionsEditor(
            profiles,
            () =>
            {
                if (!injected)
                {
                    injected = true;
                    profiles.UpdateSelectedProfile(profile => profile with { Name = "Edited concurrently" });
                }

                return "new-instance";
            });
        editor.RemoveSelectedElement();

        editor.AddSelectedElement(LayoutAlignment.Leading);

        Assert.Equal("Edited concurrently", profiles.SelectedProfile!.Name);
        Assert.Contains(profiles.SelectedProfile.Layouts.Top.Leading, element => element.InstanceId == "new-instance");
        Assert.Empty(context.Store.Writes);
    }
}
