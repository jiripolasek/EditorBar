// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarFileAction_EditBranchMarksCommand)]
internal sealed class EditBranchMarksCommand()
    : BaseGitCommand<EditBranchMarksCommand>(GitActions.EditBranchMarksAsync)
{
}
