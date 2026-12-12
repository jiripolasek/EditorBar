// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Resolves available elements once and measures their overflow as the editor resizes.</summary>
internal sealed class RowLayout
{
    private readonly int[] _overflowOrder;

    internal RowLayout(SurfaceLayout surface, MachineConfiguration machine)
    {
        this.Elements = surface.Elements.Where(element => element.ElementId switch
        {
            BuiltInElementIds.DebugInformation => machine.DebugMode,
            BuiltInElementIds.OpenExternalEditor => !string.IsNullOrWhiteSpace(machine.ExternalEditorCommand),
            _ => LayoutElementCatalog.Find(element.ElementId) != null,
        }).ToImmutableArray();

        this.SpacerIndex = -1;
        for (var index = 0; index < this.Elements.Length; index++)
        {
            if (this.Elements[index].ElementId == BuiltInElementIds.FlexibleSpace)
            {
                this.SpacerIndex = index;
                break;
            }
        }

        var center = this.SpacerIndex < 0 ? (this.Elements.Length - 1) / 2.0 : this.SpacerIndex;
        this._overflowOrder = Enumerable.Range(0, this.Elements.Length)
            .Where(i => i != this.SpacerIndex)
            .OrderBy(i => Priority(this.Elements[i].OverflowBehavior))
            .ThenBy(i => Math.Abs(i - center))
            .ToArray();
    }

    internal ImmutableArray<LayoutElement> Elements { get; }

    internal int SpacerIndex { get; }

    internal bool IsDisplayed => this._overflowOrder.Length != 0;

    internal double Measure(double availableWidth, double[] widths, double buttonWidth, bool[] overflow)
    {
        var width = 0d;
        foreach (var index in this._overflowOrder)
        {
            width += widths[index];
        }

        Array.Clear(overflow, 0, overflow.Length);
        if (width <= availableWidth)
        {
            return width;
        }

        width += buttonWidth;
        foreach (var index in this._overflowOrder)
        {
            if (width <= availableWidth)
            {
                break;
            }

            if (widths[index] > 0)
            {
                overflow[index] = true;
                width -= widths[index];
            }
        }

        return width;
    }

    private static int Priority(LayoutOverflowBehavior behavior) => behavior switch
    {
        LayoutOverflowBehavior.OverflowFirst => 0,
        LayoutOverflowBehavior.Automatic => 1,
        LayoutOverflowBehavior.KeepVisible => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(behavior)),
    };
}
