// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class EditorBarRowTests
{
    [Fact]
    public void CommandsOnlyAffectTheInvokingProfileAndKeepDensityOnThePhysicalRow()
    {
        var settings = ConfigurationDefaults.CreatePortable();
        var original = settings.Profiles[0];
        settings = settings with { Profiles = [original, original with { Id = "other" }] };
        var row = new EditorBarRow("other", new LayoutRowKey(EditorBarSurface.Top, "top"));

        settings = row.SetDensity(settings, DisplayStyle.Compact);
        Assert.Equal(DisplayStyle.Compact, row.Find(settings)!.Density);
        Assert.False(row.CanMoveTo(settings, EditorBarSurface.Top));
        Assert.True(row.CanMoveTo(settings, EditorBarSurface.BottomControl));
        settings = row.MoveTo(settings, EditorBarSurface.BottomControl);

        Assert.Same(original, settings.Profiles[0]);
        var updated = settings.Profiles[1].Layouts;
        Assert.Empty(updated.Top[0].Elements);
        Assert.Equal(DisplayStyle.Compact, updated.Top[0].Density);
        Assert.Equal(DisplayStyle.Normal, updated.BottomControl[0].Density);
        Assert.Equal(original.Layouts.Top[0].Elements, updated.BottomControl[0].Elements);
        Assert.False(row.CanMoveTo(settings, EditorBarSurface.Bottom));
    }

    [Fact]
    public async Task MenuOpenedBeforeAnotherInstancePopulatedTheTargetCannotOverwriteIt()
    {
        var context = await ServiceTestContext.CreateAsync();
        var other = context.CreateService();
        await other.InitializeAsync();
        var initial = context.Service.Current.Configuration.Portable;
        var row = new EditorBarRow(initial.DefaultProfileId, new LayoutRowKey(EditorBarSurface.Top, "top"));
        Assert.True(row.CanMoveTo(initial, EditorBarSurface.Bottom));
        await other.UpdatePortableAsync(current =>
        {
            var profile = current.Profiles[0];
            var spacer = profile.Layouts.Top[0].Elements.Single(e => e.ElementId == BuiltInElementIds.FlexibleSpace);
            var target = profile.Layouts.Bottom[0] with { Elements = [spacer with { InstanceId = "new-spacer" }] };
            return current with { Profiles = [profile with { Layouts = profile.Layouts with { Bottom = [target] } }] };
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.UpdatePortableAsync(current => row.MoveTo(current, EditorBarSurface.Bottom)));
        var refreshed = (await context.Service.RefreshAsync()).Configuration.Portable;
        Assert.False(row.CanMoveTo(refreshed, EditorBarSurface.Bottom));
        Assert.Equal("new-spacer", Assert.Single(refreshed.Profiles[0].Layouts.Bottom[0].Elements).InstanceId);
        Assert.True(refreshed.Profiles[0].Layouts.Top[0].IsDisplayed);
    }

    [Fact]
    public async Task AppliedProfileDrivesAllThreeRowsAndCommandsPersistAcrossViews()
    {
        var context = await ServiceTestContext.CreateAsync();
        var original = context.Service.Current.Configuration.Portable.Profiles[0];
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var layouts = original.Layouts;
        var structure = layouts.Top[0].Elements.Single(e => e.ElementId == BuiltInElementIds.StructureBreadcrumbs);
        var profile = original with
        {
            Id = "code",
            Name = "Code",
            Layouts = layouts with
            {
                Bottom = [layouts.Bottom[0] with { Elements = [structure with { InstanceId = "second" }] }],
                BottomControl = [layouts.BottomControl[0] with { Elements = [structure with { InstanceId = "third" }] }],
            },
        };
        dialog.UpdateDraft(draft => draft with
        {
            Portable = draft.Portable with
            {
                Profiles = [original, profile],
                Rules = [new ProfileRule("source", ProfileMatchKind.FileExtension, ".cs", profile.Id)],
            },
        });

        var other = context.CreateService();
        await other.InitializeAsync();
        Assert.Equal(original.Id, Resolve(other, "Data.cs").Id);
        await dialog.ApplyAsync();
        await other.RefreshAsync();
        var selected = Resolve(other, "Data.CS");
        Assert.Equal(profile.Id, selected.Id);
        foreach (var surface in Enum.GetValues<EditorBarSurface>())
        {
            Assert.True(new RowLayout(selected.Layouts.GetRows(surface).Single(), other.Current.Configuration.Machine).IsDisplayed);
        }

        var row = new EditorBarRow(selected.Id, new LayoutRowKey(EditorBarSurface.Bottom, "bottom"));
        Assert.False(row.CanMoveTo(other.Current.Configuration.Portable, EditorBarSurface.Top));
        Assert.False(row.CanMoveTo(other.Current.Configuration.Portable, EditorBarSurface.BottomControl));
        await other.UpdatePortableAsync(current => row.SetDensity(row.SetFilterVisibility(current, "second", true), DisplayStyle.Compact));
        await context.Service.RefreshAsync();
        var changed = Resolve(context.Service, "Data.cs").Layouts;
        Assert.Equal(DisplayStyle.Compact, changed.Bottom[0].Density);
        Assert.Equal(DisplayStyle.Normal, changed.Top[0].Density);
        Assert.True(Assert.IsType<StructureBreadcrumbElementSettings>(Assert.Single(changed.Bottom[0].Elements).Settings).ShowFilterBoxWhenEmpty);
        Assert.False(Assert.IsType<StructureBreadcrumbElementSettings>(Assert.Single(changed.BottomControl[0].Elements).Settings).ShowFilterBoxWhenEmpty);
        Assert.False(Resolve(context.Service, "Data.txt").Layouts.Bottom[0].IsDisplayed);
        Assert.Empty(context.Reports);

        static EditorBarProfile Resolve(ConfigurationService service, string path) =>
            ProfileResolver.Resolve(service.Current.Configuration.Portable, path, _ => false);
    }

    [Fact]
    public void StaleMenusCannotTargetTheDefaultProfileOrAReplacementElement()
    {
        var settings = ConfigurationDefaults.CreatePortable();
        var missing = new EditorBarRow("deleted", new LayoutRowKey(EditorBarSurface.Top, "top"));
        Assert.Same(settings, missing.SetDensity(settings, DisplayStyle.Compact));
        Assert.Same(settings, missing.MoveTo(settings, EditorBarSurface.Bottom));
        var row = new EditorBarRow(settings.DefaultProfileId, new LayoutRowKey(EditorBarSurface.Top, "top"));
        Assert.Same(settings, row.SetFilterVisibility(settings, "removed", true));
        var element = row.Find(settings)!.Elements.Single(e => e.ElementId == BuiltInElementIds.StructureBreadcrumbs);
        var updated = row.SetFilterVisibility(settings, element.InstanceId, true);
        var changed = row.Find(updated)!.Elements.Single(e => e.InstanceId == element.InstanceId);
        Assert.True(Assert.IsType<StructureBreadcrumbElementSettings>(changed.Settings).ShowFilterBoxWhenEmpty);
    }
}
