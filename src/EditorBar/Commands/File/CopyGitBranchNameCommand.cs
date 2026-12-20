// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarFileAction_CopyGitBranchNameCommand)]
internal sealed class CopyGitBranchNameCommand()
    : BaseGitCommand<CopyGitBranchNameCommand>(GitActions.CopyGitBranchNameAsync)
{
    protected override void BeforeQueryStatus(EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        base.BeforeQueryStatus(e);
        var branch = this.ActiveContext?.Repository?.BranchName;
        this.Command.Enabled = branch != null;
        if (branch is { Length: > 60 })
        {
            branch = branch.Substring(0, 28) + "..." + branch.Substring(branch.Length - 28);
        }

        this.Command.Text = branch == null
            ? "Copy Branch Name (detached HEAD)"
            : $"Copy &Branch Name ({branch.Replace("&", "&&")})";
    }
}
