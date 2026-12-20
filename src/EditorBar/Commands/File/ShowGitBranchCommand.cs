// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarFileAction_ShowGitBranchCommand)]
internal sealed class ShowGitBranchCommand()
    : BaseGitCommand<ShowGitBranchCommand>(repository => GitActions.ShowBranchAsync(repository.Root, repository.BranchName))
{
    protected override void BeforeQueryStatus(EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        base.BeforeQueryStatus(e);
        this.Command.Enabled = this.ActiveContext?.Repository?.BranchName != null;
    }
}
