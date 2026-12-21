// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using JPSoftworks.EditorBar.Configuration;

namespace JPSoftworks.EditorBar.Controls;

internal sealed class EditorBarRowPanel : Panel
{
    private readonly RowLayout _layout;
    private readonly double[] _widths;
    private readonly RowItemWidth?[] _flexibleWidths;
    private readonly bool[] _overflow;
    private readonly List<BreadcrumbScrollBar> _scrollBars = [];
    private HwndSource? _mouseSource;
    private bool _fittingLabel;

    internal EditorBarRowPanel(RowLayout layout, Func<RowItem, FrameworkElement> createElement, Button more)
    {
        this._layout = layout;
        this._widths = new double[layout.Items.Length];
        this._flexibleWidths = new RowItemWidth?[layout.Items.Length];
        this._overflow = new bool[layout.Items.Length];
        foreach (var item in layout.Items)
        {
            var child = createElement(item);
            if (child is EditorBarBreadcrumbs crumbs)
            {
                crumbs.ScrollBar = new BreadcrumbScrollBar { DataContext = crumbs };
                this._scrollBars.Add(crumbs.ScrollBar);
            }

            this.Children.Add(child);
        }

        this.Children.Add(more);
        foreach (var overlay in this._scrollBars)
        {
            this.Children.Add(overlay);
        }

        this.Unloaded += (_, _) => this.DetachMouseSource();
    }

    internal IEnumerable<RowItem> OverflowItems =>
        this._layout.Items.Where((_, index) => this._overflow[index]);

    protected override void OnChildDesiredSizeChanged(UIElement child)
    {
        // Keep the natural width when measuring an ellipsized label for its slot.
        if (!this._fittingLabel)
        {
            base.OnChildDesiredSizeChanged(child);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var desired = new Size(double.PositiveInfinity, availableSize.Height);
        var height = 0d;
        var width = 0d;
        for (var index = 0; index <= this._widths.Length; index++)
        {
            var child = this.InternalChildren[index];
            child.Measure(desired);
            height = Math.Max(height, child.DesiredSize.Height);
            if (index < this._widths.Length)
            {
                this._flexibleWidths[index] = this._layout.Items[index].Element.ElementId == BuiltInElementIds.CustomLabel
                    ? RowItemWidth.ForCustomLabel(child.DesiredSize.Width)
                    : (child as EditorBarBreadcrumbs)?.Trail.WidthRange;
                this._widths[index] = this._flexibleWidths[index]?.Full ?? child.DesiredSize.Width;
                if (this._layout.Items[index].Element.ElementId != BuiltInElementIds.Separator)
                {
                    width += this._widths[index];
                }
            }
        }

        foreach (var overlay in this._scrollBars)
        {
            overlay.Measure(desired);
        }

        width += this._layout.MeasureSeparators(this._widths);
        return new Size(Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var more = this.InternalChildren[this._widths.Length];
        var used = this._layout.Measure(finalSize.Width, this._widths, more.DesiredSize.Width, this._overflow, this._flexibleWidths);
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

            if (this._layout.Items[index].Element.ElementId == BuiltInElementIds.Separator && this._widths[index] == 0)
            {
                child.Visibility = Visibility.Hidden;
                continue;
            }

            if (this._overflow[index])
            {
                hasOverflow = true;
                child.Visibility = Visibility.Hidden;
                if (child is EditorBarBreadcrumbs { ScrollBar: { } hiddenBar })
                {
                    hiddenBar.Visibility = Visibility.Hidden;
                    hiddenBar.FollowCurrent();
                }

                continue;
            }

            followsBreadcrumbs = child is EditorBarBreadcrumbs && this._widths[index] > 0;
            var width = index == this._layout.SpacerIndex ? Math.Max(0, finalSize.Width - used) : this._widths[index];
            child.Visibility = index != this._layout.SpacerIndex || this._layout.ShowSeparator
                ? Visibility.Visible
                : Visibility.Hidden;
            var slot = new Rect(x, 0, width, finalSize.Height);
            if (child is EditorBarBreadcrumbs { ScrollBar: { } overlay } section)
            {
                overlay.ArrangeTrail(section, slot);
            }
            else
            {
                if (this._layout.Items[index].Element.ElementId == BuiltInElementIds.CustomLabel && width != child.DesiredSize.Width)
                {
                    this._fittingLabel = true;
                    try
                    {
                        child.Measure(slot.Size);
                    }
                    finally
                    {
                        this._fittingLabel = false;
                    }
                }

                child.Arrange(slot);
            }

            x += width;
        }

        more.Visibility = hasOverflow ? Visibility.Visible : Visibility.Hidden;
        if (hasOverflow)
        {
            more.Arrange(new Rect(x, 0, Math.Min(more.DesiredSize.Width, Math.Max(0, finalSize.Width - x)), finalSize.Height));
        }

        return finalSize;
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (!e.Handled)
        {
            e.Handled = this.TryScrollBreadcrumbs(e.GetPosition(this), e.Delta, Keyboard.Modifiers);
        }
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (this._scrollBars.Count > 0 && this._mouseSource == null)
        {
            this._mouseSource = PresentationSource.FromVisual(this) as HwndSource;
            this._mouseSource?.AddHook(this.OnHorizontalMouseWheel);
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        this.DetachMouseSource();
    }

    private void DetachMouseSource()
    {
        if (this._mouseSource is { IsDisposed: false } source)
        {
            source.RemoveHook(this.OnHorizontalMouseWheel);
        }

        this._mouseSource = null;
    }

    private IntPtr OnHorizontalMouseWheel(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmMouseHWheel = 0x020E;
        if (message == WmMouseHWheel && !handled && this.IsMouseOver)
        {
            // A positive horizontal wheel delta points right.
            var delta = unchecked((short)(wParam.ToInt64() >> 16));
            handled = this.TryScrollBreadcrumbs(Mouse.GetPosition(this), -delta, Keyboard.Modifiers);
        }

        return IntPtr.Zero;
    }

    private bool TryScrollBreadcrumbs(Point point, int wheelDelta, ModifierKeys modifiers)
    {
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift) || point.Y < 0 || point.Y >= this.ActualHeight)
        {
            return false;
        }

        foreach (var overlay in this._scrollBars)
        {
            if (overlay.Contains(point.X))
            {
                return overlay.Pan(-wheelDelta * overlay.SmallChange / Mouse.MouseWheelDeltaForOneLine);
            }
        }

        return false;
    }
}
