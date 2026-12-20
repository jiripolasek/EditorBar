// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarFileAction_ShowGitWorktreesCommand)]
internal sealed class ShowGitWorktreesCommand()
    : BaseGitCommand<ShowGitWorktreesCommand>(GitActions.ShowGitWorktreesAsync)
{
}
