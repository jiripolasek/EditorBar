// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class MultiRowLayoutTests
{
    [Theory]
    [InlineData((int)BreadcrumbStyle.Underline)]
    [InlineData((int)BreadcrumbStyle.Text)]
    [InlineData((int)BreadcrumbStyle.Tags)]
    public async Task BreadcrumbStyleOverridesSurviveChangesToTheDefaultAndReload(int style)
    {
        var selectedStyle = (BreadcrumbStyle)style;
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var appearance = new ProfileDetailsOptionsEditor(dialog.ProfilesEditor);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var top = editor.SelectedRow;
        var inherited = editor.DuplicateRow(top);
        var explicitStyle = editor.DuplicateRow(top);
        Assert.Equal(BreadcrumbStyle.Chevrons, appearance.DefaultBreadcrumbStyle);
        Assert.Equal("\uFE65", appearance.BreadcrumbSeparator);
        Assert.Equal(BreadcrumbStyle.Inherit, editor.SelectedBreadcrumbStyle);
        editor.TrySelectRow(top);
        editor.SelectedBreadcrumbStyle = BreadcrumbStyle.Chevrons;
        editor.TrySelectRow(explicitStyle);
        editor.SelectedBreadcrumbStyle = selectedStyle;
        appearance.DefaultBreadcrumbStyle = selectedStyle;
        appearance.BreadcrumbSeparator = "\u203A";
        editor.Undo();
        Assert.Equal(BreadcrumbStyle.Inherit, editor.SelectedBreadcrumbStyle);
        Assert.Equal(selectedStyle, appearance.DefaultBreadcrumbStyle);
        editor.Redo();
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        var saved = service.Current.Configuration.Portable.Profiles.Single();
        RowItem Trail(LayoutRowKey key) => new RowLayout(saved.Layouts.GetRow(key), ConfigurationDefaults.CreateMachine()).Items[0];

        Assert.Equal(selectedStyle, saved.Appearance.DefaultBreadcrumbStyle);
        Assert.Equal("\u203A", saved.Appearance.BreadcrumbSeparator);
        Assert.Equal(BreadcrumbStyle.Chevrons, Trail(top).ResolveBreadcrumbStyle(saved.Appearance));
        Assert.Equal(BreadcrumbStyle.Inherit, Trail(inherited).TrailStyle);
        Assert.Equal(selectedStyle, Trail(inherited).ResolveBreadcrumbStyle(saved.Appearance));
        var changed = saved.Appearance with { DefaultBreadcrumbStyle = BreadcrumbStyle.Chevrons };
        Assert.Equal(BreadcrumbStyle.Chevrons, Trail(inherited).ResolveBreadcrumbStyle(changed));
        Assert.Equal(selectedStyle, Trail(explicitStyle).ResolveBreadcrumbStyle(changed));
    }

    [Fact]
    public async Task JoiningKeepsIndependentStylesUntilEitherSegmentEditsTheTrail()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var row = editor.SelectedRow;
        var location = editor.Elements.Single(item => item.ElementId == BuiltInElementIds.LocationBreadcrumbs).InstanceId;
        var structure = editor.Elements.Single(item => item.ElementId == BuiltInElementIds.StructureBreadcrumbs).InstanceId;
        var spacer = editor.Elements.Single(item => item.ElementId == BuiltInElementIds.FlexibleSpace).InstanceId;

        Assert.Equal(structure, Assert.Single(editor.Elements, item => item.IsStyleLinkedToPrevious).InstanceId);
        editor.MoveElement(spacer, row, 1);
        Assert.DoesNotContain(editor.Elements, item => item.IsStyleLinkedToPrevious);
        editor.TrySelectElement(location);
        Assert.Null(editor.LinkedBreadcrumbName);
        editor.SelectedBreadcrumbStyle = BreadcrumbStyle.Tags;
        editor.TrySelectElement(structure);
        editor.SelectedBreadcrumbStyle = BreadcrumbStyle.Text;
        editor.UpdateSelectedElementSettings<StructureBreadcrumbElementSettings>(settings => settings with { ShowFilterBoxWhenEmpty = true });

        editor.MoveElement(structure, row, 1);
        Assert.Equal(structure, Assert.Single(editor.Elements, item => item.IsStyleLinkedToPrevious).InstanceId);
        Assert.Equal("Location breadcrumbs", editor.LinkedBreadcrumbName);
        Assert.Equal(BreadcrumbStyle.Tags, editor.SelectedBreadcrumbStyle);
        editor.TrySelectElement(location);
        Assert.Equal("Code structure", editor.LinkedBreadcrumbName);
        Assert.Equal(BreadcrumbStyle.Tags, editor.SelectedBreadcrumbStyle);

        editor.TrySelectElement(structure);
        editor.SelectedBreadcrumbStyle = BreadcrumbStyle.Underline;
        Assert.All(SavedStyles(), style => Assert.Equal(BreadcrumbStyle.Underline, style));
        Assert.True(Assert.IsType<StructureBreadcrumbElementSettings>(editor.SelectedElementSettings).ShowFilterBoxWhenEmpty);
        editor.Undo();
        Assert.Equal([BreadcrumbStyle.Tags, BreadcrumbStyle.Text], SavedStyles());
        editor.Redo();
        editor.TrySelectElement(location);
        editor.SelectedBreadcrumbStyle = BreadcrumbStyle.Inherit;
        Assert.All(SavedStyles(), style => Assert.Equal(BreadcrumbStyle.Inherit, style));
        editor.Undo();
        editor.Undo();
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        using var reopened = new OptionsDialogCoordinator(service, context.Reports.Enqueue);
        var restored = new ProfileLayoutsOptionsEditor(reopened.ProfilesEditor);
        restored.MoveElement(spacer, row, 1);
        restored.TrySelectElement(structure);
        Assert.Null(restored.LinkedBreadcrumbName);
        Assert.Equal(BreadcrumbStyle.Text, restored.SelectedBreadcrumbStyle);
        restored.TrySelectElement(location);
        Assert.Equal(BreadcrumbStyle.Tags, restored.SelectedBreadcrumbStyle);

        BreadcrumbStyle[] SavedStyles() => dialog.ProfilesEditor.SelectedProfile!.Layouts.GetRow(row).Elements
            .Select(element => element.Settings).OfType<BreadcrumbElementSettings>().Select(settings => settings.BreadcrumbStyle).ToArray();
    }

    [Fact]
    public async Task LinkedSegmentsShareOnlyStyleAndKeepSeparatePopupPreferencesAfterReload()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var row = editor.SelectedRow;
        var location = editor.Elements[0].InstanceId;
        var structure = editor.Elements[1].InstanceId;

        editor.TrySelectElement(location);
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(s => s with { SearchResultViewDefault = MemberTreeSearchResultView.List });
        editor.UpdateSelectedElementSettings<BreadcrumbElementSettings>(s => s with { ShowFilterBoxWhenEmpty = true });
        editor.TrySelectElement(structure);
        Assert.False(Assert.IsType<StructureBreadcrumbElementSettings>(editor.SelectedElementSettings).ShowFilterBoxWhenEmpty);
        editor.SelectedBreadcrumbStyle = BreadcrumbStyle.Tags;
        editor.UpdateSelectedElementSettings<BreadcrumbElementSettings>(s => s with { ShowFilterBoxWhenEmpty = true });
        editor.Undo();
        Assert.False(Assert.IsType<StructureBreadcrumbElementSettings>(editor.SelectedElementSettings).ShowFilterBoxWhenEmpty);
        editor.TrySelectElement(location);
        Assert.Equal(BreadcrumbStyle.Tags, editor.SelectedBreadcrumbStyle);
        Assert.True(Assert.IsType<LocationBreadcrumbElementSettings>(editor.SelectedElementSettings).ShowFilterBoxWhenEmpty);

        var other = editor.AddRow(EditorBarSurface.Bottom);
        editor.MoveElement(location, other, 0);
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(s => s with { SearchResultViewDefault = MemberTreeSearchResultView.RememberLastUsed });
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        var rows = service.Current.Configuration.Portable.Profiles.Single().Layouts;
        var savedLocation = Assert.IsType<LocationBreadcrumbElementSettings>(Assert.Single(rows.GetRow(other).Elements).Settings);
        var savedCode = Assert.IsType<StructureBreadcrumbElementSettings>(rows.GetRow(row).Elements.Single(element => element.InstanceId == structure).Settings);
        Assert.Equal(MemberTreeSearchResultView.RememberLastUsed, savedLocation.SearchResultViewDefault);
        Assert.True(savedLocation.ShowFilterBoxWhenEmpty);
        Assert.False(savedCode.ShowFilterBoxWhenEmpty);
        Assert.Equal(BreadcrumbStyle.Tags, savedCode.BreadcrumbStyle);
    }

    [Fact]
    public async Task AStyleFollowsItsSegmentAcrossRowsAndASeparatorUnlinksThePair()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var row = editor.SelectedRow;
        var location = editor.Elements[0].InstanceId;
        var structure = editor.Elements[1].InstanceId;
        var other = editor.AddRow(EditorBarSurface.Bottom);
        editor.MoveElement(structure, other, 0);
        editor.SelectedBreadcrumbStyle = BreadcrumbStyle.Text;
        editor.MoveElement(structure, row, 1);
        editor.TrySelectElement(location);
        Assert.Equal(BreadcrumbStyle.Text, editor.SelectedBreadcrumbStyle);
        Assert.Equal("Code structure", editor.LinkedBreadcrumbName);
        editor.AddElement(BuiltInElementIds.Separator, row, 1);
        Assert.Null(editor.LinkedBreadcrumbName);
        editor.TrySelectElement(location);
        Assert.Equal(BreadcrumbStyle.Inherit, editor.SelectedBreadcrumbStyle);
        editor.TrySelectElement(structure);
        Assert.Equal(BreadcrumbStyle.Text, editor.SelectedBreadcrumbStyle);
        Assert.Throws<ArgumentOutOfRangeException>(() => editor.SelectedBreadcrumbStyle = (BreadcrumbStyle)999);
    }

    [Fact]
    public async Task DuplicatingCopiesTheStyleAndResettingRestoresInheritance()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var original = editor.SelectedRow;
        editor.SelectedBreadcrumbStyle = BreadcrumbStyle.Underline;
        var copy = editor.DuplicateRow(original);
        Assert.True(editor.CanResetRow(original));
        editor.ResetRow(original);
        editor.TrySelectRow(original);
        Assert.Equal(BreadcrumbStyle.Inherit, editor.SelectedBreadcrumbStyle);
        editor.TrySelectRow(copy);
        Assert.Equal(BreadcrumbStyle.Underline, editor.SelectedBreadcrumbStyle);
        var added = editor.AddRow(original.Surface);
        editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, added, 0);
        Assert.Equal(BreadcrumbStyle.Inherit, editor.SelectedBreadcrumbStyle);
    }

    [Theory]
    [InlineData((int)EditorBarSurface.Top)]
    [InlineData((int)EditorBarSurface.Bottom)]
    [InlineData((int)EditorBarSurface.BottomControl)]
    [InlineData((int)EditorBarSurface.BottomControlRight)]
    public async Task RowsKeepVisualOrderAndIndependentDensityThroughApplyAndReload(int location)
    {
        var surface = (EditorBarSurface)location;
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var primary = editor.Rows.Single(key => key.Surface == surface);
        if (!editor.RowHasElements(primary))
        {
            editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, primary, 0);
        }

        var other = editor.AddRow(surface);
        editor.SetRowDensity(other, DisplayStyle.Compact);
        var element = editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, other, 0);
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(settings => settings with { ShowProject = false });
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.OverflowFirst;
        editor.ReorderRow(other, 0);

        Assert.Equal(other, editor.SelectedRow);
        Assert.Equal(element, editor.SelectedElementInstanceId);
        Assert.False(editor.CanPlaceElement(BuiltInElementIds.LocationBreadcrumbs, other));
        Assert.False(editor.CanPlaceElement(BuiltInElementIds.LocationBreadcrumbs, primary));
        Assert.Empty(context.Store.Writes);
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        var rows = service.Current.Configuration.Portable.Profiles.Single().Layouts.GetRows(surface);
        Assert.Equal([other.Id, primary.Id], rows.Select(row => row.Id));
        Assert.Equal(DisplayStyle.Compact, rows[0].Density);
        Assert.Equal(DisplayStyle.Normal, rows[1].Density);
        var added = Assert.Single(rows[0].Elements);
        Assert.Equal(element, added.InstanceId);
        Assert.Equal(LayoutOverflowBehavior.OverflowFirst, added.OverflowBehavior);
        Assert.False(Assert.IsType<LocationBreadcrumbElementSettings>(added.Settings).ShowProject);
        var original = rows[1].Elements.Single(item => item.ElementId == BuiltInElementIds.LocationBreadcrumbs);
        Assert.True(Assert.IsType<LocationBreadcrumbElementSettings>(original.Settings).ShowProject);
        Assert.Empty(context.Reports);
    }

    [Fact]
    public async Task DuplicateCreatesIndependentInstancesAndRemovingTheSelectedRowRestoresSelection()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var original = editor.SelectedRow;
        var copy = editor.DuplicateRow(original);

        var rows = dialog.Draft.Portable.Profiles[0].Layouts.Top;
        Assert.NotEqual(original.Id, copy.Id);
        Assert.Equal(rows[0].Elements.Select(e => e.ElementId), rows[1].Elements.Select(e => e.ElementId));
        Assert.Empty(rows[0].Elements.Select(e => e.InstanceId).Intersect(rows[1].Elements.Select(e => e.InstanceId)));
        var copied = rows[1].Elements.Single(e => e.ElementId == BuiltInElementIds.StructureBreadcrumbs);
        editor.TrySelectElement(copy, copied.InstanceId);
        editor.UpdateSelectedElementSettings<StructureBreadcrumbElementSettings>(s => s with { ShowFilterBoxWhenEmpty = true });
        Assert.Same(rows[0], dialog.Draft.Portable.Profiles[0].Layouts.Top[0]);

        editor.RemoveRow(copy);
        Assert.Equal(original, editor.SelectedRow);
        Assert.Single(dialog.Draft.Portable.Profiles[0].Layouts.Top);
        Assert.False(dialog.IsDirty);
    }

    [Fact]
    public async Task MovingTilesBetweenSiblingRowsAndRemovingTheLastOptionsHostPreservesAccess()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var top = editor.SelectedRow;
        var second = editor.AddRow(EditorBarSurface.Top);
        var original = dialog.Draft.Portable.Profiles[0].Layouts.GetRow(top);
        var location = original.Elements.First();
        var options = original.Elements.Last();

        Assert.True(editor.CanMoveElement(location.InstanceId, second, 0));
        editor.MoveElement(location.InstanceId, second, 0);
        Assert.True(editor.CanCopyElement(location.InstanceId, top));
        editor.CopyElement(location.InstanceId, top, 0);
        Assert.False(editor.CanRemoveElement(options.InstanceId));
        editor.RemoveRow(top);

        var final = Assert.Single(dialog.Draft.Portable.Profiles[0].Layouts.Top);
        Assert.Equal(second.Id, final.Id);
        Assert.Equal([location, options], final.Elements.ToArray());
        Assert.False(editor.CanRemoveElement(options.InstanceId));
        editor.RemoveRow(second);
        Assert.False(Assert.Single(dialog.Draft.Portable.Profiles[0].Layouts.Top).HasElements);
        Assert.Empty(dialog.ValidationErrors);
    }

    [Fact]
    public async Task StaleCommandsNeverRetargetSiblingRowsAfterReorderOrRemoval()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var second = editor.DuplicateRow(editor.SelectedRow);
        var row = new EditorBarRow(dialog.Draft.Portable.DefaultProfileId, second);
        editor.ReorderRow(second, 0);

        var changed = row.SetDensity(dialog.Draft.Portable, DisplayStyle.Compact);
        Assert.Equal(DisplayStyle.Compact, changed.Profiles[0].Layouts.Top[0].Density);
        Assert.Equal(DisplayStyle.Normal, changed.Profiles[0].Layouts.Top[1].Density);

        editor.RemoveRow(second);
        var latest = dialog.Draft.Portable;
        Assert.Null(row.Find(latest));
        Assert.False(row.CanMoveTo(latest, EditorBarSurface.Bottom));
        Assert.Same(latest, row.SetDensity(latest, DisplayStyle.Compact));
        Assert.Same(latest, row.MoveTo(latest, EditorBarSurface.Bottom));
    }

    [Fact]
    public async Task PositionUsesTheFirstEmptySlotAndLeavesBothOccupiedSiblingsAlone()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var source = editor.DuplicateRow(editor.SelectedRow);
        var bottom = editor.Rows.Single(key => key.Surface == EditorBarSurface.Bottom);
        editor.AddElement(BuiltInElementIds.OpenTerminal, bottom, 0);
        var target = editor.AddRow(EditorBarSurface.Bottom);
        editor.SetRowDensity(target, DisplayStyle.Compact);
        var settings = dialog.Draft.Portable;
        var layouts = settings.Profiles[0].Layouts;
        var row = new EditorBarRow(settings.DefaultProfileId, source);

        Assert.True(row.CanMoveTo(settings, EditorBarSurface.Bottom));
        var after = row.MoveTo(settings, EditorBarSurface.Bottom).Profiles[0].Layouts;
        Assert.Same(layouts.Top[0], after.Top[0]);
        Assert.Same(layouts.Bottom[0], after.Bottom[0]);
        Assert.Empty(after.GetRow(source).Elements);
        Assert.Equal(layouts.GetRow(source).Elements, after.GetRow(target).Elements);
        Assert.Equal(DisplayStyle.Compact, after.GetRow(target).Density);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("empty")]
    [InlineData("null")]
    [InlineData("blank-id")]
    [InlineData("duplicate-id")]
    [InlineData("duplicate-instance")]
    public void InvalidRowCollectionsCannotBeSaved(string damage)
    {
        var portable = ConfigurationDefaults.CreatePortable();
        var profile = portable.Profiles[0];
        var layouts = profile.Layouts;
        var row = layouts.Top[0];
        ImmutableArray<SurfaceLayout> rows = damage switch
        {
            "missing" => default,
            "empty" => [],
            "null" => [null!],
            "blank-id" => [row with { Id = " " }],
            "duplicate-id" => [row, layouts.Bottom[0] with { Id = row.Id }],
            "duplicate-instance" => [row, row with { Id = "extra" }],
            _ => throw new ArgumentOutOfRangeException(nameof(damage)),
        };
        var invalid = portable with { Profiles = [profile with { Layouts = layouts with { Top = rows } }] };
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.SerializePortable(invalid));
    }
}
