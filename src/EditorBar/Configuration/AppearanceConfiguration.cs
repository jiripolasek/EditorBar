// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

internal sealed record AppearanceConfiguration(
    DisplayStyle DisplayStyle,
    VisualStyle VisualStyle,
    EditorBarColorSet DarkColors,
    EditorBarColorSet LightColors);
