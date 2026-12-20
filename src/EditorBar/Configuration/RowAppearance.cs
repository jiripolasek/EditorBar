// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

internal readonly record struct RowAppearance(
    VisualStyle Background,
    Color DarkBackground,
    Color LightBackground,
    bool ShowEdge,
    bool UseCustomEdgeColor,
    Color DarkEdge,
    Color LightEdge)
{
    internal static RowAppearance Default => new(
        VisualStyle.FullRowTransparent,
        Color.FromArgb(37, 37, 38),
        Color.FromArgb(245, 245, 245),
        ShowEdge: true,
        UseCustomEdgeColor: false,
        Color.FromArgb(70, 70, 70),
        Color.FromArgb(204, 204, 204));

    internal Color GetBackground(EditorColorMode mode) => mode == EditorColorMode.Light ? this.LightBackground : this.DarkBackground;

    internal Color GetEdge(EditorColorMode mode) => mode == EditorColorMode.Light ? this.LightEdge : this.DarkEdge;
}
