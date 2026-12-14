// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Controls;
using JPSoftworks.EditorBar.Configuration;

namespace JPSoftworks.EditorBar.Controls;

internal sealed class EditorBarRowPanel : Panel
{
    private readonly RowLayout _layout;
    private readonly double[] _widths;
    private readonly bool[] _overflow;

    internal EditorBarRowPanel(RowLayout layout, Func<LayoutElement, FrameworkElement> createElement, Button more)
    {
        this._layout = layout;
        this._widths = new double[layout.Elements.Length];
        this._overflow = new bool[layout.Elements.Length];
        foreach (var element in layout.Elements)
        {
            this.Children.Add(createElement(element));
        }

        this.Children.Add(more);
    }

    internal IEnumerable<LayoutElement> OverflowElements =>
        this._layout.Elements.Where((_, index) => this._overflow[index]);

    internal bool IsOverflowed(string elementId) =>
        this.OverflowElements.Any(element => element.ElementId == elementId);

    protected override Size MeasureOverride(Size availableSize)
    {
        var desired = new Size(double.PositiveInfinity, availableSize.Height);
        var height = 0d;
        var width = 0d;
        for (var index = 0; index < this.InternalChildren.Count; index++)
        {
            var child = this.InternalChildren[index];
            child.Measure(desired);
            height = Math.Max(height, child.DesiredSize.Height);
            if (index < this._widths.Length)
            {
                this._widths[index] = child.DesiredSize.Width;
                width += this._widths[index];
            }
        }

        return new Size(Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var more = this.InternalChildren[this._widths.Length];
        var used = this._layout.Measure(finalSize.Width, this._widths, more.DesiredSize.Width, this._overflow);
        var x = 0d;
        var hasOverflow = false;
        var followsBreadcrumbs = false;
        for (var index = 0; index < this._widths.Length; index++)
        {
            var child = this.InternalChildren[index];
            if (child is EditorBarBreadcrumbs crumbs)
            {
                crumbs.IsContinuation = followsBreadcrumbs && !this._overflow[index] && this._widths[index] > 0;
            }

            if (this._overflow[index])
            {
                hasOverflow = true;
                child.Visibility = Visibility.Hidden;
                continue;
            }

            followsBreadcrumbs = child is EditorBarBreadcrumbs && this._widths[index] > 0;
            var width = index == this._layout.SpacerIndex ? Math.Max(0, finalSize.Width - used) : this._widths[index];
            child.Visibility = Visibility.Visible;
            child.Arrange(new Rect(x, 0, width, finalSize.Height));
            x += width;
        }

        more.Visibility = hasOverflow ? Visibility.Visible : Visibility.Hidden;
        if (hasOverflow)
        {
            more.Arrange(new Rect(x, 0, Math.Min(more.DesiredSize.Width, Math.Max(0, finalSize.Width - x)), finalSize.Height));
        }

        return finalSize;
    }
}
