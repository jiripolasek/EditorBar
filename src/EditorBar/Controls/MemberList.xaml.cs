// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using JPSoftworks.EditorBar.Commands;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Threading;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Interaction logic for MemberList.xaml
/// </summary>
public partial class MemberList : UserControl
{
    public event EventHandler? ItemSelected;

    private readonly CollectionViewSource _collectionViewSource;
    private readonly MemberListPreferences? _preferences;
    private SearchPatternMatcher? _filterMatcher;
    private bool _showFilterBoxWhenEmpty;

    public MemberList()
        : this(Array.Empty<MemberListItemViewModel>())
    {
    }

    public MemberList(IEnumerable<MemberListItemViewModel> members)
        : this(members, null)
    {
    }

    internal MemberList(IEnumerable<MemberListItemViewModel> members, MemberListPreferences? preferences)
        : this((IEnumerable)members, preferences)
    {
    }

    internal MemberList(object[] overflowItems, MemberListPreferences? preferences, string filterHint)
        : this((IEnumerable)overflowItems, preferences)
    {
        this.ListBox.IsTextSearchEnabled = false;
        this.FilterTextBox.Tag = filterHint;
    }

    private MemberList(IEnumerable members, MemberListPreferences? preferences)
    {
        this.InitializeComponent();
        this._preferences = preferences;
        this._showFilterBoxWhenEmpty = preferences?.Settings.ShowFilterBoxWhenEmpty == true;
        this._collectionViewSource = new CollectionViewSource { Source = members };
        this.ApplyEmptyFilterVisibilityPreference();
        this.ListBox!.ItemsSource = this._collectionViewSource.View;
        this.UpdateFilterPredicate();
    }

    public MemberListPopup? PopupHost { get; set; }

    internal bool ShowFilterBoxWhenEmpty => this._showFilterBoxWhenEmpty;

    private void ListBox_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Escape)
        {
            this.HandleEscape(e);
        }
        else if (this.ShouldIgnoreHiddenEmptyFilterDeletion(e))
        {
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Space || (e.Key == Key.Right && this.ListBox.SelectedItem is BreadcrumbModel { CanHaveChildren: true }))
        {
            this.OnItemSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.Apps || (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift))
        {
            e.Handled = this.OpenContextMenuForSelectedItem();
        }
        else if (IsCtrlEdgeNavigation(e))
        {
            this.MoveSelectionToEdge(e.Key == Key.Up);
            e.Handled = true;
        }
        else if (IsTextInputKey(e))
        {
            this.ShowFilterAndForwardKey(e);
        }
    }

    private static bool IsCtrlEdgeNavigation(KeyEventArgs e)
    {
        return (e.Key == Key.Up || e.Key == Key.Down) &&
               (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
    }

    private static bool IsTextInputKey(KeyEventArgs e)
    {
        // Ignore modifier-only keys and navigation
        if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl ||
            e.Key == Key.LeftShift || e.Key == Key.RightShift ||
            e.Key == Key.LeftAlt || e.Key == Key.RightAlt ||
            e.Key == Key.Tab || e.Key == Key.Escape ||
            e.Key == Key.Up || e.Key == Key.Down || e.Key == Key.Left || e.Key == Key.Right)
        {
            return false;
        }

        // Let PreviewTextInput handle most text, but include Back/Del
        return e.Key == Key.Back || e.Key == Key.Delete || Keyboard.Modifiers == ModifierKeys.None;
    }

    private void ShowFilterAndForwardKey(KeyEventArgs e)
    {
        if (this.ShouldIgnoreHiddenEmptyFilterDeletion(e))
        {
            return;
        }

        if (this.FilterTextBox!.Visibility != Visibility.Visible)
        {
            this.FilterTextBox.Visibility = Visibility.Visible;
            this.FilterTextBox.Text = string.Empty;
        }

        if (!this.FilterTextBox.IsKeyboardFocused)
        {
            this.FilterTextBox.Focus();
        }
    }

    private void OnItemSelected()
    {
        this.ItemSelected?.Invoke(this, EventArgs.Empty!);
    }

    private void ListBox_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(this.ListBox, source) is ListBoxItem { IsSelected: true, DataContext: not LegacyLabelViewModel })
        {
            this.OnItemSelected();
        }
    }

    private void ListBoxItem_OnPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBoxItem container || !this.OpenContextMenu(container))
        {
            return;
        }

        e.Handled = true;
    }

    private bool OpenContextMenuForSelectedItem()
    {
        if (this.ListBox?.SelectedItem is not { } item ||
            this.ListBox.ItemContainerGenerator.ContainerFromItem(item) is not ListBoxItem container)
        {
            return false;
        }

        return this.OpenContextMenu(container);
    }

    private bool OpenContextMenu(ListBoxItem container)
    {
        var command = container.DataContext switch
        {
            MemberListItemViewModel member => member.ContextCommand,
            BreadcrumbModel crumb => crumb.ContextCommand,
            LegacyLabelViewModel label => label.ContextMenuCommand,
            _ => null,
        };
        var parameter = container.DataContext is BreadcrumbModel ? container : null;
        if (command == null || !command.CanExecute(parameter))
        {
            return false;
        }

        container.IsSelected = true;
        using var popupMenuScope = this.PopupHost != null
            ? MemberListPopup.EnterMenuInteraction(this.PopupHost)
            : null;
        command.Execute(parameter);
        return true;
    }

    private void ListBox_OnGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (this.ListBox!.SelectedItem is null or SeparatorListItemViewModel)
        {
            this.SelectFirstItemForFocusedList();
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100:Avoid async void methods", Justification = "Event handler")]
    private async void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            var shouldReturnFocusToList = string.IsNullOrEmpty(this.FilterTextBox!.Text);

            if (shouldReturnFocusToList)
            {
                this.ApplyEmptyFilterVisibilityPreference();
            }

            this.UpdateFilterPredicate();

            if (shouldReturnFocusToList)
            {
                // Wait for the view to settle, but leave a new search alone.
                await Task.Yield();
                if (!string.IsNullOrEmpty(this.FilterTextBox.Text))
                {
                    return;
                }

                this.ListBox!.Focus();
                this.SelectFirstItemForFocusedList();
            }
        }
        catch (Exception ex)
        {
            await ex.LogAsync();
        }
    }

    private void FilterTextBox_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            this.HandleEscape(e);
            return;
        }

        if (IsCtrlEdgeNavigation(e))
        {
            this.MoveSelectionToEdge(e.Key == Key.Up);
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            this.MoveSelection(1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            this.MoveSelection(-1);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (this.ListBox!.SelectedIndex < 0 && this.ListBox.Items.Count > 0)
            {
                this.ListBox.SelectedIndex = 0;
            }

            if (this.ListBox.SelectedItem != null)
            {
                this.OnItemSelected();
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Apps || (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift))
        {
            e.Handled = this.OpenContextMenuForSelectedItem();
        }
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

        new MemberListOptionsMenuContext(this, GetMenuLocation(button)).ShowMenu();
        e.Handled = true;
    }

    private void HandleEscape(KeyEventArgs e)
    {
        // If text present, clear and swallow; if already empty, let popup handle (close)
        if (!string.IsNullOrEmpty(this.FilterTextBox!.Text))
        {
            this.FilterTextBox.Clear(); // triggers TextChanged -> collapse & focus list
            e.Handled = true; // prevent popup from closing
        }
    }

    private void ListBox_OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        if (this.FilterTextBox!.Visibility != Visibility.Visible)
        {
            this.FilterTextBox.Visibility = Visibility.Visible;
            this.FilterTextBox.Text = string.Empty;
        }

        this.FilterTextBox.Text += e.Text;
        this.FilterTextBox.CaretIndex = this.FilterTextBox.Text.Length;
        this.FilterTextBox.Focus();

        e.Handled = true; // prevent ListBox text search
    }

    private void MoveSelection(int delta)
    {
        var view = this._collectionViewSource?.View;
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
            bool moved = delta > 0 ? view.MoveCurrentToNext() : view.MoveCurrentToPrevious();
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

        var current = view.CurrentItem;
        if (current != null)
        {
            this.ListBox!.ScrollIntoView(current);
        }
    }

    private void MoveSelectionToEdge(bool toFirst)
    {
        var view = this._collectionViewSource?.View;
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

        var current = view.CurrentItem;
        if (current != null)
        {
            this.ListBox!.ScrollIntoView(current);
        }
    }

    private void UpdateFilterPredicate()
    {
        var view = this._collectionViewSource?.View;
        if (view == null)
        {
            return;
        }

        if (this.FilterTextBox?.Text is not { Length: > 0 } filterText)
        {
            this._filterMatcher = null;
            view.Filter = null;
        }
        else
        {
            this._filterMatcher = new SearchPatternMatcher(filterText);
            view.Filter = this.FilterItem;
        }

        // After filter applied update placeholders
        this.UpdatePlaceholders();
    }

    private void UpdatePlaceholders()
    {
        if (this.ListBox == null)
        {
            return;
        }

        var sourceCollection = this._collectionViewSource.Source as IEnumerable;
        bool hasAnySourceItem = false;
        if (sourceCollection != null)
        {
            var enumerator = sourceCollection.GetEnumerator();
            if (enumerator.MoveNext())
            {
                hasAnySourceItem = true;
            }
        }

        var view = this._collectionViewSource.View;
        var hasVisibleItems = view != null && !view.IsEmpty;
        var filterActive = !string.IsNullOrWhiteSpace(this.FilterTextBox?.Text);

        if (!hasAnySourceItem)
        {
            // Nothing at all
            this.EmptyPlaceholder!.Visibility = Visibility.Visible;
            this.FilteredPlaceholder!.Visibility = Visibility.Collapsed;
        }
        else if (filterActive && !hasVisibleItems)
        {
            // Filter removed all
            this.EmptyPlaceholder!.Visibility = Visibility.Collapsed;
            this.FilteredPlaceholder!.Visibility = Visibility.Visible;
        }
        else
        {
            this.EmptyPlaceholder!.Visibility = Visibility.Collapsed;
            this.FilteredPlaceholder!.Visibility = Visibility.Collapsed;
        }
    }

    private bool FilterItem(object obj)
    {
        if (this._filterMatcher == null)
        {
            return true;
        }

        if (obj is SeparatorListItemViewModel)
        {
            return false;
        }

        if (obj is BreadcrumbModel crumb)
        {
            return this._filterMatcher.IsMatch(crumb.Text);
        }

        if (obj is LegacyLabelViewModel label)
        {
            return this._filterMatcher.IsMatch(label.Label);
        }

        if (obj is MemberListItemViewModel model)
        {
            var searchText = model.SearchText ?? model.PrimaryName ?? string.Empty;
            return this._filterMatcher.IsMatch(searchText);
        }

        return true;
    }

    private bool ShouldIgnoreHiddenEmptyFilterDeletion(KeyEventArgs e)
    {
        return this.FilterTextBox!.Visibility != Visibility.Visible &&
               string.IsNullOrEmpty(this.FilterTextBox.Text) &&
               e.Key is Key.Back or Key.Delete;
    }

    private void ApplyEmptyFilterVisibilityPreference()
    {
        if (this.FilterTextBox == null)
        {
            return;
        }

        this.FilterTextBox.Visibility = this._showFilterBoxWhenEmpty
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    internal void SetShowFilterBoxWhenEmpty(bool showFilterBoxWhenEmpty)
    {
        if (this._showFilterBoxWhenEmpty == showFilterBoxWhenEmpty)
        {
            return;
        }

        this._showFilterBoxWhenEmpty = showFilterBoxWhenEmpty;

        this._preferences?.SetFilterVisibility(showFilterBoxWhenEmpty);

        if (string.IsNullOrEmpty(this.FilterTextBox!.Text))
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
            var list = this.ListBox!;
            if (list.SelectedIndex < 0 ||
                list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) is not ListBoxItem item ||
                !item.Focus())
            {
                list.Focus();
            }
        }
    }

    private void SelectFirstItemForFocusedList()
    {
        var view = this._collectionViewSource.View;
        if (view == null || view.IsEmpty || this.ListBox == null)
        {
            return;
        }

        for (var i = 0; i < this.ListBox.Items.Count; i++)
        {
            if (this.ListBox.Items[i] is SeparatorListItemViewModel)
            {
                continue;
            }

            this.ListBox.SelectedIndex = i;
            _ = view.MoveCurrentToPosition(i);
            this.ListBox.ScrollIntoView(this.ListBox.Items[i]);
            return;
        }
    }

    private static System.Drawing.Point GetMenuLocation(FrameworkElement element)
    {
        var screenPoint = element.PointToScreen(new Point(0, element.ActualHeight));
        return new System.Drawing.Point((int)Math.Round(screenPoint.X), (int)Math.Round(screenPoint.Y));
    }
}
