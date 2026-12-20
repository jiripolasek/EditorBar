// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Presentation and activation behavior owned by one File label element.
/// </summary>
internal sealed record FileLabelElementSettings(
    FileLabelDisplay Display,
    FileAction DoubleClickAction,
    FileAction ControlDoubleClickAction) : LayoutElementSettings
{
    internal static string GetActionName(FileAction action) => action switch
    {
        FileAction.None => "Do nothing",
        FileAction.OpenContainingFolder => "Open containing folder",
        FileAction.OpenInTerminal => "Open in terminal",
        FileAction.OpenInExternalEditor => "Open in external editor",
        FileAction.OpenInDefaultEditor => "Open in default editor",
        FileAction.CopyRelativePath => "Copy relative path",
        FileAction.CopyAbsolutePath => "Copy full path",
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };
}
