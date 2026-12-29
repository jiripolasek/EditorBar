// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Worker;

internal readonly struct OutlineRow(int start, int end, int nameStart, int nameEnd, OutlineKind kind)
{
    public readonly int Start = start;
    public readonly int End = end;
    public readonly int NameStart = nameStart;
    public readonly int NameEnd = nameEnd;
    public readonly OutlineKind Kind = kind;

    public OutlineRow WithEnd(int position) => new(this.Start, position, this.NameStart, this.NameEnd, this.Kind);

    public OutlineRow Shift(int delta) => new(this.Start + delta, this.End + delta, this.NameStart + delta, this.NameEnd + delta, this.Kind);

    // Retain enclosing declarations and a small source window on either side of the target.
    public bool IsNear(int? position) =>
        position is not { } target || (this.Start <= target + 256 && this.End >= target - 256);

    public static void Write(BinaryWriter output, List<OutlineRow> rows, int truncatedAt, List<int>? ordinals = null)
    {
        output.Write(truncatedAt);
        output.Write(rows.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            output.Write((byte)row.Kind);
            output.Write(row.Start);
            output.Write(row.End);
            output.Write(row.NameStart);
            output.Write(row.NameEnd);
            if (ordinals != null && row.Kind == OutlineKind.ArrayItem)
            {
                output.Write(ordinals[i]);
            }
        }
    }
}
