// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections;
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Community.VisualStudio.Toolkit;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace JPSoftworks.EditorBar.Helpers.VisualStudio;

internal enum GitWorktreeAction
{
    OpenFile,
    Compare,
    CopyPath,
    OpenFolder,
    OpenTerminal,
    ShowBranch,
    Checkout,
    CherryPick,
    ViewHistory,
    OpenCurrent,
    OpenNew,
    Delete,
}

internal static class GitBranchNavigator
{
    internal static Task ShowAsync(string root, string branch) =>
        NavigateAsync(root, branch, null, GitWorktreeAction.ShowBranch);

    internal static Task ExecuteAsync(string root, GitRepository target, GitWorktreeAction action) =>
        NavigateAsync(root, target.BranchName, target, action);

    private static async Task NavigateAsync(string root, string? branch, GitRepository? target, GitWorktreeAction action)
    {
        if (!await VS.Commands.ExecuteAsync("View.GitRepositoryWindow"))
        {
            await VS.StatusBar.ShowMessageAsync("Git Repository is unavailable.");
            return;
        }

        var monitor = await VS.Services.GetMonitorSelectionAsync();
        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();
        var reason = "The branch list is unavailable.";
        for (var attempt = 0; attempt < 25; attempt++)
        {
            await Task.Delay(100);
            if (GetBranchTree(monitor) is not { } tree)
            {
                continue;
            }

            var selected = branch != null
                ? SelectBranch(tree, root, branch, out reason)
                : SelectDetached(tree, root, target!.Root, out reason);
            if (!selected)
            {
                continue;
            }

            if (target != null && !TryExecute(tree, target, action, out reason))
            {
                continue;
            }

            return;
        }

        await VS.StatusBar.ShowMessageAsync($"Could not complete the action for {target?.Root ?? branch}. {reason}");
    }

    private static bool TryExecute(ListBox tree, GitRepository target, GitWorktreeAction action, out string reason)
    {
        reason = "Check the selected worktree in Git Repository.";
        var model = tree.DataContext;
        if (model == null || tree.SelectedItems.Count != 1 || Read(model, "SelectedItem") != tree.SelectedItem)
        {
            return false;
        }

        var command = action switch
        {
            GitWorktreeAction.Checkout => "CheckoutBranchCommand",
            GitWorktreeAction.CherryPick => "CherryPickCommand",
            GitWorktreeAction.ViewHistory => "ViewHistoryCommand",
            GitWorktreeAction.OpenCurrent => "OpenWorktreeCurrentWindowCommand",
            GitWorktreeAction.OpenNew => "OpenWorktreeNewWindowCommand",
            GitWorktreeAction.Delete when !target.IsMain => "DeleteWorktreeCommand",
            _ => null,
        };
        if (command == null || Read(model, command) is not ICommand handler || !handler.CanExecute(null))
        {
            reason = "Visual Studio does not offer this command for the selection.";
            return false;
        }

        // Verify the exact path resolved by the VS command before acting on its selection.
        if (action != GitWorktreeAction.ViewHistory)
        {
            var resolve = model.GetType().GetMethod("GetWorktreeForSelectedNode", BindingFlags.Instance | BindingFlags.NonPublic);
            if (!MatchesWorktree(resolve?.Invoke(model, null), target.Root))
            {
                reason = "Visual Studio could not confirm the selected worktree path.";
                return false;
            }
        }

        handler.Execute(null);
        return true;
    }

    private static bool MatchesWorktree(object? worktree, string root) =>
        worktree != null && (Read(worktree, "WorktreePath") ?? Read(worktree, "Path")) is string path &&
        string.Equals(path.TrimEnd('\\', '/'), root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private static bool SelectDetached(ListBox tree, string root, string target, out string reason)
    {
        reason = "The detached worktree is not visible in Git Repository.";
        var repo = FindRepository(tree, root);
        if (repo == null || Read(repo, "Children") is not IEnumerable children)
        {
            return false;
        }

        Expand(repo);
        foreach (var item in children)
        {
            if (MatchesWorktree(Read(item, "Worktree"), target))
            {
                return Select(tree, item);
            }

            if (Read(item, "Category")?.ToString() == "DetachedWorktrees")
            {
                Expand(item);
                if (Read(item, "Children") is IEnumerable entries)
                {
                    var node = entries.Cast<object>().FirstOrDefault(entry => MatchesWorktree(Read(entry, "Worktree"), target));
                    return node != null && Select(tree, node);
                }
            }
        }

        return false;
    }

    private static ListBox? GetBranchTree(IVsMonitorSelection monitor)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        monitor.GetCurrentElementValue((uint)VSConstants.VSSELELEMID.SEID_WindowFrame, out var current);
        if (current is IVsWindowFrame frame)
        {
            frame.GetProperty((int)__VSFPROPID.VSFPROPID_DocView, out var view);
            if (view is ToolWindowPane { Content: DependencyObject content })
            {
                return Find<ListBox>(content, IsBranchList);
            }
        }

        return Keyboard.FocusedElement is Visual focused && PresentationSource.FromVisual(focused)?.RootVisual is { } visual
            ? Find<ListBox>(visual, IsBranchList) : null;

        static bool IsBranchList(ListBox tree) => tree.IsVisible &&
            (tree.Name == "branchesList" || AutomationProperties.GetAutomationId(tree) == "branchesList");
    }

    // VS exposes the window command but no branch argument. Match the tree's bound data.
    private static bool SelectBranch(ListBox tree, string root, string branch, out string reason)
    {
        reason = "The repository isn't in the branch tree.";
        var repo = FindRepository(tree, root);
        if (repo == null)
        {
            return false;
        }

        var node = repo;
        foreach (var segment in branch.Split('/'))
        {
            reason = "Check the branch filter and local branches.";
            if (Read(node, "Children") is not IEnumerable children)
            {
                return false;
            }

            var child = children.Cast<object>().FirstOrDefault(item => Read(item, "ItemText") as string == segment);
            if (child == null)
            {
                return false;
            }

            Expand(node);
            node = child;
        }

        var name = Read(node, "RefName") as string;
        if (name != branch && name != "refs/heads/" + branch)
        {
            reason = "The selected ref is not a local branch.";
            return false;
        }

        return Select(tree, node);
    }

    private static object? FindRepository(ListBox tree, string root) =>
        tree.Items.Cast<object>().FirstOrDefault(item =>
            Read(item, "Parent") == null && Read(item, "RepositoryPath") is string path &&
            string.Equals(path.TrimEnd('\\', '/'), root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase));

    private static void Expand(object node)
    {
        var expanded = TypeDescriptor.GetProperties(node)["IsExpanded"];
        if (expanded is { IsReadOnly: false } && expanded.GetValue(node) is false)
        {
            expanded.SetValue(node, true);
        }
    }

    private static bool Select(ListBox tree, object node)
    {
        if (!tree.Items.Contains(node))
        {
            return false;
        }

        tree.SelectedItem = node;
        tree.ScrollIntoView(node);
        return tree.SelectedItem == node;
    }

    private static object? Read(object item, string property) =>
        TypeDescriptor.GetProperties(item)[property]?.GetValue(item);

    private static T? Find<T>(DependencyObject root, Func<T, bool> predicate)
        where T : DependencyObject
    {
        if (root is T match && predicate(match))
        {
            return match;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is not UIElement { IsVisible: false } && Find(child, predicate) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
