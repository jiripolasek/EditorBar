// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Controls;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.ShowDocumentOutlineCommand)]
[UsedImplicitly]
internal sealed class ShowDocumentOutlineCommand : BaseCommand<ShowDocumentOutlineCommand>
{
    protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
    {
        var pane = await this.Package.ShowToolWindowAsync(typeof(DocumentOutlineWindow), 0, true, this.Package.DisposalToken);
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        (pane as DocumentOutlineWindow)?.FocusFilter();
    }
}
