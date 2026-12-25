// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.VisualStudio;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using WorktreeGroup = JPSoftworks.EditorBar.Configuration.Persistence.WorktreeViewSettings.GroupField;
using WorktreeSort = JPSoftworks.EditorBar.Configuration.Persistence.WorktreeViewSettings.SortField;

namespace JPSoftworks.EditorBar.Dialogs;

public partial class GitWorktreePicker : UserControl
{
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly DispatcherTimer? _activity;
    private ImmutableArray<string> _searchCollapsed = ImmutableArray<string>.Empty;
    private bool _selectFirstOnLoad = true;
    private CancellationTokenSource? _activityCheck;
    private GitWorktreeStatus[] _rows;
    private CancellationTokenSource? _check;
    private Dictionary<string, WorktreeChat[]> _chats = [];

    internal GitWorktreePicker(GitRepository current, IReadOnlyList<GitRepository> peers, WorktreeViewSettings settings)
    {
        this.ViewSettings = settings;
        this._rows = [new GitWorktreeStatus(current) { IsCurrent = true }, .. peers.Select(item => new GitWorktreeStatus(item))];
        this.InitializeComponent();
        var sorts = new List<SortOption>
        {
            new(WorktreeSort.Default, "Default"),
            new(WorktreeSort.Branch, "Branch", row => row.Repository.BranchName),
            new(WorktreeSort.Path, "Path", row => row.Repository.Root),
        };
        var groups = new List<GroupOption> { new(WorktreeGroup.None, "None") };
        if (FeatureFlags.AgentIntegration)
        {
            this.FilterHint.Text = "Filter by branch, path, chat title, agent, activity or PR";
            this.SortBy.ToolTip = "Sort worktrees within each group. Last activity uses the displayed chat's update time.";
            this._activity = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            this._activity.Tick += (_, _) => this.RefreshActivityAsync().FireAndForget();
            sorts.Add(new(WorktreeSort.ChatTitle, "Chat title", row => row.DisplayedChat?.Title));
            sorts.Add(new(WorktreeSort.LastActivity, "Last activity", row => row.DisplayedChat?.Updated, descending: true));
            sorts.Add(new(WorktreeSort.Agent, "Agent", row => row.DisplayedChat?.Name));
            groups.Add(new(WorktreeGroup.Agent, "Agent", row => row.DisplayedChat is { } chat ? (0, chat.App, chat.Name) : (1, "No chat", "None")));
            groups.Add(new(WorktreeGroup.Activity, "Activity", row => row.DisplayedChat switch
            {
                { State: WorktreeChat.Activity.Waiting } chat => (0, chat.StatusText, chat.State.ToString()),
                { State: WorktreeChat.Activity.Working } chat => (1, chat.StatusText, chat.State.ToString()),
                { } chat => (2, chat.StatusText, chat.State.ToString()),
                null => (3, "No chat", "None"),
            }));
        }
        else
        {
            this.Actions.Items.Remove(this.OpenChatItem);
            this.Actions.Items.Remove(this.OtherChatsItem);
        }

        sorts.Add(new(WorktreeSort.PullRequestNumber, "PR number", row => row.PullRequest?.Number, descending: true));
        groups.Add(new(WorktreeGroup.PullRequestStatus, "PR status", row => row.IsDetached ? (2, "Detached HEAD", "Detached")
            : row.PullRequest is { } pr ? (0, pr.State.ToString(), pr.State.ToString()) : (1, "No linked PR", "None")));
        groups.Add(new(WorktreeGroup.WorktreeType, "Worktree type", row => row.IsDetached ? (2, "Detached HEAD", "Detached")
            : row.Repository.IsMain ? (0, "Main worktree", "Main") : (1, "Linked branch", "Linked")));
        this.SortBy.ItemsSource = sorts;
        this.GroupBy.ItemsSource = groups;
        this.SortBy.SelectedItem = sorts.Find(option => option.Id == settings.Sort) ?? sorts[0];
        this.GroupBy.SelectedItem = groups.Find(option => option.Id == settings.Group) ?? groups[0];
        this.UpdateDirection();

        // Keep unavailable preferences until the user changes that field.
        this.SortBy.SelectionChanged += (_, _) => this.SetSort(this.Sort.Descending);
        this.GroupBy.SelectionChanged += (_, _) =>
        {
            this.ViewSettings = this.ViewSettings with { Group = this.Group.Id };
            this.ApplyFilter(this.Selection);
        };
        this._refresh.Tick += (_, _) => this.CheckStatusAsync(false).FireAndForget();
        this.Loaded += (_, _) => this.CheckStatusAsync(false, initial: true).FireAndForget();
        this.Unloaded += (_, _) =>
        {
            this._refresh.Stop();
            this._activity?.Stop();
            this._activityCheck?.Cancel();
            this._check?.Cancel();
        };
        this.FileName.Text = current.RelativePath;
        this.FileName.ToolTip = current.FilePath;
        if (current.RelativePath.Length == 0)
        {
            this.HeaderIcon.Moniker = KnownMonikers.GitRepository;
            this.FileName.Text = System.IO.Path.GetFileName(current.Root);
            this.OpenFile.Visibility = this.Compare.Visibility = Visibility.Collapsed;
            this.OpenFileItem.Visibility = this.CompareItem.Visibility = this.FileSeparator.Visibility = Visibility.Collapsed;
            this.OpenFile.IsDefault = false;
            this.OpenWorktree.Visibility = Visibility.Visible;
            this.OpenWorktree.IsDefault = true;
        }

        this.ApplyStatusFilter();
    }

    internal GitWorktreeAction Action { get; private set; }

    internal GitRepository? Target { get; private set; }

    internal WorktreeViewSettings ViewSettings { get; private set; }

    internal bool? ShowModal()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var dialog = new ThemedDialogWindow
        {
            Title = "Git Worktrees",
            Width = 800,
            Height = 600,
            MinWidth = 560,
            MinHeight = 430,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = this,
        };
        dialog.Loaded += (_, _) => this.Filter.Focus();
        return dialog.ShowModal();
    }

    private void Filter_OnTextChanged(object sender, TextChangedEventArgs e)
    {
        // Reveal matching rows without changing the saved layout.
        this._searchCollapsed = ImmutableArray<string>.Empty;
        this.ApplyFilter();
    }

    private ImmutableArray<string> CollapsedGroups => this.Filter.Text.Trim().Length == 0 ? this.ViewSettings.CollapsedGroups : this._searchCollapsed;

    private GitRepository Current => this._rows[0].Repository;

    private GitRepository? Selection => (this.Worktrees.SelectedItem as GitWorktreeStatus)?.Repository;

    private SortOption Sort => (SortOption)this.SortBy.SelectedItem;

    private GroupOption Group => (GroupOption)this.GroupBy.SelectedItem;

    private void SortDirection_OnClick(object sender, RoutedEventArgs e) => this.SetSort(!this.ViewSettings.Descending);

    private void SetSort(bool descending)
    {
        this.ViewSettings = this.ViewSettings with { Sort = this.Sort.Id, Descending = descending };
        this.UpdateDirection();
        this.ApplyFilter(this.Selection);
    }

    private void UpdateDirection()
    {
        var descending = this.Sort.Key != null && this.ViewSettings.Descending;
        this.DirectionIcon.RenderTransform = new System.Windows.Media.RotateTransform(descending ? 180 : 0);
        this.SortDirection.IsEnabled = this.Sort.Key != null;
        this.SortDirection.Visibility = this.SortDirection.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        this.SortDirection.ToolTip = descending ? "Descending. Switch to ascending" : "Ascending. Switch to descending";
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.Alt)
        {
            return;
        }

        var action = e.SystemKey switch
        {
            Key.B => this.ShowBranch,
            Key.P => this.CopyPath,
            Key.D => this.Folder,
            Key.T => this.Terminal,
            _ => null,
        };
        if (e.SystemKey == Key.F)
        {
            e.Handled = this.Filter.Focus();
        }
        else if (action?.IsEnabled == true)
        {
            e.Handled = true;
            this.Action_OnClick(action, e);
        }
    }

    private void CheckStatus_OnClick(object sender, RoutedEventArgs e) => this.CheckStatusAsync(true).FireAndForget();

    private async Task CheckStatusAsync(bool forceRefresh, bool initial = false)
    {
        if (this._check != null)
        {
            return;
        }

        using var check = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        this._refresh.Stop();
        this._activity?.Stop();
        this._activityCheck?.Cancel();
        this._check = check;
        this.CheckStatus.IsEnabled = false;
        this.Progress.Visibility = Visibility.Visible;
        this.Summary.Text = "Checking Git history and pull requests...";
        try
        {
            GitRepository[] worktrees;
            if (initial)
            {
                worktrees = this._rows.Select(row => row.Repository).ToArray();
            }
            else
            {
                var current = await GitRepository.FindAsync(this.Current.FilePath);
                if (current == null || !string.Equals(current.GitDirectory, this.Current.GitDirectory, StringComparison.OrdinalIgnoreCase))
                {
                    this.ShowStatusWithoutResults("Repository changed. Reopen Worktrees to reload it.");
                    return;
                }

                worktrees = [current, .. await current.GetOtherWorktreesAsync()];
            }

            if (FeatureFlags.AgentIntegration)
            {
                this._chats = await Task.Run(() => WorktreeChats.Find(worktrees, check.Token), check.Token);
            }

            check.Token.ThrowIfCancellationRequested();
            this.ShowStatus(worktrees.Select(item => new GitWorktreeStatus(item)).ToArray(), this.Summary.Text);
            this._activity?.Start();
            var report = await Task.Run(() => GitWorktreeStatus.CheckAsync(worktrees, forceRefresh, check.Token), check.Token);
            check.Token.ThrowIfCancellationRequested();
            this.ShowStatus(report.Rows, report.Summary);
        }
        catch (OperationCanceledException)
        {
            if (this.IsLoaded)
            {
                this.ShowStatusWithoutResults("Status check timed out. Use Refresh to try again.");
            }
        }
        catch (Exception ex)
        {
            this.ShowStatusWithoutResults("Could not check worktree status.");
            ex.Log();
        }
        finally
        {
            this._selectFirstOnLoad = false;
            this._check = null;
            this.Progress.Visibility = Visibility.Hidden;
            this.CheckStatus.IsEnabled = true;
            if (this.IsLoaded)
            {
                this._refresh.Start();
                this._activity?.Start();
            }
        }
    }

    private async Task RefreshActivityAsync()
    {
        if (this._activityCheck != null || this.Actions.IsOpen || !this.IsVisible)
        {
            return;
        }

        using var check = new CancellationTokenSource();
        this._activityCheck = check;
        try
        {
            var known = this._chats;
            var latest = await Task.Run(() => WorktreeChats.Refresh(known, check.Token), check.Token);
            if (check.IsCancellationRequested || this.Actions.IsOpen)
            {
                return;
            }

            this._chats = latest;
            var changed = false;
            foreach (var row in this._rows)
            {
                if (!latest.TryGetValue(row.Repository.Root, out var chats))
                {
                    continue;
                }

                if (row.Chats.Select(c => (c.Link, c.State, c.Updated)).SequenceEqual(chats.Select(c => (c.Link, c.State, c.Updated))))
                {
                    continue;
                }

                changed |= this.Sort.Id == WorktreeSort.LastActivity ||
                    !row.Chats.Select(c => (c.Link, c.State)).SequenceEqual(chats.Select(c => (c.Link, c.State)));
                row.Chats = chats;
            }

            if (changed && (this.Filter.Text.Trim().Length != 0 || this.Sort.Key != null || this.Group.Key != null))
            {
                this.ApplyStatusFilter();
            }
            else if (changed)
            {
                this.UpdateActions();
            }
        }
        catch (OperationCanceledException) when (check.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ex.Log();
        }
        finally
        {
            this._activityCheck = null;
        }
    }

    private void ShowStatusWithoutResults(string message)
    {
        this.ShowStatus(this._rows.Select(row => new GitWorktreeStatus(row.Repository)).ToArray(), message);
    }

    private void ShowStatus(GitWorktreeStatus[] rows, string summary)
    {
        foreach (var row in rows)
        {
            if (this._chats.TryGetValue(row.Repository.Root, out var chats))
            {
                row.Chats = chats;
            }
        }

        this.Summary.Text = summary;
        rows[0].IsCurrent = true;
        this._rows = rows;
        this.ApplyStatusFilter();
    }

    private void ApplyStatusFilter()
    {
        // Rebinding raises SelectionChanged even while the initial order is still settling.
        var selectFirst = this._selectFirstOnLoad && !this.Worktrees.IsKeyboardFocusWithin && !this.Actions.IsOpen;
        this.ApplyFilter(selectFirst ? null : this.Selection);
        this._selectFirstOnLoad = selectFirst;
    }

    private void PullRequest_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkContentElement { DataContext: GitWorktreeStatus { PullRequest: { } request } })
        {
            e.Handled = true;
            try
            {
                VsShellUtilities.OpenSystemBrowser(request.Url);
            }
            catch (Exception ex)
            {
                ex.Log();
            }
        }
    }

    private void ApplyFilter(GitRepository? selection = null)
    {
        var query = this.Filter.Text.Trim();
        var filtered = this._rows.Where(item => item.ApplyFilter(query));
        if (this.Sort.Key is { } sort)
        {
            // Keep missing values last in either direction.
            var ordered = filtered.OrderBy(row => sort(row) == null);
            filtered = this.ViewSettings.Descending ? ordered.ThenByDescending(sort) : ordered.ThenBy(sort);
        }

        // Stable ordering keeps the chosen sort within each group.
        var matches = (this.Group.Key is { } group ? filtered.OrderBy(group) : filtered).ToArray();
        if (this.Group.Key == null)
        {
            this.Worktrees.ItemsSource = matches;
        }
        else
        {
            var view = new ListCollectionView(matches);
            view.GroupDescriptions.Add(new WorktreeGroups(this, this.Group));
            this.Worktrees.ItemsSource = view;
        }

        var visible = this.VisibleRows();
        if (visible.Length != 0)
        {
            // Keep Enter useful for switching when the list is unfiltered.
            var fallback = query.Length == 0 ? visible.FirstOrDefault(row => !row.IsCurrent) ?? visible[0] : visible[0];
            this.Worktrees.SelectedItem = visible.FirstOrDefault(row =>
                string.Equals(row.Repository.Root, selection?.Root, StringComparison.OrdinalIgnoreCase)) ?? fallback;
            this.Worktrees.ScrollIntoView(this.Worktrees.SelectedItem);
        }
        else
        {
            this.Worktrees.SelectedItem = null;
        }

        this.Count.Text = query.Length != 0 ? $"{matches.Length} of {this._rows.Length}"
            : matches.Length == 1 ? "1 worktree" : $"{matches.Length} worktrees";
        this.EmptyMessage.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (this.Actions.IsOpen && (this.Selection?.GitDirectory != selection?.GitDirectory || this.Selection?.Revision != selection?.Revision))
        {
            this.Actions.IsOpen = false;
        }

        this.UpdateActions();
    }

    private GitWorktreeStatus[] VisibleRows()
    {
        return this.Worktrees.Items.Groups is { } groups
            ? groups.Cast<CollectionViewGroup>().Where(group => group.Name is GroupHeader { IsExpanded: true })
                .SelectMany(group => group.Items.Cast<GitWorktreeStatus>()).ToArray()
            : this.Worktrees.Items.Cast<GitWorktreeStatus>().ToArray();
    }

    private void SetExpanded(string key, bool expanded)
    {
        var collapsed = this.CollapsedGroups;
        if (collapsed.Contains(key) != expanded)
        {
            return;
        }

        collapsed = expanded ? collapsed.Remove(key) : collapsed.Add(key);
        if (this.Filter.Text.Trim().Length == 0)
        {
            this.ViewSettings = this.ViewSettings with { CollapsedGroups = collapsed };
        }
        else
        {
            this._searchCollapsed = collapsed;
        }

        var visible = this.VisibleRows();
        if (this.Worktrees.SelectedItem is not GitWorktreeStatus selected || !visible.Contains(selected))
        {
            this.Worktrees.SelectedItem = visible.FirstOrDefault();
        }
    }

    private void Filter_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Down or Key.Up) || this.VisibleRows() is not { Length: > 0 } visible)
        {
            return;
        }

        var next = Array.IndexOf(visible, this.Worktrees.SelectedItem) + (e.Key == Key.Down ? 1 : -1);
        this.Worktrees.SelectedItem = visible[Math.Max(0, Math.Min(next, visible.Length - 1))];
        this.Worktrees.ScrollIntoView(this.Worktrees.SelectedItem);
        e.Handled = true;
    }

    private void Worktrees_OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        this._selectFirstOnLoad = false;
        this.UpdateActions();
    }

    private void UpdateActions()
    {
        var row = this.Worktrees.SelectedItem as GitWorktreeStatus;
        var selected = row?.Repository;
        var other = row is { IsCurrent: false };
        this.Details.Text = row?.Description ?? string.Empty;
        this.OpenFileItem.IsEnabled = other && selected?.HasFile == true;
        this.CompareItem.IsEnabled = this.OpenFileItem.IsEnabled && this.Current.HasFile;
        this.CopyPathItem.IsEnabled = this.OpenFolderItem.IsEnabled = this.OpenTerminalItem.IsEnabled = selected != null;
        this.ShowBranchItem.IsEnabled = this.ViewHistoryItem.IsEnabled = selected?.BranchName != null;
        this.CheckoutItem.IsEnabled = this.CherryPickItem.IsEnabled = other && selected?.BranchName != null;
        this.More.IsEnabled = this.OpenNewItem.IsEnabled = selected != null;
        this.OpenCurrentItem.IsEnabled = other;
        ContextMenuService.SetIsEnabled(this.Worktrees, selected != null);
        this.DeleteItem.IsEnabled = other && selected is { IsMain: false };
        this.OpenChatItem.Visibility = row?.DisplayedChat == null ? Visibility.Collapsed : Visibility.Visible;
        this.SelectedAgent.DataContext = row?.DisplayedChat;
        this.OpenChatItem.Header = $"Open {row?.DisplayedChat?.Name} Chat";
        this.OtherChatsItem.Visibility = row?.MoreChats == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Worktrees_OnPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(this.Worktrees, source) is ListBoxItem item)
        {
            item.IsSelected = true;
        }
    }

    private void More_OnClick(object sender, RoutedEventArgs e)
    {
        this.Actions.PlacementTarget = this.More;
        this.Actions.Placement = PlacementMode.Top;
        this.Actions.IsOpen = true;
        this.Actions.Closed += this.Actions_OnClosed;
    }

    private void Actions_OnClosed(object sender, RoutedEventArgs e)
    {
        this.Actions.Closed -= this.Actions_OnClosed;
        this.Actions.ClearValue(ContextMenu.PlacementTargetProperty);
        this.Actions.ClearValue(ContextMenu.PlacementProperty);
    }

    private void GitAction_OnClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource == this.OpenChatItem && this.Worktrees.SelectedItem is GitWorktreeStatus { DisplayedChat: { } chat })
        {
            GitActions.OpenAgentChat(chat);
        }
        else if (e.OriginalSource == this.OtherChatsItem && this.Worktrees.SelectedItem is GitWorktreeStatus row)
        {
            this.ShowChats(this.More, row);
        }
        else if (e.OriginalSource is MenuItem item)
        {
            this.Choose(item);
        }
    }

    private void Chat_OnClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkContentElement { DataContext: GitWorktreeStatus { DisplayedChat: { } chat } })
        {
            GitActions.OpenAgentChat(chat);
        }
    }

    private void OtherChats_OnClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkContentElement { Parent: FrameworkElement anchor, DataContext: GitWorktreeStatus row })
        {
            this.ShowChats(anchor, row);
        }
    }

    private void ShowChats(FrameworkElement anchor, GitWorktreeStatus row)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom,
            Style = (Style)this.FindResource("ChatMenu"),
        };
        foreach (var chat in row.Chats)
        {
            var item = new MenuItem
            {
                Header = new TextBlock
                {
                    Text = $"{chat.Name}  -  {chat.DisplayTitle}",
                    MaxWidth = 340,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
                InputGestureText = $"{chat.StatusText}   {chat.Updated.LocalDateTime:g}",
                ToolTip = chat.Tooltip,
                Icon = new AgentIcon { DataContext = chat },
            };
            item.Click += (_, _) => GitActions.OpenAgentChat(chat);
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    private void Worktrees_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var primary = this.OpenWorktree.IsDefault ? this.OpenWorktree : this.OpenFile;
        if (e.ChangedButton == MouseButton.Left && primary.IsEnabled && e.OriginalSource is not FrameworkContentElement &&
            e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(this.Worktrees, source) is ListBoxItem { IsSelected: true })
        {
            this.Action_OnClick(primary, e);
        }
    }

    private void Action_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MenuItem item })
        {
            this.Choose(item);
        }
    }

    private void Choose(MenuItem item)
    {
        if (!item.IsEnabled || item.Tag is not GitWorktreeAction action || this.Selection is not { } target)
        {
            return;
        }

        this.Target = target;
        this.Action = action;
        Window.GetWindow(this)!.DialogResult = true;
    }

    private sealed class SortOption(WorktreeSort id, string label, Func<GitWorktreeStatus, IComparable?>? key = null, bool descending = false)
    {
        internal WorktreeSort Id { get; } = id;

        internal Func<GitWorktreeStatus, IComparable?>? Key { get; } = key;

        internal bool Descending { get; } = descending;

        public override string ToString() => label;
    }

    private sealed class GroupOption(WorktreeGroup id, string label, Func<GitWorktreeStatus, (int Rank, string Name, string Value)>? key = null)
    {
        internal WorktreeGroup Id { get; } = id;

        internal Func<GitWorktreeStatus, (int Rank, string Name, string Value)>? Key { get; } = key;

        public override string ToString() => label;
    }

    private sealed class WorktreeGroups(GitWorktreePicker owner, GroupOption option) : GroupDescription
    {
        public override object GroupNameFromItem(object item, int level, CultureInfo culture)
        {
            var group = option.Key!((GitWorktreeStatus)item);
            return new GroupHeader(owner, $"{option.Id}.{group.Value}", group.Name);
        }
    }

    private sealed record GroupHeader(GitWorktreePicker Owner, string Key, string Label)
    {
        public bool IsExpanded
        {
            get => !this.Owner.CollapsedGroups.Contains(this.Key);
            set => this.Owner.SetExpanded(this.Key, value);
        }

        public override string ToString() => this.Label;
    }
}
