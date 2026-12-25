// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Windows;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Dialogs;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace JPSoftworks.EditorBar.Commands;

internal static class GitActions
{
    private static WorktreeViewSettings _unsavedView = WorktreeViewSettings.Default;

    internal static event EventHandler? BranchMarksChanged;

    internal static void OpenAgentChat(WorktreeChat chat)
    {
        if (!FeatureFlags.AgentIntegration)
        {
            return;
        }

        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(chat.Link) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            VS.MessageBox.ShowWarningAsync("Agent chat", $"Could not open this chat. Check that {chat.App} is installed and handles chat links.").FireAndForget();
        }
    }

    internal static async Task EditBranchMarksAsync(GitRepository repository)
    {
        var globalSaved = false;
        try
        {
            var solution = (await VS.Solutions.GetCurrentSolutionAsync())?.FullPath;
            var marks = SolutionBranchMarks.GetFilePath(solution) == null ? null
                : await Task.Run(() => SolutionBranchMarks.Load(solution!, repository.GetCommonDirectory()));
            var service = ConfigurationHost.IsReady ? ConfigurationHost.Service : await ConfigurationHost.GetRefreshedServiceAsync();
            await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();
            var original = service.Current.Configuration.Portable.GitBranch;
            var editor = marks == null
                ? new LabelStylesEditor(BuiltInElementIds.GitBranchLabel, original)
                : LabelStylesEditor.ForSolution(marks, Path.GetFileName(solution!), repository.Root, repository.BranchName, original);
            if (editor.ShowModal() != true)
            {
                return;
            }

            var settings = editor.Settings;
            var global = marks == null ? settings : editor.GlobalRules;
            async Task SaveGlobalAsync()
            {
                await service.UpdatePortableAsync(current => current.WithBranchRules(original, global));
                globalSaved = true;
            }

            if (!global.Rules.SequenceEqual(original.Rules))
            {
                await Task.Run(() => marks == null ? SaveGlobalAsync() : marks.SaveWithGlobalAsync(settings, SaveGlobalAsync));
            }
            else if (marks != null)
            {
                await Task.Run(() => marks.Save(settings));
            }

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            BranchMarksChanged?.Invoke(null, EventArgs.Empty);
            await VS.StatusBar.ShowMessageAsync("Git branch rules updated.");
        }
        catch (ConfigurationConflictException)
        {
            await VS.MessageBox.ShowWarningAsync(
                LabelStylesEditor.BranchRulesTitle,
                "Global branch rules changed while you were editing. Reopen the dialog to review the latest rules.");
        }
        catch (Exception ex)
        {
            await ex.LogAsync();
            await VS.MessageBox.ShowErrorAsync(
                LabelStylesEditor.BranchRulesTitle,
                globalSaved
                    ? "Global rules were saved, but solution rules could not be saved. Check the solution's .vs folder and reopen the dialog."
                    : "Could not read or save branch rules. Reopen the dialog to retry.");
        }
    }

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

    internal static async Task ShowGitWorktreesAsync(GitRepository repository)
    {
        var peers = await repository.GetOtherWorktreesAsync();
        SolutionWorktreeView? view = null;
        var settings = WorktreeViewSettings.Default;
        var sessionOnly = false;
        try
        {
            var solution = (await VS.Solutions.GetCurrentSolutionAsync())?.FullPath;
            view = await Task.Run(() => SolutionWorktreeView.Load(solution));
            sessionOnly = view == null;
            settings = view?.Settings ?? _unsavedView;
        }
        catch (Exception ex)
        {
            await ex.LogAsync();
            await VS.StatusBar.ShowMessageAsync("Could not read the worktree view. Using defaults for this dialog.");
        }

        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();
        var picker = new GitWorktreePicker(repository, peers, settings);
        var accepted = picker.ShowModal();
        var updated = picker.ViewSettings;
        if (sessionOnly)
        {
            _unsavedView = updated;
        }
        else if (view != null && updated != settings)
        {
            try
            {
                await Task.Run(() => view.Save(updated));
            }
            catch (Exception ex)
            {
                await ex.LogAsync();
                await VS.StatusBar.ShowMessageAsync("Could not save the worktree view in the solution's .vs folder.");
            }

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        }

        if (accepted != true || picker.Target is not { } target)
        {
            return;
        }

        switch (picker.Action)
        {
            case GitWorktreeAction.ShowBranch:
                // A linked worktree's branch is also available in the active checkout.
                await ShowBranchAsync(repository.Root, target.BranchName);
                break;
            case GitWorktreeAction.OpenFile:
                await VS.Documents.OpenAsync(target.FilePath);
                break;
            case GitWorktreeAction.Compare:
                var diff = await VS.GetRequiredServiceAsync<SVsDifferenceService, IVsDifferenceService>();
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                diff.OpenComparisonWindow2(
                    target.FilePath,
                    repository.FilePath,
                    $"Compare {repository.RelativePath}",
                    target.FilePath + Environment.NewLine + repository.FilePath,
                    $"{target.Revision} - {target.Root}",
                    $"Current - {repository.Revision} - {repository.Root}",
                    null!,
                    null!,
                    (uint)__VSDIFFSERVICEOPTIONS.VSDIFFOPT_DetectBinaryFiles);
                break;
            case GitWorktreeAction.CopyPath:
                await CopyAsync(target.Root, "Git worktree path");
                break;
            case GitWorktreeAction.OpenFolder:
                await OpenGitRepositoryFolderAsync(target);
                break;
            case GitWorktreeAction.OpenTerminal:
                await OpenGitRepositoryTerminalAsync(target);
                break;
            default:
                try
                {
                    await GitBranchNavigator.ExecuteAsync(repository.Root, target, picker.Action);
                }
                catch (Exception ex)
                {
                    await ex.LogAsync();
                    await VS.MessageBox.ShowErrorAsync("Git Worktrees", $"Visual Studio could not complete the action for {target.Root}.");
                }

                break;
        }
    }

    private static Task CopyAsync(string value, string description)
    {
        Clipboard.SetText(value, TextDataFormat.UnicodeText);
        return VS.StatusBar.ShowMessageAsync($"{description} copied to clipboard");
    }
}
