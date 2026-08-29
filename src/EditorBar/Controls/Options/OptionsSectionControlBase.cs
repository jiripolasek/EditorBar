// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.ComponentModel;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Threading;
using JPSoftworks.EditorBar.Configuration;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Provides the shared coordinator and UI-thread invalidation lifecycle for an internal options section.
/// </summary>
public class OptionsSectionControlBase : UserControl, INotifyPropertyChanged, IDisposable
{
    private OptionsDialogCoordinator? _coordinator;
    private bool _disposed;
    private int _syncQueued;

    /// <summary>
    /// Initializes a new instance of the <see cref="OptionsSectionControlBase" /> class.
    /// </summary>
    public OptionsSectionControlBase()
    {
        this.IsEnabled = false;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    internal OptionsDialogCoordinator Coordinator
    {
        get
        {
            this.RequireAttached();
            return this._coordinator!;
        }
    }

    internal void Attach(OptionsDialogCoordinator coordinator)
    {
        this.Dispatcher.VerifyAccess();
        this.RequireNotDisposed();

        if (coordinator == null)
        {
            throw new ArgumentNullException(nameof(coordinator));
        }

        if (this._coordinator != null)
        {
            throw new InvalidOperationException("The options section is already attached to a dialog coordinator.");
        }

        this._coordinator = coordinator;
        coordinator.Changed += this.CoordinatorOnChanged;
        try
        {
            this.OnAttached();
            this.IsEnabled = true;
            this.SynchronizeFromCoordinator(coordinator);
        }
        catch (Exception)
        {
            coordinator.Changed -= this.CoordinatorOnChanged;
            this._coordinator = null;
            this.IsEnabled = false;
            try
            {
                this.OnDetached();
            }
            catch (Exception cleanupException)
            {
                coordinator.ReportFailure(cleanupException);
            }

            throw;
        }
    }

    internal void Detach()
    {
        this.Dispatcher.VerifyAccess();
        var coordinator = this._coordinator;
        if (coordinator == null)
        {
            this.IsEnabled = false;
            return;
        }

        coordinator.Changed -= this.CoordinatorOnChanged;
        this._coordinator = null;
        try
        {
            this.OnDetached();
        }
        finally
        {
            this.IsEnabled = false;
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

    internal virtual void OnAttached()
    {
    }

    internal virtual void OnCoordinatorChangedOnUIThread()
    {
    }

    internal virtual void OnDetached()
    {
    }

    /// <summary>
    /// Raises binding notifications on the owning UI thread.
    /// </summary>
    /// <param name="propertyNames">Names of properties whose current values must be reread.</param>
    protected void RaisePropertyChanged(params string[] propertyNames)
    {
        this.Dispatcher.VerifyAccess();
        var handlers = this.PropertyChanged;
        if (handlers == null)
        {
            return;
        }

        foreach (var propertyName in propertyNames)
        {
            var eventArgs = new PropertyChangedEventArgs(propertyName);
            foreach (PropertyChangedEventHandler handler in handlers.GetInvocationList())
            {
                handler(this, eventArgs);
            }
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
        if (ReferenceEquals(this._coordinator, coordinator))
        {
            this.OnCoordinatorChangedOnUIThread();
        }
    }

    private void RequireAttached()
    {
        this.RequireNotDisposed();
        if (this._coordinator == null)
        {
            throw new InvalidOperationException("Attach the options section before using it.");
        }
    }

    private void RequireNotDisposed()
    {
        if (this._disposed)
        {
            throw new ObjectDisposedException(this.GetType().Name);
        }
    }
}
