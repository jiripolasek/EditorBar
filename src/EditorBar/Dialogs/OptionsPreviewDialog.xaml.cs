// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Controls;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Dialogs;

public partial class OptionsPreviewDialog : DialogWindow
{
    private readonly EditorBarOptionsControl _optionsControl = new();
    private readonly OptionsDialogCoordinator _coordinator;
    private bool _disposed;

    internal OptionsPreviewDialog(ConfigurationService service, Action<Exception> reportFailure)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.InitializeComponent();
        this._coordinator = new OptionsDialogCoordinator(service, reportFailure);
        this._coordinator.NavigateTo(OptionsSection.Designer);
        this._coordinator.Changed += this.CoordinatorOnChanged;
        this._optionsControl.Attach(this._coordinator);
        this.OptionsHost.Content = this._optionsControl;
        this.UpdateState();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._coordinator.IsBusy)
        {
            e.Cancel = true;
            return;
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.DisposeOwnedState();
        base.OnClosed(e);
    }

    private void ApplyButton_OnClick(object sender, RoutedEventArgs e) => this.ApplyAsync().FireAndForget();

    private async Task ApplyAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (!this._optionsControl.TryCommitPendingEdit())
        {
            this.StatusTextBlock.Text = "Correct the current value before applying the preview.";
            return;
        }

        if (!this._coordinator.IsDirty)
        {
            this.StatusTextBlock.Text = "There are no preview changes to apply.";
            return;
        }

        try
        {
            await this._coordinator.ApplyAsync();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            this.StatusTextBlock.Text = "Applied to this preview only. Live Editor Bars and settings are unchanged.";
        }
        catch (ConfigurationValidationException)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            this.StatusTextBlock.Text = "Correct the highlighted settings before applying the preview.";
        }
        catch (Exception exception)
        {
            this._coordinator.ReportFailure(exception);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            this.StatusTextBlock.Text = "The preview update failed. See the Visual Studio Activity Log for details.";
        }
    }

    private void DiscardButton_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!this._optionsControl.TryCommitPendingEdit())
        {
            this.StatusTextBlock.Text = "Correct or undo the current value before discarding the preview draft.";
            return;
        }

        this._coordinator.Cancel();
        this.StatusTextBlock.Text = "Unapplied preview changes were discarded.";
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e) => this.Close();

    private void CoordinatorOnChanged(object? sender, EventArgs e)
    {
        if (!this.Dispatcher.HasShutdownStarted)
        {
#pragma warning disable VSTHRD001 // Preview invalidation returns to its owning WPF dispatcher.
            _ = this.Dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(this.UpdateState));
#pragma warning restore VSTHRD001
        }
    }

    private void UpdateState()
    {
        this.Dispatcher.VerifyAccess();
        if (this._disposed)
        {
            return;
        }

        var busy = this._coordinator.IsBusy;
        this.ApplyButton.IsEnabled = !busy;
        this.DiscardButton.IsEnabled = !busy && this._coordinator.IsDirty;
        this.CloseButton.IsEnabled = !busy;
        if (busy)
        {
            this.StatusTextBlock.Text = "Applying changes to the in-memory preview…";
        }
        else if (!this._coordinator.ValidationErrors.IsEmpty)
        {
            this.StatusTextBlock.Text = "Correct the highlighted settings before applying the preview.";
        }
        else if (this._coordinator.IsDirty)
        {
            this.StatusTextBlock.Text = "Unapplied changes are held only in this preview window.";
        }
    }

    private void DisposeOwnedState()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._disposed)
        {
            return;
        }

        this._disposed = true;
        this._coordinator.Changed -= this.CoordinatorOnChanged;
        this.OptionsHost.Content = null;
        this._optionsControl.Dispose();
        this._coordinator.Dispose();
    }
}
