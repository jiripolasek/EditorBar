// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using Microsoft.VisualStudio.Threading;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Sole owner of committed snapshots. IO runs off the caller's thread; host adapters marshal their own SDK calls.
/// Notifications are ordered, outside all write locks, and may run on a worker thread.
/// </summary>
internal sealed class ConfigurationService
{
    private readonly ConfigurationRepository _repository;
    private readonly ConfigurationMigrationCoordinator _migration;
    private readonly Func<CancellationToken, Task<LegacySettingsBackup>> _readLegacySettings;
    private readonly IConfigurationBootstrap _bootstrap;
    private readonly Action<Exception> _reportFailure;
    private readonly ReentrantSemaphore _gate;
    private readonly object _notificationLock = new();
    private readonly Queue<Action> _notifications = new();
    private ConfigurationSnapshot? _current;
    private bool _initialized;
    private bool _drainingNotifications;
    private int _requiresRefresh;
    private int _bootstrapRepairRequired;

    internal ConfigurationService(
        IConfigurationStore store,
        Func<CancellationToken, Task<LegacySettingsBackup>> readLegacySettings,
        IConfigurationBootstrap bootstrap,
        Action<Exception> reportFailure,
        JoinableTaskContext? threadingContext)
    {
        this._repository = new ConfigurationRepository(store);
        this._migration = new ConfigurationMigrationCoordinator(store);
        this._readLegacySettings = readLegacySettings ?? throw new ArgumentNullException(nameof(readLegacySettings));
        this._bootstrap = bootstrap ?? throw new ArgumentNullException(nameof(bootstrap));
        this._reportFailure = reportFailure ?? throw new ArgumentNullException(nameof(reportFailure));

        // A synchronous VS import must let the current writer finish its UI-thread projection.
        this._gate = ReentrantSemaphore.Create(1, threadingContext, ReentrantSemaphore.ReentrancyMode.NotAllowed);
    }

    internal event EventHandler<ConfigurationChangedEventArgs>? Changed;

    internal ConfigurationSnapshot Current
    {
        get
        {
            if (Volatile.Read(ref this._requiresRefresh) != 0)
            {
                throw new InvalidOperationException("Configuration must be refreshed from storage before it can be used.");
            }

            return Volatile.Read(ref this._current) ?? throw new InvalidOperationException("Configuration has not been initialized.");
        }
    }

    internal bool RequiresRefresh => Volatile.Read(ref this._requiresRefresh) != 0;

    internal bool BootstrapRepairRequired => Volatile.Read(ref this._bootstrapRepairRequired) != 0;

    internal Task<ConfigurationSnapshot> InitializeAsync(CancellationToken cancellationToken = default) =>
        this.ExecuteAsync(
            async () =>
            {
                if (this._initialized)
                {
                    return this.Current;
                }

                await this._migration.MigrateIfNeededAsync(this._readLegacySettings, cancellationToken).ConfigureAwait(false);
                using var lease = await this._repository.AcquireWriteLockAsync(cancellationToken).ConfigureAwait(false);
                var stored = this._repository.ReadCurrent();
                await this.TryRepairBootstrapAsync(stored.Snapshot.Configuration.Portable.General.Enabled).ConfigureAwait(false);
                this._initialized = true;
                this.Publish(stored.Snapshot);
                return stored.Snapshot;
            },
            cancellationToken);

    internal Task<ConfigurationSnapshot> RefreshAsync(CancellationToken cancellationToken = default) =>
        this.ExecuteAsync(
            async () =>
            {
                this.RequireInitialized();
                using var lease = await this._repository.AcquireWriteLockAsync(cancellationToken).ConfigureAwait(false);
                var stored = this.ReadCurrent();
                await this.TryRepairBootstrapAsync(stored.Snapshot.Configuration.Portable.General.Enabled).ConfigureAwait(false);
                this.Publish(stored.Snapshot);
                return stored.Snapshot;
            },
            cancellationToken);

    internal Task<ConfigurationSnapshot> SaveAsync(ConfigurationEdit edit, CancellationToken cancellationToken = default)
    {
        if (edit == null)
        {
            throw new ArgumentNullException(nameof(edit));
        }

        return this.SaveAsync(_ => edit, cancellationToken);
    }

    internal Task<ConfigurationSnapshot> ApplyRoamedSettingsAsync(
        ConfigurationSnapshot baseline,
        PortableConfiguration settings,
        CancellationToken cancellationToken)
    {
        var general = settings.General with { Enabled = baseline.Configuration.Portable.General.Enabled };
        var edit = new ConfigurationEdit(baseline, Portable: settings with { General = general });

        // Another window may have turned sync off while this download was queued.
        return this.SaveAsync(
            current => current.Configuration.Machine.SettingsSync == SettingsSyncMode.Disabled
                ? new ConfigurationEdit(current)
                : edit,
            cancellationToken);
    }

    internal Task<ConfigurationSnapshot> UpdatePortableAsync(
        Func<PortableConfiguration, PortableConfiguration> update,
        CancellationToken cancellationToken = default)
    {
        if (update == null)
        {
            throw new ArgumentNullException(nameof(update));
        }

        return this.SaveAsync(
            current => new ConfigurationEdit(current, Portable: update(current.Configuration.Portable) ?? throw new InvalidOperationException("An update must return a portable document.")),
            cancellationToken);
    }

    internal Task<ConfigurationSnapshot> UpdateMachineAsync(
        Func<MachineConfiguration, MachineConfiguration> update,
        CancellationToken cancellationToken = default)
    {
        if (update == null)
        {
            throw new ArgumentNullException(nameof(update));
        }

        return this.SaveAsync(
            current => new ConfigurationEdit(current, Machine: update(current.Configuration.Machine) ?? throw new InvalidOperationException("An update must return a machine document.")),
            cancellationToken);
    }

    internal Task<ConfigurationSnapshot> UpdateApplicationStateAsync(
        Func<ApplicationState, ApplicationState> update,
        CancellationToken cancellationToken = default)
    {
        if (update == null)
        {
            throw new ArgumentNullException(nameof(update));
        }

        return this.SaveAsync(
            current => new ConfigurationEdit(current, State: update(current.Configuration.State) ?? throw new InvalidOperationException("An update must return an application-state document.")),
            cancellationToken);
    }

    private Task<ConfigurationSnapshot> SaveAsync(
        Func<ConfigurationSnapshot, ConfigurationEdit> createEdit,
        CancellationToken cancellationToken) =>
        this.ExecuteAsync(
            async () =>
            {
                this.RequireInitialized();
                if (this.RequiresRefresh)
                {
                    throw new InvalidOperationException("Refresh the uncertain configuration before saving again.");
                }

                using var lease = await this._repository.AcquireWriteLockAsync(cancellationToken).ConfigureAwait(false);
                var current = this.ReadCurrent();
                var enableAttempted = false;
                try
                {
                    var proposal = createEdit(current.Snapshot).ApplyTo(current.Snapshot.Configuration);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (proposal.Portable.General.Enabled)
                    {
                        // A committed enabled configuration must never be stranded behind a false autoload query.
                        enableAttempted = true;
                        await this._bootstrap.EnsureEnabledAsync(true, cancellationToken).ConfigureAwait(false);
                        Volatile.Write(ref this._bootstrapRepairRequired, 0);
                    }

                    var saved = this._repository.Save(current, proposal, cancellationToken);

                    // Disabling is safe only after commit. Keep the file lease through projection so another
                    // instance cannot enable the bar and then have its projection overwritten by this save.
                    await this.TryRepairBootstrapAsync(saved.Snapshot.Configuration.Portable.General.Enabled).ConfigureAwait(false);
                    this.Publish(saved.Snapshot);
                    return saved.Snapshot;
                }
                catch (ConfigurationCommitUncertainException)
                {
                    // Do not restore a false bootstrap value: the enabled proposal may already be committed.
                    Volatile.Write(ref this._requiresRefresh, 1);
                    throw;
                }
                catch (Exception)
                {
                    if (enableAttempted)
                    {
                        await this.TryRepairBootstrapAsync(current.Snapshot.Configuration.Portable.General.Enabled).ConfigureAwait(false);
                    }

                    this.Publish(current.Snapshot);
                    throw;
                }
            },
            cancellationToken);

    private StoredConfiguration ReadCurrent()
    {
        try
        {
            return this._repository.ReadCurrent();
        }
        catch (Exception)
        {
            Volatile.Write(ref this._requiresRefresh, 1);
            throw;
        }
    }

    private void RequireInitialized()
    {
        if (!this._initialized)
        {
            throw new InvalidOperationException("Initialize configuration before reading or editing it.");
        }
    }

    private async Task TryRepairBootstrapAsync(bool enabled)
    {
        try
        {
            await this._bootstrap.EnsureEnabledAsync(enabled, CancellationToken.None).ConfigureAwait(false);
            Volatile.Write(ref this._bootstrapRepairRequired, 0);
        }
        catch (Exception exception)
        {
            // This cannot turn a successful durable save into a failed save. Refresh retries the projection.
            Volatile.Write(ref this._bootstrapRepairRequired, 1);
            this.EnqueueNotification(() => this.ReportFailure(exception));
        }
    }

    private async Task<ConfigurationSnapshot> ExecuteAsync(
        Func<Task<ConfigurationSnapshot>> operation,
        CancellationToken cancellationToken)
    {
        var entered = false;
        try
        {
            return await this._gate.ExecuteAsync<ConfigurationSnapshot>(
                () =>
                {
                    entered = true;
                    return new ValueTask<ConfigurationSnapshot>(Task.Run(operation, cancellationToken));
                },
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (entered)
            {
                this.DrainNotifications();
            }
        }
    }

    private void Publish(ConfigurationSnapshot snapshot)
    {
        var previous = Volatile.Read(ref this._current);
        Volatile.Write(ref this._current, snapshot);
        var recovered = Interlocked.Exchange(ref this._requiresRefresh, 0) != 0;
        if (recovered || previous?.Revision != snapshot.Revision)
        {
            var args = new ConfigurationChangedEventArgs(previous, snapshot, recovered);
            this.EnqueueNotification(() => this.RaiseChanged(args));
        }
    }

    private void EnqueueNotification(Action notification)
    {
        lock (this._notificationLock)
        {
            this._notifications.Enqueue(notification);
        }
    }

    private void DrainNotifications()
    {
        lock (this._notificationLock)
        {
            if (this._drainingNotifications)
            {
                return;
            }

            this._drainingNotifications = true;
        }

        while (true)
        {
            Action notification;
            lock (this._notificationLock)
            {
                if (this._notifications.Count == 0)
                {
                    this._drainingNotifications = false;
                    return;
                }

                notification = this._notifications.Dequeue();
            }

            try
            {
                notification();
            }
            catch (Exception exception)
            {
                this.ReportFailure(exception);
            }
        }
    }

    private void RaiseChanged(ConfigurationChangedEventArgs args)
    {
        var handlers = this.Changed;
        if (handlers == null)
        {
            return;
        }

        foreach (EventHandler<ConfigurationChangedEventArgs> handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, args);
            }
            catch (Exception exception)
            {
                this.ReportFailure(exception);
            }
        }
    }

    private void ReportFailure(Exception exception)
    {
        try
        {
            this._reportFailure(exception);
        }
        catch (Exception)
        {
            // A diagnostic sink, like a subscriber, cannot change a completed save's outcome.
        }
    }
}
