// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Windows;
using System.Windows.Controls;
using JPSoftworks.EditorBar.Configuration;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Lays out a designer row as one ordered sequence while allowing its structural spacer to consume the remaining width.
/// </summary>
internal sealed class DesignerRowPanel : Panel
{
    private const double MinimumFlexibleSpaceWidth = 44;

    protected override Size MeasureOverride(Size availableSize)
    {
        UIElement? flexibleSpace = null;
        var fixedWidth = 0d;
        var desiredHeight = 0d;
        foreach (UIElement child in this.InternalChildren)
        {
            if (child is FrameworkElement { DataContext: LayoutElementSummary { ElementId: BuiltInElementIds.FlexibleSpace } })
            {
                flexibleSpace = child;
                continue;
            }

            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            fixedWidth += child.DesiredSize.Width;
            desiredHeight = Math.Max(desiredHeight, child.DesiredSize.Height);
        }

        if (flexibleSpace != null)
        {
            var flexibleWidth = double.IsInfinity(availableSize.Width)
                ? MinimumFlexibleSpaceWidth
                : Math.Max(MinimumFlexibleSpaceWidth, availableSize.Width - fixedWidth);
            flexibleSpace.Measure(new Size(flexibleWidth, availableSize.Height));
            fixedWidth += flexibleWidth;
            desiredHeight = Math.Max(desiredHeight, flexibleSpace.DesiredSize.Height);
        }

        return new Size(double.IsInfinity(availableSize.Width) ? fixedWidth : Math.Max(availableSize.Width, fixedWidth), desiredHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        UIElement? flexibleSpace = null;
        var fixedWidth = 0d;
        foreach (UIElement child in this.InternalChildren)
        {
            if (child is FrameworkElement { DataContext: LayoutElementSummary { ElementId: BuiltInElementIds.FlexibleSpace } })
            {
                flexibleSpace = child;
            }
            else
            {
                fixedWidth += child.DesiredSize.Width;
            }
        }

        var flexibleWidth = flexibleSpace == null
            ? 0
            : Math.Max(MinimumFlexibleSpaceWidth, finalSize.Width - fixedWidth);
        var x = 0d;
        foreach (UIElement child in this.InternalChildren)
        {
            var width = ReferenceEquals(child, flexibleSpace) ? flexibleWidth : child.DesiredSize.Width;
            child.Arrange(new Rect(x, 0, width, finalSize.Height));
            x += width;
        }

        return new Size(Math.Max(finalSize.Width, x), finalSize.Height);
    }
}
