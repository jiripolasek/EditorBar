// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections;
using System.Collections.Immutable;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Dialogs;
using JPSoftworks.EditorBar.Options;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Presents the profile-scoped, drag-and-drop Editor Bar designer.
/// </summary>
public partial class DesignerOptionsSectionControl
{
    private const string LayoutDragFormat = "JPSoftworks.EditorBar.LayoutElement";

    private const string RowDragFormat = "JPSoftworks.EditorBar.Row";

    private static readonly EnumViewModel<int>[] OverflowBehaviorOptions =
    [
        new((int)LayoutOverflowBehavior.KeepVisible, "Keep visible"),
        new((int)LayoutOverflowBehavior.Automatic, "Automatic"),
        new((int)LayoutOverflowBehavior.OverflowFirst, "Overflow first"),
    ];

    private static readonly EnumViewModel<DisplayStyle>[] SurfaceDensityOptions =
    [
        new(DisplayStyle.Normal, "Normal"),
        new(DisplayStyle.Compact, "Compact"),
    ];

    private LayoutRowKey? _dragRow;
    private LayoutRowKey? _revealRow;

    private ProfileLayoutsOptionsEditor? _layoutsEditor;
    private Point _dragStart;
    private LayoutDragPayload? _pendingDrag;
    private InsertionAdorner? _insertionAdorner;
    private string? _displayedElementId;
    private ImmutableHashSet<ToolboxCategory> _collapsedGroups = ImmutableHashSet<ToolboxCategory>.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="DesignerOptionsSectionControl" /> class.
    /// </summary>
    public DesignerOptionsSectionControl()
    {
        this.InitializeComponent();
        this.CustomLabelInsertVariable.ContextMenu = this.CreateCustomLabelVariableMenu();
        this.FilterToolbox();
    }

    private void FilterToolbox()
    {
        var search = this.ToolboxSearch.Text;
        var searching = !string.IsNullOrWhiteSpace(search);
        var groups = LayoutElementCatalog.GetToolboxGroups(search)
            .Select(group => new ToolboxGroup(
                group,
                searching || !this._collapsedGroups.Contains(group.Key),
                searching ? null : (category, expanded) => this.SaveGroupExpansion(ImmutableArray.Create(category), expanded)))
            .ToArray();
        this.ToolboxGroups.ItemsSource = groups;
        this.ToolboxActionsButton.IsEnabled = groups.Length != 0;
        this.NoToolboxResults.Visibility = groups.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        this.ToolboxSearchHint.Visibility = search.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        this.ClearToolboxSearch.Visibility = search.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        this.ToolboxScrollViewer.ScrollToTop();
    }

    private void OpenButtonMenu_OnClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var menu = button.ContextMenu;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private ContextMenu CreateCustomLabelVariableMenu()
    {
        var menu = new ContextMenu { Style = (Style)this.FindResource("FluentContextMenuStyle") };
        AddVariable("File name", CustomLabelElementSettings.FileName);
        AddVariable("Solution name", CustomLabelElementSettings.SolutionName);
        AddVariable("Git repository", CustomLabelElementSettings.GitRepository);
        AddVariable("Git branch", CustomLabelElementSettings.GitBranch);
        menu.Items.Add(new Separator());
        AddVariable("Environment variable", "%NAME%");
        return menu;

        void AddVariable(string name, string token)
        {
            var item = new MenuItem { Header = name, InputGestureText = token };
            item.Click += (_, _) =>
            {
                var box = this.CustomLabelTextBox;
                var start = box.SelectionStart;
                box.SelectedText = token;
                box.Focus();
                if (token[0] == '%')
                {
                    box.Select(start + 1, token.Length - 2);
                }
                else
                {
                    box.Select(start + token.Length, 0);
                }
            };
            menu.Items.Add(item);
        }
    }

    private void ToolboxGroupMenu_OnOpened(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        var groups = this.ToolboxGroups.Items.Cast<ToolboxGroup>();
        ((MenuItem)menu.Items[0]).IsEnabled = groups.Any(group => !group.IsExpanded);
        ((MenuItem)menu.Items[1]).IsEnabled = groups.Any(group => group.IsExpanded);
    }

    private void ExpandAllToolboxGroups_OnClick(object sender, RoutedEventArgs e) => this.SetAllGroupsExpanded(true);

    private void CollapseAllToolboxGroups_OnClick(object sender, RoutedEventArgs e) => this.SetAllGroupsExpanded(false);

    private void SetAllGroupsExpanded(bool expanded)
    {
        var groups = this.ToolboxGroups.Items.Cast<ToolboxGroup>();
        foreach (var group in groups)
        {
            group.SetExpanded(expanded);
        }

        if (string.IsNullOrWhiteSpace(this.ToolboxSearch.Text))
        {
            this.SaveGroupExpansion(groups.Select(group => group.Elements.Key).ToImmutableArray(), expanded);
        }
    }

    private void SaveGroupExpansion(ImmutableArray<ToolboxCategory> categories, bool expanded)
    {
        this._collapsedGroups = expanded ? this._collapsedGroups.Except(categories) : this._collapsedGroups.Union(categories);
        if (this._layoutsEditor != null)
        {
            this.Coordinator.SetToolboxGroupsExpandedAsync(categories, expanded).FireAndForget();
        }
    }

    private sealed class ToolboxGroup(
        IGrouping<ToolboxCategory, LayoutElementDefinition> elements,
        bool expanded,
        Action<ToolboxCategory, bool>? changed) : ObservableObject
    {
        private bool _expanded = expanded;

        public string Title => this.Elements.First().ToolboxTitle;

        public IGrouping<ToolboxCategory, LayoutElementDefinition> Elements { get; } = elements;

        public bool IsExpanded
        {
            get => this._expanded;
            set
            {
                if (this.SetExpanded(value))
                {
                    changed?.Invoke(this.Elements.Key, value);
                }
            }
        }

        internal bool SetExpanded(bool value) => this.SetProperty(ref this._expanded, value, nameof(this.IsExpanded));
    }

    private void ToolboxSearch_OnTextChanged(object sender, TextChangedEventArgs e) => this.FilterToolbox();

    private void ToolboxSearch_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && this.ToolboxSearch.Text.Length > 0)
        {
            this.ToolboxSearch.Clear();
            e.Handled = true;
        }
    }

    private void ClearToolboxSearch_OnClick(object sender, RoutedEventArgs e)
    {
        this.ToolboxSearch.Clear();
        this.ToolboxSearch.Focus();
    }

    /// <summary>Gets the rows above the document.</summary>
    public IEnumerable TopRows => this.GetRows(EditorBarSurface.Top);

    /// <summary>Gets the rows between Zoom and the scrollbar.</summary>
    public IEnumerable LeftRows => this.GetRows(EditorBarSurface.BottomControl);

    /// <summary>Gets the rows to the right of the scrollbar.</summary>
    public IEnumerable RightRows => this.GetRows(EditorBarSurface.BottomControlRight);

    /// <summary>Gets the rows below the scrollbar.</summary>
    public IEnumerable BottomRows => this.GetRows(EditorBarSurface.Bottom);

    /// <summary>Gets the compact row for the active document in the IDE status bar.</summary>
    public IEnumerable StatusRows => this.GetRows(EditorBarSurface.StatusBar);

    private IEnumerable GetRows(EditorBarSurface surface) =>
        this.LayoutsEditor.Rows.Where(key => key.Surface == surface).Select(key => new DesignerRow(this.LayoutsEditor, key)).ToArray();

    /// <summary>Gets the responsive overflow choices for the selected element.</summary>
    public IEnumerable OverflowBehaviors => OverflowBehaviorOptions;

    /// <summary>Gets a value indicating whether a canvas element is selected.</summary>
    public bool HasSelectedLayoutElement => this.LayoutsEditor.HasSelectedElement;

    /// <summary>Gets a value indicating whether the selected label supports name-based styles.</summary>
    public bool HasSelectedContextLabel => this.LayoutsEditor.SelectedElementId == BuiltInElementIds.GitBranchLabel ||
        this.LayoutsEditor.SelectedElementSettings is ContextLabelSettings;

    /// <summary>Gets the command label for the selected rule scope.</summary>
    public string EditRulesLabel => this.LayoutsEditor.SelectedElementId == BuiltInElementIds.GitBranchLabel
        ? "Edit global rules..." : "Edit rules...";

    private void EditLabelStyles_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.LayoutsEditor.SelectedElementId is not { } id)
        {
            return;
        }

        if (id == BuiltInElementIds.GitBranchLabel)
        {
            var global = new LabelStylesEditor(id, this.Coordinator.GlobalBranchRules);
            if (global.ShowModal() == true)
            {
                this.Coordinator.GlobalBranchRules = global.Settings;
            }

            return;
        }

        if (this.LayoutsEditor.SelectedElementSettings is not ContextLabelSettings settings)
        {
            return;
        }

        var instanceId = this.LayoutsEditor.SelectedElementInstanceId;
        var editor = new LabelStylesEditor(id, settings);
        if (editor.ShowModal() == true && instanceId == this.LayoutsEditor.SelectedElementInstanceId)
        {
            this.LayoutsEditor.UpdateSelectedElementSettings<ContextLabelSettings>(_ => editor.Settings);
        }
    }

    /// <summary>Gets a value indicating whether the selected element controls row layout.</summary>
    public bool SelectedLayoutElementIsStructural => this.LayoutsEditor.SelectedElementIsStructural;

    /// <summary>Gets or sets when the selected element enters responsive overflow.</summary>
    public int SelectedLayoutElementOverflowBehavior
    {
        get => (int)this.LayoutsEditor.SelectedElementOverflowBehavior;
        set => this.LayoutsEditor.SelectedElementOverflowBehavior = (LayoutOverflowBehavior)value;
    }

    /// <summary>Gets the selected element's display name.</summary>
    public string SelectedLayoutElementDisplayName => this.LayoutsEditor.SelectedElementDisplayName;

    /// <summary>Gets the selected element's description.</summary>
    public string SelectedLayoutElementDescription => this.LayoutsEditor.SelectedElementDescription;

    /// <summary>Gets the selected element's surface and anchored side.</summary>
    public string SelectedLayoutElementAlignment => this.LayoutsEditor.SelectedElementAlignment;

    /// <summary>Gets guidance for the selected responsive behavior.</summary>
    public string SelectedLayoutElementOverflowHelpText => this.LayoutsEditor.SelectedOverflowHelpText;

    /// <summary>Gets a value indicating whether the selected element can move earlier.</summary>
    public bool CanMoveLayoutElementEarlier => this.LayoutsEditor.CanMoveSelectedElementEarlier;

    /// <summary>Gets a value indicating whether the selected element can move later.</summary>
    public bool CanMoveLayoutElementLater => this.LayoutsEditor.CanMoveSelectedElementLater;

    /// <summary>Gets a value indicating whether removing the selected element keeps the layout safely configurable.</summary>
    public bool CanRemoveLayoutElement => this.LayoutsEditor.CanRemoveSelectedElement;

    /// <summary>Gets the catalog entry for the selected segment's icon.</summary>
    public object? SelectedDefinition => this.LayoutsEditor.SelectedElementId is { } id ? LayoutElementCatalog.Find(id) : null;

    /// <summary>Gets a value indicating whether another copy is allowed on the same row.</summary>
    public bool CanDuplicate => this.LayoutsEditor.SelectedElementId is { } id && LayoutElementCatalog.CanRepeat(id);

    /// <summary>Gets a value indicating whether the last layout change can be undone.</summary>
    public bool CanUndo => this.LayoutsEditor.CanUndo;

    /// <summary>Gets a value indicating whether the last undone layout change can be restored.</summary>
    public bool CanRedo => this.LayoutsEditor.CanRedo;

    private ProfileLayoutsOptionsEditor LayoutsEditor =>
        this._layoutsEditor ?? throw new InvalidOperationException("Attach the Designer options section before editing layouts.");

    internal override void OnAttached()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._layoutsEditor = new ProfileLayoutsOptionsEditor(this.Coordinator.ProfilesEditor);
        this._collapsedGroups = this.Coordinator.CollapsedToolboxGroups;
        this.FilterToolbox();
        if (this.Coordinator.InitialRow is { } key)
        {
            this._layoutsEditor.TrySelectRow(key);
            this._revealRow = key;
        }

        this.DataContext = this;
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.RaiseDesignerProperties();
    }

    internal override void OnDetached()
    {
        this.ClearInsertionAdorner();
        this.DataContext = null;
        this._pendingDrag = null;
        this._dragRow = null;
        this._revealRow = null;
        this._displayedElementId = null;
        this._layoutsEditor = null;
    }

    private static bool TryGetDropTarget(
        ItemsControl itemsControl,
        out LayoutRowKey surface)
    {
        if (itemsControl.Tag is not LayoutRowKey key)
        {
            surface = default;
            return false;
        }

        surface = key;
        return true;
    }

    private static bool TryGetAncestorDropTarget(
        DependencyObject source,
        out LayoutRowKey surface)
    {
        DependencyObject? current = source;
        while (current != null)
        {
            if (current is ItemsControl itemsControl && TryGetDropTarget(itemsControl, out surface))
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        surface = default;
        return false;
    }

    private static int GetInsertionIndex(ItemsControl itemsControl, Point point)
    {
        for (var index = 0; index < itemsControl.Items.Count; index++)
        {
            if (itemsControl.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement container)
            {
                continue;
            }

            var origin = container.TranslatePoint(new Point(0, 0), itemsControl);
            if (point.X < origin.X + (container.ActualWidth / 2))
            {
                return index;
            }
        }

        return itemsControl.Items.Count;
    }

    private static LayoutDragPayload? GetDragPayload(IDataObject data) =>
        data.GetDataPresent(LayoutDragFormat) ? data.GetData(LayoutDragFormat) as LayoutDragPayload : null;

    private void Undo_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.ExecuteRowAction(this.LayoutsEditor.Undo);
    }

    private void Redo_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.ExecuteRowAction(this.LayoutsEditor.Redo);
    }

    private void Designer_OnKeyDown(object sender, KeyEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (e.OriginalSource is TextBoxBase || this._layoutsEditor == null)
        {
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z && this.CanUndo)
        {
            this.Undo_OnClick(sender, e);
            e.Handled = true;
        }
        else if (((Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y) ||
                  (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.Z)) && this.CanRedo)
        {
            this.Redo_OnClick(sender, e);
            e.Handled = true;
        }
    }

    private void Duplicate_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.LayoutsEditor.SelectedElementInstanceId is { } id && this.CanDuplicate)
        {
            this.ExecuteRowAction(() => this.LayoutsEditor.DuplicateElement(id));
        }
    }

    internal void ResetRows()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.ExecuteRowAction(this.LayoutsEditor.ResetToDefaults);
    }

    private void Row_OnLoaded(object sender, RoutedEventArgs e)
    {
        var border = (Border)sender;
        if (this._revealRow is { } key && border.DataContext is DesignerRow row && row.Key == key)
        {
            this._revealRow = null;
            border.BringIntoView();
        }
    }

    private void RowOption_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var button = (Button)sender;
        var row = (DesignerRow)button.DataContext;
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        if (row.Placement is { } placement)
        {
            foreach (StatusBarPlacement choice in Enum.GetValues(typeof(StatusBarPlacement)))
            {
                AddChoice(choice.ToString(), placement == choice, () => this.LayoutsEditor.SetStatusBarPlacement(row.Key, choice));
            }
        }
        else
        {
            foreach (var choice in SurfaceDensityOptions)
            {
                AddChoice(choice.DisplayName, row.Density == choice.Value, () => this.LayoutsEditor.SetRowDensity(row.Key, choice.Value));
            }
        }

        menu.IsOpen = true;

        void AddChoice(string name, bool selected, Action apply)
        {
            var item = new MenuItem { Header = name, IsChecked = selected };
            item.Click += (_, _) => this.ExecuteRowAction(apply);
            menu.Items.Add(item);
        }
    }

    private void ChooseSegment_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var button = (Button)sender;
        var row = (DesignerRow)button.DataContext;
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        this.AddSegmentChoices(menu, row.Key);
        menu.IsOpen = true;
    }

    private void AddSegmentChoices(ItemsControl menu, LayoutRowKey row)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        foreach (var group in LayoutElementCatalog.GetToolboxGroups(string.Empty))
        {
            var category = new MenuItem { Header = group.Key == ToolboxCategory.FileActions ? "File actions" : group.Key.ToString() };
            foreach (var definition in group)
            {
                var item = new MenuItem
                {
                    Header = definition.DisplayName,
                    ToolTip = definition.Description,
                    IsEnabled = this.LayoutsEditor.CanPlaceElement(definition.ElementId, row),
                };
                item.Click += (_, _) => this.AddSegment(definition, row);
                category.Items.Add(item);
            }

            menu.Items.Add(category);
        }
    }

    private void AddSegment(LayoutElementDefinition definition, LayoutRowKey row)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.ExecuteRowAction(() =>
        {
            this.LayoutsEditor.AddElement(definition, row, this.LayoutsEditor.GetElements(row).Length);
            this._revealRow = row;
        });
    }

    private void RowActionsButton_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var button = (Button)sender;
        var source = ((DesignerRow)button.DataContext).Key;
        var editor = this.LayoutsEditor;
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };

        void AddAction(string label, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = label, IsEnabled = enabled };
            item.Click += (_, _) => this.ExecuteRowAction(action);
            menu.Items.Add(item);
        }

        var count = editor.RowCount(source.Surface);
        var index = editor.IndexOf(source);
        var populated = editor.RowHasElements(source);
        var add = new MenuItem { Header = "Add segment" };
        this.AddSegmentChoices(add, source);
        menu.Items.Add(add);
        if (source.Surface != EditorBarSurface.StatusBar)
        {
            AddAction("Add row below", () => this._revealRow = editor.AddRowBelow(source));
            AddAction("Duplicate row", () => this._revealRow = editor.DuplicateRow(source));
        }

        if (count > 1)
        {
            AddAction("Move row up", () => editor.ReorderRow(source, index - 1), index > 0);
            AddAction("Move row down", () => editor.ReorderRow(source, index + 1), index + 1 < count);
        }

        var transfer = new MenuItem { Header = "Move or swap contents" };
        foreach (var target in editor.Rows)
        {
            if (source == target)
            {
                continue;
            }

            var targetPopulated = editor.RowHasElements(target);
            if (!populated && !targetPopulated)
            {
                continue;
            }

            var swap = populated && targetPopulated;
            var verb = swap ? "Swap with " : populated ? "Move to " : "Move here from ";
            var item = new MenuItem { Header = verb + editor.GetRowDisplayName(target) };
            item.Click += (_, _) => this.ExecuteRowAction(() =>
            {
                if (swap)
                {
                    editor.SwapRowContents(source, target);
                }
                else
                {
                    editor.MoveRowContents(populated ? source : target, populated ? target : source);
                }
            });
            transfer.Items.Add(item);
        }

        if (transfer.HasItems)
        {
            menu.Items.Add(transfer);
        }

        menu.Items.Add(new Separator());
        AddAction("Reset row", () => editor.ResetRow(source), editor.CanResetRow(source));
        if (populated || count > 1)
        {
            AddAction("Clear row", () => editor.ClearRow(source), populated);
            if (count > 1)
            {
                AddAction("Remove row", () => editor.RemoveRow(source));
            }
        }

        menu.IsOpen = true;
    }

    private void RowGrip_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        this._dragStart = e.GetPosition(this);
        this._pendingDrag = null;
        this._dragRow = ((DesignerRow)((FrameworkElement)sender).DataContext).Key;
    }

    private void RowGrip_OnMouseMove(object sender, MouseEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._dragRow is not { } key || !this.ShouldStartDrag(e))
        {
            return;
        }

        this._dragRow = null;
        try
        {
            var data = new DataObject(RowDragFormat, key);
            DragDrop.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Move);
        }
        catch (Exception exception)
        {
            this.Coordinator.ReportFailure(exception);
        }
    }

    private void Row_OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(RowDragFormat) || e.Data.GetData(RowDragFormat) is not LayoutRowKey source)
        {
            return;
        }

        var border = (Border)sender;
        var target = ((DesignerRow)border.DataContext).Key;
        var canMove = source.Surface == target.Surface && source != target;
        if (canMove)
        {
            border.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.SystemHighlightBrushKey);
        }

        e.Effects = canMove ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void Row_OnDragLeave(object sender, DragEventArgs e)
    {
        ((Border)sender).ClearValue(Border.BorderBrushProperty);
    }

    private void Row_OnDrop(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var border = (Border)sender;
        border.ClearValue(Border.BorderBrushProperty);
        if (!e.Data.GetDataPresent(RowDragFormat) || e.Data.GetData(RowDragFormat) is not LayoutRowKey source)
        {
            return;
        }

        e.Handled = true;
        e.Effects = DragDropEffects.None;
        var target = ((DesignerRow)border.DataContext).Key;
        if (source.Surface == target.Surface && source != target)
        {
            this.ExecuteRowAction(() => this.LayoutsEditor.ReorderRow(source, this.LayoutsEditor.IndexOf(target)));
            e.Effects = DragDropEffects.Move;
        }
    }

    private bool ShouldStartDrag(MouseEventArgs e)
    {
        var current = e.GetPosition(this);
        return e.LeftButton == MouseButtonState.Pressed &&
            (Math.Abs(current.X - this._dragStart.X) >= SystemParameters.MinimumHorizontalDragDistance ||
             Math.Abs(current.Y - this._dragStart.Y) >= SystemParameters.MinimumVerticalDragDistance);
    }

    private void ExecuteRowAction(Action action)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        try
        {
            action();
            this.RaiseDesignerProperties();
        }
        catch (Exception exception)
        {
            this.Coordinator.ReportFailure(exception);
        }
    }

    private void LayoutElementTile_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (sender is not FrameworkElement element)
        {
            return;
        }

        this._dragRow = null;
        this._dragStart = e.GetPosition(this);
        switch (element.DataContext)
        {
            case LayoutElementDefinition definition:
                this._pendingDrag = new LayoutDragPayload(definition);
                break;
            case LayoutElementSummary summary when TryGetAncestorDropTarget(element, out var surface):
                this._pendingDrag = new LayoutDragPayload(summary);
                if (this.LayoutsEditor.TrySelectElement(surface, summary.InstanceId))
                {
                    this.RaiseDesignerProperties();
                }

                break;
            default:
                this._pendingDrag = null;
                break;
        }
    }

    private void ToolboxTile_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._pendingDrag = null;
        this.ShowTileMenu((Button)sender, PlacementMode.Bottom);
    }

    private void LayoutElementTile_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (e.Key is Key.Enter or Key.Space or Key.Apps ||
            (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift))
        {
            e.Handled = true;
            this.ShowTileMenu((FrameworkElement)sender, PlacementMode.Bottom);
        }
    }

    private void LayoutElementTile_OnPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        e.Handled = true;
        this.ShowTileMenu((FrameworkElement)sender, PlacementMode.MousePoint);
    }

    private void ShowTileMenu(FrameworkElement tile, PlacementMode placement)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        ContextMenu menu;
        if (tile.DataContext is LayoutElementDefinition definition)
        {
            menu = new ContextMenu();
            foreach (var target in this.LayoutsEditor.Rows)
            {
                var add = new MenuItem
                {
                    Header = "Add to " + this.LayoutsEditor.GetRowDisplayName(target),
                    IsEnabled = this.LayoutsEditor.CanPlaceElement(definition.ElementId, target),
                };
                add.Click += (_, _) => this.AddSegment(definition, target);
                menu.Items.Add(add);
            }
        }
        else if (tile.DataContext is LayoutElementSummary summary && TryGetAncestorDropTarget(tile, out var surface))
        {
            if (this.LayoutsEditor.TrySelectElement(surface, summary.InstanceId))
            {
                this.RaiseSelectionProperties();
            }

            menu = this.CreateElementContextMenu(summary, surface);
            menu.Closed += (_, _) => this.RaiseDesignerProperties();
        }
        else
        {
            return;
        }

        menu.PlacementTarget = tile;
        menu.Placement = placement;
        menu.IsOpen = true;
    }

    private ContextMenu CreateElementContextMenu(LayoutElementSummary summary, LayoutRowKey sourceSurface)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var menu = new ContextMenu();
        var moveEarlier = new MenuItem
        {
            Header = "Move earlier",
            IsEnabled = this.LayoutsEditor.CanMoveSelectedElementEarlier,
        };
        moveEarlier.Click += (_, _) => this.ExecuteRowAction(this.LayoutsEditor.MoveSelectedElementEarlier);
        menu.Items.Add(moveEarlier);

        var moveLater = new MenuItem
        {
            Header = "Move later",
            IsEnabled = this.LayoutsEditor.CanMoveSelectedElementLater,
        };
        moveLater.Click += (_, _) => this.ExecuteRowAction(this.LayoutsEditor.MoveSelectedElementLater);
        menu.Items.Add(moveLater);

        if (LayoutElementCatalog.CanRepeat(summary.ElementId))
        {
            var duplicate = new MenuItem { Header = "Duplicate" };
            duplicate.Click += (_, _) => this.ExecuteRowAction(() => this.LayoutsEditor.DuplicateElement(summary.InstanceId));
            menu.Items.Add(duplicate);
        }

        var moveTo = new MenuItem { Header = "Move to row" };
        var copyTo = new MenuItem { Header = "Copy to row" };
        foreach (var targetSurface in this.LayoutsEditor.Rows)
        {
            if (targetSurface == sourceSurface)
            {
                continue;
            }

            var capturedTarget = targetSurface;
            var move = new MenuItem
            {
                Header = this.LayoutsEditor.GetRowDisplayName(targetSurface),
                IsEnabled = this.LayoutsEditor.CanPlaceElement(summary.ElementId, targetSurface, summary.InstanceId),
            };
            move.Click += (_, _) => this.ExecuteRowAction(
                () => this.LayoutsEditor.MoveElement(
                    summary.InstanceId,
                    capturedTarget,
                    this.LayoutsEditor.GetElements(capturedTarget).Length));
            moveTo.Items.Add(move);

            var copy = new MenuItem
            {
                Header = this.LayoutsEditor.GetRowDisplayName(targetSurface),
                IsEnabled = this.LayoutsEditor.CanCopyElement(summary.InstanceId, targetSurface),
            };
            copy.Click += (_, _) => this.ExecuteRowAction(
                () => this.LayoutsEditor.CopyElement(
                    summary.InstanceId,
                    capturedTarget,
                    this.LayoutsEditor.GetElements(capturedTarget).Length));
            copyTo.Items.Add(copy);
        }

        menu.Items.Add(moveTo);
        menu.Items.Add(copyTo);
        menu.Items.Add(new Separator());

        var remove = new MenuItem
        {
            Header = "Remove",
            IsEnabled = this.LayoutsEditor.CanRemoveElement(summary.InstanceId),
        };
        remove.Click += (_, _) => this.ExecuteRowAction(() => this.LayoutsEditor.RemoveElement(summary.InstanceId));
        menu.Items.Add(remove);
        return menu;
    }

    private void LayoutElementTile_OnMouseMove(object sender, MouseEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var payload = this._pendingDrag;
        if (payload == null || !this.ShouldStartDrag(e))
        {
            return;
        }

        this._pendingDrag = null;
        try
        {
            // Release the toolbox button before dragging so dropping does not open its menu.
            if (sender is Button button)
            {
                button.ReleaseMouseCapture();
            }

            if (payload.InstanceId != null)
            {
                this.RowsCommands.Visibility = Visibility.Hidden;
                this.RemoveDropZone.Visibility = Visibility.Visible;
            }

            var data = new DataObject(LayoutDragFormat, payload);
            DragDrop.DoDragDrop(
                (DependencyObject)sender,
                data,
                payload.InstanceId == null ? DragDropEffects.Copy : DragDropEffects.Move | DragDropEffects.Copy);
        }
        catch (Exception exception)
        {
            this.Coordinator.ReportFailure(exception);
        }
        finally
        {
            this.RemoveDropZone.Visibility = Visibility.Collapsed;
            this.RowsCommands.Visibility = Visibility.Visible;
            this.ClearInsertionAdorner();
        }
    }

    private LayoutDrop? GetLayoutDrop(ItemsControl target, DragEventArgs e)
    {
        if (!TryGetDropTarget(target, out var row) || GetDragPayload(e.Data) is not { } payload)
        {
            return null;
        }

        var editor = this.LayoutsEditor;
        var copy = payload.InstanceId == null || IsCopyRequested(e);
        var index = editor.GetDropInsertionIndex(
            row, GetInsertionIndex(target, e.GetPosition(target)), payload.ElementId, copy ? null : payload.InstanceId);
        var allowed = payload.InstanceId == null
            ? editor.CanPlaceElement(payload.ElementId, row)
            : copy
                ? editor.CanCopyElement(payload.InstanceId, row)
                : editor.CanMoveElement(payload.InstanceId, row, index);
        return allowed ? new LayoutDrop(payload, row, index, copy ? DragDropEffects.Copy : DragDropEffects.Move) : null;
    }

    private void LayoutDropZone_OnDragOver(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var target = (ItemsControl)sender;
        var drop = this.GetLayoutDrop(target, e);
        e.Effects = drop?.Effect ?? DragDropEffects.None;
        e.Handled = true;
        if (drop is not { } placement)
        {
            this.ClearInsertionAdorner();
            return;
        }

        if (this._insertionAdorner?.AdornedElement == target && this._insertionAdorner.Index == placement.Index)
        {
            return;
        }

        this.ClearInsertionAdorner();
        if (AdornerLayer.GetAdornerLayer(target) is { } layer)
        {
            this._insertionAdorner = new InsertionAdorner(target, placement.Index, layer);
            layer.Add(this._insertionAdorner);
        }
    }

    private void LayoutDropZone_OnDragLeave(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._insertionAdorner?.AdornedElement == sender)
        {
            this.ClearInsertionAdorner();
        }
    }

    private void LayoutDropZone_OnDrop(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        this.ClearInsertionAdorner();

        try
        {
            if (this.GetLayoutDrop((ItemsControl)sender, e) is not { } drop)
            {
                return;
            }

            if (drop.Payload.ToolboxItem is { } definition)
            {
                this.LayoutsEditor.AddElement(definition, drop.Row, drop.Index);
            }
            else if (drop.Payload.InstanceId is { } instanceId)
            {
                if (drop.Effect == DragDropEffects.Copy)
                {
                    this.LayoutsEditor.CopyElement(instanceId, drop.Row, drop.Index);
                }
                else
                {
                    this.LayoutsEditor.MoveElement(instanceId, drop.Row, drop.Index);
                }
            }

            e.Effects = drop.Effect;
            this.RaiseDesignerProperties();
        }
        catch (Exception exception)
        {
            this.Coordinator.ReportFailure(exception);
        }
    }

    private void RemoveDropZone_OnDragOver(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var instanceId = GetDragPayload(e.Data)?.InstanceId;
        var canRemove = instanceId != null && this.LayoutsEditor.CanRemoveElement(instanceId);
        e.Effects = canRemove ? DragDropEffects.Move : DragDropEffects.None;
        if (sender is Border border)
        {
            SetRemoveDropZoneActive(border, canRemove);
        }

        e.Handled = true;
    }

    private void RemoveDropZone_OnDragLeave(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (sender is Border border)
        {
            SetRemoveDropZoneActive(border, false);
        }
    }

    private void RemoveDropZone_OnDrop(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        e.Handled = true;
        if (sender is Border border)
        {
            SetRemoveDropZoneActive(border, false);
        }

        var instanceId = GetDragPayload(e.Data)?.InstanceId;
        if (instanceId == null || !this.LayoutsEditor.CanRemoveElement(instanceId))
        {
            return;
        }

        try
        {
            this.LayoutsEditor.RemoveElement(instanceId);
            this.RaiseDesignerProperties();
        }
        catch (Exception exception)
        {
            this.Coordinator.ReportFailure(exception);
        }
    }

    private void MoveLayoutElementEarlierButton_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanMoveLayoutElementEarlier)
        {
            this.LayoutsEditor.MoveSelectedElementEarlier();
            this.RaiseDesignerProperties();
        }
    }

    private void MoveLayoutElementLaterButton_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanMoveLayoutElementLater)
        {
            this.LayoutsEditor.MoveSelectedElementLater();
            this.RaiseDesignerProperties();
        }
    }

    private void RemoveLayoutElementButton_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanRemoveLayoutElement)
        {
            this.LayoutsEditor.RemoveSelectedElement();
            this.RaiseDesignerProperties();
        }
    }

    private void Designer_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged)
        {
            return;
        }

        const double paneInset = 20;
        const double topInset = 16;
        const double divider = 1;
        const double toolboxWidth = 224 + (2 * paneInset);
        const double propertiesWidth = 248 + (2 * paneInset);
        const double workspaceInsets = 2 * (paneInset + divider);
        var stacked = e.NewSize.Width < toolboxWidth + propertiesWidth + workspaceInsets + this.RowsControl.MinWidth + SystemParameters.VerticalScrollBarWidth;
        var star = new GridLength(1, GridUnitType.Star);
        var toolboxColumnWidth = stacked ? star : new GridLength(toolboxWidth);
        if (this.ToolboxColumn.Width == toolboxColumnWidth)
        {
            return;
        }

        this.ToolboxColumn.Width = toolboxColumnWidth;
        this.RowsColumn.Width = stacked ? new GridLength(0) : star;
        this.PropertiesColumn.Width = stacked ? star : new GridLength(propertiesWidth);
        this.RowsArea.Height = star;
        this.ToolsArea.Height = stacked ? star : new GridLength(0);
        this.ToolsArea.MinHeight = stacked ? 134 : 0;
        this.ToolsSplitter.Visibility = stacked ? Visibility.Visible : Visibility.Collapsed;
        this.ElementDescription.Visibility = stacked ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumn(this.RowsWorkspace, stacked ? 0 : 1);
        Grid.SetColumnSpan(this.RowsWorkspace, stacked ? 3 : 1);
        this.RowsWorkspace.BorderThickness = stacked ? new Thickness(0, 0, 0, divider) : new Thickness(divider, 0, divider, 0);
        this.RowsHeader.Margin = new Thickness(paneInset, stacked ? 12 : topInset, paneInset, 0);
        this.RowsControl.Margin = new Thickness(paneInset, 0, paneInset, stacked ? 8 : topInset);

        // Stacked tools share the gap and sit directly below the splitter.
        var inner = stacked ? paneInset / 2 : paneInset;
        var top = stacked ? 0 : topInset;
        this.ToolboxPane.Margin = new Thickness(paneInset, top, 0, 0);
        var headingGap = stacked ? 8 : 10;
        this.ToolboxHeading.Margin = new Thickness(0, 0, inner, headingGap);
        this.PropertiesHeader.Margin = new Thickness(0, 0, paneInset, headingGap);
        this.ToolboxSearchBox.Margin = new Thickness(0, 0, inner, 12);
        this.PropertiesPane.Margin = new Thickness(inner, top, 0, 0);
        Grid.SetRow(this.ToolboxPane, stacked ? 2 : 0);
        Grid.SetRow(this.PropertiesPane, stacked ? 2 : 0);
    }

    private void ClearInsertionAdorner()
    {
        if (this._insertionAdorner is { } adorner)
        {
            adorner.Layer.Remove(adorner);
            this._insertionAdorner = null;
        }
    }

    private static void SetRemoveDropZoneActive(Border target, bool active)
    {
        if (active)
        {
            target.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.AccentPaleBrushKey);
        }
        else
        {
            target.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
        }
    }

    private static bool IsCopyRequested(DragEventArgs e) =>
        (e.KeyStates & DragDropKeyStates.ControlKey) == DragDropKeyStates.ControlKey;

    private void RaiseDesignerProperties()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.RaisePropertyChanged(nameof(this.TopRows), nameof(this.LeftRows), nameof(this.RightRows), nameof(this.BottomRows), nameof(this.StatusRows));
        this.RaiseSelectionProperties();
    }

    private void RaiseSelectionProperties()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var selectedId = this.LayoutsEditor.SelectedElementInstanceId;
        if (selectedId != this._displayedElementId)
        {
            this._displayedElementId = selectedId;
            this.AdvancedSettings.IsExpanded = false;
            this.PropertiesScrollViewer.ScrollToTop();
        }

        this.RaisePropertyChanged(
            nameof(this.CanUndo),
            nameof(this.CanRedo),
            nameof(this.CanDuplicate),
            nameof(this.SelectedDefinition),
            nameof(this.HasSelectedLayoutElement),
            nameof(this.SelectedLayoutElementIsStructural),
            nameof(this.SelectedLayoutElementOverflowBehavior),
            nameof(this.SelectedLayoutElementDisplayName),
            nameof(this.SelectedLayoutElementDescription),
            nameof(this.SelectedLayoutElementAlignment),
            nameof(this.SelectedLayoutElementOverflowHelpText),
            nameof(this.CanMoveLayoutElementEarlier),
            nameof(this.CanMoveLayoutElementLater),
            nameof(this.CanRemoveLayoutElement),
            nameof(this.HasSelectedBreadcrumbSettings),
            nameof(this.SelectedBreadcrumbStyle),
            nameof(this.BreadcrumbLinkText),
            nameof(this.HasSelectedLocationBreadcrumbSettings),
            nameof(this.HasSelectedCustomLabelSettings),
            nameof(this.SelectedCustomLabelText),
            nameof(this.SelectedCustomLabelExpandVariables),
            nameof(this.SelectedCustomLabelPreview),
            nameof(this.HasSelectedFileLabelSettings),
            nameof(this.HasSelectedAgentStatusSettings),
            nameof(this.SelectedAgentShowText),
            nameof(this.HasSelectedContextLabel),
            nameof(this.EditRulesLabel),
            nameof(this.SelectedLocationShowSolutionRoot),
            nameof(this.SelectedLocationShowSolutionFolders),
            nameof(this.SelectedLocationShowProject),
            nameof(this.SelectedLocationShowProjectFolders),
            nameof(this.SelectedLocationShowParentFolder),
            nameof(this.SelectedLocationShowFileName),
            nameof(this.SelectedFileLabelDisplay),
            nameof(this.SelectedFileLabelDoubleClickAction),
            nameof(this.SelectedFileLabelControlDoubleClickAction),
            nameof(this.SelectedLocationResultView),
            nameof(this.SelectedPopupShowFilterBoxWhenEmpty));
    }

    private sealed class DesignerRow
    {
        internal DesignerRow(ProfileLayoutsOptionsEditor editor, LayoutRowKey key)
        {
            this.Key = key;
            this.Title = editor.GetRowDisplayName(key);
            this.CanReorder = editor.RowCount(key.Surface) > 1;
            var index = editor.IndexOf(key);
            var first = index == 0;
            var marker = first ? Visibility.Visible : Visibility.Hidden;
            this.IsControlsRow = key.Surface is EditorBarSurface.BottomControl or EditorBarSurface.BottomControlRight;
            this.CanvasTitle = this.Title;
            if (this.IsControlsRow)
            {
                var side = key.Surface == EditorBarSurface.BottomControl ? "Left" : "Right";
                this.CanvasTitle = this.CanReorder ? $"{side} {index + 1}" : side;
            }

            this.ZoomVisibility = key.Surface == EditorBarSurface.BottomControl ? marker : Visibility.Collapsed;
            this.ScrollbarVisibility = this.IsControlsRow ? marker : Visibility.Collapsed;
            this.PlacementHint = first ? key.Surface switch
            {
                EditorBarSurface.BottomControl => "Between zoom and the horizontal scrollbar",
                EditorBarSurface.BottomControlRight => "To the right of the horizontal scrollbar",
                EditorBarSurface.Bottom => "Below the horizontal scrollbar",
                EditorBarSurface.StatusBar => "One compact row for the active editor",
                _ => null,
            } : null;
            var status = editor.GetRowStatus(key);
            this.Status = this.IsControlsRow && this.PlacementHint != null ? this.PlacementHint + Environment.NewLine + status : status;
            var elements = editor.GetElements(key);
            this.Elements = elements;
            this.Density = editor.GetRowDensity(key);
            this.Placement = editor.GetStatusBarPlacement(key);
        }

        public LayoutRowKey Key { get; }

        public string Title { get; }

        public string CanvasTitle { get; }

        public bool IsControlsRow { get; }

        public string Status { get; }

        public string? PlacementHint { get; }

        public Visibility ZoomVisibility { get; }

        public Visibility ScrollbarVisibility { get; }

        public int ScrollbarColumn => this.Key.Surface == EditorBarSurface.BottomControlRight ? 0 : 2;

        public string AddPrompt => this.ScrollbarVisibility == Visibility.Collapsed ? "+  Drop here or choose a segment" : "+  Add segment";

        public string ActionsLabel => this.Title + " actions";

        public string RowOptionLabel => this.Title + (this.Placement.HasValue ? " placement" : " size");

        public string RowOptionValue => this.Placement?.ToString() ?? this.Density.ToString();

        public StatusBarPlacement? Placement { get; }

        public bool CanReorder { get; }

        public IEnumerable Elements { get; }

        public DisplayStyle Density { get; }
    }

    private readonly record struct LayoutDrop(LayoutDragPayload Payload, LayoutRowKey Row, int Index, DragDropEffects Effect);

    private sealed class InsertionAdorner : Adorner
    {
        internal InsertionAdorner(ItemsControl target, int index, AdornerLayer layer)
            : base(target)
        {
            this.Index = index;
            this.Layer = layer;
            this.IsHitTestVisible = false;
        }

        internal int Index { get; }

        internal AdornerLayer Layer { get; }

        protected override void OnRender(DrawingContext drawingContext)
        {
            var target = (ItemsControl)this.AdornedElement;
            var accent = this.TryFindResource(EnvironmentColors.SystemHighlightBrushKey) as Brush ?? SystemColors.HighlightBrush;
            if (!target.HasItems)
            {
                var bounds = new Rect(target.RenderSize);
                bounds.Inflate(-1, -1);
                drawingContext.DrawRoundedRectangle(null, new Pen(accent, 2), bounds, 4, 4);
                return;
            }

            var afterLast = this.Index == target.Items.Count;
            var neighbor = afterLast ? this.Index - 1 : this.Index;
            if (target.ItemContainerGenerator.ContainerFromIndex(neighbor) is not FrameworkElement container)
            {
                return;
            }

            var origin = container.TranslatePoint(new Point(afterLast ? container.ActualWidth : 0, 0), target);
            var end = new Point(origin.X, origin.Y + container.ActualHeight);
            var background = this.TryFindResource(ThemedDialogColors.ListBoxBrushKey) as Brush ?? SystemColors.WindowBrush;
            var outline = new Pen(background, 1);
            drawingContext.DrawLine(new Pen(background, 5), origin, end);
            drawingContext.DrawLine(new Pen(accent, 3), origin, end);
            drawingContext.DrawEllipse(accent, outline, origin, 3.5, 3.5);
            drawingContext.DrawEllipse(accent, outline, end, 3.5, 3.5);
        }
    }

    private sealed class LayoutDragPayload
    {
        internal LayoutDragPayload(LayoutElementDefinition definition)
        {
            this.ToolboxItem = definition;
            this.ElementId = definition.ElementId;
        }

        internal LayoutDragPayload(LayoutElementSummary summary)
        {
            this.InstanceId = summary.InstanceId;
            this.ElementId = summary.ElementId;
        }

        internal LayoutElementDefinition? ToolboxItem { get; }

        internal string? InstanceId { get; }

        internal string ElementId { get; }
    }
}
