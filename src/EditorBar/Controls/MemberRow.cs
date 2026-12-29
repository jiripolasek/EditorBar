// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

using System.Windows;
using System.Windows.Controls;

namespace JPSoftworks.EditorBar.Controls;

internal sealed class MemberRow : Grid
{
    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(constraint);
        if (this.MinHeight > 0)
        {
            // Solution Explorer rounds tall rows to whole DIPs even on high DPI displays.
            size.Height = Math.Round(size.Height);
        }

        return size;
    }
}
