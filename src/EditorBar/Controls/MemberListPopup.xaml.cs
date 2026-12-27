// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Language.Intellisense;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Interaction logic for MemberListPopup.xaml
/// </summary>
public partial class MemberListPopup : Popup
{
    private static readonly AsyncLocal<MemberListPopup?> CurrentMenuInteractionPopupHolder = new();
    private int _suspendAutoCloseCount;
    private MemberListPopup? _submenu;
    private IWpfKeyboardTrackingService? _keyboard;
    private bool _tracking;
    private int _overflowIndex = -1;

    public static readonly DependencyProperty ContentProperty = DependencyProperty.Register(
        nameof(Content), typeof(UIElement), typeof(MemberListPopup), new PropertyMetadata(default(UIElement)));

    internal static MemberListPopup? CurrentMenuInteractionPopup => CurrentMenuInteractionPopupHolder.Value;

    public UIElement Content
    {
        get => (UIElement)this.GetValue(ContentProperty);
        set => this.SetValue(ContentProperty, value);
    }

    public MemberListPopup()
    {
        this.InitializeComponent();

        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Local);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.None);
        KeyboardNavigation.SetControlTabNavigation(this, KeyboardNavigationMode.None);
    }

    internal void ShowOverflow(object[] entries, BreadcrumbPopupPreferences? preferences, string filterHint, int focusIndex = 0)
    {
        if (entries.Length == 0)
        {
            this.IsOpen = false;
            return;
        }

        this._overflowIndex = Math.Max(0, focusIndex);
        if (this.Content is not MemberList { FilterTextBox.Text.Length: 0 })
        {
            var menu = new MemberList(entries, preferences?.ForOverflow(entries), filterHint) { PopupHost = this };
            menu.ItemSelected += (_, _) => this.InvokeOverflowItem(menu.ListBox, preferences);
            this.Content = menu;
        }

        if (this.IsOpen)
        {
            this.FocusOverflowItem();
            return;
        }

        this.IsOpen = true;
    }

    private void FocusOverflowItem()
    {
        var list = ((MemberList)this.Content).ListBox;
        list.SelectedIndex = this._overflowIndex;
        list.ScrollIntoView(list.SelectedItem);
        list.UpdateLayout();
        if (list.ItemContainerGenerator.ContainerFromIndex(this._overflowIndex) is ListBoxItem item)
        {
            item.AcquireWin32Focus(out _);
            item.Focus();
        }
    }

    private void InvokeOverflowItem(ListBox list, BreadcrumbPopupPreferences? preferences)
    {
        switch (list.SelectedItem)
        {
            case BreadcrumbModel crumb when list.ItemContainerGenerator.ContainerFromItem(crumb) is ListBoxItem row:
                crumb.Command?.Execute(null);
                if (crumb.CanHaveChildren)
                {
                    this._submenu ??= new MemberListPopup { Placement = PlacementMode.Right, _keyboard = this._keyboard };
                    this._submenu.PlacementTarget = row;
                    this._submenu.ShowItemsAsync(crumb.ItemsProvider, crumb.TreeItemsProvider, preferences?.For(crumb)).FireAndForget();
                }

                break;
            case MemberListItemViewModel action when action.Command?.CanExecute(action.CommandParameter) == true:
                action.Command.Execute(action.CommandParameter);
                this.IsOpen = false;
                break;
            case LegacyLabelViewModel label:
                var command = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? label.SecondaryCommand : label.PrimaryCommand;
                this.IsOpen = false;
                command.Execute(null!);
                break;
        }
    }

    internal async Task ShowItemsAsync(
        Func<Task<IList<MemberListItemViewModel>>>? itemsProvider,
        Func<Task<IList<MemberTreeItemViewModel>>>? treeProvider,
        MemberListPreferences? preferences)
    {
        var target = this.PlacementTarget;
        if (treeProvider != null)
        {
            var items = await treeProvider();
            if (items.Count == 0 || !IsCurrent())
            {
                return;
            }

            var tree = new MemberTree(items, preferences) { PopupHost = this };
            tree.ItemInvoked += (_, _) =>
            {
                if (tree.SelectedItem is MemberTreeItemViewModel item)
                {
                    this.IsOpen = false;
                    item.Command?.Execute(item.CommandParameter);
                }
            };
            this.Content = tree;
        }
        else if (itemsProvider != null)
        {
            var items = await itemsProvider();
            if (items is not { Count: > 0 } || !IsCurrent())
            {
                return;
            }

            var list = new MemberList(items, preferences) { PopupHost = this };
            list.ItemSelected += (_, _) =>
            {
                if (list.ListBox.SelectedItem is MemberListItemViewModel item)
                {
                    this.IsOpen = false;
                    item.Command?.Execute(item.CommandParameter);
                }
            };
            this.Content = list;
        }
        else
        {
            return;
        }

        this.IsOpen = true;

        // The parent list can close or move to another row while a provider is loading.
        bool IsCurrent() => target == this.PlacementTarget && target?.IsVisible != false;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        this._keyboard ??= this.FindAncestor<StatusBarHost>()?.KeyboardService;
        if (this._keyboard != null)
        {
            this.Child!.IsKeyboardFocusWithinChanged += this.OnPopupFocusChanged;
        }

        if (this._overflowIndex >= 0)
        {
            this.FocusOverflowItem();
        }

        this.PopupBorder.UpdateLayout();
        var openSessionWidth = this.PopupBorder.ActualWidth;
        if (openSessionWidth > 0)
        {
            // Filtering changes which items participate in measurement. Lock the opening
            // width so those changes cannot resize the popup while it remains open.
            this.PopupBorder.Width = openSessionWidth;
        }

        if (this.Child?.IsKeyboardFocusWithin == false)
        {
            this.Child.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        }
    }

    private void OnPopupFocusChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        // VS otherwise routes navigation and editing keys to the active document.
        if ((bool)e.NewValue && PresentationSource.FromVisual(this.Child!) is HwndSource source)
        {
            const uint wmKeyDown = 0x0100;
            const uint wmKeyUp = 0x0101;
            this._keyboard!.BeginTrackingKeyboard(source.Handle, [wmKeyDown, wmKeyUp]);
            this._tracking = true;
        }
        else
        {
            this.StopTracking();
        }
    }

    private void StopTracking()
    {
        if (this._tracking)
        {
            this._tracking = false;
            this._keyboard!.EndTrackingKeyboard();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (this._keyboard != null)
        {
            this.Child!.IsKeyboardFocusWithinChanged -= this.OnPopupFocusChanged;
            this.StopTracking();
        }

        base.OnClosed(e);
        if (this._submenu != null)
        {
            this._submenu.IsOpen = false;
            this._submenu.ClearValue(PlacementTargetProperty);
            this._submenu = null;
        }

        if (this._overflowIndex >= 0 || this.Content is MemberTree)
        {
            this._overflowIndex = -1;
            this.ClearValue(ContentProperty);
        }

        this.PopupBorder.ClearValue(FrameworkElement.WidthProperty);
        this._suspendAutoCloseCount = 0;
        this.StaysOpen = false;
        if (Equals(this, Mouse.Captured!))
        {
            Mouse.Capture(null!);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            var target = this.PlacementTarget;
            this.IsOpen = false;

            var symbolChevronButton = this.FindAncestor<SymbolChevronButton>();
            if (target != null)
            {
                target.Focus();
            }
            else if (symbolChevronButton != null)
            {
                FocusOwnerAsync(symbolChevronButton).FireAndForget();
            }

            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private static async Task FocusOwnerAsync(SymbolChevronButton symbolChevronButton)
    {
        await Task.Yield();
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

        //symbolChevronButton.AcquireWin32Focus(out _);
        symbolChevronButton.FocusButton();
    }

    internal IDisposable SuspendAutoClose()
    {
        this._suspendAutoCloseCount++;
        this.StaysOpen = true;
        return new SuspendAutoCloseScope(this);
    }

    internal static IDisposable EnterMenuInteraction(MemberListPopup popup)
    {
        var previousPopup = CurrentMenuInteractionPopupHolder.Value;
        CurrentMenuInteractionPopupHolder.Value = popup;
        return new MenuInteractionScope(previousPopup);
    }

    private void ResumeAutoClose()
    {
        if (this._suspendAutoCloseCount > 0)
        {
            this._suspendAutoCloseCount--;
        }

        if (this._suspendAutoCloseCount == 0)
        {
            this.StaysOpen = false;
        }
    }

    private sealed class SuspendAutoCloseScope(MemberListPopup popup) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (this._disposed)
            {
                return;
            }

            popup.ResumeAutoClose();
            this._disposed = true;
        }
    }

    private sealed class MenuInteractionScope(MemberListPopup? previousPopup) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (this._disposed)
            {
                return;
            }

            CurrentMenuInteractionPopupHolder.Value = previousPopup;
            this._disposed = true;
        }
    }
}
