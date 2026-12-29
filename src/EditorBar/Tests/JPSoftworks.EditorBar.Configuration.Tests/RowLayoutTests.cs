// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class RowLayoutTests
{
    [Fact]
    public void RuntimeCapabilitiesDoNotMutateThePortableLayout()
    {
        var surface = new SurfaceLayout("sample", DisplayStyle.Normal,
        [
            Element(BuiltInElementIds.DebugInformation),
            Element(BuiltInElementIds.FlexibleSpace),
            Element("future"),
            Element(BuiltInElementIds.OpenExternalEditor),
        ]);
        var machine = ConfigurationDefaults.CreateMachine() with { ExternalEditorCommand = " " };
        var hidden = new RowLayout(surface, machine);
        Assert.False(hidden.IsDisplayed);
        Assert.Equal(BuiltInElementIds.FlexibleSpace, Assert.Single(hidden.Items).Element.ElementId);
        var visible = new RowLayout(surface, machine with { DebugMode = true, ExternalEditorCommand = "notepad" });
        Assert.True(visible.IsDisplayed);
        Assert.Equal([surface.Elements[0], surface.Elements[1], surface.Elements[3]], visible.Items.Select(item => item.Element));
        Assert.Equal(4, surface.Elements.Length);
    }

    [Fact]
    public void SeparatorsOnlyDivideVisibleGroupsAndNeverCauseOverflow()
    {
        var separator = Element(BuiltInElementIds.Separator, LayoutOverflowBehavior.KeepVisible);
        Assert.False(CreateRow(separator, Element(BuiltInElementIds.FlexibleSpace)).IsDisplayed);
        var layout = CreateRow(
            separator,
            Element(BuiltInElementIds.FileLabel),
            separator,
            Element(BuiltInElementIds.GitBranchLabel, LayoutOverflowBehavior.OverflowFirst),
            separator,
            Element(BuiltInElementIds.Options),
            separator);
        double[] widths = [1, 40, 1, 30, 1, 40, 1];
        var overflow = new bool[widths.Length];
        Assert.Equal(128, layout.Measure(200, widths, 10, overflow));
        Assert.Equal([0, 40, 9, 30, 9, 40, 0], widths);
        Assert.Equal(112, layout.Measure(112, widths, 10, overflow));
        Assert.Equal([0, 40, 1, 30, 1, 40, 0], widths);
        Assert.Equal(110, layout.Measure(110, widths, 10, overflow));
        Assert.DoesNotContain(true, overflow);
        Assert.Equal(99, layout.Measure(100, widths, 10, overflow));
        Assert.Equal([false, false, false, true, false, false, false], overflow);
        Assert.Equal(128, layout.Measure(200, widths, 10, overflow));
        widths[3] = 0;
        Assert.Equal(89, layout.Measure(200, widths, 10, overflow));
        Assert.DoesNotContain(true, overflow);
    }

    [Fact]
    public void OverflowReservesButtonSpaceAndRestoresElementsAsWidthGrows()
    {
        var layout = CreateRow(
            Element(BuiltInElementIds.FileLabel, LayoutOverflowBehavior.OverflowFirst),
            Element(BuiltInElementIds.LocationBreadcrumbs),
            Element(BuiltInElementIds.FlexibleSpace),
            Element(BuiltInElementIds.OpenTerminal),
            Element(BuiltInElementIds.Options, LayoutOverflowBehavior.KeepVisible));
        double[] widths = [30, 60, 500, 35, 40];
        var overflow = new bool[5];

        Assert.Equal(155, layout.Measure(160, widths, 20, overflow));
        Assert.True(layout.ShowSeparator);
        Assert.Equal([true, false, false, false, false], overflow);
        Assert.Equal(120, layout.Measure(120, widths, 20, overflow));
        Assert.Equal([true, false, false, true, false], overflow);
        Assert.Equal(60, layout.Measure(75, widths, 20, overflow));
        Assert.Equal([true, true, false, true, false], overflow);
        Assert.Equal(20, layout.Measure(10, widths, 20, overflow));
        Assert.Equal([true, true, false, true, true], overflow);
        Assert.Equal(165, layout.Measure(165, widths, 20, overflow));
        Assert.DoesNotContain(true, overflow);
    }

    [Fact]
    public void BreadcrumbsUseTheMiddleThenTheBeginningAndAlwaysKeepTheLeaf()
    {
        var trail = new BreadcrumbLayout([68.5, 134, 64.5, 152.5], 32);

        Assert.Equal(128, trail.MinimumWidth);
        Assert.Equal(new BreadcrumbFit(419.5, 0, 0), trail.Fit(419.5));
        Assert.Equal(new BreadcrumbFit(419, 1, 0, 1, 133.5), trail.Fit(419));
        Assert.Equal(new BreadcrumbFit(317.5, 1, 1), trail.Fit(320));
        Assert.Equal(new BreadcrumbFit(253, 1, 2), trail.Fit(253));
        Assert.Equal(new BreadcrumbFit(249, 0, 2), trail.Fit(252.5));
        Assert.Equal(new BreadcrumbFit(184.5, 0, 3), trail.Fit(184.5));
        Assert.Equal(new BreadcrumbFit(419.5, 0, 0), trail.Fit(double.PositiveInfinity));
    }

    [Fact]
    public void EllipsisMustSaveSpaceAndCannotReplaceTheFinalCrumb()
    {
        Assert.Equal(new BreadcrumbFit(0, 0, 0), new BreadcrumbLayout([], 32).Fit(0));
        Assert.Equal(new BreadcrumbFit(100, 0, 0, 0, 100), new BreadcrumbLayout([250], 32).Fit(100));
        Assert.Equal(new BreadcrumbFit(118, 0, 0, 1, 98), new BreadcrumbLayout([20, 100], 32).Fit(118));
        Assert.Equal(new BreadcrumbFit(132, 0, 1), new BreadcrumbLayout([40, 100], 32).Fit(132));
    }

    [Fact]
    public void MethodParametersGiveWayBeforeTheFileOrType()
    {
        var trail = new BreadcrumbLayout([45, 80, 90, 350], 32, [45, 80, 90, 95]);
        var full = trail.Fit(565);
        Assert.Equal(350, trail.GetWidth(3, full));

        var partial = trail.Fit(400);
        Assert.Equal(0, partial.HiddenCount);
        Assert.Equal(90, trail.GetWidth(2, partial));
        Assert.Equal(185, trail.GetWidth(3, partial));

        var compact = trail.Fit(310);
        Assert.Equal(0, compact.HiddenCount);
        Assert.Equal(-1, compact.TrimmedIndex);
        Assert.Equal(95, trail.GetWidth(3, compact));
        Assert.Equal(0, trail.CurrentOffset(310));

        var narrow = trail.Fit(185);
        Assert.True(narrow.IsHidden(1));
        Assert.False(narrow.IsHidden(3));
        Assert.Equal(95, trail.GetWidth(3, narrow));
        Assert.Equal(full, trail.Fit(trail.FullWidth));
    }

    [Fact]
    public void NestedMethodsRestoreTheInnermostParametersFirst()
    {
        var trail = new BreadcrumbLayout([90, 300, 180], 32, [90, 100, 80]);
        var partial = trail.Fit(400);
        Assert.Equal(0, partial.HiddenCount);
        Assert.Equal(130, trail.GetWidth(1, partial));
        Assert.Equal(180, trail.GetWidth(2, partial));
        Assert.Equal(200, trail.CurrentOffset(270));
        Assert.Equal(0, trail.CurrentOffset(570));
    }

    [Fact]
    public void LongSignaturesKeepTheirNameVisibleAndCanScrollInBothDirections()
    {
        var trail = new BreadcrumbLayout([60, 120, 800], 32);
        Assert.Equal(128, trail.MinimumWidth);
        Assert.Equal(new BreadcrumbFit(128, 0, 2, 2, 96), trail.Fit(128));
        Assert.Equal(new BreadcrumbFit(360, 0, 2, 2, 328), trail.Fit(360));
        Assert.Equal(148, trail.CurrentOffset(360));
        Assert.Equal(148, trail.CurrentOffset(832));
        Assert.Equal(80, trail.CurrentOffset(900));
        Assert.Equal(0, trail.CurrentOffset(980));
        Assert.Equal(0, new BreadcrumbLayout([800], 32).CurrentOffset(240));
        Assert.Equal(new BreadcrumbFit(980, 0, 0), trail.Fit(980));
    }

    [Fact]
    public void ScrollingUsesTheWholeViewportAndOnlyTheCompressedSpacerShowsADivider()
    {
        var layout = CreateRow(
            Element(BuiltInElementIds.LocationBreadcrumbs, LayoutOverflowBehavior.KeepVisible),
            Element(BuiltInElementIds.StructureBreadcrumbs),
            Element(BuiltInElementIds.FlexibleSpace),
            Element(BuiltInElementIds.OpenTerminal),
            Element(BuiltInElementIds.Options, LayoutOverflowBehavior.KeepVisible));
        double[] widths = [1200, 0, 32, 32];
        RowItemWidth?[] trails = [new BreadcrumbLayout([60, 140, 1000], 32).WidthRange, null, null, null];
        var overflow = new bool[4];
        Assert.Equal(641, layout.Measure(650, widths, 32, overflow, trails));
        Assert.Equal(577, widths[0]);
        Assert.DoesNotContain(true, overflow);
        Assert.True(layout.ShowSeparator);
        Assert.Equal(192, layout.Measure(200, widths, 32, overflow, trails));
        Assert.DoesNotContain(true, overflow);
        Assert.True(layout.ShowSeparator);
        Assert.Equal(1264, layout.Measure(1274, widths, 32, overflow, trails));
        Assert.False(layout.ShowSeparator);
        Assert.Equal(64, layout.Measure(120, widths, 32, overflow, trails));
        Assert.True(overflow[0]);
        Assert.False(layout.ShowSeparator);
    }

    [Fact]
    public void AdjacentBreadcrumbsUseOneEllipsisAndOverflowTogetherAfterAutomaticActions()
    {
        var location = Element(BuiltInElementIds.LocationBreadcrumbs, LayoutOverflowBehavior.KeepVisible);
        var structure = Element(BuiltInElementIds.StructureBreadcrumbs);
        var layout = CreateRow(
            location,
            structure,
            Element(BuiltInElementIds.FlexibleSpace),
            Element(BuiltInElementIds.LocateInSolutionExplorer),
            Element(BuiltInElementIds.OpenTerminal),
            Element(BuiltInElementIds.Options, LayoutOverflowBehavior.KeepVisible));
        Assert.Equal(5, layout.Items.Length);
        Assert.Equal(1, layout.SpacerIndex);
        var pair = layout.Items[0];
        Assert.Same(location, pair.Element);
        Assert.Same(structure, pair.Continuation);
        Assert.True(pair.Contains(location.ElementId));
        Assert.True(pair.Contains(structure.ElementId));

        var trail = new BreadcrumbLayout([60, 70, 50, 60, 50], 20);
        double[] widths = [290, 0, 32, 32, 32];
        RowItemWidth?[] trails = [trail.WidthRange, null, null, null, null];
        var overflow = new bool[5];
        Assert.Equal(166, layout.Measure(175, widths, 32, overflow, trails));
        Assert.Equal(new BreadcrumbFit(70, 0, 4), trail.Fit(widths[0]));
        Assert.DoesNotContain(true, overflow);
        Assert.Equal(156, layout.Measure(165, widths, 32, overflow, trails));
        Assert.Equal([false, false, true, true, false], overflow);
        Assert.Equal(64, layout.Measure(133, widths, 32, overflow, trails));
        Assert.Equal([true, false, true, true, false], overflow);
        Assert.Equal(386, layout.Measure(395, widths, 32, overflow, trails));
        Assert.DoesNotContain(true, overflow);
        Assert.Equal(290, widths[0]);
    }

    [Fact]
    public void LinkedTrailsUseTheFirstExplicitStyleAndIgnoreTemporaryActionVisibility()
    {
        var location = Element(BuiltInElementIds.LocationBreadcrumbs);
        var structure = Element(BuiltInElementIds.StructureBreadcrumbs);
        var tags = location with { Settings = ((BreadcrumbElementSettings)location.Settings) with { BreadcrumbStyle = BreadcrumbStyle.Tags } };
        var text = structure with { Settings = ((BreadcrumbElementSettings)structure.Settings) with { BreadcrumbStyle = BreadcrumbStyle.Text } };

        Assert.Equal(BreadcrumbStyle.Inherit, Assert.Single(CreateRow(location, structure).Items).TrailStyle);
        Assert.Equal(BreadcrumbStyle.Text, Assert.Single(CreateRow(location, text).Items).TrailStyle);
        Assert.Equal(BreadcrumbStyle.Tags, Assert.Single(CreateRow(tags, text).Items).TrailStyle);
        Assert.Equal(BreadcrumbStyle.Text, Assert.Single(CreateRow(text, tags).Items).TrailStyle);

        var row = new SurfaceLayout("sample", DisplayStyle.Normal, [tags, Element(BuiltInElementIds.DebugInformation), text]);
        var layout = new RowLayout(row, ConfigurationDefaults.CreateMachine() with { DebugMode = false });
        Assert.Equal([BreadcrumbStyle.Tags, BreadcrumbStyle.Text], layout.Items.Select(item => item.TrailStyle));
        Assert.All(layout.Items, item => Assert.Null(item.Continuation));
    }

    [Fact]
    public void JoiningPreservesLayoutOrderAndTheStrongerPriority()
    {
        var structure = Element(BuiltInElementIds.StructureBreadcrumbs, LayoutOverflowBehavior.OverflowFirst);
        var location = Element(BuiltInElementIds.LocationBreadcrumbs, LayoutOverflowBehavior.KeepVisible);
        var layout = CreateRow(structure, location, Element(BuiltInElementIds.OpenTerminal));
        var overflow = new bool[2];
        Assert.Equal(new RowItem(structure, location), layout.Items[0]);
        Assert.Equal(90, layout.Measure(95, [70, 32], 20, overflow));
        Assert.Equal([false, true], overflow);

        var separate = CreateRow(location, Element(BuiltInElementIds.OpenTerminal), structure);
        Assert.Equal(3, separate.Items.Length);
        Assert.All(separate.Items, item => Assert.Null(item.Continuation));
    }

    [Fact]
    public void SeparatedTrailsShareWidthAndExpandInPriorityOrder()
    {
        var layout = CreateRow(
            Element(BuiltInElementIds.LocationBreadcrumbs, LayoutOverflowBehavior.KeepVisible),
            Element(BuiltInElementIds.FlexibleSpace),
            Element(BuiltInElementIds.StructureBreadcrumbs),
            Element(BuiltInElementIds.OpenTerminal),
            Element(BuiltInElementIds.Options, LayoutOverflowBehavior.KeepVisible));
        double[] widths = [180, 0, 110, 32, 32];
        RowItemWidth?[] trails = [new BreadcrumbLayout([60, 70, 50], 20).WidthRange, null, new BreadcrumbLayout([60, 50], 20).WidthRange, null, null];
        var overflow = new bool[5];

        Assert.Equal(344, layout.Measure(353, widths, 32, overflow, trails));
        Assert.Equal([180, 0, 100, 32, 32], widths);
        Assert.DoesNotContain(true, overflow);
        Assert.Equal(204, layout.Measure(213, widths, 32, overflow, trails));
        Assert.Equal([70, 0, 70, 32, 32], widths);
        Assert.DoesNotContain(true, overflow);
        Assert.Equal(194, layout.Measure(203, widths, 32, overflow, trails));
        Assert.Equal([false, false, true, true, false], overflow);
        Assert.Equal(354, layout.Measure(363, widths, 32, overflow, trails));
        Assert.Equal([180, 0, 110, 32, 32], widths);
        Assert.DoesNotContain(true, overflow);
    }

    [Fact]
    public void AutomaticActionsOverflowBeforeTheCompactTrailAcrossTheSpacer()
    {
        var layout = CreateRow(
            Element(BuiltInElementIds.LocationBreadcrumbs),
            Element(BuiltInElementIds.StructureBreadcrumbs),
            Element(BuiltInElementIds.FlexibleSpace),
            Element(BuiltInElementIds.LocateInSolutionExplorer),
            Element(BuiltInElementIds.DebugInformation, LayoutOverflowBehavior.OverflowFirst),
            Element(BuiltInElementIds.OpenDefaultEditor),
            Element(BuiltInElementIds.OpenExternalEditor),
            Element(BuiltInElementIds.OpenContainingFolder),
            Element(BuiltInElementIds.OpenTerminal),
            Element(BuiltInElementIds.Options, LayoutOverflowBehavior.KeepVisible));
        double[] widths = [1200, 0, 32, 32, 32, 32, 32, 32, 32];
        RowItemWidth?[] trails = [new BreadcrumbLayout([60, 140, 1000], 32).WidthRange, null, null, null, null, null, null, null, null];
        var overflow = new bool[9];

        Assert.Equal(290, layout.Measure(299, widths, 32, overflow, trails));
        Assert.Equal(130, widths[0]);
        Assert.Equal([false, false, true, true, true, false, false, false, false], overflow);
    }

    [Fact]
    public void CustomLabelsUseAvailableWidthAndRespectOverflowPriority()
    {
        var layout = CreateRow(
            Element(BuiltInElementIds.CustomLabel, LayoutOverflowBehavior.KeepVisible),
            Element(BuiltInElementIds.CustomLabel),
            Element(BuiltInElementIds.Options, LayoutOverflowBehavior.KeepVisible));
        double[] widths = [540, 300, 32];
        RowItemWidth?[] ranges = [RowItemWidth.ForCustomLabel(540), RowItemWidth.ForCustomLabel(300), null];
        var overflow = new bool[3];

        Assert.Equal(872, layout.Measure(1000, widths, 24, overflow, ranges));
        Assert.Equal([540, 300, 32], widths);
        Assert.Equal(600, layout.Measure(600, widths, 24, overflow, ranges));
        Assert.Equal([472, 96, 32], widths);
        Assert.DoesNotContain(true, overflow);
        Assert.Equal(210, layout.Measure(210, widths, 24, overflow, ranges));
        Assert.Equal([false, true, false], overflow);
        Assert.Equal(154, widths[0]);
        Assert.Equal(872, layout.Measure(872, widths, 24, overflow, ranges));
        Assert.Equal([540, 300, 32], widths);
        Assert.DoesNotContain(true, overflow);
    }

    [Fact]
    public void CandidatesNearestTheSpacerLeaveBeforeOuterOnes()
    {
        var layout = CreateRow(
            Element(BuiltInElementIds.LocationBreadcrumbs),
            Element(BuiltInElementIds.FileLabel),
            Element(BuiltInElementIds.OpenTerminal),
            Element(BuiltInElementIds.FlexibleSpace));
        var overflow = new bool[4];
        Assert.Equal(90, layout.Measure(99, [40, 40, 20, 0], 10, overflow));
        Assert.Equal([false, false, true, false], overflow);
    }

    [Fact]
    public void WithoutASpacerOverflowStartsInTheMiddleAndSkipsEmptyControls()
    {
        var layout = CreateRow(
            Element(BuiltInElementIds.LocationBreadcrumbs),
            Element(BuiltInElementIds.OpenTerminal),
            Element(BuiltInElementIds.FileLabel),
            Element(BuiltInElementIds.Options));
        var overflow = new bool[4];
        Assert.Equal(90, layout.Measure(100, [40, 0, 40, 40], 10, overflow));
        Assert.Equal([false, false, true, false], overflow);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DisablingStructurePreservesLocationAndFileActionsInEitherOrder(bool locationFirst)
    {
        var location = Element(BuiltInElementIds.LocationBreadcrumbs);
        var structure = Element(BuiltInElementIds.StructureBreadcrumbs);
        var action = Element(BuiltInElementIds.OpenContainingFolder);
        var row = new SurfaceLayout("sample", DisplayStyle.Normal,
            [locationFirst ? location : structure, locationFirst ? structure : location, action]);
        var machine = ConfigurationDefaults.CreateMachine();
        var off = new RowLayout(row, machine, structureEnabled: false);
        Assert.Equal([new RowItem(location), new RowItem(action)], off.Items.ToArray());
        var on = new RowLayout(row, machine, structureEnabled: true);
        Assert.True(on.Items[0].Contains(BuiltInElementIds.StructureBreadcrumbs));
        Assert.True(on.Items[0].Contains(BuiltInElementIds.LocationBreadcrumbs));
        Assert.Equal(3, row.Elements.Length);
    }

    [Fact]
    public void HideEmptyRowsAndKeepTheCommandThatOpensTheDisabledOutline()
    {
        var machine = ConfigurationDefaults.CreateMachine();
        var row = new SurfaceLayout("sample", DisplayStyle.Normal,
            [Element(BuiltInElementIds.StructureBreadcrumbs), Element(BuiltInElementIds.LocateInOutline), Element(BuiltInElementIds.OutlineDialect)]);
        Assert.False(new RowLayout(row, machine, structureEnabled: false).IsDisplayed);
        var show = Element(BuiltInElementIds.ShowDocumentOutline);
        var withCommand = row with { Elements = row.Elements.Add(show) };
        var disabled = new RowLayout(withCommand, machine, structureEnabled: false);
        Assert.Equal(new RowItem(show), Assert.Single(disabled.Items));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DefaultTopRowOffersTheOutlineButtonRegardlessOfLanguageSettings(bool structureEnabled)
    {
        var top = ConfigurationDefaults.CreatePortable().Profiles.Single().Layouts.Top.Single();
        var layout = new RowLayout(top, ConfigurationDefaults.CreateMachine(), structureEnabled);

        var button = Assert.Single(layout.Items, item => item.Contains(BuiltInElementIds.ShowDocumentOutline));
        Assert.Equal(layout.SpacerIndex + 1, layout.Items.IndexOf(button));
    }

    [Fact]
    public void EnablingStructureDoesNotAddBreadcrumbsToALayoutWithoutThem()
    {
        var row = new SurfaceLayout("outline", DisplayStyle.Normal,
            [Element(BuiltInElementIds.LocationBreadcrumbs), Element(BuiltInElementIds.LocateInOutline), Element(BuiltInElementIds.OutlineDialect)]);
        var windowOnly = new RowLayout(row, ConfigurationDefaults.CreateMachine(), structureEnabled: true);
        Assert.Contains(windowOnly.Items, item => item.Contains(BuiltInElementIds.LocationBreadcrumbs));
        Assert.Contains(windowOnly.Items, item => item.Contains(BuiltInElementIds.LocateInOutline));
        Assert.Contains(windowOnly.Items, item => item.Contains(BuiltInElementIds.OutlineDialect));
        Assert.DoesNotContain(windowOnly.Items, item => item.Contains(BuiltInElementIds.StructureBreadcrumbs));
    }

    private static LayoutElement Element(string id, LayoutOverflowBehavior behavior = LayoutOverflowBehavior.Automatic) =>
        new(id, id, id == BuiltInElementIds.FlexibleSpace ? LayoutOverflowBehavior.KeepVisible : behavior);

    private static RowLayout CreateRow(params LayoutElement[] elements) =>
        new(new SurfaceLayout("sample", DisplayStyle.Normal, [.. elements]), ConfigurationDefaults.CreateMachine() with { DebugMode = true });
}
