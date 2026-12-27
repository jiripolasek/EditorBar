// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Configuration;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.Commands;

[MenuId(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarSettingsMenu)]
internal sealed record SettingsMenuContext(
    IWpfTextView? CurrentTextView,
    EditorBarRow Row,
    Point? MenuLocation = null) : MenuContext
{
    public override Point? ScreenLocation => this.MenuLocation;

    public override async Task PrepareAsync()
    {
        this.SubmenuContext = await OutlineDialectMenu.CreateAsync(this.CurrentTextView);
    }
}
