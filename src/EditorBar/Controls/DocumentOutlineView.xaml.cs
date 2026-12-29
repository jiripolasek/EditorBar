// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Settings;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Settings;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.Controls;

internal partial class DocumentOutlineView : Grid
{
    private const string Collection = "JPSoftworks.EditorBar.Outline";
    private const string SplitSetting = "SplitContainersAndMembers";

    private readonly MemberTree _tree = new();
    private MemberTree? _members;
    private StructureHierarchy? _hierarchy;
    private IWpfTextView? _view;
    private OutlineSplit? _split;
    private OutlineNode? _scope;
    private CancellationTokenSource? _pendingLocate;
    private bool _showingLocation;
    private GridLength _memberHeight = new(2, GridUnitType.Star);

    internal DocumentOutlineView()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.InitializeComponent();
        this.OutlineHost.Content = this._tree;
        this._tree.SplitButton.IsChecked = LoadSplitPreference();
        this._tree.SplitButton.Checked += this.ToggleSplit;
        this._tree.SplitButton.Unchecked += this.ToggleSplit;
        this._tree.TreeView.SelectedItemChanged += this.ContainerSelected;
        this._tree.LocationClosed += (_, _) => this.RestoreLayout();
        this.Filter.TextChanged += (_, _) =>
        {
            this._pendingLocate?.Cancel();
            this.UpdateLayoutMode();
        };
        this._tree.CollapseAllButton.Click += (_, _) => this._members?.CollapseAll();
        this._tree.ShowCurrentButton.Click += (_, _) => this.LocateRequested?.Invoke(this, EventArgs.Empty);
    }

    internal event EventHandler? LocateRequested;

    internal TextBox Filter => this._tree.FilterTextBox;

    internal OutlineFormat? DisabledLanguage { get; private set; }

    internal void SetCompactSpacing(bool compact)
    {
        this._tree.MemberRowMinHeight = compact ? 20 : 24;
        if (this._members != null)
        {
            this._members.MemberRowMinHeight = this._tree.MemberRowMinHeight;
        }
    }

    internal void FocusFilter()
    {
        if (this.DisabledLanguage != null)
        {
            this.EnableOutlineLink.Focus();
            return;
        }

        this._tree.SetShowFilterBoxWhenEmpty(true);
        this.Filter.Focus();
        this.Filter.SelectAll();
    }

    internal void ShowDisabled(OutlineFormat language)
    {
        this.Clear(string.Empty);
        this.DisabledLanguage = language;
        this.EnableOutlineText.Text = $"Enable for {StructurePreferences.DisplayName(language)}";
        AutomationProperties.SetName(this.EnableOutlineLink, this.EnableOutlineText.Text);
        this.OutlineHost.Visibility = Visibility.Collapsed;
        this.DisabledPanel.Visibility = Visibility.Visible;
    }

    internal void Clear(string message)
    {
        this.CancelLocate();
        this.DisabledLanguage = null;
        this.DisabledPanel.Visibility = Visibility.Collapsed;
        this.OutlineHost.Visibility = Visibility.Visible;
        this._showingLocation = false;
        this._hierarchy = null;
        this._view = null;
        this._split = null;
        this._scope = null;
        this._members?.SetOutline(null, string.Empty);
        this._tree.SetOutline(null, message, resetFilter: true);
        this.UpdateLayoutMode();
    }

    internal void Refresh(StructureHierarchy hierarchy, IWpfTextView view, string emptyMessage)
    {
        var changed = this._hierarchy?.Root != hierarchy.Root;
        if (changed || this._hierarchy?.CaretPosition != hierarchy.CaretPosition)
        {
            this._pendingLocate?.Cancel();
        }

        this._hierarchy = hierarchy;
        this._view = view;
        if (changed)
        {
            this._split = OutlineSplit.TryCreate(hierarchy.Root, hierarchy.Format);
            this.Rebuild(emptyMessage);
        }

        this.FollowCaret();
    }

    private bool Split => this._split != null && this._tree.SplitButton.IsChecked == true;

    private void RestoreLayout()
    {
        if (this._showingLocation)
        {
            this._showingLocation = false;
            this.UpdateLayoutMode();
        }
    }

    private void Rebuild(string emptyMessage)
    {
        this._showingLocation = false;
        this._scope = null;
        this._members?.SetOutline(null, string.Empty);
        var items = new StructureTreeItems(this._hierarchy!, this._view, this.Split ? this._split : null);
        this._tree.SetOutline(items, emptyMessage);
        this.UpdateLayoutMode();
    }

    private void UpdateLayoutMode()
    {
        bool searching = !string.IsNullOrWhiteSpace(this.Filter.Text);
        this._tree.SplitButton.Visibility = this._split == null ? Visibility.Collapsed : Visibility.Visible;
        this._tree.SplitButton.IsEnabled = !searching && !this._showingLocation;
        bool show = this.Split && !searching && !this._showingLocation;
        if (show == (this.MembersPane.Visibility == Visibility.Visible))
        {
            return;
        }

        if (show)
        {
            if (this._members == null)
            {
                this._members = new MemberTree(this._tree);
                AutomationProperties.SetName(this._members.TreeView, "Members");
                this.MembersPane.Children.Add(this._members);
            }

            AutomationProperties.SetName(this._tree.TreeView, "Containers");
            this.OutlineRow.MinHeight = 58;
            this.MembersRow.MinHeight = 52;
            this.MembersRow.Height = this._memberHeight;
            this.Divider.Visibility = this.MembersPane.Visibility = Visibility.Visible;
            this.FollowCaret();
        }
        else
        {
            AutomationProperties.SetName(this._tree.TreeView, "Document structure");
            this._memberHeight = this.MembersRow.Height;
            this.OutlineRow.MinHeight = this.MembersRow.MinHeight = 0;
            this.MembersRow.Height = new GridLength(0);
            this.Divider.Visibility = this.MembersPane.Visibility = Visibility.Collapsed;
        }
    }

    internal void CancelLocate()
    {
        this._pendingLocate?.Cancel();
        this._tree.CancelLocate();
        this._members?.CancelLocate();
    }

    internal void LocateCurrentSymbol(OutlineStructureProvider provider, SnapshotSpan? target)
    {
        if (this._hierarchy is not { } hierarchy || !hierarchy.IsCurrent())
        {
            return;
        }

        this.CancelLocate();
        AnchorPointTextSpan? declaration = target is { } span ? new(span.Start.Position, span.Length) : null;
        var symbol = declaration is { } anchor
            ? hierarchy.Root.FindDeclaration(anchor)
            : hierarchy.Root.PathAt(hierarchy.CaretPosition).LastOrDefault();

        if (this._view is { } view && OutlineParser.NeedsLocate(hierarchy.Format, hierarchy.Root, symbol, target == null))
        {
            this.LocateMissingAsync(provider, hierarchy, view, declaration, symbol).FireAndForget();
            return;
        }

        this.Reveal(symbol);
    }

    private void Reveal(OutlineNode? symbol)
    {
        if (symbol == null)
        {
            if (this._showingLocation)
            {
                this._tree.ShowCurrentSymbol(null, focus: false);
                this.RestoreLayout();
            }

            this.FocusFilter();
            return;
        }

        this.RestoreLayout();
        if (!this.Split)
        {
            this._tree.ShowCurrentSymbol(symbol, focus: true);
            return;
        }

        var (scope, member) = this._split!.At(symbol.NameSpan.Start, symbol);
        this._tree.ShowCurrentSymbol(scope, focus: member == null);
        this.ShowMembers(scope);
        this._members!.ShowCurrentSymbol(member, focus: member != null);
    }

    private async Task LocateMissingAsync(
        OutlineStructureProvider provider,
        StructureHierarchy hierarchy,
        IWpfTextView view,
        AnchorPointTextSpan? declaration,
        OutlineNode? existing)
    {
        using var request = new CancellationTokenSource();
        this._pendingLocate = request;
        var token = request.Token;
        try
        {
            var result = await provider.LocateAsync(hierarchy.CaretPosition, declaration, token);
            if (token.IsCancellationRequested || !this.Filter.IsKeyboardFocused || this._view != view || !hierarchy.IsCurrent())
            {
                return;
            }

            if (result is { } page && (existing == null || page.Target.NameSpan != existing.NameSpan || page.Target.Kind != existing.Kind))
            {
                var branch = hierarchy with
                {
                    Root = page.Root.PageFor(page.Target, OutlineSearch.MaxTreeDepth),
                    DocumentRoot = page.Root,
                    CaretPosition = page.Target.NameSpan.Start
                };
                this._showingLocation = true;
                this.UpdateLayoutMode();
                this._tree.ShowLocatedBranch(new StructureTreeItems(branch, view), page.Target);
            }
            else
            {
                this.Reveal(existing);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        finally
        {
            if (this._pendingLocate == request)
            {
                this._pendingLocate = null;
            }
        }
    }

    private void FollowCaret()
    {
        if (this._showingLocation || this._hierarchy is not { } hierarchy)
        {
            return;
        }

        if (!this.Split)
        {
            this._tree.TrackCaret(hierarchy.Root.PathAt(hierarchy.CaretPosition).LastOrDefault());
            return;
        }

        var (scope, member) = this._split!.At(hierarchy.CaretPosition);
        this._tree.TrackCaret(scope, force: this._scope != scope);
        if (this.MembersPane.Visibility != Visibility.Visible || this._tree.IsBrowsingBranch ||
            (this._tree.TreeView.IsKeyboardFocusWithin && this._tree.SelectedItem != null))
        {
            return;
        }

        this.ShowMembers(scope);
        this._members!.TrackCaret(member);
    }

    private void ContainerSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (this.Split && this.MembersPane.Visibility == Visibility.Visible &&
            e.NewValue is MemberTreeItemViewModel { Symbol: { } scope })
        {
            this.ShowMembers(scope);
        }
    }

    private void ShowMembers(OutlineNode scope)
    {
        if (this._scope == scope || this._hierarchy is not { } hierarchy || !hierarchy.IsCurrent())
        {
            return;
        }

        this._scope = scope;
        this.MembersTitle.Text = scope == hierarchy.Root ? "File members" : "Members of " + OutlineStructureProvider.GetLabel(scope);
        var items = new StructureTreeItems(hierarchy, this._view, this._split, scope);
        this._members!.SetOutline(items, scope.Kind == OutlineKind.Namespace && scope.Children.Count > 0
            ? "Select a type to see its members."
            : "No members in this container.");
    }

    private void ToggleSplit(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._split == null)
        {
            return;
        }

        this.Rebuild(string.Empty);
        this.FollowCaret();
        try
        {
            var store = new ShellSettingsManager(ServiceProvider.GlobalProvider).GetWritableSettingsStore(SettingsScope.UserSettings);
            if (!store.CollectionExists(Collection))
            {
                store.CreateCollection(Collection);
            }

            store.SetBoolean(Collection, SplitSetting, this.Split);
        }
        catch (Exception ex)
        {
            ex.Log("Save outline split preference");
        }
    }

    private static bool LoadSplitPreference()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        try
        {
            var store = new ShellSettingsManager(ServiceProvider.GlobalProvider).GetReadOnlySettingsStore(SettingsScope.UserSettings);
            return store.CollectionExists(Collection) && store.GetBoolean(Collection, SplitSetting, false);
        }
        catch (Exception ex)
        {
            ex.Log("Read outline split preference");
            return false;
        }
    }
}
