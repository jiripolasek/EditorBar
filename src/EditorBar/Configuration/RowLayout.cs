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
    private const double MinimumSpacerWidth = 9;
    private readonly bool _hasSeparators;
    private readonly int[] _overflowOrder;

    internal RowLayout(SurfaceLayout surface, MachineConfiguration machine)
        : this(surface, machine, showStructure: true, showOutline: true)
    {
    }

    internal RowLayout(SurfaceLayout surface, MachineConfiguration machine, bool showStructure, bool showOutline)
    {
        var elements = surface.Elements;
        var items = ImmutableArray.CreateBuilder<RowItem>(elements.Length);
        this.SpacerIndex = -1;
        for (var index = 0; index < elements.Length; index++)
        {
            var element = elements[index];
            if (!IsAvailable(element, machine, showStructure, showOutline))
            {
                continue;
            }

            if (element.ElementId == BuiltInElementIds.FlexibleSpace)
            {
                this.SpacerIndex = items.Count;
            }
            else if (element.ElementId == BuiltInElementIds.Separator)
            {
                this._hasSeparators = true;
            }

            // A hidden action between two segments must not link their styles.
            var item = !showStructure && element.ElementId == BuiltInElementIds.LocationBreadcrumbs
                ? new RowItem(element)
                : RowItem.At(elements, index);
            items.Add(item);
            if (item.Continuation != null)
            {
                index++;
            }
        }

        this.Items = items.ToImmutable();
        var center = this.SpacerIndex < 0 ? (this.Items.Length - 1) / 2.0 : this.SpacerIndex;
        this._overflowOrder = Enumerable.Range(0, this.Items.Length)
            .Where(i => !LayoutElementCatalog.IsStructural(this.Items[i].Element.ElementId))
            .OrderBy(i => this.Items[i].OverflowPriority)
            .ThenBy(i => Math.Abs(i - center))
            .ToArray();
    }

    internal ImmutableArray<RowItem> Items { get; }

    internal int SpacerIndex { get; }

    internal bool ShowSeparator { get; private set; }

    internal bool IsDisplayed => this._overflowOrder.Length != 0;

    private static bool IsAvailable(
        LayoutElement element, MachineConfiguration machine, bool showStructure, bool showOutline) => element.ElementId switch
    {
        BuiltInElementIds.DebugInformation => machine.DebugMode,
        BuiltInElementIds.OpenExternalEditor => !string.IsNullOrWhiteSpace(machine.ExternalEditorCommand),
        BuiltInElementIds.StructureBreadcrumbs => showStructure,
        BuiltInElementIds.LocateInOutline => showOutline,
        BuiltInElementIds.OutlineDialect => showStructure || showOutline,
        _ => LayoutElementCatalog.Find(element.ElementId) != null,
    };

    internal double Measure(
        double availableWidth,
        double[] widths,
        double buttonWidth,
        bool[] overflow,
        RowItemWidth?[]? flexibleWidths = null)
    {
        var width = 0d;
        foreach (var index in this._overflowOrder)
        {
            if (flexibleWidths?[index] is { } range)
            {
                widths[index] = range.Minimum;
            }

            width += widths[index];
        }

        Array.Clear(overflow, 0, overflow.Length);
        if (width > availableWidth)
        {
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
        }

        // Dividers alone should never send an item into More.
        width += this.MeasureSeparators(widths, overflow, availableWidth - width);

        var spacer = this.HasItemsAroundSpacer(widths, overflow)
            ? Math.Min(MinimumSpacerWidth, Math.Max(0, availableWidth - width))
            : 0;
        var budget = availableWidth - spacer;
        for (var i = this._overflowOrder.Length - 1; i >= 0 && width < budget; i--)
        {
            var index = this._overflowOrder[i];
            if (!overflow[index] && flexibleWidths?[index] is { } range)
            {
                var extra = Math.Min(range.Full - widths[index], budget - width);
                width += extra;
                widths[index] += extra;
            }
        }

        this.ShowSeparator = spacer >= 1 && width >= budget;
        return width;
    }

    internal double MeasureSeparators(double[] widths, bool[]? overflow = null, double remaining = double.PositiveInfinity)
    {
        if (!this._hasSeparators)
        {
            return 0;
        }

        var count = 0;
        var hasContent = false;
        var pending = -1;
        for (var index = 0; index < this.Items.Length; index++)
        {
            if (index == this.SpacerIndex)
            {
                hasContent = false;
                pending = -1;
            }
            else if (this.Items[index].Element.ElementId == BuiltInElementIds.Separator)
            {
                widths[index] = 0;
                pending = index;
            }
            else if (overflow?[index] != true && widths[index] > 0)
            {
                if (hasContent && pending >= 0)
                {
                    widths[pending] = MinimumSpacerWidth;
                    count++;
                }

                hasContent = true;
                pending = -1;
            }
        }

        if (count == 0 || remaining >= count * MinimumSpacerWidth)
        {
            return count * MinimumSpacerWidth;
        }

        // Share the remaining space so the first divider cannot consume the others' slots.
        var slot = Math.Max(0, Math.Floor(remaining / count));
        for (var index = 0; index < this.Items.Length; index++)
        {
            if (this.Items[index].Element.ElementId == BuiltInElementIds.Separator && widths[index] > 0)
            {
                widths[index] = slot;
            }
        }

        return count * slot;
    }

    private bool HasItemsAroundSpacer(double[] widths, bool[] overflow)
    {
        if (this.SpacerIndex <= 0)
        {
            return false;
        }

        var before = false;
        var after = false;
        foreach (var index in this._overflowOrder)
        {
            if (!overflow[index] && widths[index] > 0)
            {
                before |= index < this.SpacerIndex;
                after |= index > this.SpacerIndex;
            }
        }

        return before && after;
    }
}

internal readonly record struct RowItemWidth(double Minimum, double Full)
{
    private const double MinimumLabelWidth = 96;

    internal static RowItemWidth ForCustomLabel(double width) => new(Math.Min(width, MinimumLabelWidth), width);
}

/// <summary>One rendered item, including both sources of a continuous breadcrumb trail.</summary>
internal readonly record struct RowItem(LayoutElement Element, LayoutElement? Continuation = null)
{
    internal int OverflowPriority => this.Continuation is { } next
        ? Math.Max(Priority(this.Element), Priority(next))
        : Priority(this.Element);

    internal bool Contains(string elementId) => this.Element.ElementId == elementId || this.Continuation?.ElementId == elementId;

    // Joining never mutates the saved choices. The first explicit style wins.
    internal BreadcrumbStyle TrailStyle =>
        this.Element.Settings is BreadcrumbElementSettings { BreadcrumbStyle: not BreadcrumbStyle.Inherit } first
            ? first.BreadcrumbStyle
            : (this.Continuation?.Settings as BreadcrumbElementSettings)?.BreadcrumbStyle ?? BreadcrumbStyle.Inherit;

    internal BreadcrumbStyle ResolveBreadcrumbStyle(AppearanceConfiguration appearance) =>
        this.TrailStyle == BreadcrumbStyle.Inherit ? appearance.DefaultBreadcrumbStyle : this.TrailStyle;

    internal static RowItem At(ImmutableArray<LayoutElement> elements, int index)
    {
        // Each breadcrumb kind occurs at most once per row.
        var element = elements[index];
        if (IsLinkedToPrevious(elements, index))
        {
            return new RowItem(elements[index - 1], element);
        }

        return new RowItem(element, IsLinkedToPrevious(elements, index + 1) ? elements[index + 1] : null);
    }

    internal static bool IsLinkedToPrevious(ImmutableArray<LayoutElement> elements, int index) =>
        index > 0 && index < elements.Length && IsBreadcrumb(elements[index - 1]) && IsBreadcrumb(elements[index]);

    private static bool IsBreadcrumb(LayoutElement? element) =>
        element?.ElementId is BuiltInElementIds.LocationBreadcrumbs or BuiltInElementIds.StructureBreadcrumbs;

    private static int Priority(LayoutElement element) => element.OverflowBehavior switch
    {
        LayoutOverflowBehavior.OverflowFirst => 0,
        LayoutOverflowBehavior.Automatic => IsBreadcrumb(element) ? 2 : 1,
        LayoutOverflowBehavior.KeepVisible => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(element)),
    };
}
