// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Controls;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using NativePoint = System.Drawing.Point;
using Screen = System.Windows.Forms.Screen;

namespace JPSoftworks.EditorBar.Dialogs;

public partial class EditorBarOptionsDialog : DialogWindow
{
    private readonly EditorBarOptionsControl _optionsControl = new();
    private readonly OptionsDialogCoordinator _coordinator;
    private readonly ConfigurationService _service;
    private bool _saving;
    private bool _disposed;

    internal EditorBarOptionsDialog(ConfigurationService service, Action<Exception> reportFailure, EditorBarRow? row, EditorFileContext? file, FileTypeCatalog catalog)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.InitializeComponent();
        this._service = service;
        this._coordinator = new OptionsDialogCoordinator(service, reportFailure, row, file, catalog, ConfigurationHost.Roaming);

        this._coordinator.Changed += this.CoordinatorOnChanged;
        this._optionsControl.Attach(this._coordinator);
        this.OptionsHost.Content = this._optionsControl;
        if (this._coordinator.Roaming != null)
        {
            this._coordinator.Roaming.SettingsReceived += this.OnSettingsReceived;
        }

        this.UpdateState();
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook(AdjustMaximizedBounds);
        }
    }

    /// <inheritdoc />
    protected override void OnClosing(CancelEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._saving || this._coordinator.IsBusy)
        {
            e.Cancel = true;
            return;
        }

        base.OnClosing(e);
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._disposed = true;
        if (this._coordinator.Roaming != null)
        {
            this._coordinator.Roaming.SettingsReceived -= this.OnSettingsReceived;
        }

        this._coordinator.Changed -= this.CoordinatorOnChanged;
        this.OptionsHost.Content = null;
        this._optionsControl.Dispose();
        this._coordinator.Dispose();
        base.OnClosed(e);
    }

    private static IntPtr AdjustMaximizedBounds(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmGetMinMaxInfo = 0x0024;
        if (message == WmGetMinMaxInfo)
        {
            // Keep the custom frame inside this monitor's work area. WPF still applies the minimum size.
            var screen = Screen.FromHandle(hwnd);
            var area = screen.WorkingArea;
            var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            info.MaxPosition = new NativePoint(area.Left - screen.Bounds.Left, area.Top - screen.Bounds.Top);
            info.MaxSize = new NativePoint(area.Width, area.Height);
            Marshal.StructureToPtr(info, lParam, false);
        }

        return IntPtr.Zero;
    }

    private void MaximizeWindow_OnExecuted(object sender, ExecutedRoutedEventArgs e) => SystemCommands.MaximizeWindow(this);

    private void RestoreWindow_OnExecuted(object sender, ExecutedRoutedEventArgs e) => SystemCommands.RestoreWindow(this);

    private void CloseWindow_OnExecuted(object sender, ExecutedRoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void OkButton_OnClick(object sender, RoutedEventArgs e) => this.ApplyAsync(true).FireAndForget();

    private void ApplyButton_OnClick(object sender, RoutedEventArgs e) => this.ApplyAsync(false).FireAndForget();

    private async Task ApplyAsync(bool closeOnSuccess)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (this._saving || this._disposed)
        {
            return;
        }

        try
        {
            if (!this._optionsControl.TryCommitPendingEdit())
            {
                this.StatusTextBlock.Text = "Correct the current value before saving.";
                return;
            }

            this._saving = true;
            this.UpdateState();
            try
            {
                if (this._service.RequiresRefresh)
                {
                    await this._coordinator.RefreshAsync();
                }

                await this._coordinator.ApplyAsync();
            }
            catch (ConfigurationConflictException)
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (MessageBox.Show(
                    this,
                    "The saved settings changed while you were editing. Discard your edits and reload the saved settings?",
                    this.Title,
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No) == MessageBoxResult.Yes)
                {
                    await this._coordinator.ReloadAndDiscardChangesAsync();
                    this.StatusTextBlock.Text = "Reloaded saved settings.";
                }
                else
                {
                    this.StatusTextBlock.Text = "Your edits are still open. No settings were overwritten.";
                }

                return;
            }

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            this.StatusTextBlock.Text = "Settings saved.";
        }
        catch (ConfigurationValidationException)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            this.StatusTextBlock.Text = "Correct the highlighted settings before saving.";
            return;
        }
        catch (Exception exception)
        {
            this._coordinator.ReportFailure(exception);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            this.StatusTextBlock.Text = "Could not confirm the changes. Your edits are still open. Try again or check Extensions in the Output window.";
            return;
        }
        finally
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            this._saving = false;
            this.UpdateState();
        }

        if (closeOnSuccess)
        {
            this.Close();
        }
    }

    private void OnSettingsReceived(object? sender, EventArgs e) => this.ShowSyncNoticeAsync().FireAndForget();

    private async Task ShowSyncNoticeAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (!this._disposed && !this._saving)
        {
            this.StatusTextBlock.Text = this._coordinator.IsDirty
                ? "Synced settings arrived. Your edits are still open."
                : "Synced settings arrived. Reopen this window to see them.";
        }
    }

    private void CoordinatorOnChanged(object? sender, EventArgs e)
    {
        if (!this.Dispatcher.HasShutdownStarted)
        {
#pragma warning disable VSTHRD001 // Invalidation returns to the owning WPF dispatcher.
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

        var busy = this._saving || this._coordinator.IsBusy;
        this.ApplyButton.IsEnabled = !busy;
        this.OkButton.IsEnabled = !busy;
        this.CancelButton.IsEnabled = !busy;
        this.OptionsHost.IsEnabled = !busy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }
}
