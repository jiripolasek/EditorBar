// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Permanent surface identities, not mutually exclusive positions.
/// </summary>
internal sealed record EditorBarLayouts(
    SurfaceLayout Top,
    SurfaceLayout Bottom,
    SurfaceLayout BottomControl)
{
    /// <summary>
    /// Gets a value indicating whether any row contains functionality that can create an Editor Bar.
    /// Structural elements such as Flexible space do not count.
    /// </summary>
    internal bool HasFunctionalElements =>
        this.Top.HasFunctionalElements ||
        this.Bottom.HasFunctionalElements ||
        this.BottomControl.HasFunctionalElements;

    /// <summary>
    /// Gets a value indicating whether at least one row ends with the Editor Bar options entry point.
    /// </summary>
    internal bool HasTrailingOptions =>
        EndsWithOptions(this.Top) ||
        EndsWithOptions(this.Bottom) ||
        EndsWithOptions(this.BottomControl);

    /// <summary>
    /// Gets a value indicating whether the layout keeps an options entry point whenever an Editor Bar is present.
    /// </summary>
    internal bool HasRequiredOptionsAccess => !this.HasFunctionalElements || this.HasTrailingOptions;

    internal bool HasTrailingOptionsOutside(EditorBarSurface surface) =>
        (surface != EditorBarSurface.Top && EndsWithOptions(this.Top)) ||
        (surface != EditorBarSurface.Bottom && EndsWithOptions(this.Bottom)) ||
        (surface != EditorBarSurface.BottomControl && EndsWithOptions(this.BottomControl));

    private static bool EndsWithOptions(SurfaceLayout surface)
    {
        if (surface.Elements.IsDefaultOrEmpty)
        {
            return false;
        }

        var last = surface.Elements[surface.Elements.Length - 1];
        return last != null && string.Equals(last.ElementId, BuiltInElementIds.Options, System.StringComparison.Ordinal);
    }
}
