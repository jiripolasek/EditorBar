// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// One options-dialog transaction shared across pages. Only Apply writes preferences.
/// Changes are invalidation notifications, may run on a worker thread, and require UI marshalling by the host.
/// </summary>
internal sealed class OptionsEditingSession
{
    private readonly ConfigurationService _service;
    private readonly Action<Exception> _reportFailure;
    private readonly object _gate = new();
    private EditingState _state;
    private bool _isBusy;
    private bool _updatingDraft;

    internal OptionsEditingSession(ConfigurationService service, Action<Exception> reportFailure)
    {
        this._service = service ?? throw new ArgumentNullException(nameof(service));
        this._reportFailure = reportFailure ?? throw new ArgumentNullException(nameof(reportFailure));
        this._state = CreateBaseline(service.Current);
    }

    internal event EventHandler? Changed;

    internal ConfigurationSnapshot Baseline => this.ReadState().Baseline;

    internal ConfigurationDraft Draft => this.ReadState().Draft;

    internal ImmutableArray<ConfigurationValidationError> ValidationErrors => this.ReadState().ValidationErrors;

    internal bool IsPortableDirty => this.ReadState().IsPortableDirty;

    internal bool IsMachineDirty => this.ReadState().IsMachineDirty;

    internal bool IsDirty
    {
        get
        {
            var state = this.ReadState();
            return state.IsPortableDirty || state.IsMachineDirty;
        }
    }

    internal bool IsBusy
    {
        get
        {
            lock (this._gate)
            {
                return this._isBusy;
            }
        }
    }

    internal bool CanApply
    {
        get
        {
            lock (this._gate)
            {
                return !this._isBusy && !this._updatingDraft && !this._service.RequiresRefresh &&
                    this._state.ValidationErrors.IsEmpty && (this._state.IsPortableDirty || this._state.IsMachineDirty);
            }
        }
    }

    /// <summary>
    /// Updates the latest shared draft atomically. The callback must be quick, pure, and non-reentrant.
    /// Invalid values are retained for correction; they are never sent to persistence by Apply.
    /// </summary>
    internal void UpdateDraft(Func<ConfigurationDraft, ConfigurationDraft> update)
    {
        if (update == null)
        {
            throw new ArgumentNullException(nameof(update));
        }

        lock (this._gate)
        {
            this.RequireIdle();
            this._updatingDraft = true;
            try
            {
                var draft = update(this._state.Draft) ?? throw new InvalidOperationException("An options update must return a draft.");
                var portableErrors = ConfigurationValidator.GetErrors(draft.Portable);
                var machineErrors = ConfigurationValidator.GetErrors(draft.Machine);
                var portableDirty = !portableErrors.IsEmpty ||
                    ConfigurationJsonSerializer.SerializePortable(draft.Portable) != this._state.BaselinePortableJson;
                var machineDirty = !machineErrors.IsEmpty ||
                    ConfigurationJsonSerializer.SerializeMachine(draft.Machine) != this._state.BaselineMachineJson;
                this._state = this._state with
                {
                    Draft = draft,
                    ValidationErrors = portableErrors.AddRange(machineErrors),
                    IsPortableDirty = portableDirty,
                    IsMachineDirty = machineDirty,
                };
            }
            finally
            {
                this._updatingDraft = false;
            }
        }

        this.RaiseChanged();
    }

    /// <summary>
    /// Discards only edits since opening or the last successful Apply. It never rolls back a committed Apply.
    /// The host closes/releases the shared session when the dialog closes, not when navigating between pages.
    /// </summary>
    internal void Cancel()
    {
        lock (this._gate)
        {
            this.RequireIdle();
            this._state = this._state with
            {
                Draft = ConfigurationDraft.FromSnapshot(this._state.Baseline),
                ValidationErrors = ImmutableArray<ConfigurationValidationError>.Empty,
                IsPortableDirty = false,
                IsMachineDirty = false,
            };
        }

        this.RaiseChanged();
    }

    internal async Task<ConfigurationSnapshot> ApplyAsync(CancellationToken cancellationToken = default)
    {
        ConfigurationEdit edit;
        lock (this._gate)
        {
            this.RequireIdle();
            cancellationToken.ThrowIfCancellationRequested();
            if (!this._state.ValidationErrors.IsEmpty)
            {
                throw new ConfigurationValidationException(this._state.ValidationErrors);
            }

            if (this._service.RequiresRefresh)
            {
                throw new InvalidOperationException("Refresh configuration before applying options again.");
            }

            edit = new ConfigurationEdit(
                this._state.Baseline,
                Portable: this._state.IsPortableDirty ? this._state.Draft.Portable : null,
                Machine: this._state.IsMachineDirty ? this._state.Draft.Machine : null);
            this._isBusy = true;
        }

        this.RaiseChanged();
        try
        {
            var saved = await this._service.SaveAsync(edit, cancellationToken).ConfigureAwait(false);
            lock (this._gate)
            {
                // Use the actual committed result: untouched documents may have changed since the dialog opened.
                this._state = CreateBaseline(saved);
            }

            return saved;
        }
        finally
        {
            this.EndOperation();
        }
    }

    /// <summary>
    /// Revalidates storage, including uncertain saves, without discarding edits or rebasing away conflicts.
    /// A subsequent Apply uses the original baseline and can recognize a proposal that already committed.
    /// </summary>
    internal Task<ConfigurationSnapshot> RefreshAsync(CancellationToken cancellationToken = default) =>
        this.ReadLatestAsync(false, cancellationToken);

    /// <summary>
    /// Explicitly discards the draft only after a successful reload. This is not a page-navigation hook.
    /// </summary>
    internal Task<ConfigurationSnapshot> ReloadAndDiscardChangesAsync(CancellationToken cancellationToken = default) =>
        this.ReadLatestAsync(true, cancellationToken);

    private static EditingState CreateBaseline(ConfigurationSnapshot snapshot) => new(
        snapshot,
        ConfigurationDraft.FromSnapshot(snapshot),
        ConfigurationJsonSerializer.SerializePortable(snapshot.Configuration.Portable),
        ConfigurationJsonSerializer.SerializeMachine(snapshot.Configuration.Machine),
        ImmutableArray<ConfigurationValidationError>.Empty,
        false,
        false);

    private EditingState ReadState()
    {
        lock (this._gate)
        {
            return this._state;
        }
    }

    internal Task<ConfigurationSnapshot> ResolveRoamingAsync(RoamingSettings roaming, RoamingStatus expected, bool useSynced) =>
        this.ReadLatestAsync(true, CancellationToken.None, () => roaming.ResolveAsync(expected, useSynced));

    private async Task<ConfigurationSnapshot> ReadLatestAsync(
        bool discardChanges,
        CancellationToken cancellationToken,
        Func<Task>? resolve = null)
    {
        lock (this._gate)
        {
            this.RequireIdle();
            if (resolve != null && this.IsDirty)
            {
                throw new InvalidOperationException("Apply or discard your edits before resolving a sync conflict.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            this._isBusy = true;
        }

        this.RaiseChanged();
        try
        {
            if (resolve != null)
            {
                await resolve().ConfigureAwait(false);
            }

            var latest = await this._service.RefreshAsync(cancellationToken).ConfigureAwait(false);
            if (discardChanges)
            {
                lock (this._gate)
                {
                    this._state = CreateBaseline(latest);
                }
            }

            return latest;
        }
        finally
        {
            this.EndOperation();
        }
    }

    private void RequireIdle()
    {
        if (this._isBusy || this._updatingDraft)
        {
            throw new InvalidOperationException("Finish the current options operation before editing, applying, reloading, or cancelling.");
        }
    }

    private void EndOperation()
    {
        lock (this._gate)
        {
            this._isBusy = false;
        }

        this.RaiseChanged();
    }

    private void RaiseChanged()
    {
        var handlers = this.Changed;
        if (handlers == null)
        {
            return;
        }

        foreach (EventHandler handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, EventArgs.Empty);
            }
            catch (Exception exception)
            {
                try
                {
                    this._reportFailure(exception);
                }
                catch (Exception)
                {
                    // A UI subscriber or diagnostic failure cannot turn a committed Apply into a failed save.
                }
            }
        }
    }

    private sealed record EditingState(
        ConfigurationSnapshot Baseline,
        ConfigurationDraft Draft,
        string BaselinePortableJson,
        string BaselineMachineJson,
        ImmutableArray<ConfigurationValidationError> ValidationErrors,
        bool IsPortableDirty,
        bool IsMachineDirty);
}
