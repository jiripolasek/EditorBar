// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record AppearanceConfiguration(
    VisualStyle VisualStyle,
    EditorBarColorSet DarkColors,
    EditorBarColorSet LightColors)
{
    internal EditorBarColorSet GetColorSet(EditorColorMode mode) =>
        mode == EditorColorMode.Light ? this.LightColors : this.DarkColors;
}
