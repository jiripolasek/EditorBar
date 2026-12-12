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
                BuiltInElementIds.FlexibleSpace,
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
            [
                BuiltInElementIds.LocateInSolutionExplorer,
                BuiltInElementIds.DebugInformation,
                BuiltInElementIds.OpenDefaultEditor,
                BuiltInElementIds.OpenExternalEditor,
                BuiltInElementIds.OpenContainingFolder,
                BuiltInElementIds.OpenTerminal,
                BuiltInElementIds.Options,
            ],
            LayoutElementCatalog.All.Where(definition => definition.IsIconButton).Select(definition => definition.ElementId));
        Assert.Equal(
            LayoutOverflowBehavior.KeepVisible,
            LayoutElementCatalog.GetDefaultOverflowBehavior(BuiltInElementIds.FlexibleSpace));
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

        editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, EditorBarSurface.Bottom, 0);
        editor.AddElement(BuiltInElementIds.Options, EditorBarSurface.BottomControl, 0);

        var after = profiles.SelectedProfile!;
        Assert.True(after.Layouts.Top.HasElements);
        Assert.True(after.Layouts.Bottom.HasElements);
        Assert.True(after.Layouts.BottomControl.HasElements);
        Assert.True(after.Layouts.Top.IsDisplayed);
        Assert.True(after.Layouts.Bottom.IsDisplayed);
        Assert.True(after.Layouts.BottomControl.IsDisplayed);
        Assert.Equal(before.Appearance, after.Appearance);
        Assert.Equal(before.Layouts.Top, after.Layouts.Top);
        Assert.IsType<LocationBreadcrumbElementSettings>(after.Layouts.Bottom.Elements.Single().Settings);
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
        Assert.Equal(originalTop.Elements, moved.Bottom.Elements);
        Assert.Equal(DisplayStyle.Normal, moved.Top.Density);
        Assert.Equal(DisplayStyle.Compact, moved.Bottom.Density);
        Assert.Equal(EditorBarSurface.Bottom, editor.SelectedSurface);
        Assert.Equal(selectedId, editor.SelectedElementInstanceId);

        var extraId = editor.AddElement(
            BuiltInElementIds.Options,
            EditorBarSurface.Top,
            0);
        editor.SwapSurfaceContents(EditorBarSurface.Top, EditorBarSurface.Bottom);

        var swapped = profiles.SelectedProfile!.Layouts;
        Assert.Equal(originalTop.Elements, swapped.Top.Elements);
        Assert.Equal(extraId, swapped.Bottom.Elements.Single().InstanceId);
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
    public async Task RemovedElementCanBeAddedBackAtANewPositionWithANewIdentity()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "replacement-instance");
        var removedType = editor.Elements[0].ElementId;

        editor.RemoveSelectedElement();

        Assert.Contains(editor.AvailableElements, definition => definition.ElementId == removedType);
        Assert.True(editor.TrySelectAvailableElement(removedType));
        var instanceId = editor.AddSelectedElement();

        var surface = profiles.SelectedProfile!.Layouts.Top;
        Assert.Equal("replacement-instance", instanceId);
        var added = surface.Elements.Single(element => element.InstanceId == instanceId);
        Assert.Equal(instanceId, added.InstanceId);
        Assert.Equal(removedType, added.ElementId);
        Assert.Equal(LayoutElementCatalog.GetDefaultOverflowBehavior(removedType), added.OverflowBehavior);
        Assert.Equal(BuiltInElementIds.Options, surface.Elements[^1].ElementId);
        Assert.Equal(instanceId, editor.SelectedElementInstanceId);
        Assert.DoesNotContain(editor.AvailableElements, definition => definition.ElementId == removedType);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ReorderingAcrossFlexibleSpacePreservesTheSelectedInstance()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var selectedId = editor.SelectedElementInstanceId;
        var secondId = editor.Elements[1].InstanceId;

        editor.MoveSelectedElementLater();

        Assert.Equal([secondId, selectedId], editor.Elements.Take(2).Select(element => element.InstanceId));
        Assert.True(editor.CanMoveSelectedElementEarlier);

        editor.MoveElement(selectedId!, EditorBarSurface.Top, editor.Elements.Length);

        Assert.Equal(selectedId, editor.Elements[^2].InstanceId);
        Assert.Equal(BuiltInElementIds.Options, editor.Elements[^1].ElementId);
        Assert.Equal(selectedId, editor.SelectedElementInstanceId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task DragStyleMovePreservesIdentityAcrossSurfacesAndDisplaysTheTarget()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var moved = editor.Elements[0];

        editor.MoveElement(moved.InstanceId, EditorBarSurface.Bottom, 0);

        var layouts = profiles.SelectedProfile!.Layouts;
        Assert.DoesNotContain(layouts.Top.Elements, element => element.InstanceId == moved.InstanceId);
        Assert.Equal(moved.InstanceId, layouts.Bottom.Elements.Single().InstanceId);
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
        editor.AddElement(BuiltInElementIds.Options, EditorBarSurface.Bottom, 0);
        editor.AddElement(BuiltInElementIds.Options, EditorBarSurface.BottomControl, 0);

        Assert.False(editor.CanPlaceElement(BuiltInElementIds.Options, EditorBarSurface.Bottom));
        Assert.Single(profiles.SelectedProfile!.Layouts.Top.Elements, element => element.ElementId == BuiltInElementIds.Options);
        Assert.Single(profiles.SelectedProfile.Layouts.Bottom.Elements, element => element.ElementId == BuiltInElementIds.Options);
        Assert.Single(profiles.SelectedProfile.Layouts.BottomControl.Elements, element => element.ElementId == BuiltInElementIds.Options);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task FlexibleSpaceIsStructuralAndDoesNotDisplayARowByItself()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "bottom-flexible-space");

        Assert.True(editor.CanPlaceElement(BuiltInElementIds.FlexibleSpace, EditorBarSurface.Bottom));
        var instanceId = editor.AddElement(BuiltInElementIds.FlexibleSpace, EditorBarSurface.Bottom, 0);
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.Automatic;

        var layout = profiles.SelectedProfile!.Layouts.Bottom;
        var element = Assert.Single(layout.Elements);
        Assert.Equal(instanceId, element.InstanceId);
        Assert.Equal(LayoutOverflowBehavior.KeepVisible, element.OverflowBehavior);
        Assert.True(layout.HasElements);
        Assert.False(layout.IsDisplayed);
        Assert.Equal("Only flexible space · hidden in editor", editor.GetSurfaceStatus(EditorBarSurface.Bottom));
        Assert.True(editor.Elements.Single().IsStructural);
        Assert.False(editor.CanPlaceElement(BuiltInElementIds.FlexibleSpace, EditorBarSurface.Bottom));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task OverflowPolicyEditsOnlyTheSelectedElement()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var selectedId = editor.SelectedElementInstanceId;
        var untouched = editor.Elements[1];

        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.OverflowFirst;

        var selected = profiles.SelectedProfile!.Layouts.Top.Elements.Single(element => element.InstanceId == selectedId);
        var actualUntouched = profiles.SelectedProfile.Layouts.Top.Elements.Single(element => element.InstanceId == untouched.InstanceId);
        Assert.Equal(LayoutOverflowBehavior.OverflowFirst, selected.OverflowBehavior);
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
            0);
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(
            settings => settings with { ShowProjectFolders = false, ShowFileName = false });

        var bottomLocation = profiles.SelectedProfile!.Layouts.Bottom.Elements.Single();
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

        editor.MoveElement(instanceId, EditorBarSurface.BottomControl, 0);

        var moved = profiles.SelectedProfile.Layouts.BottomControl.Elements.Single();
        Assert.Equal(bottomSettings, moved.Settings);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task FileLabelContentChangesTheCanvasPreviewWithoutChangingElementIdentity()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "top-file-label");
        var fileLabelId = editor.AddElement(BuiltInElementIds.FileLabel, EditorBarSurface.Top, 2);
        var fileLabel = editor.Elements.Single(element => element.InstanceId == fileLabelId);
        Assert.Equal(fileLabel.InstanceId, editor.SelectedElementInstanceId);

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
            var summary = editor.Elements.Single(element => element.InstanceId == fileLabel.InstanceId);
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
                    Elements = profile.Layouts.BottomControl.Elements.Add(
                        new LayoutElement("future-instance", "future-element", LayoutOverflowBehavior.KeepVisible)),
                },
            },
        });
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        editor.TrySelectSurface(EditorBarSurface.BottomControl);

        Assert.True(editor.TrySelectElement("future-instance"));
        Assert.False(editor.Elements.Single(element => element.InstanceId == "future-instance").IsAvailable);
        Assert.Contains("Unavailable", editor.SelectedElementDisplayName);

        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.Automatic;

        var preserved = profiles.SelectedProfile!.Layouts.BottomControl.Elements.Single(element => element.InstanceId == "future-instance");
        Assert.Equal("future-element", preserved.ElementId);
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

        editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, EditorBarSurface.Bottom, 0);

        var allProfiles = coordinator.Draft.Portable.Profiles;
        Assert.Equal(original.Layouts, allProfiles.Single(profile => profile.Id == original.Id).Layouts);
        Assert.True(allProfiles.Single(profile => profile.Id == "second").Layouts.Bottom.HasElements);
        Assert.Single(allProfiles.Single(profile => profile.Id == "second").Layouts.Bottom.Elements);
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
        editor.SelectedElementOverflowBehavior = editor.SelectedElementOverflowBehavior;
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(settings => settings);
        editor.MoveSelectedElementEarlier();

        Assert.Equal(0, notifications);
        Assert.False(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task CopyingBetweenRowsCreatesANewInstanceWithTheSameSettings()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "bottom-location-copy");
        var source = editor.Elements.Single(element => element.ElementId == BuiltInElementIds.LocationBreadcrumbs);
        editor.TrySelectElement(source.InstanceId);
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(
            settings => settings with { ShowProjectFolders = false, ShowFileName = false });

        Assert.True(editor.CanCopyElement(source.InstanceId, EditorBarSurface.Bottom));
        Assert.False(editor.CanCopyElement(source.InstanceId, EditorBarSurface.Top));
        var copyId = editor.CopyElement(source.InstanceId, EditorBarSurface.Bottom, 0);

        var layouts = profiles.SelectedProfile!.Layouts;
        var original = layouts.Top.Elements.Single(element => element.InstanceId == source.InstanceId);
        var copy = layouts.Bottom.Elements.Single();
        Assert.Equal("bottom-location-copy", copyId);
        Assert.NotEqual(original.InstanceId, copy.InstanceId);
        Assert.Equal(original.ElementId, copy.ElementId);
        Assert.Equal(original.OverflowBehavior, copy.OverflowBehavior);
        Assert.Equal(original.Settings, copy.Settings);
        Assert.Equal(EditorBarSurface.Bottom, editor.SelectedSurface);
        Assert.Equal(copyId, editor.SelectedElementInstanceId);
        Assert.False(editor.CanCopyElement(source.InstanceId, EditorBarSurface.Bottom));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task FirstFunctionalElementOnAnEmptyCanvasAlsoCreatesTheSafetyOptionsEntryPoint()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var identities = new Queue<string>(["bottom-location", "bottom-options"]);
        var editor = new ProfileLayoutsOptionsEditor(profiles, identities.Dequeue);
        editor.ClearSurface(EditorBarSurface.Top);

        var locationId = editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, EditorBarSurface.Bottom, 0);

        var layouts = profiles.SelectedProfile!.Layouts;
        Assert.False(layouts.Top.HasElements);
        Assert.Equal(
            [BuiltInElementIds.LocationBreadcrumbs, BuiltInElementIds.Options],
            layouts.Bottom.Elements.Select(element => element.ElementId));
        Assert.Equal(locationId, layouts.Bottom.Elements[0].InstanceId);
        Assert.Equal("bottom-options", layouts.Bottom.Elements[1].InstanceId);
        Assert.True(layouts.HasRequiredOptionsAccess);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ReorderCommandsRespectTheLastTrailingOptionsTile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(coordinator.ProfilesEditor);
        var row = editor.Elements;
        var options = row[^1];
        var neighbor = row[^2];
        var draft = coordinator.Draft;
        Assert.Equal(BuiltInElementIds.Options, options.ElementId);

        editor.TrySelectElement(options.InstanceId);
        Assert.False(editor.CanMoveSelectedElementEarlier);
        Assert.False(editor.CanMoveElement(options.InstanceId, EditorBarSurface.Top, 0));
        editor.MoveSelectedElementEarlier();
        editor.TrySelectElement(neighbor.InstanceId);
        Assert.False(editor.CanMoveSelectedElementLater);
        Assert.False(editor.CanMoveElement(neighbor.InstanceId, EditorBarSurface.Top, row.Length));
        editor.MoveSelectedElementLater();
        Assert.Same(draft, coordinator.Draft);
        Assert.False(coordinator.IsDirty);

        editor.AddElement(BuiltInElementIds.Options, EditorBarSurface.Bottom, 0);
        editor.TrySelectElement(EditorBarSurface.Top, options.InstanceId);
        Assert.True(editor.CanMoveSelectedElementEarlier);
        editor.MoveSelectedElementEarlier();
        Assert.Equal(options.InstanceId, editor.Elements[^2].InstanceId);
        Assert.Equal(neighbor.InstanceId, editor.Elements[^1].InstanceId);
    }

    [Fact]
    public async Task TheLastOptionsEntryPointCannotBeRemovedWhileOtherFunctionalityRemains()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var options = editor.Elements.Single(element => element.ElementId == BuiltInElementIds.Options);

        Assert.False(editor.CanRemoveElement(options.InstanceId));
        Assert.Throws<InvalidOperationException>(() => editor.RemoveElement(options.InstanceId));

        editor.ClearSurface(EditorBarSurface.Top);

        Assert.False(profiles.SelectedProfile!.Layouts.HasFunctionalElements);
        Assert.True(profiles.SelectedProfile.Layouts.HasRequiredOptionsAccess);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ClearingTheSafetyRowMovesItsOptionsEntryPointToAnotherPopulatedRow()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "bottom-location");
        var safetyOptionsId = profiles.SelectedProfile!.Layouts.Top.Elements
            .Single(element => element.ElementId == BuiltInElementIds.Options)
            .InstanceId;
        editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, EditorBarSurface.Bottom, 0);

        editor.ClearSurface(EditorBarSurface.Top);

        var layouts = profiles.SelectedProfile!.Layouts;
        Assert.Empty(layouts.Top.Elements);
        Assert.Equal(
            [BuiltInElementIds.LocationBreadcrumbs, BuiltInElementIds.Options],
            layouts.Bottom.Elements.Select(element => element.ElementId));
        Assert.Equal(safetyOptionsId, layouts.Bottom.Elements[^1].InstanceId);
        Assert.True(layouts.HasRequiredOptionsAccess);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ResetRestoresOnlyTheSelectedProfilesThreeRows()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator, () => "second");
        var firstBefore = profiles.SelectedProfile!;
        profiles.CreateProfile();
        var secondAppearance = profiles.SelectedProfile!.Appearance;
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "second-file-label");
        editor.SetSurfaceDensity(EditorBarSurface.Bottom, DisplayStyle.Compact);
        editor.AddElement(BuiltInElementIds.FileLabel, EditorBarSurface.Bottom, 0);

        editor.ResetToDefaults();

        var allProfiles = coordinator.Draft.Portable.Profiles;
        Assert.Equal(firstBefore, allProfiles.Single(profile => profile.Id == firstBefore.Id));
        var second = allProfiles.Single(profile => profile.Id == "second");
        var defaults = ConfigurationDefaults.CreatePortable().Profiles[0].Layouts;
        Assert.Equal(defaults.Top.Density, second.Layouts.Top.Density);
        Assert.Equal(defaults.Bottom.Density, second.Layouts.Bottom.Density);
        Assert.Equal(defaults.BottomControl.Density, second.Layouts.BottomControl.Density);
        Assert.Equal(defaults.Top.Elements.ToArray(), second.Layouts.Top.Elements.ToArray());
        Assert.Equal(defaults.Bottom.Elements.ToArray(), second.Layouts.Bottom.Elements.ToArray());
        Assert.Equal(defaults.BottomControl.Elements.ToArray(), second.Layouts.BottomControl.Elements.ToArray());
        Assert.Equal(secondAppearance, second.Appearance);
        Assert.Equal(EditorBarSurface.Top, editor.SelectedSurface);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task IdentityFailureLeavesTheLayoutAndSelectionsUntouched()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var existingId = profiles.SelectedProfile!.Layouts.Top.Elements[1].InstanceId;
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => existingId);
        editor.RemoveSelectedElement();
        var before = profiles.SelectedProfile!.Layouts;
        var selectedBefore = editor.SelectedElementInstanceId;
        var availableBefore = editor.SelectedAvailableElementId;

        Assert.Throws<InvalidOperationException>(() => editor.AddSelectedElement());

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

        editor.AddSelectedElement();

        Assert.Equal("Edited concurrently", profiles.SelectedProfile!.Name);
        Assert.Contains(profiles.SelectedProfile.Layouts.Top.Elements, element => element.InstanceId == "new-instance");
        Assert.Empty(context.Store.Writes);
    }
}
