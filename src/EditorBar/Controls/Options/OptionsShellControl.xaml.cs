// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using JPSoftworks.EditorBar.Configuration;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Hosts the internal options navigation and one shared section transaction.
/// </summary>
public partial class OptionsShellControl : IDisposable
{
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
        this.SectionListBox.ItemsSource = OptionsDialogCoordinator.SectionDefinitions;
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
        this._coordinator.Changed += this.CoordinatorOnChanged;
        this.SynchronizeFromCoordinator(this._coordinator);
    }

    internal bool TryCommitPendingEdit()
    {
        this.Dispatcher.VerifyAccess();
        this.RequireAttached();
        return this.SectionContentPresenter.BindingGroup?.CommitEdit() != false;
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
            this.SectionContentPresenter.Content = null;
            this.SectionHeadingTextBlock.Text = string.Empty;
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
            this.SectionListBox.SelectedItem is not OptionsSectionDefinition definition ||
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
            this.SectionListBox.SelectedValue = selectedSection;
            this.SectionListBox.IsEnabled = !isBusy;
            this.SectionHeadingTextBlock.Text = definition.Title;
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
