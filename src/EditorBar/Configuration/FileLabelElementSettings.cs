// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Presentation and activation behavior owned by one File label element.
/// </summary>
internal sealed record FileLabelElementSettings(
    FileLabelDisplay Display,
    FileAction DoubleClickAction,
    FileAction ControlDoubleClickAction) : LayoutElementSettings;
