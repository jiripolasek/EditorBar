// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Concurrent;
using System.ComponentModel;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Dialogs;
using Microsoft.VisualStudio.Settings;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class RoamingSettingsTests
{
    [Fact]
    public async Task CommittedChangesTravelBothWaysWithoutEchoingOrSharingLocalData()
    {
        var a = await ServiceTestContext.CreateAsync();
        var b = await FreshAsync();
        await b.UpdatePortableAsync(p => p with { General = p.General with { Enabled = false } });
        var before = b.Current.Configuration;
        var first = new Manager();
        var second = new Manager();
        first.Peer = second;
        second.Peer = first;
        using var source = new RoamingSettings(a.Service, first);
        using var target = new RoamingSettings(b, second);
        await source.RefreshAsync();
        await target.RefreshAsync();
        Assert.Empty(first.Uploads);
        Assert.Empty(second.Uploads);

        var fixture = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v5", "portable.json"));
        await new PortableConfigurationTransfer(a.Service).ImportAsync(fixture, a.Service.Current);
        await WaitForChangeAsync(b, () => b.Current.Configuration.Portable.Profiles.Length == 2);
        await target.RefreshAsync();
        var payload = Assert.Single(first.Uploads);
        Assert.DoesNotContain("private", payload);
        Assert.DoesNotContain("ratingRequests", payload);
        Assert.DoesNotContain("\"enabled\"", payload);
        Assert.DoesNotContain(a.Service.Current.Revision, payload);
        Assert.DoesNotContain("debugMode", payload);
        Assert.DoesNotContain("settingsSync", payload);
        Assert.False(b.Current.Configuration.Portable.General.Enabled);
        Assert.Equal(before.Machine, b.Current.Configuration.Machine);
        Assert.Equal(before.State, b.Current.Configuration.State);
        Assert.Equal(PortableHash(a.Service), PortableHash(b));
        Assert.Empty(second.Uploads);

        await RenameAsync(b, "Change on B");
        await WaitForChangeAsync(a.Service, () => Name(a.Service) == "Change on B");
        await RenameAsync(a.Service, "Change on A");
        await WaitForChangeAsync(b, () => Name(b) == "Change on A");
        await b.UpdateMachineAsync(m => m with { DebugMode = true });
        await b.UpdateApplicationStateAsync(s => s with { RatingRequests = 99 });
        await b.UpdatePortableAsync(p => p with { General = p.General with { Enabled = true } });
        await target.RefreshAsync();
        await source.RefreshAsync();
        Assert.Single(second.Uploads);
        Assert.Equal(2, first.Uploads.Count());
        Assert.True(b.Current.Configuration.Portable.General.Enabled);
        Assert.True(b.Current.Configuration.Machine.DebugMode);
        Assert.Equal(99, b.Current.Configuration.State.RatingRequests);
        Assert.Equal(RoamingState.Current, source.Status.State);
        Assert.Equal(RoamingState.Current, target.Status.State);
    }

    [Fact]
    public async Task FirstDownloadCanArriveAfterStartupAndAfterRestart()
    {
        var service = await FreshAsync();
        var manager = new Manager();
        using (var first = new RoamingSettings(service, manager))
        {
            await first.RefreshAsync();
            Assert.Equal(RoamingState.Waiting, first.Status.State);
            Assert.Empty(manager.Uploads);
            await manager.DeliverAsync(Shared("Incoming"));
            await WaitForChangeAsync(service, () => Name(service) == "Incoming");
            await first.RefreshAsync();
        }

        Assert.False(manager.Subscribed);
        var previous = RoamingDocument.Read(manager.Payload!);
        await manager.DeliverAsync(Shared("While closed", previous));
        Assert.Equal("Incoming", Name(service));
        using var restarted = new RoamingSettings(service, manager);
        await restarted.RefreshAsync();
        var revision = service.Current.Revision;
        await manager.DeliverAsync(manager.Payload!);
        await restarted.RefreshAsync();
        Assert.Equal("While closed", Name(service));
        Assert.Equal(revision, service.Current.Revision);
        Assert.Empty(manager.Uploads);
    }

    [Fact]
    public async Task FirstContactProtectsExistingPreferencesAndRejectsAnOutdatedDecision()
    {
        var service = await FreshAsync();
        await RenameAsync(service, "Existing");
        var manager = new Manager();
        using var roaming = new RoamingSettings(service, manager);
        await roaming.RefreshAsync();
        Assert.Equal(RoamingState.Unpublished, roaming.Status.State);
        Assert.Empty(manager.Uploads);
        await manager.DeliverAsync(Shared("Other PC"));
        await roaming.RefreshAsync();
        var conflict = roaming.Status;
        Assert.Equal(RoamingState.Conflict, conflict.State);
        Assert.Equal("Existing", Name(service));

        await manager.DeliverAsync(Shared("Newer"));
        await roaming.ResolveAsync(conflict, useSynced: false);
        Assert.Equal(RoamingState.Conflict, roaming.Status.State);
        Assert.Equal("Existing", Name(service));
        Assert.Empty(manager.Uploads);
        await roaming.ResolveAsync(roaming.Status, useSynced: true);
        Assert.Equal("Newer", Name(service));
        Assert.Equal(RoamingState.Current, roaming.Status.State);
        Assert.Empty(manager.Uploads);
    }

    [Fact]
    public async Task AcceptingSyncOnUpgradeSharesExistingSettingsOnceAndSurvivesRestart()
    {
        var service = await FreshAsync();
        await RenameAsync(service, "Existing");
        var manager = new Manager();
        using (var roaming = new RoamingSettings(service, manager))
        {
            await roaming.RefreshAsync();
            var context = UpgradeTour();
            Assert.Equal(RoamingState.Unpublished, roaming.Status.State);
            Assert.Empty(manager.Uploads);
            await service.UpdateMachineAsync(machine => context.ApplySyncChoice(machine, context.SyncSettings));
            await roaming.RefreshAsync();
            var published = RoamingDocument.Read(Assert.Single(manager.Uploads));
            Assert.Equal("Existing", published.Settings.Profiles[0].Name);
        }

        await RenameAsync(service, "Edited offline");
        using var restarted = new RoamingSettings(service, manager);
        await restarted.RefreshAsync();
        Assert.Equal(2, manager.Uploads.Count());
        Assert.Equal(PortableHash(service), RoamingDocument.Read(manager.Payload!).Hash);
    }

    [Fact]
    public async Task AcceptingSyncDoesNotReplaceAConflictingCopyThatArrivedDuringTheTour()
    {
        var service = await FreshAsync();
        await RenameAsync(service, "Existing");
        var manager = new Manager();
        using var roaming = new RoamingSettings(service, manager);
        await roaming.RefreshAsync();
        var context = UpgradeTour();
        var remote = Shared("Other device");
        await manager.DeliverAsync(remote);
        await service.UpdateMachineAsync(machine => context.ApplySyncChoice(machine, true));
        await roaming.RefreshAsync();

        Assert.Equal(RoamingState.Conflict, roaming.Status.State);
        Assert.Equal("Existing", Name(service));
        Assert.Equal(remote, manager.Payload);
        Assert.Empty(manager.Uploads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AcceptingSyncRespectsVisualStudioAndDoesNotUploadUntouchedDefaults(bool customized)
    {
        var service = await FreshAsync();
        if (customized)
        {
            await RenameAsync(service, "Existing");
        }

        var manager = new Manager { Enabled = false };
        var context = UpgradeTour();
        using var roaming = new RoamingSettings(service, manager);
        await service.UpdateMachineAsync(machine => context.ApplySyncChoice(machine, true));
        await roaming.RefreshAsync();
        Assert.Equal(RoamingState.Disabled, roaming.Status.State);
        Assert.Empty(manager.Writes);
        await manager.ChangeEnabledAsync(true);
        await roaming.RefreshAsync();
        if (customized)
        {
            Assert.Equal("Existing", RoamingDocument.Read(Assert.Single(manager.Uploads)).Settings.Profiles[0].Name);
            Assert.Equal(RoamingState.Current, roaming.Status.State);
        }
        else
        {
            Assert.Empty(manager.Uploads);
            Assert.Equal(RoamingState.Waiting, roaming.Status.State);
        }
    }

    [Fact]
    public async Task AdvancedCanCancelOrApplySyncAlongsideEditsAndKeepsTheChoiceOnRestart()
    {
        var service = await FreshAsync();
        var manager = new Manager { Payload = Shared("Common") };
        using (var roaming = new RoamingSettings(service, manager))
        {
            await roaming.RefreshAsync();
            using var dialog = new OptionsDialogCoordinator(service, _ => { }, roaming: roaming);
            var editor = new AdvancedOptionsSectionEditor(dialog);
            Assert.True(editor.SyncSettings);
            editor.SyncSettings = false;
            Assert.True(dialog.IsSyncChangePending);
            editor.SyncSettings = true;
            Assert.False(dialog.IsDirty);
            editor.SyncSettings = false;
            Assert.Equal(SettingsSyncMode.Automatic, service.Current.Configuration.Machine.SettingsSync);
            dialog.Cancel();
            Assert.True(editor.SyncSettings);
            Assert.False(dialog.IsSyncChangePending);
            Assert.False(dialog.IsDirty);

            editor.SyncSettings = false;
            dialog.UpdateDraft(draft => draft with { Portable = ServiceTestContext.RenameProfile(draft.Portable, "This PC") });
            await dialog.ApplyAsync();
            await roaming.RefreshAsync();
            Assert.Equal(RoamingState.LocalOnly, roaming.Status.State);
            Assert.False(dialog.IsSyncChangePending);
            Assert.Equal("This PC", Name(service));
            Assert.Empty(manager.Uploads);
        }

        await service.RefreshAsync();
        using var restarted = new RoamingSettings(service, manager);
        using var reopened = new OptionsDialogCoordinator(service, _ => { }, roaming: restarted);
        var advanced = new AdvancedOptionsSectionEditor(reopened);
        Assert.False(advanced.SyncSettings);
        await manager.DeliverAsync(Shared("Changed elsewhere", RoamingDocument.Read(manager.Payload!)));
        await restarted.RefreshAsync();
        Assert.Equal(RoamingState.LocalOnly, restarted.Status.State);
        Assert.Equal("This PC", Name(service));
        Assert.Single(manager.Writes);

        advanced.SyncSettings = true;
        await reopened.ApplyAsync();
        await restarted.RefreshAsync();
        Assert.Equal(SettingsSyncMode.Enabled, service.Current.Configuration.Machine.SettingsSync);
        Assert.Equal(RoamingState.Conflict, restarted.Status.State);
        Assert.Equal("This PC", Name(service));
        Assert.Empty(manager.Uploads);
    }

    [Fact]
    public async Task DecliningSyncBlocksPendingDownloadsAndFurtherEdits()
    {
        var service = await FreshAsync();
        var snapshot = service.Current;
        var context = UpgradeTour();
        await service.UpdateMachineAsync(machine => context.ApplySyncChoice(machine, false));
        var manager = new Manager { Payload = Shared("Other device") };
        using var roaming = new RoamingSettings(service, manager);
        await roaming.RefreshAsync();
        var incoming = ServiceTestContext.RenameProfile(snapshot.Configuration.Portable, "Already queued");
        await service.ApplyRoamedSettingsAsync(snapshot, incoming, CancellationToken.None);
        Assert.Equal("Default", Name(service));
        await RenameAsync(service, "Private");
        await roaming.RefreshAsync();
        Assert.Equal(RoamingState.LocalOnly, roaming.Status.State);
        Assert.Equal("Private", Name(service));
        Assert.Empty(manager.Writes);
    }

    [Fact]
    public async Task ConcurrentUploadsPauseEvenWhenVisualStudioAcceptedEachLocalWrite()
    {
        var service = await FreshAsync();
        var manager = new Manager { Payload = Shared("Common") };
        var common = RoamingDocument.Read(manager.Payload);
        using var roaming = new RoamingSettings(service, manager);
        await roaming.RefreshAsync();
        await RenameAsync(service, "Mine");
        await roaming.RefreshAsync();
        Assert.Single(manager.Uploads);
        var theirs = Shared("Theirs", common);
        await manager.DeliverAsync(theirs);
        await roaming.RefreshAsync();
        Assert.Equal(RoamingState.Conflict, roaming.Status.State);
        Assert.Equal("Mine", Name(service));
        Assert.Equal(theirs, manager.Payload);

        using var dialog = new OptionsDialogCoordinator(service, _ => { }, roaming: roaming);
        await dialog.ResolveRoamingAsync(roaming.Status, useSynced: false);
        Assert.Equal(2, manager.Uploads.Count());
        var resolved = RoamingDocument.Read(manager.Payload!);
        Assert.True(resolved.Follows(RoamingDocument.Read(theirs).Hash));
        Assert.Equal("Mine", resolved.Settings.Profiles[0].Name);
        Assert.Equal(RoamingState.Current, roaming.Status.State);
    }

    [Fact]
    public async Task DisabledVisualStudioSyncSkipsBothDirectionsAndRechecksWhenEnabled()
    {
        var service = await FreshAsync();
        var manager = new Manager { Enabled = false, Payload = Shared("Remote") };
        using var roaming = new RoamingSettings(service, manager);
        await roaming.RefreshAsync();
        Assert.Equal(RoamingState.Disabled, roaming.Status.State);
        Assert.Equal("Default", Name(service));
        Assert.Empty(manager.Writes);
        await manager.ChangeEnabledAsync(true);
        await WaitForChangeAsync(service, () => Name(service) == "Remote");
        await roaming.RefreshAsync();
        await manager.ChangeEnabledAsync(false);
        await RenameAsync(service, "Local edit");
        await roaming.RefreshAsync();
        Assert.Empty(manager.Uploads);
        await manager.DeliverAsync(Shared("Other edit", RoamingDocument.Read(manager.Payload!)));
        await manager.ChangeEnabledAsync(true);
        await roaming.RefreshAsync();
        Assert.Equal(RoamingState.Conflict, roaming.Status.State);
        Assert.Equal("Local edit", Name(service));
        Assert.Empty(manager.Uploads);
    }

    [Fact]
    public async Task UnsavedDraftSurvivesAConflictingIncomingChange()
    {
        var service = await FreshAsync();
        var manager = new Manager();
        using var roaming = new RoamingSettings(service, manager);
        await roaming.RefreshAsync();
        using var dialog = new OptionsDialogCoordinator(service, _ => { }, roaming: roaming);
        dialog.UpdateDraft(draft => draft with { Portable = ServiceTestContext.RenameProfile(draft.Portable, "Draft") });
        var received = 0;
        roaming.SettingsReceived += (_, _) => Interlocked.Increment(ref received);
        await manager.DeliverAsync(Shared("Changed elsewhere"));
        await roaming.RefreshAsync();
        Assert.Equal("Changed elsewhere", Name(service));
        Assert.Equal(1, received);
        await Assert.ThrowsAsync<ConfigurationConflictException>(() => dialog.ApplyAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => dialog.ResolveRoamingAsync(roaming.Status, useSynced: true));
        Assert.Equal("Draft", dialog.Draft.Portable.Profiles[0].Name);
        Assert.True(dialog.IsDirty);
        Assert.Empty(manager.Uploads);
    }

    [Fact]
    public async Task UnreadableUnexpectedOrOversizedPayloadsLeaveLocalSettingsAndBaselineAlone()
    {
        var service = await FreshAsync();
        var manager = new Manager();
        using var roaming = new RoamingSettings(service, manager);
        await roaming.RefreshAsync();
        var original = service.Current.Revision;
        var valid = Shared("New");
        var invalid = new[]
        {
            "{",
            "{}",
            valid.Replace("\"schemaVersion\":" + ConfigurationSchema.Portable, "\"schemaVersion\":999"),
            valid.Replace("\"general\":{", "\"general\":{\"enabled\":false,"),
            valid.Replace("\"previous\":[]", "\"previous\":[\"bad\"]"),
            new string(' ', 512 * 1024) + valid,
        };

        foreach (var value in invalid)
        {
            Assert.NotEqual(valid, value);
            await manager.DeliverAsync(value);
            await roaming.RefreshAsync();
            Assert.Equal(RoamingState.Invalid, roaming.Status.State);
            Assert.Equal(original, service.Current.Revision);
        }

        Assert.Single(manager.Writes);
        Assert.Empty(manager.Uploads);
        await manager.DeliverAsync(valid);
        await roaming.RefreshAsync();
        Assert.Equal("New", Name(service));
    }

    [Fact]
    public async Task FailedUploadDoesNotFailTheLocalSaveAndRetriesFromTheSameBaseline()
    {
        var service = await FreshAsync();
        var manager = new Manager { Payload = Shared("Synced") };
        using var roaming = new RoamingSettings(service, manager);
        await roaming.RefreshAsync();
        var baseline = manager.Baseline;
        manager.FailWrites = true;
        await RenameAsync(service, "Saved locally");
        await roaming.RefreshAsync();
        Assert.Equal(RoamingState.Unavailable, roaming.Status.State);
        Assert.Equal(baseline, manager.Baseline);
        Assert.Equal("Saved locally", Name(service));
        Assert.Empty(manager.Uploads);

        manager.FailWrites = false;
        await roaming.RefreshAsync();
        Assert.Single(manager.Uploads);
        Assert.Equal(PortableHash(service), manager.Baseline);
    }

    [Fact]
    public async Task IntermediateEditsCanBeSkippedAndOldHistoryIsBounded()
    {
        var service = await FreshAsync();
        var manager = new Manager { Payload = Shared("Initial") };
        using var roaming = new RoamingSettings(service, manager);
        await roaming.RefreshAsync();

        // Queued refreshes must only see the final edit in each offline batch.
        manager.Payload = EditOffline(manager.Payload, "Edit", 3);
        await roaming.RefreshAsync();
        Assert.Equal("Edit 2", Name(service));
        var baseline = PortableHash(service);
        Assert.Equal(baseline, manager.Baseline);

        var atLimit = RoamingDocument.Read(EditOffline(manager.Payload, "Later", 32));
        Assert.True(atLimit.Follows(baseline));
        manager.Payload = Shared("One more edit", atLimit);
        Assert.False(RoamingDocument.Read(manager.Payload).Follows(baseline));
        await roaming.RefreshAsync();
        Assert.Equal(RoamingState.Conflict, roaming.Status.State);
        Assert.Equal("Edit 2", Name(service));
        Assert.Equal(baseline, manager.Baseline);
        Assert.Empty(manager.Uploads);

        static string EditOffline(string payload, string prefix, int count)
        {
            for (var i = 0; i < count; i++)
            {
                payload = Shared($"{prefix} {i}", RoamingDocument.Read(payload));
            }

            return payload;
        }
    }

    private static WhatsNewDisplayContext UpgradeTour() =>
        new(new ApplicationState(ConfigurationSchema.ApplicationState, true, "4.5.0", 0, false), "5.0.0", isAutomatic: true);

    private static Task<ConfigurationService> FreshAsync() => InMemoryConfigurationFactory.CreateAsync(_ => { });

    private static string Name(ConfigurationService service) => service.Current.Configuration.Portable.Profiles[0].Name;

    private static string PortableHash(ConfigurationService service) => new RoamingDocument(service.Current.Configuration.Portable).Hash;

    private static Task RenameAsync(ConfigurationService service, string name) =>
        service.UpdatePortableAsync(p => ServiceTestContext.RenameProfile(p, name));

    private static string Shared(string name, RoamingDocument? previous = null) =>
        new RoamingDocument(ServiceTestContext.RenameProfile(ConfigurationDefaults.CreatePortable(), name)).Write(previous);

    private static async Task WaitForChangeAsync(ConfigurationService service, Func<bool> condition)
    {
        var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? sender, ConfigurationChangedEventArgs? e)
        {
            if (condition())
            {
                completed.TrySetResult(true);
            }
        }

        service.Changed += Check;
        try
        {
            Check(null, null);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            service.Changed -= Check;
        }
    }

    private sealed class Manager : ISettingsManager
    {
        private readonly Subset _portable = new();
        private readonly Subset _enabled = new();

        internal bool Subscribed => this._portable.Subscribed || this._enabled.Subscribed;

        internal Manager? Peer { get; set; }

        internal bool FailWrites { get; set; }

        internal bool? Enabled { get; set; }

        internal string? Payload { get; set; }

        internal string? Baseline { get; private set; }

        internal ConcurrentQueue<(string Key, string Value, bool Local)> Writes { get; } = new();

        internal IEnumerable<string> Uploads => this.Writes.Where(item => !item.Local).Select(item => item.Value);

        internal Task DeliverAsync(string value)
        {
            this.Payload = value;
            return this._portable.NotifyAsync(RoamingSettings.PortableKey);
        }

        internal Task ChangeEnabledAsync(bool enabled)
        {
            this.Enabled = enabled;
            return this._enabled.NotifyAsync(RoamingSettings.EnabledKey);
        }

        public async Task SetValueAsync(string name, object value, bool isMachineLocal)
        {
            if (this.FailWrites)
            {
                throw new IOException();
            }

            var text = (string)value;
            this.Writes.Enqueue((name, text, isMachineLocal));
            if (isMachineLocal)
            {
                Assert.Equal(RoamingSettings.BaselineKey, name);
                this.Baseline = text;
                return;
            }

            Assert.Equal(RoamingSettings.PortableKey, name);
            await this.DeliverAsync(text);
            if (this.Peer != null)
            {
                await this.Peer.DeliverAsync(text);
            }
        }

        public GetValueResult TryGetValue<T>(string name, out T value)
        {
            object? result = name switch
            {
                RoamingSettings.EnabledKey => this.Enabled,
                RoamingSettings.PortableKey => this.Payload,
                RoamingSettings.BaselineKey => this.Baseline,
                _ => throw new InvalidOperationException(name),
            };

            value = result == null ? default! : (T)result;
            return result == null ? GetValueResult.Missing : GetValueResult.Success;
        }

        public ISettingsSubset GetSubset(string namePattern) => namePattern switch
        {
            RoamingSettings.PortableKey => this._portable,
            RoamingSettings.EnabledKey => this._enabled,
            _ => throw new InvalidOperationException(namePattern),
        };

        public string[] NamesStartingWith(string prefix) => throw new NotSupportedException();

        public T GetValueOrDefault<T>(string name, T defaultValue = default!) => throw new NotSupportedException();

        public ISettingsList GetOrCreateList(string name, bool isMachineLocal) => throw new NotSupportedException();

        public void SetSharedStore(IAsyncStringStorage store) => throw new NotSupportedException();

        public void SetOnlineStore(IAsyncStringStorage store) => throw new NotSupportedException();

        private sealed class Subset : ISettingsSubset
        {
            public event PropertyChangedAsyncEventHandler? SettingChangedAsync;

            internal bool Subscribed => this.SettingChangedAsync != null;

            internal Task NotifyAsync(string key) =>
                this.SettingChangedAsync?.Invoke(this, new PropertyChangedEventArgs(key)) ?? Task.CompletedTask;
        }
    }
}
