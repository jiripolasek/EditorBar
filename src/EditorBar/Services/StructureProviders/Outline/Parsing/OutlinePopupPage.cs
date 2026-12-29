// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal sealed record OutlinePopupPage(OutlineNode Root, OutlineNode Target, OutlinePopupPage? Previous)
{
    internal const int MaxRows = 48;
    internal const int MaxSiblings = 20;

    internal static OutlinePopupPage? Create(OutlineNode root, int caret)
    {
        // Count the visual rows before creating any containers. Materialize earlier pages only on Back.
        OutlinePopupPage? previous = null;
        var start = root;
        var parent = root;
        int rows = 0;
        int depth = 0;
        foreach (var node in root.PathAt(caret))
        {
            var (width, levels) = Measure(parent, caret);
            if (rows + width > MaxRows || depth + levels > OutlineSearch.MaxTreeDepth)
            {
                previous = new OutlinePopupPage(start, parent, previous);
                start = parent;
                rows = depth = 0;
            }

            rows += width;
            depth += levels;
            parent = node;
        }

        // The active container can stay visible even when its children must start collapsed.
        if (previous == null && (parent == root || depth == OutlineSearch.MaxTreeDepth ||
                                 rows + Measure(parent, caret).Rows <= MaxRows))
        {
            return null;
        }

        return new OutlinePopupPage(start, parent, previous);
    }

    internal static int RangeSize(int count)
    {
        // Use powers of ten so array ranges have predictable boundaries.
        int size = 10;
        while (count > MaxSiblings * size)
        {
            size *= 10;
        }

        return size;
    }

    private static (int Rows, int Levels) Measure(OutlineNode parent, int caret)
    {
        int count = parent.Children.Count;
        if (count <= MaxSiblings)
        {
            return (count, 1);
        }

        int index = parent.FindChildIndex(caret);
        int rows = 0;
        int levels = 1;
        while (count > MaxSiblings)
        {
            int size = RangeSize(count);
            rows += (count + size - 1) / size;
            if (index < 0)
            {
                return (rows, levels);
            }

            count = Math.Min(size, count - ((index / size) * size));
            index %= size;
            levels++;
        }

        return (rows + count, levels);
    }
}
