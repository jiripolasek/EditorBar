// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarFileAction_CopyGitRepositoryPathCommand)]
internal sealed class CopyGitRepositoryPathCommand()
    : BaseGitCommand<CopyGitRepositoryPathCommand>(GitActions.CopyGitRepositoryPathAsync)
{
}
