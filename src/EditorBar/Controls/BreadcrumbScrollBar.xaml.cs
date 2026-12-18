// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>Scrolls the full trail within the space reserved for its compact form.</summary>
internal partial class BreadcrumbScrollBar : ScrollBar
{
    private double _left;
    private double _currentOffset;

    internal BreadcrumbScrollBar()
    {
        this.InitializeComponent();
        this.Maximum = 0;
        this.ValueChanged += (_, _) => (this.Parent as EditorBarRowPanel)?.InvalidateArrange();
    }

    internal void FollowCurrent() => this.Value = this._currentOffset;

    internal bool Pan(double delta)
    {
        var previous = this.Value;
        var next = Math.Max(0, Math.Min(this.Maximum, previous + delta));

        // Stop once at the start of a long member before scrolling through its signature.
        this.Value = (previous < this._currentOffset && next > this._currentOffset) ||
            (previous > this._currentOffset && next < this._currentOffset) ? this._currentOffset : next;
        return previous != this.Value;
    }

    internal void Reveal(FrameworkElement target)
    {
        if (this.Value == this._currentOffset)
        {
            return;
        }

        var left = target.TranslatePoint(default, this).X;
        var right = left + target.ActualWidth;
        if (left < 0 || right > this.ViewportSize)
        {
            var delta = left < 0 || target.ActualWidth > this.ViewportSize ? left : right - this.ViewportSize;
            this.Value = Math.Max(0, Math.Min(this.Maximum, this.Value + delta));
        }
    }

    internal bool Contains(double x) => this.Visibility == Visibility.Visible && x >= this._left && x < this._left + this.ViewportSize;

    internal void ArrangeTrail(EditorBarBreadcrumbs trail, Rect slot)
    {
        var follow = this.Value == this._currentOffset;
        this._left = slot.Left;
        this.ViewportSize = slot.Width;
        this.LargeChange = slot.Width;
        this.Maximum = Math.Max(0, trail.Trail.FullWidth - slot.Width);
        this._currentOffset = trail.Trail.CurrentOffset(slot.Width);
        if (follow)
        {
            this.FollowCurrent();
        }

        this.Visibility = this.Maximum > 0 ? Visibility.Visible : Visibility.Hidden;
        if (this.Maximum > 0)
        {
            this.Arrange(new Rect(slot.Left, slot.Top, slot.Width, this.Height));
        }

        var panning = this.Value != this._currentOffset;
        trail.Clip = panning ? new RectangleGeometry(new Rect(this.Value, 0, slot.Width, slot.Height)) : null;
        trail.Arrange(panning ? new Rect(slot.Left - this.Value, slot.Top, trail.Trail.FullWidth, slot.Height) : slot);
    }
}
