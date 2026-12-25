// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Each location keeps at least one drop target. The status bar holds one compact row.</summary>
internal sealed record EditorBarLayouts(
    ImmutableArray<SurfaceLayout> Top,
    ImmutableArray<SurfaceLayout> Bottom,
    ImmutableArray<SurfaceLayout> BottomControl,
    ImmutableArray<SurfaceLayout> BottomControlRight,
    ImmutableArray<StatusBarLayout> StatusBar)
{
    internal static readonly ImmutableArray<EditorBarSurface> Locations =
        ImmutableArray.Create(EditorBarSurface.Top, EditorBarSurface.Bottom, EditorBarSurface.BottomControl, EditorBarSurface.BottomControlRight, EditorBarSurface.StatusBar);

    internal IEnumerable<SurfaceLayout> AllRows => Locations.SelectMany(location => this.GetRows(location));

    internal IEnumerable<LayoutRowKey> RowKeys =>
        Locations.SelectMany(location => this.GetRows(location).Select(row => new LayoutRowKey(location, row.Id)));

    internal bool HasFunctionalElements => this.AllRows.Any(row => row.HasFunctionalElements);

    internal bool HasTrailingOptions => this.AllRows.Any(EndsWithOptions);

    internal bool HasRequiredOptionsAccess => !this.HasFunctionalElements || this.HasTrailingOptions;

    internal IEnumerable<LayoutElement> AllElements => this.AllRows.SelectMany(row => row.Elements);

    internal bool HasTrailingOptionsOutside(LayoutRowKey key) =>
        this.AllRows.Any(row => row.Id != key.Id && EndsWithOptions(row));

    internal ImmutableArray<SurfaceLayout> GetRows(EditorBarSurface location) => location switch
    {
        EditorBarSurface.Top => this.Top,
        EditorBarSurface.Bottom => this.Bottom,
        EditorBarSurface.BottomControl => this.BottomControl,
        EditorBarSurface.BottomControlRight => this.BottomControlRight,
        EditorBarSurface.StatusBar => ImmutableArray<SurfaceLayout>.CastUp(this.StatusBar),
        _ => throw new ArgumentOutOfRangeException(nameof(location)),
    };

    internal EditorBarLayouts WithRows(EditorBarSurface location, ImmutableArray<SurfaceLayout> rows) => location switch
    {
        EditorBarSurface.Top => this with { Top = rows },
        EditorBarSurface.Bottom => this with { Bottom = rows },
        EditorBarSurface.BottomControl => this with { BottomControl = rows },
        EditorBarSurface.BottomControlRight => this with { BottomControlRight = rows },
        EditorBarSurface.StatusBar => this with { StatusBar = rows.Cast<StatusBarLayout>().ToImmutableArray() },
        _ => throw new ArgumentOutOfRangeException(nameof(location)),
    };

    internal int IndexOf(LayoutRowKey key)
    {
        var rows = this.GetRows(key.Surface);
        for (var index = 0; index < rows.Length; index++)
        {
            if (rows[index].Id == key.Id)
            {
                return index;
            }
        }

        return -1;
    }

    internal SurfaceLayout? FindRow(LayoutRowKey key)
    {
        var index = this.IndexOf(key);
        return index < 0 ? null : this.GetRows(key.Surface)[index];
    }

    internal SurfaceLayout GetRow(LayoutRowKey key) =>
        this.FindRow(key) ?? throw new InvalidOperationException("The selected row no longer exists.");

    internal EditorBarLayouts WithRow(LayoutRowKey key, SurfaceLayout row)
    {
        var rows = this.GetRows(key.Surface);
        var index = this.IndexOf(key);
        if (index < 0 || row.Id != key.Id)
        {
            throw new InvalidOperationException("The selected row changed before this edit could be applied.");
        }

        return this.WithRows(key.Surface, rows.SetItem(index, row));
    }

    internal EditorBarLayouts MoveContents(LayoutRowKey from, LayoutRowKey to)
    {
        var source = this.GetRow(from);
        var target = this.GetRow(to);
        if (!source.HasElements || target.HasElements)
        {
            throw new InvalidOperationException("Move a populated row into an empty row.");
        }

        return this.WithRow(from, source with { Elements = ImmutableArray<LayoutElement>.Empty })
            .WithRow(to, target with { Elements = source.Elements });
    }

    private static bool EndsWithOptions(SurfaceLayout row) =>
        !row.Elements.IsDefaultOrEmpty && row.Elements[row.Elements.Length - 1]?.ElementId == BuiltInElementIds.Options;
}
