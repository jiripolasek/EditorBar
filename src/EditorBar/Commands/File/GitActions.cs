// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Windows;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace JPSoftworks.EditorBar.Commands;

internal static class GitActions
{
    internal static async Task ExecuteAsync(string filePath, Func<GitRepository, Task> action)
    {
        var repository = await GitRepository.FindAsync(filePath);
        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();
        if (repository == null)
        {
            await VS.StatusBar.ShowMessageAsync("No local Git repository found for this file.");
            return;
        }

        await action(repository);
    }

    internal static Task CopyGitBranchNameAsync(GitRepository repository) =>
        repository.BranchName is { } branch
            ? CopyAsync(branch, "Git branch name")
            : VS.StatusBar.ShowMessageAsync("Git HEAD is detached. There is no current branch.");

    internal static Task CopyGitRepositoryPathAsync(GitRepository repository) =>
        CopyAsync(repository.Root, "Git repository path");

    internal static Task CopyGitRelativePathAsync(GitRepository repository) =>
        CopyAsync(repository.RelativePath, "Repository-relative file path");

    internal static Task OpenGitRepositoryFolderAsync(GitRepository repository)
    {
        Launcher.OpenFolder(repository.Root);
        return Task.CompletedTask;
    }

    internal static Task OpenGitRepositoryTerminalAsync(GitRepository repository)
    {
        Launcher.OpenTerminal(repository.Root);
        return Task.CompletedTask;
    }

    internal static async Task ShowBranchAsync(string root, string? branch)
    {
        if (branch == null)
        {
            return;
        }

        try
        {
            await GitBranchNavigator.ShowAsync(root, branch);
        }
        catch (Exception ex)
        {
            await ex.LogAsync();
            await VS.StatusBar.ShowMessageAsync($"Could not show {branch} in the Git Repository window.");
        }
    }

    private static Task CopyAsync(string value, string description)
    {
        Clipboard.SetText(value, TextDataFormat.UnicodeText);
        return VS.StatusBar.ShowMessageAsync($"{description} copied to clipboard");
    }
}
