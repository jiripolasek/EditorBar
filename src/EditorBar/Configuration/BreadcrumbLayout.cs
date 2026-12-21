// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed class BreadcrumbLayout(double[] widths, double ellipsisWidth, double[]? compactWidths = null)
{
    private const double MinimumLeafWidth = 96;
    private const double MinimumContextWidth = 64;

    private readonly double[] _compactWidths = compactWidths ?? widths;
    private readonly double _compactWidth = (compactWidths ?? widths).Sum();

    internal double FullWidth { get; } = widths.Sum();

    private double LeafWidth => widths.Length == 0 ? 0 : this._compactWidths[widths.Length - 1];

    private double PrefixWidth => Math.Min(ellipsisWidth, this._compactWidth - this.LeafWidth);

    internal double MinimumWidth => this.PrefixWidth + Math.Min(MinimumLeafWidth, this.LeafWidth);

    internal RowItemWidth WidthRange => new(this.MinimumWidth, this.FullWidth);

    internal double GetWidth(int index, BreadcrumbFit fit)
    {
        if (index == fit.TrimmedIndex)
        {
            return fit.TrimmedWidth;
        }

        if (fit.Width >= this.FullWidth || this._compactWidths[index] == widths[index])
        {
            return widths[index];
        }

        // Give any room left after fitting the entire trail to the innermost method first.
        var extra = fit.Width - this._compactWidth;
        for (var i = widths.Length - 1; i > index && extra > 0; i--)
        {
            extra -= widths[i] - this._compactWidths[i];
        }

        return Math.Min(widths[index], this._compactWidths[index] + Math.Max(0, extra));
    }

    internal double CurrentOffset(double viewport)
    {
        // Panning expands outer methods as well, so locate the leaf in the full trail.
        var leafStart = widths.Length == 0 ? 0 : this.FullWidth - widths[widths.Length - 1];
        return Math.Max(0, leafStart - Math.Max(this.PrefixWidth, viewport - this.LeafWidth));
    }

    internal BreadcrumbFit Fit(double availableWidth)
    {
        if (this._compactWidth <= availableWidth)
        {
            return new BreadcrumbFit(Math.Min(this.FullWidth, availableWidth), 0, 0);
        }

        if (this._compactWidth <= this.MinimumWidth)
        {
            return new BreadcrumbFit(this._compactWidth, 0, 0);
        }

        var compact = this.PrefixWidth + this.LeafWidth;
        if (availableWidth < compact)
        {
            var budget = Math.Max(this.MinimumWidth, availableWidth);
            var hidden = compact < this._compactWidth ? widths.Length - 1 : 0;
            return new BreadcrumbFit(budget, 0, hidden, widths.Length - 1, budget - this.PrefixWidth);
        }

        // Keep the root when possible, then fill from the current crumb backwards.
        var start = widths.Length >= 3 && this._compactWidths[0] + compact <= availableWidth ? 1 : 0;
        var width = compact + (start == 1 ? this._compactWidths[0] : 0);
        var end = widths.Length - 1;
        while (end > start + 1 && width + this._compactWidths[end - 1] <= availableWidth)
        {
            width += this._compactWidths[--end];
        }

        // Use a substantial remainder for the nearest ancestor, keeping its icon and label.
        var remaining = availableWidth - width + (end == start + 1 ? ellipsisWidth : 0);
        if (remaining >= MinimumContextWidth)
        {
            return new BreadcrumbFit(availableWidth, start, end - start - 1, end - 1, remaining);
        }

        return new BreadcrumbFit(width, start, end - start);
    }
}

internal readonly record struct BreadcrumbFit(
    double Width, int HiddenStart, int HiddenCount, int TrimmedIndex = -1, double TrimmedWidth = 0)
{
    internal bool IsHidden(int index) => index >= this.HiddenStart && index < this.HiddenStart + this.HiddenCount;
}
