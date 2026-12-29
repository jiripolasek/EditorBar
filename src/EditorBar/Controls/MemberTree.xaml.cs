// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.ComponentModel;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using JPSoftworks.EditorBar.Commands;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

public partial class MemberTree : UserControl
{
    private static readonly TimeSpan FilterThrottleDelay = TimeSpan.FromMilliseconds(350);
    private static readonly TimeSpan OutlineFilterDelay = TimeSpan.FromMilliseconds(150);

    private readonly bool _docked;
    private readonly MemberTree? _filterOwner;
    private readonly MemberListPreferences? _preferences;
    private readonly bool _defaultListResultsView;
    private IList<MemberTreeItemViewModel> _items;
    private OutlineNode? _currentSymbol;
    private RevealMode _revealMode;
    private Branch _branch;
    private Branch? _branchBeforeSearch;
    private CancellationTokenSource? _filterDebounceCancellationTokenSource;
    private EventHandler? _pendingSelectFirstItemHandler;
    private EventHandler? _pendingSelectSpecificTreeItemHandler;
    private int _filterRequestVersion;
    private bool? _manualListResultsView;
    private bool _showFilterBoxWhenEmpty;

    private enum RevealMode
    {
        Track,
        Expand,
        Focus,
    }

    private sealed record Branch(IList<MemberTreeItemViewModel> Items, MemberTreeItemViewModel? Parent = null, Branch? Previous = null);

    public event EventHandler? ItemInvoked;

    internal event EventHandler? LocationClosed;

    public MemberListPopup? PopupHost { get; set; }

    public object? SelectedItem => this.IsListResultsViewActive ? this.ResultsListBox.SelectedItem : this.TreeView.SelectedItem;

    internal bool ShowFilterBoxWhenEmpty => this._showFilterBoxWhenEmpty;

    internal double MemberRowMinHeight
    {
        get => (double)this.Resources[nameof(MemberRowMinHeight)];
        set => this.Resources[nameof(MemberRowMinHeight)] = value;
    }

    public MemberTree(IEnumerable<MemberTreeItemViewModel> items)
        : this(items, null)
    {
    }

    internal MemberTree(IEnumerable<MemberTreeItemViewModel> items, MemberListPreferences? preferences)
    {
        this.InitializeComponent();

        this._preferences = preferences;
        this._items = items is StructureTreeItems structure ? structure : items.ToList();
        this._showFilterBoxWhenEmpty = preferences?.Settings.ShowFilterBoxWhenEmpty == true;
        this._defaultListResultsView = preferences?.PreferList == true;
        this._branch = new Branch(this._items);
        this.SetResultsView(false);
        this.ShowNotice((this._items as StructureTreeItems)?.GetNotice());
        this.Unloaded += (_, _) => this._filterDebounceCancellationTokenSource?.Cancel();
        this.ApplyEmptyFilterVisibilityPreference();
        this.UpdatePlaceholders(this._items.Count > 0);
    }

    internal MemberTree()
        : this([])
    {
        this._docked = true;
        this.MemberRowMinHeight = 20;
        this.Resources["MemberRowInset"] = new Thickness(1, 0, 1, 0);
        this.Resources["TreeRowMargin"] = new Thickness(2, 0, 4, 0);
        this.Resources["PopupMemberItemPadding"] = new Thickness(8, 0, 8, 0);
        this.Resources["TreeIndent"] = new Thickness(13, 0, 0, 0);
        this.OutlineActions.SetBinding(VisibilityProperty, new Binding(nameof(this.FilterTextBox.Visibility)) { Source = this.FilterTextBox });
        this._showFilterBoxWhenEmpty = true;
        this.TreeView.MinWidth = this.ResultsListBox.MinWidth = 0;
        this.ApplyEmptyFilterVisibilityPreference();
        this.ItemInvoked += (_, _) =>
        {
            if (this.SelectedItem is MemberTreeItemViewModel item)
            {
                item.Command?.Execute(item.CommandParameter);
            }
        };
    }

    internal MemberTree(MemberTree filterOwner)
        : this()
    {
        this._filterOwner = filterOwner;
        this.MemberRowMinHeight = filterOwner.MemberRowMinHeight;
        this.CompactMoreOptionsButton.Visibility = Visibility.Collapsed;
        this.SetShowFilterBoxWhenEmpty(false);
    }

    internal void SetOutline(StructureTreeItems? items, string emptyMessage, bool resetFilter = false)
    {
        this._filterDebounceCancellationTokenSource?.Cancel();
        this.CancelPendingSelection();
        this._currentSymbol = null;
        this._items = items == null ? Array.Empty<MemberTreeItemViewModel>() : items;
        this._branch = new Branch(this._items);
        this._branchBeforeSearch = null;
        this.EmptyPlaceholder.Text = emptyMessage;
        if (!resetFilter && !string.IsNullOrWhiteSpace(this.FilterTextBox.Text))
        {
            // Keep the filtered rows visible until the new snapshot has been searched.
            this.QueueFilter(debounce: false);
            return;
        }

        this.ResultsListBox.ItemsSource = null;
        this.SetResultsView(false);
        this.ShowNotice((this._items as StructureTreeItems)?.GetNotice());
        if (resetFilter)
        {
            this.FilterTextBox.Clear();
        }

        this.UpdatePlaceholders(this._items.Count > 0);
    }

    internal void CancelLocate() => this._revealMode = RevealMode.Track;

    private void CancelPendingSelection()
    {
        this.CancelLocate();
        this.CancelFirstItemSelection();
        if (this._pendingSelectSpecificTreeItemHandler != null)
        {
            this.TreeView.LayoutUpdated -= this._pendingSelectSpecificTreeItemHandler;
            this._pendingSelectSpecificTreeItemHandler = null;
        }
    }

    private void CancelFirstItemSelection()
    {
        if (this._pendingSelectFirstItemHandler != null)
        {
            this.TreeView.LayoutUpdated -= this._pendingSelectFirstItemHandler;
            this.ResultsListBox.LayoutUpdated -= this._pendingSelectFirstItemHandler;
            this._pendingSelectFirstItemHandler = null;
        }
    }

    private OutlinePopupPage? PopupPage => (this._branch.Items as StructureTreeItems)?.Page;

    internal bool IsBrowsingBranch => this._branch.Previous != null || this.PopupPage?.Previous != null;

    internal void TrackCaret(OutlineNode? symbol, bool force = false)
    {
        if (!force && this._currentSymbol == symbol)
        {
            return;
        }

        if (this._currentSymbol != symbol)
        {
            this.CancelLocate();
        }

        this._currentSymbol = symbol;
        if (this.FilterTextBox.Text.Length == 0 && !this.TreeView.IsKeyboardFocusWithin && !this.IsBrowsingBranch)
        {
            this.RevealCurrentSymbol();
        }
    }

    private void CollapseAllButton_OnClick(object sender, RoutedEventArgs e) => this.CollapseAll();

    internal void CollapseAll()
    {
        foreach (var row in this.GetVisibleTreeItems().AsEnumerable().Reverse())
        {
            row.IsExpanded = false;
        }
    }

    internal void ShowCurrentSymbol(OutlineNode? symbol, bool focus)
    {
        this.CancelPendingSelection();
        this._currentSymbol = symbol;
        this._revealMode = focus ? RevealMode.Focus : RevealMode.Expand;
        if (this.IsBrowsingBranch)
        {
            this.ShowBranch(new Branch(this._items));
        }

        if (symbol == null)
        {
            this.CancelLocate();
        }

        this.RevealCurrentSymbol();
    }

    internal void ShowLocatedBranch(StructureTreeItems items, OutlineNode symbol)
    {
        this.CancelPendingSelection();
        this._currentSymbol = symbol;
        this._revealMode = RevealMode.Focus;
        this.ShowBranch(new Branch(items, Previous: new Branch(this._items)));
        this.RevealCurrentSymbol();
    }

    private void RevealCurrentSymbol()
    {
        if (this._currentSymbol == null && this.TreeView.SelectedItem is MemberTreeItemViewModel selected)
        {
            var container = this.FindContainer(this.TreeView, selected);
            if (container != null)
            {
                container.IsSelected = false;
            }

            return;
        }

        ItemsControl level = this.TreeView;
        while (level.Items.Cast<MemberTreeItemViewModel>().FirstOrDefault(this.ContainsCaret) is { } item &&
               level.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem container)
        {
            if (this.RevealCaretItem(container, item) || !container.IsExpanded)
            {
                break;
            }

            level = container;
        }
    }

    private bool ContainsCaret(MemberTreeItemViewModel item)
    {
        if (this._currentSymbol is not { } symbol)
        {
            return false;
        }

        // A single top-level function can have the same span as its parent.
        if (item.Symbol == symbol)
        {
            return true;
        }

        return item.CanHaveChildren && (item.Symbol?.FullSpan ?? item.GroupSpan) is { } span &&
               span.Contains(symbol.FullSpan.Start) && symbol.FullSpan.End <= span.End;
    }

    private bool RevealCaretItem(TreeViewItem container, MemberTreeItemViewModel item)
    {
        bool exact = item.Symbol == this._currentSymbol;
        if (!exact && this._revealMode != RevealMode.Track)
        {
            if (item.OpenChildrenAsRoot)
            {
                this.OpenBranchAsync(item).FireAndForget();
                return true;
            }

            item.WasExpanded = null;
        }

        if (exact || item.OpenChildrenAsRoot || item.WasExpanded == false)
        {
            container.IsSelected = true;
            container.BringIntoView();
            if (exact && container.IsLoaded && this._revealMode != RevealMode.Track)
            {
                bool focus = this._revealMode == RevealMode.Focus;
                this.CancelLocate();
                if (focus)
                {
                    container.Focus();
                }
            }

            return true;
        }

        container.IsExpanded = true;
        return false;
    }

    private void TreeViewItem_OnRequestBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        if (!this._docked || !e.TargetRect.IsEmpty ||
            e.TargetObject is not ContentPresenter { Name: "PART_Header" } header ||
            FindNearestAncestor<ScrollContentPresenter>(header) is not { ActualWidth: > 0 } viewport)
        {
            return;
        }

        // Reveal a visible slice of the row so wide headers do not pan the tree.
        double x = viewport.TranslatePoint(new Point(viewport.ActualWidth / 2, 0), header).X;
        x = Math.Max(0, Math.Min(x, header.ActualWidth - 1));
        e.Handled = true;
        header.BringIntoView(new Rect(x, 0, 1, header.ActualHeight));
    }

    private void TreeViewItem_OnExpansionChanged(object sender, RoutedEventArgs e)
    {
        if (!ReferenceEquals(sender, e.OriginalSource) ||
            sender is not TreeViewItem { DataContext: MemberTreeItemViewModel item } container || item.IsPlaceholder)
        {
            return;
        }

        if (this._items is StructureTreeItems)
        {
            item.WasExpanded = container.IsExpanded;
        }

        if (!container.IsExpanded)
        {
            return;
        }

        if (item.OpenChildrenAsRoot)
        {
            container.IsExpanded = false;
            this.OpenBranchAsync(item).FireAndForget();
            return;
        }

        item.EnsureChildrenLoadedAsync().FireAndForget();
    }

    private async Task OpenBranchAsync(MemberTreeItemViewModel item)
    {
        var branch = this._branch;
        if (await item.ChildrenProvider!() is { Count: > 0 } children &&
            ReferenceEquals(branch, this._branch) && !this.IsListResultsViewActive)
        {
            this.ShowBranch(new Branch(children, item, branch));
        }
    }

    private void ShowBranch(Branch branch, bool showList = false, MemberTreeItemViewModel? returnTo = null)
    {
        this._branch = branch;
        this.SetResultsView(showList);
        if (returnTo != null)
        {
            this.SelectTreeItem(returnTo, expand: false);
        }
        else if (this._revealMode == RevealMode.Track)
        {
            this.SelectFirstItem();
        }
    }

    private void BranchBackButton_OnClick(object sender, RoutedEventArgs e) => this.GoBack();

    private void GoBack()
    {
        if (this._branch.Previous is { } previous)
        {
            var parent = this._branch.Parent;
            this.ShowBranch(previous, returnTo: parent);
            if (parent == null)
            {
                this._currentSymbol = null;
                this.LocationClosed?.Invoke(this, EventArgs.Empty);
            }
        }
        else if (this._branch.Items is StructureTreeItems items && items.PreviousPage() is { } page)
        {
            this.ShowBranch(new Branch(page));
        }
    }

    private void TreeViewItem_OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is TreeViewItem { DataContext: MemberTreeItemViewModel item } treeViewItem)
        {
            if (item.WasExpanded ?? item.AutoExpand)
            {
                treeViewItem.IsExpanded = true;
            }

            if (this.PopupPage is { } page && item.Symbol == page.Target)
            {
                this.SelectTreeContainer(treeViewItem, expand: false);
            }
            else if (this._docked && this.FilterTextBox.Text.Length == 0 && this.ContainsCaret(item))
            {
                this.RevealCaretItem(treeViewItem, item);
            }
        }
    }

    private void TreeView_OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!this._docked)
        {
            this.SelectFirstItem();
        }
    }

    private void QueueFilter(bool debounce = true)
    {
        this._filterDebounceCancellationTokenSource?.Cancel();
        this._filterDebounceCancellationTokenSource?.Dispose();
        this._filterDebounceCancellationTokenSource = new CancellationTokenSource();
        var version = ++this._filterRequestVersion;
        this.ApplyFilterWithDebounceAsync(version, this._filterDebounceCancellationTokenSource.Token, debounce).FireAndForget();
    }

    private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        this.CancelLocate();
        this.QueueFilter();

        if (string.IsNullOrEmpty(this.FilterTextBox.Text))
        {
            this.ApplyEmptyFilterVisibilityPreference();
            if (!this._docked)
            {
                this.FocusCurrentResultsView();
            }
        }
    }

    private void FilterTextBox_OnKeyDown(object sender, KeyEventArgs e)
    {
        this.FilterTextBoxOnKeyDownAsync(e).FireAndForget();
    }

    private async Task FilterTextBoxOnKeyDownAsync(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            this.HandleEscape(e);
            return;
        }

        if (this.IsListResultsViewActive && IsCtrlEdgeNavigation(e))
        {
            this.MoveResultsListSelectionToEdge(e.Key == Key.Up);
            e.Handled = true;
        }
        else if (this.IsListResultsViewActive && e.Key == Key.Down)
        {
            this.MoveResultsListSelection(1);
            e.Handled = true;
        }
        else if (this.IsListResultsViewActive && e.Key == Key.Up)
        {
            this.MoveResultsListSelection(-1);
            e.Handled = true;
        }
        else if (IsCtrlEdgeNavigation(e))
        {
            this.MoveTreeSelectionToEdge(e.Key == Key.Up);
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            this.MoveTreeSelection(1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            this.MoveTreeSelection(-1);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            await this.ActivateSelectedItemAsync();
            e.Handled = true;
        }
    }

    private void TreeView_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        this.TreeViewOnPreviewKeyDownAsync(e).FireAndForget();
    }

    private async Task TreeViewOnPreviewKeyDownAsync(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            this.HandleEscape(e);
        }
        else if (e.Key == Key.Back && this.BranchHeader.IsVisible && this.FilterTextBox.Text.Length == 0)
        {
            this.GoBack();
            e.Handled = true;
        }
        else if (this.ShouldIgnoreHiddenEmptyFilterDeletion(e))
        {
            e.Handled = true;
        }
        else if (IsCtrlEdgeNavigation(e))
        {
            this.MoveTreeSelectionToEdge(e.Key == Key.Up);
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            this.MoveTreeSelection(1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            this.MoveTreeSelection(-1);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            await this.ActivateSelectedItemAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Apps || (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift))
        {
            e.Handled = this.OpenContextMenuForSelectedItem();
        }
        else if (IsTextInputKey(e))
        {
            this.ShowFilterAndForwardKey();
        }
    }

    private void TreeView_OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        var owner = this._filterOwner ?? this;
        owner.ShowFilterAndForwardKey();
        owner.FilterTextBox.Text += e.Text;
        owner.FilterTextBox.CaretIndex = owner.FilterTextBox.Text.Length;
        e.Handled = true;
    }

    private void ResultsListBox_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        this.ResultsListBoxOnPreviewKeyDownAsync(e).FireAndForget();
    }

    private async Task ResultsListBoxOnPreviewKeyDownAsync(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            this.HandleEscape(e);
        }
        else if (this.ShouldIgnoreHiddenEmptyFilterDeletion(e))
        {
            e.Handled = true;
        }
        else if (IsCtrlEdgeNavigation(e))
        {
            this.MoveResultsListSelectionToEdge(e.Key == Key.Up);
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            this.MoveResultsListSelection(1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            this.MoveResultsListSelection(-1);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            await this.ActivateSelectedItemAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Apps || (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift))
        {
            e.Handled = this.OpenContextMenuForSelectedItem();
        }
        else if (IsTextInputKey(e))
        {
            this.ShowFilterAndForwardKey();
        }
    }

    private void ResultsListBox_OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        this.ShowFilterAndForwardKey();
        this.FilterTextBox.Text += e.Text;
        this.FilterTextBox.CaretIndex = this.FilterTextBox.Text.Length;
        e.Handled = true;
    }

    private void TreeViewItem_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 1)
        {
            return;
        }

        if (sender is not TreeViewItem { DataContext: MemberTreeItemViewModel item } container)
        {
            return;
        }

        if (!ReferenceEquals(FindNearestAncestor<TreeViewItem>(e.OriginalSource as DependencyObject), container))
        {
            return;
        }

        if (FindNearestAncestor<ToggleButton>(e.OriginalSource as DependencyObject) != null)
        {
            return;
        }

        e.Handled = true;
        container.IsSelected = true;
        this.ActivateItemAsync(item).FireAndForget();
    }

    private void TreeViewItem_OnPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TreeViewItem { DataContext: MemberTreeItemViewModel item } container)
        {
            return;
        }

        if (!ReferenceEquals(FindNearestAncestor<TreeViewItem>(e.OriginalSource as DependencyObject), container))
        {
            return;
        }

        if (!this.OpenContextMenu(item, container))
        {
            return;
        }

        e.Handled = true;
    }

    private async Task ActivateSelectedItemAsync()
    {
        var selectedItem = this.IsListResultsViewActive
            ? this.ResultsListBox.SelectedItem
            : this.TreeView.SelectedItem;

        if (selectedItem is not MemberTreeItemViewModel { IsPlaceholder: false } selectedTreeItem)
        {
            return;
        }

        await this.ActivateItemAsync(selectedTreeItem);
    }

    private async Task ActivateItemAsync(MemberTreeItemViewModel item)
    {
        if (item.IsPlaceholder)
        {
            return;
        }

        if (this.IsListResultsViewActive)
        {
            if (item.CanHaveChildren && item.ExpandOnActivate)
            {
                this.SelectTreeItem(item, expand: true);
                return;
            }

            this.ItemInvoked?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (item.CanHaveChildren && item.ExpandOnActivate)
        {
            if (this.FindContainer(this.TreeView, item) is { } container)
            {
                container.IsSelected = true;
                if (!container.IsExpanded && !item.OpenChildrenAsRoot)
                {
                    await item.EnsureChildrenLoadedAsync();
                }

                container.IsExpanded = !container.IsExpanded;
            }

            return;
        }

        this.ItemInvoked?.Invoke(this, EventArgs.Empty);
    }

    private bool OpenContextMenuForSelectedItem()
    {
        if (this.IsListResultsViewActive)
        {
            if (this.ResultsListBox.SelectedItem is not MemberTreeItemViewModel selectedListItem || selectedListItem.IsPlaceholder)
            {
                return false;
            }

            return this.OpenContextMenu(selectedListItem, this.FindListContainer(selectedListItem));
        }

        if (this.TreeView.SelectedItem is not MemberTreeItemViewModel selectedItem || selectedItem.IsPlaceholder)
        {
            return false;
        }

        return this.OpenContextMenu(selectedItem, this.FindContainer(this.TreeView, selectedItem));
    }

    private bool OpenContextMenu(MemberTreeItemViewModel item, TreeViewItem? container)
    {
        if (item.IsPlaceholder || container == null || item.ContextCommand == null || !item.ContextCommand.CanExecute(null))
        {
            return false;
        }

        container.IsSelected = true;
        this.ExecutePopupAwareContextCommand(item.ContextCommand);
        return true;
    }

    private bool OpenContextMenu(MemberTreeItemViewModel item, ListBoxItem? container)
    {
        if (item.IsPlaceholder || container == null || item.ContextCommand == null || !item.ContextCommand.CanExecute(null))
        {
            return false;
        }

        container.IsSelected = true;
        this.ExecutePopupAwareContextCommand(item.ContextCommand);
        return true;
    }

    private void ExecutePopupAwareContextCommand(ICommand contextCommand)
    {
        using var popupMenuScope = this.PopupHost != null
            ? MemberListPopup.EnterMenuInteraction(this.PopupHost)
            : null;
        contextCommand.Execute(null);
    }

    private async Task ApplyFilterWithDebounceAsync(int version, CancellationToken cancellationToken, bool debounce)
    {
        try
        {
            if (debounce && !string.IsNullOrWhiteSpace(this.FilterTextBox.Text))
            {
                var delay = !this._docked && this._items is StructureTreeItems ? OutlineFilterDelay : FilterThrottleDelay;
                await Task.Delay(delay, cancellationToken);
            }

            await this.ApplyFilterAsync(version, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A newer query or a closed popup superseded this search.
        }
    }

    private async Task ApplyFilterAsync(int version, CancellationToken cancellationToken)
    {
        var filter = this.FilterTextBox.Text;
        if (string.IsNullOrWhiteSpace(filter))
        {
            if (!this.IsCurrentFilterRequest(version, cancellationToken))
            {
                return;
            }

            this.ShowNotice((this._items as StructureTreeItems)?.GetNotice());
            this.ResultsListBox.ItemsSource = null;
            this.UpdatePlaceholders(this._items.Count > 0);
            this.ShowBranch(this._branchBeforeSearch ?? this._branch);
            this._branchBeforeSearch = null;
            if (this._docked && !this.IsBrowsingBranch)
            {
                this.RevealCurrentSymbol();
            }

            return;
        }

        var scope = (this._branchBeforeSearch ?? this._branch).Items as StructureTreeItems ?? this._items as StructureTreeItems;
        if (scope != null)
        {
            var results = await scope.SearchAsync(filter, cancellationToken);
            if (results == null || !this.IsCurrentFilterRequest(version, cancellationToken))
            {
                return;
            }

            this.ShowNotice((this._items as StructureTreeItems ?? scope).GetNotice(results));
            this.ShowResults(scope.FilteredTree(results), scope.FilteredList(results), results.PreferList);
            return;
        }

        var matcher = new SearchPatternMatcher(filter);
        var filteredItems = new List<MemberTreeItemViewModel>();
        foreach (var item in this._items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filteredItem = await this.CreateFilteredNodeAsync(item, matcher, cancellationToken);
            if (filteredItem != null)
            {
                filteredItems.Add(filteredItem);
            }
        }

        var flatListItems = FlattenMatches(filteredItems, matcher);

        if (!this.IsCurrentFilterRequest(version, cancellationToken))
        {
            return;
        }

        this.ShowResults(filteredItems, flatListItems);
    }

    private void ShowNotice(string? notice)
    {
        if (this._filterOwner != null)
        {
            return;
        }

        this.SearchNotice.Text = notice;
        this.SearchNotice.Visibility = notice == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowResults(
        IList<MemberTreeItemViewModel> filteredItems,
        List<MemberTreeItemViewModel> flatListItems,
        bool preferList = false)
    {
        this._branchBeforeSearch ??= this._branch;

        // A search spans all pages. Avoid expanding the full path again unless the user selects Tree.
        preferList |= this._branchBeforeSearch.Items is StructureTreeItems { Page.Previous: not null };
        this.ResultsListBox.ItemsSource = flatListItems;
        this.ShowBranch(new Branch(filteredItems), this._manualListResultsView ?? (this._defaultListResultsView || preferList));
        this.UpdatePlaceholders(flatListItems.Count > 0);
    }

    private async Task<MemberTreeItemViewModel?> CreateFilteredNodeAsync(
        MemberTreeItemViewModel item,
        SearchPatternMatcher matcher,
        CancellationToken cancellationToken)
    {
        var matchesSelf = this.MatchesFilter(item, matcher);
        var filteredChildren = new List<MemberTreeItemViewModel>();

        if (item.CanHaveChildren)
        {
            await item.EnsureChildrenLoadedAsync();
            cancellationToken.ThrowIfCancellationRequested();

            foreach (var child in item.Children.Where(static child => !child.IsPlaceholder))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var filteredChild = await this.CreateFilteredNodeAsync(child, matcher, cancellationToken);
                if (filteredChild != null)
                {
                    filteredChildren.Add(filteredChild);
                }
            }
        }

        if (!matchesSelf && filteredChildren.Count == 0)
        {
            return null;
        }

        var clone = new MemberTreeItemViewModel
        {
            PrimaryName = item.PrimaryName,
            SearchText = item.SearchText,
            SecondaryName = item.SecondaryName,
            ImageMoniker = item.ImageMoniker,
            Command = item.Command,
            CommandParameter = item.CommandParameter,
            ContextCommand = item.ContextCommand,
            ExpandOnActivate = item.ExpandOnActivate,
            InvokeOnActivate = item.InvokeOnActivate,
            ChildrenProvider = filteredChildren.Count > 0
                ? () => Task.FromResult<IList<MemberTreeItemViewModel>>(filteredChildren)
                : null,
            AutoExpand = filteredChildren.Count > 0 && !matchesSelf
        };

        if (filteredChildren.Count > 0)
        {
            clone.SetLoadedChildren(filteredChildren);
        }

        return clone;
    }

    private bool IsCurrentFilterRequest(int version, CancellationToken cancellationToken)
    {
        return !cancellationToken.IsCancellationRequested && version == this._filterRequestVersion;
    }

    private static List<MemberTreeItemViewModel> FlattenMatches(
        IEnumerable<MemberTreeItemViewModel> treeItems,
        SearchPatternMatcher matcher)
    {
        var matches = new List<MemberTreeItemViewModel>();
        foreach (var item in treeItems)
        {
            CollectMatches(item, matcher, matches);
        }

        return matches;
    }

    private static void CollectMatches(
        MemberTreeItemViewModel item,
        SearchPatternMatcher matcher,
        ICollection<MemberTreeItemViewModel> matches)
    {
        if (item.IsPlaceholder)
        {
            return;
        }

        var searchText = string.IsNullOrWhiteSpace(item.SearchText) ? item.PrimaryName : item.SearchText;
        if (matcher.IsMatch(searchText))
        {
            matches.Add(item);
        }

        foreach (var child in item.Children.Where(static child => !child.IsPlaceholder))
        {
            CollectMatches(child, matcher, matches);
        }
    }

    private bool MatchesFilter(MemberTreeItemViewModel item, SearchPatternMatcher matcher)
    {
        var searchText = string.IsNullOrWhiteSpace(item.SearchText) ? item.PrimaryName : item.SearchText;
        return matcher.IsMatch(searchText);
    }

    private void SelectFirstItem()
    {
        this.CancelFirstItemSelection();
        if (this.IsListResultsViewActive)
        {
            this.SelectFirstListItem();
            return;
        }

        if (this.TreeView.Items.Count == 0)
        {
            return;
        }

        if (this.TrySelectFirstItem())
        {
            return;
        }

        this._pendingSelectFirstItemHandler = (_, _) =>
        {
            if (!this.TrySelectFirstItem())
            {
                return;
            }

            if (this._pendingSelectFirstItemHandler != null)
            {
                this.TreeView.LayoutUpdated -= this._pendingSelectFirstItemHandler;
                this._pendingSelectFirstItemHandler = null;
            }
        };

        this.TreeView.LayoutUpdated += this._pendingSelectFirstItemHandler;
    }

    private void SelectFirstListItem()
    {
        if (this.ResultsListBox.Items.Count == 0)
        {
            return;
        }

        if (this.TrySelectFirstListItem())
        {
            return;
        }

        this._pendingSelectFirstItemHandler = (_, _) =>
        {
            if (!this.TrySelectFirstListItem())
            {
                return;
            }

            if (this._pendingSelectFirstItemHandler != null)
            {
                this.ResultsListBox.LayoutUpdated -= this._pendingSelectFirstItemHandler;
                this._pendingSelectFirstItemHandler = null;
            }
        };

        this.ResultsListBox.LayoutUpdated += this._pendingSelectFirstItemHandler;
    }

    private bool TrySelectFirstItem()
    {
        if (this.PopupPage is { } page && this.TreeView.SelectedItem is MemberTreeItemViewModel selected && selected.Symbol == page.Target)
        {
            return true;
        }

        if (this.TreeView.ItemContainerGenerator.ContainerFromIndex(0) is not TreeViewItem firstItem)
        {
            return false;
        }

        firstItem.IsSelected = true;
        if ((this._docked && !this.IsKeyboardFocusWithin) || this.FilterTextBox.IsKeyboardFocused)
        {
            return true;
        }

        firstItem.Focus();
        return true;
    }

    private bool TrySelectFirstListItem()
    {
        if (this.ResultsListBox.ItemContainerGenerator.ContainerFromIndex(0) is not ListBoxItem firstItem)
        {
            return false;
        }

        firstItem.IsSelected = true;
        if ((this._docked && !this.IsKeyboardFocusWithin) || this.FilterTextBox.IsKeyboardFocused)
        {
            return true;
        }

        firstItem.Focus();
        return true;
    }

    private void UpdatePlaceholders(bool hasVisibleItems)
    {
        var filterActive = !string.IsNullOrWhiteSpace(this.FilterTextBox.Text);
        if (this._items.Count == 0)
        {
            this.EmptyPlaceholder.Visibility = Visibility.Visible;
            this.FilteredPlaceholder.Visibility = Visibility.Collapsed;
        }
        else if (filterActive && !hasVisibleItems)
        {
            this.EmptyPlaceholder.Visibility = Visibility.Collapsed;
            this.FilteredPlaceholder.Visibility = Visibility.Visible;
        }
        else
        {
            this.EmptyPlaceholder.Visibility = Visibility.Collapsed;
            this.FilteredPlaceholder.Visibility = Visibility.Collapsed;
        }
    }

    private void HandleEscape(KeyEventArgs e)
    {
        if (!string.IsNullOrEmpty(this.FilterTextBox.Text))
        {
            this.FilterTextBox.Clear();
            e.Handled = true;
        }
    }

    private void ShowFilterAndForwardKey()
    {
        if (this._filterOwner != null)
        {
            this._filterOwner.ShowFilterAndForwardKey();
            return;
        }

        if (this.FilterTextBox.Visibility != Visibility.Visible)
        {
            this.FilterTextBox.Visibility = Visibility.Visible;
            this.FilterTextBox.Text = string.Empty;
        }

        if (!this.FilterTextBox.IsKeyboardFocused)
        {
            this.FilterTextBox.Focus();
        }
    }

    private static bool IsTextInputKey(KeyEventArgs e)
    {
        if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl ||
            e.Key == Key.LeftShift || e.Key == Key.RightShift ||
            e.Key == Key.LeftAlt || e.Key == Key.RightAlt ||
            e.Key == Key.Tab || e.Key == Key.Escape ||
            e.Key == Key.Up || e.Key == Key.Down || e.Key == Key.Left || e.Key == Key.Right)
        {
            return false;
        }

        return e.Key == Key.Back || e.Key == Key.Delete || Keyboard.Modifiers == ModifierKeys.None;
    }

    private static bool IsCtrlEdgeNavigation(KeyEventArgs e)
    {
        return (e.Key == Key.Up || e.Key == Key.Down) &&
               (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
    }

    private bool ShouldIgnoreHiddenEmptyFilterDeletion(KeyEventArgs e)
    {
        return this.FilterTextBox.Visibility != Visibility.Visible &&
               string.IsNullOrEmpty(this.FilterTextBox.Text) &&
               e.Key is Key.Back or Key.Delete;
    }

    private static T? FindNearestAncestor<T>(DependencyObject? source)
        where T : DependencyObject
    {
        var current = source;
        while (current != null)
        {
            if (current is T match)
            {
                return match;
            }

            // A click on a name or signature can originate from a non-visual Run.
            var visualParent = current is Visual or Visual3D ? VisualTreeHelper.GetParent(current) : null;
            current = visualParent ?? LogicalTreeHelper.GetParent(current);
        }

        return null;
    }

    private void ApplyEmptyFilterVisibilityPreference()
    {
        this.FilterTextBox.Visibility = this._showFilterBoxWhenEmpty
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void MoreOptionsButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
        {
            return;
        }

        using var popupMenuScope = this.PopupHost != null
            ? MemberListPopup.EnterMenuInteraction(this.PopupHost)
            : null;

        new MemberTreeResultsMenuContext(this, GetMenuLocation(button)).ShowMenu();
        e.Handled = true;
    }

    private void SetResultsView(bool showList)
    {
        bool canShowList = showList && this.ResultsListBox.HasItems;

        // A popup can reuse its tree during a list search. A docked outline may change snapshots.
        if (!canShowList || this._docked || this._items is not StructureTreeItems)
        {
            this.TreeView.ItemsSource = this._branch.Items;
        }

        this.BranchName.Text = this.PopupPage is { Previous: not null } page
            ? page.Root.Name
            : this._branch.Parent?.PrimaryName ?? (this.IsBrowsingBranch ? "Located symbol" : null);
        this.BranchHeader.Visibility = !canShowList && this.IsBrowsingBranch ? Visibility.Visible : Visibility.Collapsed;
        this.TreeView.Visibility = canShowList ? Visibility.Collapsed : Visibility.Visible;
        this.ResultsListBox.Visibility = canShowList ? Visibility.Visible : Visibility.Collapsed;
    }

    internal bool IsListResultsViewActive => this.ResultsListBox.Visibility == Visibility.Visible;

    internal bool IsListResultsViewChecked => this.ResultsListBox.HasItems
        ? this.IsListResultsViewActive
        : this._manualListResultsView ?? this._defaultListResultsView;

    private void FocusCurrentResultsView()
    {
        if (this.IsListResultsViewActive)
        {
            this.ResultsListBox.Focus();
            return;
        }

        this.TreeView.Focus();
    }

    private void MoveTreeSelection(int delta)
    {
        var visibleItems = this.GetVisibleTreeItems();
        if (visibleItems.Count == 0)
        {
            return;
        }

        var currentIndex = this.GetCurrentTreeSelectionIndex(visibleItems);
        var targetIndex = currentIndex < 0
            ? delta > 0 ? 0 : visibleItems.Count - 1
            : (currentIndex + delta + visibleItems.Count) % visibleItems.Count;

        this.SelectTreeContainer(visibleItems[targetIndex], expand: false);
    }

    private void MoveTreeSelectionToEdge(bool toFirst)
    {
        var visibleItems = this.GetVisibleTreeItems();
        if (visibleItems.Count == 0)
        {
            return;
        }

        this.SelectTreeContainer(toFirst ? visibleItems[0] : visibleItems[visibleItems.Count - 1], expand: false);
    }

    private void MoveResultsListSelection(int delta)
    {
        var view = CollectionViewSource.GetDefaultView(this.ResultsListBox.ItemsSource);
        if (view == null || view.IsEmpty)
        {
            return;
        }

        if (view.CurrentItem == null)
        {
            view.MoveCurrentToFirst();
        }
        else
        {
            var moved = delta > 0 ? view.MoveCurrentToNext() : view.MoveCurrentToPrevious();
            if (!moved)
            {
                if (delta > 0)
                {
                    view.MoveCurrentToFirst();
                }
                else
                {
                    view.MoveCurrentToLast();
                }
            }
        }

        this.SyncResultsListSelection(view);
    }

    private void MoveResultsListSelectionToEdge(bool toFirst)
    {
        var view = CollectionViewSource.GetDefaultView(this.ResultsListBox.ItemsSource);
        if (view == null || view.IsEmpty)
        {
            return;
        }

        if (toFirst)
        {
            view.MoveCurrentToFirst();
        }
        else
        {
            view.MoveCurrentToLast();
        }

        this.SyncResultsListSelection(view);
    }

    private void SyncResultsListSelection(ICollectionView view)
    {
        var current = view.CurrentItem;
        if (current == null)
        {
            return;
        }

        this.ResultsListBox.SelectedItem = current;
        this.ResultsListBox.ScrollIntoView(current);
    }

    private void SelectTreeItem(MemberTreeItemViewModel item, bool expand)
    {
        this.SetResultsView(showList: false);

        if (this.FindContainer(this.TreeView, item) is { } container)
        {
            this.SelectTreeContainer(container, expand);
            return;
        }

        if (this._pendingSelectSpecificTreeItemHandler != null)
        {
            this.TreeView.LayoutUpdated -= this._pendingSelectSpecificTreeItemHandler;
        }

        this._pendingSelectSpecificTreeItemHandler = (_, _) =>
        {
            if (this.FindContainer(this.TreeView, item) is not { } pendingContainer)
            {
                return;
            }

            this.SelectTreeContainer(pendingContainer, expand);
            if (this._pendingSelectSpecificTreeItemHandler != null)
            {
                this.TreeView.LayoutUpdated -= this._pendingSelectSpecificTreeItemHandler;
                this._pendingSelectSpecificTreeItemHandler = null;
            }
        };

        this.TreeView.LayoutUpdated += this._pendingSelectSpecificTreeItemHandler;
    }

    private void SelectTreeContainer(TreeViewItem container, bool expand)
    {
        container.IsSelected = true;
        if (expand)
        {
            container.IsExpanded = true;
        }

        container.BringIntoView();

        if ((this._docked && !this.IsKeyboardFocusWithin) || this.FilterTextBox.IsKeyboardFocused)
        {
            return;
        }

        container.Focus();
    }

    private void ResultsListBoxItem_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 1)
        {
            return;
        }

        if (sender is not ListBoxItem { DataContext: MemberTreeItemViewModel item } container)
        {
            return;
        }

        if (!ReferenceEquals(FindNearestAncestor<ListBoxItem>(e.OriginalSource as DependencyObject), container))
        {
            return;
        }

        e.Handled = true;
        container.IsSelected = true;
        this.ActivateItemAsync(item).FireAndForget();
    }

    private void ResultsListBoxItem_OnPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: MemberTreeItemViewModel item } container)
        {
            return;
        }

        if (!ReferenceEquals(FindNearestAncestor<ListBoxItem>(e.OriginalSource as DependencyObject), container))
        {
            return;
        }

        if (!this.OpenContextMenu(item, container))
        {
            return;
        }

        e.Handled = true;
    }

    private TreeViewItem? FindContainer(ItemsControl parent, object item)
    {
        if (parent.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem directMatch)
        {
            return directMatch;
        }

        foreach (var child in parent.Items.Cast<object>())
        {
            if (parent.ItemContainerGenerator.ContainerFromItem(child) is not TreeViewItem childContainer)
            {
                continue;
            }

            var nestedMatch = this.FindContainer(childContainer, item);
            if (nestedMatch != null)
            {
                return nestedMatch;
            }
        }

        return null;
    }

    private ListBoxItem? FindListContainer(object item)
    {
        return this.ResultsListBox.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem;
    }

    private List<TreeViewItem> GetVisibleTreeItems()
    {
        var visibleItems = new List<TreeViewItem>();
        this.CollectVisibleTreeItems(this.TreeView, visibleItems);
        return visibleItems;
    }

    private void CollectVisibleTreeItems(ItemsControl parent, ICollection<TreeViewItem> visibleItems)
    {
        foreach (var child in parent.Items.Cast<object>())
        {
            if (parent.ItemContainerGenerator.ContainerFromItem(child) is not TreeViewItem container)
            {
                continue;
            }

            if (container.DataContext is not MemberTreeItemViewModel { IsPlaceholder: true })
            {
                visibleItems.Add(container);
            }

            if (container.IsExpanded)
            {
                this.CollectVisibleTreeItems(container, visibleItems);
            }
        }
    }

    private int GetCurrentTreeSelectionIndex(IReadOnlyList<TreeViewItem> visibleItems)
    {
        for (var index = 0; index < visibleItems.Count; index++)
        {
            if (visibleItems[index].IsSelected)
            {
                return index;
            }
        }

        if (this.TreeView.SelectedItem is not MemberTreeItemViewModel selectedItem)
        {
            return -1;
        }

        for (var index = 0; index < visibleItems.Count; index++)
        {
            if (ReferenceEquals(visibleItems[index].DataContext, selectedItem))
            {
                return index;
            }
        }

        return -1;
    }

    internal void SetPreferredResultsView(bool preferList)
    {
        this._manualListResultsView = preferList;
        this._preferences?.RememberResultsView(preferList);
        this.SetResultsView(preferList);
        this.SelectFirstItem();
    }

    internal void SetShowFilterBoxWhenEmpty(bool showFilterBoxWhenEmpty)
    {
        if (this._showFilterBoxWhenEmpty == showFilterBoxWhenEmpty)
        {
            return;
        }

        this._showFilterBoxWhenEmpty = showFilterBoxWhenEmpty;

        this._preferences?.SetFilterVisibility(showFilterBoxWhenEmpty);

        if (string.IsNullOrEmpty(this.FilterTextBox.Text))
        {
            this.ApplyEmptyFilterVisibilityPreference();
        }

        // The More options button that opened the menu can now be hidden.
        if (this.FilterTextBox.IsVisible)
        {
            this.FilterTextBox.Focus();
        }
        else if (this.IsVisible)
        {
            this.FocusCurrentResultsView();
        }
    }

    private static System.Drawing.Point GetMenuLocation(FrameworkElement element)
    {
        var screenPoint = element.PointToScreen(new Point(0, element.ActualHeight));
        return new System.Drawing.Point((int)Math.Round(screenPoint.X), (int)Math.Round(screenPoint.Y));
    }
}
