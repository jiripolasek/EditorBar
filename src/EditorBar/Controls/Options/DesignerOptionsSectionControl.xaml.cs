// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections;
using System.Collections.Immutable;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Options;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Presents the profile-scoped, three-surface drag-and-drop Editor Bar designer.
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

    private ProfilesOptionsSectionEditor? _profilesEditor;
    private ProfileLayoutsOptionsEditor? _layoutsEditor;
    private Point _dragStart;
    private LayoutDragPayload? _pendingDrag;
    private bool _contextDockVisible = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="DesignerOptionsSectionControl" /> class.
    /// </summary>
    public DesignerOptionsSectionControl()
    {
        this.InitializeComponent();
    }

    /// <summary>Gets the complete profiles available for editing.</summary>
    public IEnumerable Profiles => this.ProfilesEditor.ProfileChoices;

    /// <summary>Gets or sets the profile whose surfaces are shown on the canvas.</summary>
    public string? SelectedProfileId
    {
        get => this.ProfilesEditor.SelectedProfileId;
        set
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (this.ProfilesEditor.TrySelectProfile(value))
            {
                _ = this.LayoutsEditor.SelectedElementInstanceId;
                this.RaiseDesignerProperties();
            }
        }
    }

    /// <summary>Gets structural elements available to drag onto a row.</summary>
    public IEnumerable LayoutPaletteElements => new[] { LayoutElementCatalog.Find(BuiltInElementIds.FlexibleSpace)! };

    /// <summary>Gets functionality elements available to drag onto a row.</summary>
    public IEnumerable FunctionPaletteElements => LayoutElementCatalog.All.RemoveAt(0);

    /// <summary>Gets the rows in visual order across the three locations.</summary>
    public IEnumerable Rows => this.LayoutsEditor.Rows.Select(key => new DesignerRow(this.LayoutsEditor, key)).ToArray();

    /// <summary>Gets the responsive overflow choices for the selected element.</summary>
    public IEnumerable OverflowBehaviors => OverflowBehaviorOptions;

    /// <summary>Gets a value indicating whether a canvas element is selected.</summary>
    public bool HasSelectedLayoutElement => this.LayoutsEditor.HasSelectedElement;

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

    private ProfilesOptionsSectionEditor ProfilesEditor =>
        this._profilesEditor ?? throw new InvalidOperationException("Attach the Designer options section before using profiles.");

    private ProfileLayoutsOptionsEditor LayoutsEditor =>
        this._layoutsEditor ?? throw new InvalidOperationException("Attach the Designer options section before editing layouts.");

    internal override void OnAttached()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._profilesEditor = this.Coordinator.ProfilesEditor;
        this._layoutsEditor = new ProfileLayoutsOptionsEditor(this._profilesEditor);
        if (this.Coordinator.InitialRow is { } key)
        {
            this._layoutsEditor.TrySelectRow(key);
            this._revealRow = key;
        }

        _ = this._layoutsEditor.SelectedElementInstanceId;
        this.DataContext = this;
        this.ContextTabControl.SelectedIndex = 0;
        this._contextDockVisible = true;
        this.UpdateContextDockState();
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        _ = this.LayoutsEditor.SelectedElementInstanceId;
        this.RaisePropertyChanged(nameof(this.Profiles), nameof(this.SelectedProfileId));
        this.RaiseDesignerProperties();
    }

    internal override void OnDetached()
    {
        this.DataContext = null;
        this._pendingDrag = null;
        this._dragRow = null;
        this._revealRow = null;
        this._layoutsEditor = null;
        this._profilesEditor = null;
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

    private void ManageProfilesButton_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.Coordinator.NavigateTo(OptionsSection.Profiles);
    }

    private void ResetToDefaultButton_OnClick(object sender, RoutedEventArgs e)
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

    private void AddRowButton_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var row = (DesignerRow)((Button)sender).DataContext;
        this.ExecuteRowAction(() => this._revealRow = this.LayoutsEditor.AddRow(row.Key.Surface));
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
        AddAction("Duplicate row", () => this._revealRow = editor.DuplicateRow(source));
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

        if (populated || count > 1)
        {
            menu.Items.Add(new Separator());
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
                this._pendingDrag = new LayoutDragPayload(null, definition.ElementId);
                break;
            case LayoutElementSummary summary when TryGetAncestorDropTarget(element, out var surface):
                this._pendingDrag = new LayoutDragPayload(summary.InstanceId, summary.ElementId);
                if (this.LayoutsEditor.TrySelectElement(surface, summary.InstanceId))
                {
                    this.ShowPropertiesPanel();
                    this.RaiseDesignerProperties();
                }

                break;
            default:
                this._pendingDrag = null;
                break;
        }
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
                add.Click += (_, _) => this.ExecuteRowAction(
                    () => this.LayoutsEditor.AddElement(definition.ElementId, target, this.LayoutsEditor.GetElements(target).Length));
                menu.Items.Add(add);
            }
        }
        else if (tile.DataContext is LayoutElementSummary summary && TryGetAncestorDropTarget(tile, out var surface))
        {
            this.LayoutsEditor.TrySelectElement(surface, summary.InstanceId);
            this.ShowPropertiesPanel();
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
    }

    private void LayoutDropZone_OnDragOver(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        e.Effects = DragDropEffects.None;
        var canPlace = false;
        if (sender is ItemsControl itemsControl &&
            TryGetDropTarget(itemsControl, out var surface) &&
            GetDragPayload(e.Data) is { } payload)
        {
            var copy = payload.InstanceId == null || IsCopyRequested(e);
            canPlace = payload.InstanceId == null
                ? this.LayoutsEditor.CanPlaceElement(payload.ElementId, surface)
                : copy
                    ? this.LayoutsEditor.CanCopyElement(payload.InstanceId, surface)
                    : this.LayoutsEditor.CanMoveElement(
                        payload.InstanceId, surface, GetInsertionIndex(itemsControl, e.GetPosition(itemsControl)));
            if (canPlace)
            {
                e.Effects = copy ? DragDropEffects.Copy : DragDropEffects.Move;
            }
        }

        if (sender is ItemsControl target)
        {
            SetDropZoneActive(target, canPlace);
        }

        e.Handled = true;
    }

    private void LayoutDropZone_OnDragLeave(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (sender is ItemsControl itemsControl)
        {
            SetDropZoneActive(itemsControl, false);
        }
    }

    private void LayoutDropZone_OnDrop(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        e.Handled = true;
        if (sender is ItemsControl dropTarget)
        {
            SetDropZoneActive(dropTarget, false);
        }

        if (sender is not ItemsControl itemsControl ||
            !TryGetDropTarget(itemsControl, out var surface) ||
            GetDragPayload(e.Data) is not { } payload)
        {
            return;
        }

        try
        {
            var insertionIndex = GetInsertionIndex(itemsControl, e.GetPosition(itemsControl));
            if (payload.InstanceId == null)
            {
                if (!this.LayoutsEditor.CanPlaceElement(payload.ElementId, surface))
                {
                    return;
                }

                this.LayoutsEditor.AddElement(payload.ElementId, surface, insertionIndex);
            }
            else if (IsCopyRequested(e))
            {
                if (!this.LayoutsEditor.CanCopyElement(payload.InstanceId, surface))
                {
                    return;
                }

                this.LayoutsEditor.CopyElement(payload.InstanceId, surface, insertionIndex);
            }
            else
            {
                if (!this.LayoutsEditor.CanMoveElement(payload.InstanceId, surface, insertionIndex))
                {
                    return;
                }

                this.LayoutsEditor.MoveElement(payload.InstanceId, surface, insertionIndex);
            }

            this.RaiseDesignerProperties();
            this.ShowPropertiesPanel();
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

    private void ToggleContextDockButton_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._contextDockVisible = !this._contextDockVisible;
        this.UpdateContextDockState();
    }

    private void ShowPropertiesPanel()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._contextDockVisible = true;
        this.UpdateContextDockState();
        this.ContextTabControl.SelectedIndex = 1;
    }

    private void UpdateContextDockState()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.ContextDock.Visibility = this._contextDockVisible ? Visibility.Visible : Visibility.Collapsed;
        this.ContextDockSpacerColumn.Width = this._contextDockVisible ? new GridLength(14) : new GridLength(0);
        this.ContextDockColumn.Width = this._contextDockVisible ? new GridLength(280) : new GridLength(0);
        this.ToggleContextDockButton.Content = this._contextDockVisible ? "\uE89F" : "\uE8A0";
        this.ToggleContextDockButton.ToolTip = this._contextDockVisible ? "Close element panel" : "Open element panel";
        AutomationProperties.SetName(
            this.ToggleContextDockButton,
            this._contextDockVisible ? "Hide element panel" : "Show element panel");
    }

    private static void SetDropZoneActive(ItemsControl target, bool active)
    {
        if (active)
        {
            target.SetResourceReference(Control.BackgroundProperty, EnvironmentColors.AccentPaleBrushKey);
        }
        else
        {
            target.Background = Brushes.Transparent;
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
            target.Background = Brushes.Transparent;
        }
    }

    private static bool IsCopyRequested(DragEventArgs e) =>
        (e.KeyStates & DragDropKeyStates.ControlKey) == DragDropKeyStates.ControlKey;

    private void RaiseDesignerProperties()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!this.HasSelectedLayoutElement)
        {
            this.ContextTabControl.SelectedIndex = 0;
        }

        this.RaisePropertyChanged(
            nameof(this.LayoutPaletteElements),
            nameof(this.FunctionPaletteElements),
            nameof(this.Rows),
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
            nameof(this.HasSelectedLocationBreadcrumbSettings),
            nameof(this.HasSelectedFileLabelSettings),
            nameof(this.HasSelectedStructureBreadcrumbSettings),
            nameof(this.SelectedLocationShowSolutionRoot),
            nameof(this.SelectedLocationShowSolutionFolders),
            nameof(this.SelectedLocationShowProject),
            nameof(this.SelectedLocationShowProjectFolders),
            nameof(this.SelectedLocationShowParentFolder),
            nameof(this.SelectedLocationShowFileName),
            nameof(this.SelectedFileLabelDisplay),
            nameof(this.SelectedFileLabelDoubleClickAction),
            nameof(this.SelectedFileLabelControlDoubleClickAction),
            nameof(this.SelectedStructureSearchResultView),
            nameof(this.SelectedStructureShowFilterBoxWhenEmpty));
    }

    private sealed class DesignerRow
    {
        private readonly ProfileLayoutsOptionsEditor _editor;

        internal DesignerRow(ProfileLayoutsOptionsEditor editor, LayoutRowKey key)
        {
            this._editor = editor;
            this.Key = key;
            this.Title = editor.GetRowDisplayName(key);
            this.Status = editor.GetRowStatus(key);
            this.Elements = editor.GetElements(key);
            this.CanReorder = editor.RowCount(key.Surface) > 1;
            this.IsLast = editor.IndexOf(key) == editor.RowCount(key.Surface) - 1;
        }

        public LayoutRowKey Key { get; }

        public string Title { get; }

        public string Status { get; }

        public string ActionsLabel => this.Title + " actions";

        public string AddLabel => "Add row below " + this.Title;

        public bool CanReorder { get; }

        public bool IsLast { get; }

        public IEnumerable Elements { get; }

        public IEnumerable Densities => SurfaceDensityOptions;

        public DisplayStyle Density
        {
            get => this._editor.GetRowDensity(this.Key);
            set => this._editor.SetRowDensity(this.Key, value);
        }
    }

    private sealed class LayoutDragPayload
    {
        internal LayoutDragPayload(string? instanceId, string elementId)
        {
            this.InstanceId = instanceId;
            this.ElementId = elementId;
        }

        internal string? InstanceId { get; }

        internal string ElementId { get; }
    }
}
