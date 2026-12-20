// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Helpers;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.BrowseGitWorktreesCommand)]
[UsedImplicitly]
internal sealed class BrowseGitWorktreesCommand : BaseCommand<BrowseGitWorktreesCommand>
{
    protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
    {
        var document = (await VS.Documents.GetActiveDocumentViewAsync())?.FilePath;
        var repository = await GitRepository.FindWorkspaceAsync(document)
            ?? await GitRepository.FindWorkspaceAsync((await VS.Solutions.GetCurrentSolutionAsync())?.FullPath)
            ?? await GitRepository.FindWorkspaceAsync((await VS.Solutions.GetActiveProjectAsync())?.FullPath);
        if (repository == null)
        {
            await VS.MessageBox.ShowWarningAsync("Git Worktrees", "Open a file, project or solution in a local Git repository.");
            return;
        }

        await GitActions.ShowGitWorktreesAsync(repository);
    }
}
