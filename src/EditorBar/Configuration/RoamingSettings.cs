// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using JPSoftworks.EditorBar.Configuration.Persistence;
using Microsoft.VisualStudio.Settings;
using Newtonsoft.Json;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Reconciles committed settings with the local Visual Studio roaming store.</summary>
internal sealed class RoamingSettings : IDisposable
{
    internal const string PortableKey = "JPSoftworks.EditorBar.PortableConfiguration";
    internal const string BaselineKey = "JPSoftworks.EditorBar.RoamingBaseline";
    internal const string EnabledKey = "Microsoft.VisualStudio.RoamingEnabled";

    private const string UpdateNoticeKey = "JPSoftworks.EditorBar.RoamingUpdateNotice";
    private const string PublishNoticeKey = "JPSoftworks.EditorBar.RoamingPublishNotice";
    private const string Pending = "pending:";
    private static readonly Lazy<string> DefaultHash = new(() => new RoamingDocument(ConfigurationDefaults.CreatePortable()).Hash);

    private readonly ConfigurationService _service;
    private readonly ISettingsManager _manager;
    private readonly Action<string>? _showNotice;
    private readonly Dictionary<string, int> _notices = new(StringComparer.Ordinal);
    private readonly ISettingsSubset _portable;
    private readonly ISettingsSubset _enabled;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Lazy<string> _initialHash;
    private int _refreshQueued;
    private volatile RoamingStatus _status = new(RoamingState.Checking);

    internal RoamingSettings(ConfigurationService service, ISettingsManager manager, Action<string>? showNotice = null)
    {
        this._service = service;
        this._showNotice = showNotice;
        this._manager = manager;
        var initial = service.Current.Configuration.Portable;
        this._initialHash = new Lazy<string>(() => new RoamingDocument(initial).Hash);
        this._portable = manager.GetSubset(PortableKey);
        this._enabled = manager.GetSubset(EnabledKey);
        this._portable.SettingChangedAsync += this.OnSettingChangedAsync;
        this._enabled.SettingChangedAsync += this.OnSettingChangedAsync;
        this._service.Changed += this.OnLocalChange;
    }

    internal event EventHandler? StatusChanged;

    internal event EventHandler? SettingsReceived;

    internal RoamingStatus Status => this._status;

    internal Task RefreshAsync() => this.RunAsync(null, false);

    internal Task ResolveAsync(RoamingStatus expected, bool useSynced) => this.RunAsync(expected, useSynced);

    public void Dispose()
    {
        this._shutdown.Cancel();
        this._service.Changed -= this.OnLocalChange;
        this._portable.SettingChangedAsync -= this.OnSettingChangedAsync;
        this._enabled.SettingChangedAsync -= this.OnSettingChangedAsync;
    }

    private void OnLocalChange(object? sender, ConfigurationChangedEventArgs args) => this.QueueRefresh();

    private Task OnSettingChangedAsync(object sender, PropertyChangedEventArgs e)
    {
        // VS may await this callback before completing our own SetValueAsync.
        this.QueueRefresh();
        return Task.CompletedTask;
    }

    private void QueueRefresh()
    {
        if (Interlocked.Exchange(ref this._refreshQueued, 1) == 0)
        {
            _ = this.RunAsync(null, false, queued: true);
        }
    }

    private Task RunAsync(RoamingStatus? expected, bool useSynced, bool queued = false) => Task.Run(async () =>
    {
        await this._gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (queued)
            {
                Interlocked.Exchange(ref this._refreshQueued, 0);
            }

            if (this._shutdown.IsCancellationRequested)
            {
                return;
            }

            RoamingStatus status;
            try
            {
                status = await this.ReconcileAsync(expected, useSynced, this._shutdown.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (this._shutdown.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                // SDK and parser errors can include the user's settings.
                status = new RoamingStatus(RoamingState.Unavailable);
            }

            if (!this._shutdown.IsCancellationRequested && this._status != status)
            {
                this._status = status;
                this.StatusChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            this._gate.Release();
        }
    });

    private async Task<RoamingStatus> ReconcileAsync(RoamingStatus? expected, bool useSynced, CancellationToken token)
    {
        var snapshot = this._service.Current;
        var mode = snapshot.Configuration.Machine.SettingsSync;
        if (mode == SettingsSyncMode.Disabled)
        {
            return new RoamingStatus(RoamingState.LocalOnly);
        }

        if (!this.IsVisualStudioSyncEnabled())
        {
            return new RoamingStatus(RoamingState.Disabled);
        }

        var local = new RoamingDocument(snapshot.Configuration.Portable);
        var payload = this.Read(PortableKey);
        var saved = this.Read(BaselineKey);
        var pending = saved == null || saved.StartsWith(Pending, StringComparison.Ordinal);
        var baseline = ReadBaseline(saved == null ? this._initialHash.Value : pending ? saved.Substring(Pending.Length) : saved);
        var unchanged = local.Hash == baseline.Local || snapshot.PreUpgradeRoamingHash == baseline.Local ||
            snapshot.PreUpgradeRoamingHash == baseline.Shared;

        RoamingDocument? shared = null;
        if (payload != null)
        {
            int schema;
            try
            {
                shared = RoamingDocument.ReadIfSupported(payload, out schema);
            }
            catch (Exception exception) when (exception is InvalidDataException or JsonException or ConfigurationValidationException or OverflowException)
            {
                return new RoamingStatus(RoamingState.Invalid);
            }

            if (shared == null)
            {
                await this.ShowNoticeOnceAsync(
                    UpdateNoticeKey,
                    schema,
                    "Editor Bar sync paused. Update Editor Bar on this PC to resume sync.").ConfigureAwait(false);
                return new RoamingStatus(RoamingState.UpdateRequired);
            }
        }

        // A decision applies only to the two copies the user was shown.
        var confirmed = expected?.State == RoamingState.Conflict && expected == this._status &&
            expected.LocalHash == local.Hash && expected.SharedHash == shared?.SourceHash;
        var shareExisting = pending && mode == SettingsSyncMode.Enabled && local.Hash != DefaultHash.Value;
        if (shared == null && !shareExisting && unchanged)
        {
            // A missing value at startup can precede the first download.
            var waiting = pending ? Pending + local.Hash : FormatBaseline(local.Hash, baseline.Shared);
            if (saved != waiting)
            {
                await this.WriteAsync(BaselineKey, waiting, token).ConfigureAwait(false);
            }

            return local.Hash == DefaultHash.Value
                ? new RoamingStatus(RoamingState.Waiting)
                : new RoamingStatus(RoamingState.Unpublished, local.Hash);
        }

        var agreed = shared ?? local;
        int? publishedSchema = null;
        if (local.Hash != shared?.Hash)
        {
            var canPublish = shared == null || (!pending && shared.SourceHash == baseline.Shared);
            var canReceive = unchanged && (pending ? local.Hash == DefaultHash.Value : shared?.Follows(baseline.Shared) == true);
            if (!confirmed && !canPublish && !canReceive)
            {
                return new RoamingStatus(RoamingState.Conflict, local.Hash, shared?.SourceHash);
            }

            if (shared != null && (confirmed ? useSynced : canReceive))
            {
                if (!this.StillCurrent(payload, saved))
                {
                    return new RoamingStatus(RoamingState.Checking);
                }

                var result = await this._service.ApplyRoamedSettingsAsync(snapshot, shared.Settings, token).ConfigureAwait(false);
                if (result.Configuration.Machine.SettingsSync == SettingsSyncMode.Disabled)
                {
                    return new RoamingStatus(RoamingState.LocalOnly);
                }

                if (!confirmed && !token.IsCancellationRequested)
                {
                    this.SettingsReceived?.Invoke(this, EventArgs.Empty);
                }
            }
            else
            {
                var upload = local.PrepareUpload(shared);

                // Check for a newer commit from another VS window before publishing.
                var latest = await this._service.RefreshAsync(token).ConfigureAwait(false);
                if (latest.Revision != snapshot.Revision || !this.StillCurrent(payload, saved))
                {
                    return new RoamingStatus(RoamingState.Checking);
                }

                await this.WriteAsync(PortableKey, upload.Payload, token).ConfigureAwait(false);
                agreed = upload.Published;
                publishedSchema = upload.SchemaVersion;
            }
        }

        var next = FormatBaseline(agreed.Hash, agreed.SourceHash);
        if (saved != next)
        {
            await this.WriteAsync(BaselineKey, next, token).ConfigureAwait(false);
        }

        if (publishedSchema == 7)
        {
            await this.ShowNoticeOnceAsync(
                PublishNoticeKey,
                publishedSchema.Value,
                "These settings require Editor Bar 5.1 or later. Update Editor Bar on your other devices to keep them in sync.").ConfigureAwait(false);
        }

        return new RoamingStatus(RoamingState.Current);
    }

    private async Task ShowNoticeOnceAsync(string key, int schema, string message)
    {
        if (this._showNotice == null || this._shutdown.IsCancellationRequested)
        {
            return;
        }

        try
        {
            if (!this._notices.TryGetValue(key, out var shown))
            {
                int.TryParse(this.Read(key), NumberStyles.None, CultureInfo.InvariantCulture, out shown);
                this._notices[key] = shown;
            }

            if (schema > shown)
            {
                this._notices[key] = schema;
                this._showNotice(message);
                await this._manager.SetValueAsync(key, schema.ToString(CultureInfo.InvariantCulture), isMachineLocal: true).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // A status bar or notice storage failure must not change the sync result.
        }
    }

    // Keep both identities locally while Visual Studio still holds an older document.
    private static string FormatBaseline(string local, string shared) => local == shared ? local : local + ":" + shared;

    private static (string Local, string Shared) ReadBaseline(string value)
    {
        var separator = value.IndexOf(':');
        var local = separator < 0 ? value : value.Substring(0, separator);
        var shared = separator < 0 ? value : value.Substring(separator + 1);
        ConfigurationJsonSerializer.ValidateHash(local);
        ConfigurationJsonSerializer.ValidateHash(shared);
        return (local, shared);
    }

    private bool StillCurrent(string? payload, string? baseline)
    {
        if (this._service.Current.Configuration.Machine.SettingsSync != SettingsSyncMode.Disabled &&
            this.IsVisualStudioSyncEnabled() && this.Read(PortableKey) == payload && this.Read(BaselineKey) == baseline)
        {
            return true;
        }

        this.QueueRefresh();
        return false;
    }

    private bool IsVisualStudioSyncEnabled() => this._manager.TryGetValue<bool>(EnabledKey, out var enabled) switch
    {
        GetValueResult.Success => enabled,
        GetValueResult.Missing => true,
        _ => throw new InvalidDataException("Unable to read the Visual Studio sync preference."),
    };

    private string? Read(string key) => this._manager.TryGetValue<string>(key, out var value) switch
    {
        GetValueResult.Success when value != null => value,
        GetValueResult.Missing => null,
        _ => throw new InvalidDataException("Unable to read the Visual Studio setting."),
    };

    private async Task WriteAsync(string key, string value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await this._manager.SetValueAsync(key, value, isMachineLocal: key == BaselineKey).ConfigureAwait(false);
        if (this.Read(key) != value)
        {
            throw new IOException("Visual Studio did not retain the setting.");
        }
    }
}
