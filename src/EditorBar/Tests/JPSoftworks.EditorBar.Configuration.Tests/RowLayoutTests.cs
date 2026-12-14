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
        Assert.Equal(BuiltInElementIds.FlexibleSpace, Assert.Single(hidden.Elements).ElementId);
        var visible = new RowLayout(surface, machine with { DebugMode = true, ExternalEditorCommand = "notepad" });
        Assert.True(visible.IsDisplayed);
        Assert.Equal([surface.Elements[0], surface.Elements[1], surface.Elements[3]], visible.Elements.ToArray());
        Assert.Equal(4, surface.Elements.Length);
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
        Assert.Equal([true, false, false, false, false], overflow);
        Assert.Equal(95, layout.Measure(120, widths, 20, overflow));
        Assert.Equal([true, true, false, false, false], overflow);
        Assert.Equal(60, layout.Measure(75, widths, 20, overflow));
        Assert.Equal([true, true, false, true, false], overflow);
        Assert.Equal(20, layout.Measure(10, widths, 20, overflow));
        Assert.Equal([true, true, false, true, true], overflow);
        Assert.Equal(165, layout.Measure(165, widths, 20, overflow));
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
            Element(BuiltInElementIds.StructureBreadcrumbs),
            Element(BuiltInElementIds.FileLabel),
            Element(BuiltInElementIds.Options));
        var overflow = new bool[4];
        Assert.Equal(90, layout.Measure(100, [40, 0, 40, 40], 10, overflow));
        Assert.Equal([false, false, true, false], overflow);
    }

    private static LayoutElement Element(string id, LayoutOverflowBehavior behavior = LayoutOverflowBehavior.Automatic) =>
        new(id, id, id == BuiltInElementIds.FlexibleSpace ? LayoutOverflowBehavior.KeepVisible : behavior);

    private static RowLayout CreateRow(params LayoutElement[] elements) =>
        new(new SurfaceLayout("sample", DisplayStyle.Normal, [.. elements]), ConfigurationDefaults.CreateMachine());
}
