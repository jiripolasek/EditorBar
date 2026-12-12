// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Services;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.PreviewV5OptionsCommand)]
[UsedImplicitly]
internal sealed class PreviewV5OptionsCommand : BaseCommand<PreviewV5OptionsCommand>
{
    protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => EditorBarOptionsService.ShowAsync(preview: true);
}
