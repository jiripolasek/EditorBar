// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Hosts the internal options navigation and one shared section transaction.
/// </summary>
public partial class OptionsShellControl : IDisposable
{
    public static RoutedCommand SelectDefaultLayoutCommand { get; } = new();

    private readonly Dictionary<OptionsSection, FrameworkElement> _sectionContents = new();
    private OptionsDialogCoordinator? _coordinator;
    private bool _disposed;
    private bool _synchronizing;
    private int _syncQueued;

    /// <summary>
    /// Initializes a new instance of the <see cref="OptionsShellControl" /> class.
    /// </summary>
    public OptionsShellControl()
    {
        this.InitializeComponent();
        this.CommandBindings.Add(new CommandBinding(
            SelectDefaultLayoutCommand,
            this.SelectDefaultLayout_OnExecuted,
            this.SelectDefaultLayout_OnCanExecute));
        this.AssignmentKind.ItemsSource = FileTypePatternBox.MatchKinds;
        this.SectionListBox.ItemsSource = OptionsSectionDefinition.MainNavigation;
        this.SettingsListBox.ItemsSource = OptionsDialogCoordinator.SectionDefinitions.Where(item => item.IsGlobal);
    }

    internal void Attach(
        OptionsDialogCoordinator coordinator,
        IReadOnlyDictionary<OptionsSection, FrameworkElement> sectionContents)
    {
        this.Dispatcher.VerifyAccess();
        this.RequireNotDisposed();

        if (this._coordinator != null)
        {
            throw new InvalidOperationException("The options shell is already attached to a dialog coordinator.");
        }

        if (coordinator == null)
        {
            throw new ArgumentNullException(nameof(coordinator));
        }

        var validatedContents = ValidateSectionContents(sectionContents);
        foreach (var pair in validatedContents)
        {
            this._sectionContents.Add(pair.Key, pair.Value);
        }

        this._coordinator = coordinator;
        this.AssignmentPatterns.Catalog = coordinator.Catalog;
        this._coordinator.Changed += this.CoordinatorOnChanged;
        this.SynchronizeFromCoordinator(this._coordinator);
    }

    internal bool TryCommitPendingEdit()
    {
        this.Dispatcher.VerifyAccess();
        this.RequireAttached();
        this.EndRename(true);
        return this.SectionContentPresenter.BindingGroup?.CommitEdit() != false && this.FinishAssignment();
    }

    internal void Detach()
    {
        this.Dispatcher.VerifyAccess();

        if (this._coordinator != null)
        {
            this._coordinator.Changed -= this.CoordinatorOnChanged;
            this._coordinator = null;
        }

        this._sectionContents.Clear();
        this._synchronizing = true;
        try
        {
            this.SectionListBox.SelectedItem = null;
            this.SettingsListBox.SelectedItem = null;
            this.LayoutSelector.ItemsSource = null;
            this.LayoutHeader.Visibility = Visibility.Collapsed;
            this.SettingsNavigation.Visibility = Visibility.Collapsed;
            this.SectionContentPresenter.Content = null;
            this.SectionDescriptionTextBlock.Text = string.Empty;
            this.ValidationItemsControl.ItemsSource = null;
            this.ValidationBorder.Visibility = Visibility.Collapsed;
            this.BusyPanel.Visibility = Visibility.Collapsed;
            this.UninitializedTextBlock.Visibility = Visibility.Visible;
        }
        finally
        {
            this._synchronizing = false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this.Dispatcher.VerifyAccess();
        if (this._disposed)
        {
            return;
        }

        this.Detach();
        this._disposed = true;
    }

    private static Dictionary<OptionsSection, FrameworkElement> ValidateSectionContents(
        IReadOnlyDictionary<OptionsSection, FrameworkElement> sectionContents)
    {
        if (sectionContents == null)
        {
            throw new ArgumentNullException(nameof(sectionContents));
        }

        if (sectionContents.Count != OptionsDialogCoordinator.Sections.Length)
        {
            throw new ArgumentException("Provide exactly one content element for every options section.", nameof(sectionContents));
        }

        var validated = new Dictionary<OptionsSection, FrameworkElement>();
        var distinctElements = new HashSet<FrameworkElement>();
        foreach (var section in OptionsDialogCoordinator.Sections)
        {
            if (!sectionContents.TryGetValue(section, out var content) || content == null)
            {
                throw new ArgumentException($"Missing content for the {section} options section.", nameof(sectionContents));
            }

            if (!distinctElements.Add(content))
            {
                throw new ArgumentException("Each options section must have its own content element.", nameof(sectionContents));
            }

            validated.Add(section, content);
        }

        return validated;
    }

    private void SectionListBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._synchronizing ||
            this._coordinator == null ||
            sender is not ListBox { SelectedItem: OptionsSectionDefinition definition } ||
            definition.Section == this._coordinator.SelectedSection)
        {
            return;
        }

        if (!this.TryCommitPendingEdit())
        {
            this.SynchronizeFromCoordinator(this._coordinator);
            return;
        }

        this._coordinator.NavigateTo(definition.Section);
    }

    private void SelectDefaultLayout_OnCanExecute(object sender, CanExecuteRoutedEventArgs e) =>
        e.CanExecute = this._coordinator != null && this.LayoutSelector.IsEnabled;

    private void SelectDefaultLayout_OnExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._coordinator is { } coordinator && this.TryCommitPendingEdit())
        {
            coordinator.SelectLayout(coordinator.ProfilesEditor.DefaultProfile.Id);
            this.LayoutSelector.Focus();
        }
    }

    private void LayoutSelector_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._synchronizing || this._coordinator == null || this.LayoutSelector.SelectedValue is not string id)
        {
            return;
        }

        if (this.TryCommitPendingEdit())
        {
            this._coordinator.SelectLayout(id);
        }
        else
        {
            this.SynchronizeFromCoordinator(this._coordinator);
        }
    }

    private void LayoutActionsButton_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var menu = this.LayoutActionsButton.ContextMenu;
        menu.PlacementTarget = this.LayoutActionsButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void NewLayout_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._coordinator!.ProfilesEditor.CreateProfile();
        this.BeginRename();
    }

    private void DuplicateLayout_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._coordinator!.ProfilesEditor.DuplicateSelectedProfile();
        this.BeginRename();
    }

    private void RenameLayout_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.BeginRename();
    }

    private void BeginRename()
    {
        this.Dispatcher.VerifyAccess();
        this.LayoutNameBox.Text = this._coordinator!.ProfilesEditor.SelectedProfileName;
        this.LayoutSelector.Visibility = Visibility.Collapsed;
        this.LayoutNameBox.Visibility = Visibility.Visible;
        this.LayoutNameBox.Focus();
        this.LayoutNameBox.SelectAll();
    }

    private void LayoutNameBox_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (e.Key is Key.Enter or Key.Escape)
        {
            e.Handled = true;
            this.EndRename(e.Key == Key.Enter);
            this.LayoutSelector.Focus();
        }
    }

    private void LayoutNameBox_OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.EndRename(true);
    }

    private void EndRename(bool commit)
    {
        this.Dispatcher.VerifyAccess();
        if (this.LayoutNameBox.Visibility != Visibility.Visible)
        {
            return;
        }

        this.LayoutNameBox.Visibility = Visibility.Collapsed;
        this.LayoutSelector.Visibility = Visibility.Visible;
        if (commit && this._coordinator != null && !string.IsNullOrWhiteSpace(this.LayoutNameBox.Text))
        {
            this._coordinator.ProfilesEditor.RenameSelectedProfile(this.LayoutNameBox.Text.Trim());
        }
    }

    private void SetDefault_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._coordinator!.ProfilesEditor.SetSelectedProfileAsDefault();
    }

    private void DeleteLayout_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._coordinator!.ProfilesEditor.DeleteSelectedProfile();
    }

    private void CustomizeExtension_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.TryCommitPendingEdit())
        {
            this._coordinator!.MatchingEditor.CustomizeExtension();
        }
    }

    private void ResetRows_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.SectionContentPresenter.Content is DesignerOptionsSectionControl designer)
        {
            designer.ResetRows();
        }
    }

    private void AssignFileType_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.TryCommitPendingEdit())
        {
            this.ToggleAssignment(true);
            this.AssignmentKind.SelectedValue = (int)ProfileMatchKind.FileNamePattern;
            this.AssignmentPatterns.Focus();
        }
    }

    private void AssignmentKind_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        this.Dispatcher.VerifyAccess();
        if (this.AssignmentKind.SelectedItem is EnumViewModel<int> choice)
        {
            this.AssignmentPatterns.Kind = (ProfileMatchKind)choice.Value;
            this.AssignmentHint.Text = this.AssignmentPatterns.PatternHint;
        }
    }

    private void ConfirmAssignment_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.FinishAssignment(requirePattern: true);
    }

    private void DismissAssignment_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.ToggleAssignment(false);
    }

    private void AssignmentPanel_OnKeyDown(object sender, KeyEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (e.Key == Key.Enter)
        {
            this.FinishAssignment(requirePattern: true);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            this.ToggleAssignment(false);
            e.Handled = true;
        }
    }

    private bool FinishAssignment(bool requirePattern = false)
    {
        this.Dispatcher.VerifyAccess();
        if (this.AssignmentPanel.Visibility != Visibility.Visible)
        {
            return true;
        }

        var box = this.AssignmentPatterns;
        if ((requirePattern || !string.IsNullOrWhiteSpace(box.Text)) &&
            this._coordinator!.MatchingEditor.AssignToSelectedLayout(box.Kind, box.Text) is { } error)
        {
            this.AssignmentHint.Text = error;
            box.Focus();
            return false;
        }

        this.ToggleAssignment(false);
        return true;
    }

    private void ToggleAssignment(bool open)
    {
        this.Dispatcher.VerifyAccess();
        this.AssignmentPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        this.LayoutSelector.IsEnabled = !open;
        this.LayoutActionsButton.IsEnabled = !open;
        this.CustomizeExtensionButton.IsEnabled = !open;
        if (!open)
        {
            this.AssignmentPatterns.Clear();
            this.AssignmentKind.SelectedIndex = -1;
            this.LayoutActionsButton.Focus();
        }
    }

    private void CoordinatorOnChanged(object? sender, EventArgs e)
    {
        if (sender is not OptionsDialogCoordinator coordinator)
        {
            return;
        }

        if (!this.Dispatcher.CheckAccess())
        {
            this.QueueSynchronization();
            return;
        }

        ThreadHelper.ThrowIfNotOnUIThread();
        this.SynchronizeFromCoordinator(coordinator);
    }

    private void QueueSynchronization()
    {
        if (Interlocked.Exchange(ref this._syncQueued, 1) != 0 || this.Dispatcher.HasShutdownStarted)
        {
            return;
        }

        try
        {
#pragma warning disable VSTHRD001 // Non-blocking WPF invalidation must return to this control's Dispatcher at data-binding priority.
            _ = this.Dispatcher.BeginInvoke(
                DispatcherPriority.DataBind,
                new Action(
                    () =>
                    {
                        Interlocked.Exchange(ref this._syncQueued, 0);
                        ThreadHelper.ThrowIfNotOnUIThread();
                        var coordinator = this._coordinator;
                        if (coordinator == null)
                        {
                            return;
                        }

                        try
                        {
                            this.SynchronizeFromCoordinator(coordinator);
                        }
                        catch (Exception exception)
                        {
                            coordinator.ReportFailure(exception);
                        }
                    }));
#pragma warning restore VSTHRD001
        }
        catch (InvalidOperationException)
        {
            Interlocked.Exchange(ref this._syncQueued, 0);
            throw;
        }
    }

    private void SynchronizeFromCoordinator(OptionsDialogCoordinator coordinator)
    {
        this.Dispatcher.VerifyAccess();
        if (!ReferenceEquals(this._coordinator, coordinator))
        {
            return;
        }

        var selectedSection = coordinator.SelectedSection;
        var definition = OptionsSectionDefinition.Get(selectedSection);
        var validationErrors = coordinator.ValidationErrors;
        var isBusy = coordinator.IsBusy;

        this._synchronizing = true;
        try
        {
            this.SectionListBox.SelectedValue = definition.IsGlobal ? OptionsSection.General : selectedSection;
            this.SectionListBox.IsEnabled = !isBusy;
            this.SettingsNavigation.Visibility = definition.IsGlobal ? Visibility.Visible : Visibility.Collapsed;
            this.ContentArea.Margin = selectedSection == OptionsSection.Designer
                ? new Thickness(0, validationErrors.IsEmpty ? 0 : 12, 0, 0)
                : new Thickness(28, definition.IsGlobal ? 20 : 18, 28, isBusy ? 0 : 22);
            this.SettingsListBox.SelectedValue = definition.IsGlobal ? selectedSection : null;
            this.SettingsListBox.IsEnabled = !isBusy;
            this.SectionDescriptionTextBlock.Visibility = selectedSection == OptionsSection.Matching ? Visibility.Visible : Visibility.Collapsed;
            this.LayoutHeader.IsEnabled = !isBusy;
            this.LayoutHeader.Visibility = selectedSection is OptionsSection.Designer or OptionsSection.Profiles ? Visibility.Visible : Visibility.Collapsed;
            if (this.LayoutHeader.Visibility == Visibility.Visible)
            {
                this.SynchronizeLayoutHeader(coordinator);
            }

            this.SectionDescriptionTextBlock.Text = definition.Description;
            this.SectionContentPresenter.Content = this._sectionContents[selectedSection];
            this.SectionContentPresenter.IsEnabled = !isBusy;
            this.ValidationItemsControl.ItemsSource = validationErrors;
            this.ValidationBorder.Visibility = validationErrors.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
            this.BusyPanel.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
            this.UninitializedTextBlock.Visibility = Visibility.Collapsed;
        }
        finally
        {
            this._synchronizing = false;
        }
    }

    private void SynchronizeLayoutHeader(OptionsDialogCoordinator coordinator)
    {
        this.Dispatcher.VerifyAccess();
        var layouts = coordinator.ProfilesEditor;
        var assignments = coordinator.MatchingEditor;
        this.LayoutSelector.ItemsSource = layouts.ProfileChoices;
        this.LayoutSelector.SelectedValue = layouts.SelectedProfileId;
        this.ResetRowsItem.Visibility = coordinator.SelectedSection == OptionsSection.Designer ? Visibility.Visible : Visibility.Collapsed;
        this.SetDefaultMenuItem.IsEnabled = layouts.CanSetSelectedProfileAsDefault;
        this.DeleteLayoutMenuItem.IsEnabled = layouts.CanDeleteSelectedProfile;
        this.DeleteLayoutMenuItem.ToolTip = layouts.DeleteHelpText;
        this.LayoutUsageText.Text = assignments.LayoutUsage;
        this.LayoutUsageText.Visibility = string.IsNullOrEmpty(this.LayoutUsageText.Text) ? Visibility.Collapsed : Visibility.Visible;
        this.CurrentFileText.Text = assignments.CurrentFileHint;
        this.CurrentFileText.Visibility = string.IsNullOrEmpty(this.CurrentFileText.Text) ? Visibility.Collapsed : Visibility.Visible;
        this.CustomizeExtensionButton.Visibility = assignments.CanCustomizeExtension ? Visibility.Visible : Visibility.Collapsed;
        this.CustomizeExtensionButton.Content = $"Customize .{coordinator.File?.Extension} files";
    }

    private void RequireAttached()
    {
        this.RequireNotDisposed();
        if (this._coordinator == null)
        {
            throw new InvalidOperationException("Attach the options shell before using it.");
        }
    }

    private void RequireNotDisposed()
    {
        if (this._disposed)
        {
            throw new ObjectDisposedException(nameof(OptionsShellControl));
        }
    }
}
