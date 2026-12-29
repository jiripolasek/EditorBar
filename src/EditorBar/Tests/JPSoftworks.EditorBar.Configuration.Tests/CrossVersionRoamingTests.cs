// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class CrossVersionRoamingTests
{
    public static TheoryData<string> Releases => new() { "v5.0.0", "v5.1.0" };

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task UpgradeAloneDoesNotPublishAndARealEditRetainsTheReleasedHistory(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        Assert.Empty(store.Uploads);
        Assert.Equal(peer.Published, store.Payload);
        var top = device.Current.Configuration.Portable.Profiles.Single().Layouts.Top.Single();
        var outline = Assert.Single(top.Elements, element => element.ElementId == BuiltInElementIds.ShowDocumentOutline);
        Assert.Equal(BuiltInElementIds.LocateInSolutionExplorer, top.Elements[top.Elements.IndexOf(outline) + 1].ElementId);

        using var dialog = new OptionsDialogCoordinator(device, _ => { });
        var profiles = new ProfilesOptionsSectionEditor(dialog, () => "linked");
        profiles.RenameSelectedProfile("Edited on new PC");
        profiles.CreateProfile();
        profiles.TrySelectProfile(profiles.DefaultProfile.Id);
        var details = new ProfileDetailsOptionsEditor(profiles);
        details.SetColor(EditorColorMode.Dark, ProfileColorField.ProjectBackground, Color.OrangeRed);
        await dialog.ApplyAsync();
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        var reply = Assert.Single(store.Uploads);
        var document = RoamingDocument.Read(reply);
        Assert.Equal("Edited on new PC", document.Settings.Profiles[0].Name);
        Assert.Equal(AppearanceInheritance.All, document.Settings.GetProfile("linked").InheritAppearance);
        Assert.Equal(document.Hash, new RoamingDocument(device.Current.Configuration.Portable).Hash);
        Assert.True(document.Follows(peer.Baseline));
        Assert.False(device.Current.Configuration.Portable.General.Enabled);
        Assert.DoesNotContain("\"enabled\"", reply);
        Assert.Equal(ConfigurationSchema.Portable, (int)JObject.Parse(reply)["schemaVersion"]!);
        var returned = peer.Exchange(reply);
        if (returned != null)
        {
            if (peer.Schema < ConfigurationSchema.Portable)
            {
                var upgraded = await peer.UpgradeAsync(returned);
                var pausedStore = peer.SyncedStore();
                pausedStore.Payload = reply;
                using var resumed = new RoamingSettings(upgraded, pausedStore);
                await resumed.RefreshAsync();
                Assert.Equal(RoamingState.Conflict, resumed.Status.State);
                Assert.Equal("Edited while paused", Name(upgraded));
                Assert.Equal(reply, pausedStore.Payload);
                Assert.Empty(pausedStore.Uploads);
                return;
            }

            await store.DeliverAsync(returned);
            await sync.RefreshAsync();
            Assert.Equal(RoamingState.Current, sync.Status.State);
            Assert.Equal("Edited on new PC", Name(device));
            Assert.True(device.Current.Configuration.Portable.General.DisplayInBlame);
            Assert.False(device.Current.Configuration.Portable.General.Enabled);
            Assert.Equal(AppearanceInheritance.All, device.Current.Configuration.Portable.GetProfile("linked").InheritAppearance);
            Assert.Single(store.Uploads);
        }
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task UpgradeWithAnIncomingOldEditAcceptsItWithoutAnEcho(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        store.Payload = peer.Edited;
        var before = device.Current.Configuration;
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        Assert.Equal("Edited on old PC", Name(device));
        Assert.False(device.Current.Configuration.Portable.General.Enabled);
        Assert.Equal(before.Machine, device.Current.Configuration.Machine);
        Assert.Equal(before.State, device.Current.Configuration.State);
        Assert.Empty(store.Uploads);
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task FreshInstallTracksOldEditsAfterSavingAndRestarting(string release)
    {
        var peer = new Release(release);
        var context = await ServiceTestContext.CreateAsync();
        var store = new TestSettingsManager { Enabled = true, Payload = peer.Published };
        await context.Service.UpdatePortableAsync(_ => ConfigurationDefaults.CreatePortable());
        using (var first = new RoamingSettings(context.Service, store))
        {
            await first.RefreshAsync();
            Assert.Equal(RoamingState.Current, first.Status.State);
            Assert.Equal("Shared", Name(context.Service));
            await context.Service.UpdateMachineAsync(m => m with { DebugMode = true });
            await first.RefreshAsync();
        }

        var restarted = context.CreateService();
        await restarted.InitializeAsync();
        store.Payload = peer.Edited;
        using var sync = new RoamingSettings(restarted, store);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        Assert.Equal("Edited on old PC", Name(restarted));
        Assert.True(restarted.Current.Configuration.Machine.DebugMode);
        Assert.True(restarted.Current.Configuration.Portable.General.Enabled);
        Assert.Empty(store.Uploads);
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task SecondMachineCanUpgradeAfterTheFirstMachinePublishedAnEdit(string release)
    {
        var peer = new Release(release);
        var newStore = peer.SyncedStore();
        var first = await peer.UpgradeAsync();
        using var writer = new RoamingSettings(first, newStore);
        await writer.RefreshAsync();
        await RenameAsync(first, "New layout");
        await writer.RefreshAsync();

        var second = await peer.UpgradeAsync();
        var oldStore = peer.SyncedStore();
        oldStore.Payload = Assert.Single(newStore.Uploads);
        using var reader = new RoamingSettings(second, oldStore);
        await reader.RefreshAsync();
        Assert.Equal(RoamingState.Current, reader.Status.State);
        Assert.Equal("New layout", Name(second));
        Assert.Empty(oldStore.Uploads);

        await RenameAsync(second, "Returned edit");
        await reader.RefreshAsync();
        await newStore.DeliverAsync(Assert.Single(oldStore.Uploads));
        await writer.RefreshAsync();
        Assert.Equal("Returned edit", Name(first));
        Assert.Equal(RoamingState.Current, writer.Status.State);
        Assert.Single(newStore.Uploads);
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task ALocalEditCanPublishIfTheOldSharedCopyIsUnchanged(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        await RenameAsync(device, "Offline");
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        Assert.Equal("Offline", RoamingDocument.Read(Assert.Single(store.Uploads)).Settings.Profiles[0].Name);
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task TwoRealEditsRequireAChoiceAndOnlyTheChosenCopyWins(string release)
    {
        var peer = new Release(release);
        foreach (var useSynced in new[] { true, false })
        {
            var device = await peer.UpgradeAsync();
            var store = peer.SyncedStore();
            await RenameAsync(device, "Edited locally");
            store.Payload = peer.Edited;
            using var sync = new RoamingSettings(device, store);
            await sync.RefreshAsync();
            Assert.Equal(RoamingState.Conflict, sync.Status.State);
            Assert.Equal("Edited locally", Name(device));
            Assert.Equal(peer.Edited, store.Payload);
            Assert.Equal(peer.Baseline, store.Baseline);
            Assert.Empty(store.Uploads);

            await sync.ResolveAsync(sync.Status, useSynced);
            Assert.Equal(RoamingState.Current, sync.Status.State);
            var expected = useSynced ? "Edited on old PC" : "Edited locally";
            Assert.Equal(expected, Name(device));
            Assert.Equal(expected, RoamingDocument.Read(store.Payload!).Settings.Profiles[0].Name);
            Assert.Equal(useSynced ? 0 : 1, store.Uploads.Count());
        }
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task DelayedDownloadDoesNotTurnALocalStateSaveIntoAnUpload(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        store.Payload = null;
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Unpublished, sync.Status.State);
        await device.UpdateApplicationStateAsync(s => s with { RatingRequests = 12 });
        await sync.RefreshAsync();
        await device.UpdatePortableAsync(p => p with { General = p.General with { Enabled = true } });
        await sync.RefreshAsync();
        Assert.Empty(store.Uploads);

        await store.DeliverAsync(peer.Edited);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        Assert.Equal("Edited on old PC", Name(device));
        Assert.Equal(12, device.Current.Configuration.State.RatingRequests);
        Assert.True(device.Current.Configuration.Portable.General.Enabled);
        Assert.Empty(store.Uploads);
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task TogglingEnabledBeforeTheFirstDownloadKeepsTheReleasedBaseline(string release)
    {
        var peer = new Release(release);
        foreach (var delayed in new[] { false, true })
        {
            var device = await peer.UpgradeAsync();
            var store = peer.SyncedStore();
            store.Enabled = false;
            store.Payload = delayed ? null : peer.Edited;
            using var sync = new RoamingSettings(device, store);
            await sync.RefreshAsync();
            Assert.Equal(RoamingState.Disabled, sync.Status.State);
            await device.UpdatePortableAsync(p => p with { General = p.General with { Enabled = true } });
            await device.RefreshAsync();
            await store.ChangeEnabledAsync(true);
            await sync.RefreshAsync();
            if (delayed)
            {
                Assert.Empty(store.Uploads);
                Assert.Equal(RoamingState.Unpublished, sync.Status.State);
                await store.DeliverAsync(peer.Edited);
                await sync.RefreshAsync();
            }

            Assert.Equal(RoamingState.Current, sync.Status.State);
            Assert.True(device.Current.Configuration.Portable.General.Enabled);
            Assert.Equal("Edited on old PC", Name(device));
            Assert.Empty(store.Uploads);
        }
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task ARealEditAlongsideTheStartupSwitchStillPublishes(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        await device.UpdatePortableAsync(p => ServiceTestContext.RenameProfile(
            p with { General = p.General with { Enabled = true } }, "Real edit"));
        var store = peer.SyncedStore();
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        var sent = RoamingDocument.Read(Assert.Single(store.Uploads));
        Assert.Equal("Real edit", sent.Settings.Profiles[0].Name);
        Assert.True(sent.Follows(peer.Baseline));
        Assert.True(device.Current.Configuration.Portable.General.Enabled);
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task EnablingSyncAfterAnUpgradeOnlyReceivesTheRemoteEdit(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        store.Enabled = false;
        store.Payload = peer.Edited;
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Disabled, sync.Status.State);
        await device.UpdateMachineAsync(m => m with { DebugMode = true });
        await sync.RefreshAsync();
        Assert.Empty(store.Writes);

        await store.ChangeEnabledAsync(true);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        Assert.Equal("Edited on old PC", Name(device));
        Assert.True(device.Current.Configuration.Machine.DebugMode);
        Assert.Empty(store.Uploads);
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task MissingHistoryRequiresAChoiceEvenWithoutALocalEdit(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        var unrelated = JObject.Parse(peer.Edited);
        unrelated["previous"] = new JArray();
        store.Payload = unrelated.ToString();
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Conflict, sync.Status.State);
        Assert.Equal("Shared", Name(device));
        Assert.Empty(store.Writes);
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task AnOldOfflineUploadCannotEraseANewerBreadcrumbStyle(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        await device.UpdatePortableAsync(p => WithStyle(p, BreadcrumbStyle.Underline));
        await sync.RefreshAsync();
        var published = Assert.Single(store.Uploads);
        var baseline = store.Baseline;
        Assert.Equal(BreadcrumbStyle.Underline, RoamingDocument.Read(published).Settings.Profiles[0].Appearance.DefaultBreadcrumbStyle);
        Assert.Equal(ConfigurationSchema.Portable, (int)JObject.Parse(published)["schemaVersion"]!);

        await store.DeliverAsync(peer.Edited);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Conflict, sync.Status.State);
        Assert.Equal(BreadcrumbStyle.Underline, device.Current.Configuration.Portable.Profiles[0].Appearance.DefaultBreadcrumbStyle);
        Assert.Equal(peer.Edited, store.Payload);
        Assert.Equal(baseline, store.Baseline);
        Assert.Single(store.Uploads);
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task AnOldOfflineUploadCannotEraseCurrentBranchRules(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        var rule = LabelStyleRule.Default with { Pattern = "feature/*", Accent = Color.Blue };
        await device.UpdatePortableAsync(p => p.WithBranchRules(ContextLabelSettings.Empty, new ContextLabelSettings([rule])));
        await sync.RefreshAsync();
        var published = Assert.Single(store.Uploads);
        var baseline = store.Baseline;
        var shared = RoamingDocument.Read(published);
        Assert.True(shared.Follows(peer.Baseline));
        Assert.Equal(rule, Assert.Single(shared.Settings.GitBranch.Rules));
        Assert.Equal(ConfigurationSchema.Portable, (int)JObject.Parse(published)["schemaVersion"]!);

        await store.DeliverAsync(peer.Edited);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Conflict, sync.Status.State);
        Assert.Equal(rule, Assert.Single(device.Current.Configuration.Portable.GitBranch.Rules));
        Assert.Equal(peer.Edited, store.Payload);
        Assert.Equal(baseline, store.Baseline);
        Assert.Single(store.Uploads);
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task RevertingANewPreferenceKeepsTheCurrentFormatAndBothVersionsInHistory(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        await device.UpdatePortableAsync(p => WithStyle(p, BreadcrumbStyle.Underline));
        await sync.RefreshAsync();
        var extended = Assert.Single(store.Uploads);
        Assert.Equal(ConfigurationSchema.Portable, (int)JObject.Parse(extended)["schemaVersion"]!);

        await device.UpdatePortableAsync(p => ServiceTestContext.RenameProfile(
            WithStyle(p, BreadcrumbStyle.Chevrons), "Reverted"));
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        var reverted = store.Payload!;
        Assert.Equal(ConfigurationSchema.Portable, (int)JObject.Parse(reverted)["schemaVersion"]!);
        var restored = RoamingDocument.Read(reverted);
        Assert.True(restored.Follows(peer.Baseline));
        Assert.True(restored.Follows(RoamingDocument.Read(extended).SourceHash));
        Assert.Equal(BreadcrumbStyle.Chevrons, restored.Settings.Profiles[0].Appearance.DefaultBreadcrumbStyle);
        Assert.Equal(2, store.Uploads.Count());
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task CorruptPrivateBaselineDoesNotAuthorizeAnUploadOrDownload(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        store.Baseline = peer.Baseline + ":broken";
        store.Payload = peer.Edited;
        using var sync = new RoamingSettings(device, store);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Unavailable, sync.Status.State);
        Assert.Equal("Shared", Name(device));
        Assert.Empty(store.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FutureSettingsShowAnUpdateHintAndResumeSafelyWhenCompatible(bool editWhilePaused)
    {
        var device = await InMemoryConfigurationFactory.CreateAsync(_ => { });
        var initial = ServiceTestContext.RenameProfile(ConfigurationDefaults.CreatePortable(), "Shared");
        var store = new TestSettingsManager { Enabled = true, Payload = new RoamingDocument(initial).Write(null) };
        var shared = RoamingDocument.Read(store.Payload);
        var next = ServiceTestContext.RenameProfile(initial, "Compatible again");
        var compatible = new RoamingDocument(next).Write(shared);
        var future = JObject.Parse(compatible);
        future["schemaVersion"] = ConfigurationSchema.Portable + 1;
        future["futurePreference"] = 1.5;
        var incoming = future.ToString();
        var notices = new List<string>();
        string? baseline;
        using (var sync = new RoamingSettings(device, store, notices.Add))
        {
            await sync.RefreshAsync();
            Assert.Equal(RoamingState.Current, sync.Status.State);
            Assert.Empty(notices);
            baseline = store.Baseline;
            var revision = device.Current.Revision;
            await store.DeliverAsync(incoming);
            await sync.RefreshAsync();
            Assert.Equal(RoamingState.UpdateRequired, sync.Status.State);
            Assert.Equal(revision, device.Current.Revision);
            Assert.Contains("Update Editor Bar on this PC", Assert.Single(notices));

            using var dialog = new OptionsDialogCoordinator(device, _ => { }, roaming: sync);
            var editor = new AdvancedOptionsSectionEditor(dialog);
            Assert.True(editor.SyncSettings);
            var message = editor.GetSyncStatusText(sync.Status.State);
            Assert.Contains("Update Editor Bar on this PC", message);
            Assert.Contains("stay on this PC until sync resumes", message);

            if (editWhilePaused)
            {
                await RenameAsync(device, "Offline");
            }

            await store.DeliverAsync(incoming);
            await sync.RefreshAsync();
            Assert.Equal(RoamingState.UpdateRequired, sync.Status.State);
            Assert.Single(notices);
        }

        using var restarted = new RoamingSettings(device, store, notices.Add);
        await restarted.RefreshAsync();
        Assert.Equal(RoamingState.UpdateRequired, restarted.Status.State);
        Assert.Equal(editWhilePaused ? "Offline" : "Shared", Name(device));
        Assert.Equal(incoming, store.Payload);
        Assert.Equal(baseline, store.Baseline);
        Assert.Empty(store.Uploads);
        Assert.Single(notices);

        await store.DeliverAsync(compatible);
        await restarted.RefreshAsync();
        Assert.Equal(editWhilePaused ? RoamingState.Conflict : RoamingState.Current, restarted.Status.State);
        Assert.Equal(editWhilePaused ? "Offline" : "Compatible again", Name(device));
        Assert.Equal(compatible, store.Payload);
        Assert.Empty(store.Uploads);
        Assert.Single(notices);
    }

    [Fact]
    public async Task AFailedNoticeWriteKeepsThePauseAndDoesNotBlockTheFirstCompatibleDownload()
    {
        var device = await InMemoryConfigurationFactory.CreateAsync(_ => { });
        var compatible = new RoamingDocument(ServiceTestContext.RenameProfile(ConfigurationDefaults.CreatePortable(), "Shared")).Write(null);
        var future = JObject.Parse(compatible);
        future["schemaVersion"] = ConfigurationSchema.Portable + 1;
        var store = new TestSettingsManager { Enabled = true, Payload = future.ToString(), FailWrites = true };
        var notices = new List<string>();
        using var sync = new RoamingSettings(device, store, notices.Add);
        await sync.RefreshAsync();
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.UpdateRequired, sync.Status.State);
        Assert.Single(notices);
        Assert.Null(store.Baseline);
        Assert.Equal(future.ToString(), store.Payload);

        store.FailWrites = false;
        await store.DeliverAsync(compatible);
        await sync.RefreshAsync();
        Assert.Equal(RoamingState.Current, sync.Status.State);
        Assert.Equal("Shared", Name(device));
        Assert.Empty(store.Uploads);
    }

    [Fact]
    public async Task FreshUploadsAndCurrentFormatEditsNeverShowThePublishingHint()
    {
        var device = await InMemoryConfigurationFactory.CreateAsync(_ => { });
        var store = new TestSettingsManager { Enabled = true };
        var notices = new List<string>();
        using var sync = new RoamingSettings(device, store, notices.Add);
        await sync.RefreshAsync();
        await RenameAsync(device, "First upload");
        await sync.RefreshAsync();
        Assert.Equal(ConfigurationSchema.Portable, (int)JObject.Parse(Assert.Single(store.Uploads))["schemaVersion"]!);
        await device.UpdatePortableAsync(p => WithStyle(p, BreadcrumbStyle.Underline));
        await sync.RefreshAsync();
        Assert.Equal(2, store.Uploads.Count());
        Assert.Empty(notices);
        Assert.All(store.Writes.Where(write => write.Local), write => Assert.Equal(RoamingSettings.BaselineKey, write.Key));
    }

    [Theory]
    [MemberData(nameof(Releases))]
    public async Task OnlyTheFirstSuccessfulReplacementOfAnOlderCopyShowsAHint(string release)
    {
        var peer = new Release(release);
        var device = await peer.UpgradeAsync();
        var store = peer.SyncedStore();
        var notices = new List<string>();
        using (var sync = new RoamingSettings(device, store, notices.Add))
        {
            await sync.RefreshAsync();
            Assert.Empty(store.Uploads);
            Assert.Empty(notices);

            store.FailWrites = true;
            await RenameAsync(device, "First portable edit");
            await sync.RefreshAsync();
            Assert.Equal(RoamingState.Unavailable, sync.Status.State);
            Assert.Empty(notices);

            store.FailWrites = false;
            await sync.RefreshAsync();
            Assert.Equal(RoamingState.Current, sync.Status.State);
            Assert.Equal(ConfigurationSchema.Portable, (int)JObject.Parse(store.Payload!)["schemaVersion"]!);
            Assert.Contains("newer than 5.1", Assert.Single(notices));
            await RenameAsync(device, "Another edit");
            await sync.RefreshAsync();
            Assert.Single(notices);
        }

        using var restarted = new RoamingSettings(device, store, notices.Add);
        await restarted.RefreshAsync();
        await store.DeliverAsync(peer.Edited);
        await restarted.RefreshAsync();
        Assert.Equal(RoamingState.Conflict, restarted.Status.State);
        await restarted.ResolveAsync(restarted.Status, useSynced: false);
        Assert.Equal(RoamingState.Current, restarted.Status.State);
        await RenameAsync(device, "After restart");
        await restarted.RefreshAsync();
        Assert.Equal("After restart", RoamingDocument.Read(store.Payload!).Settings.Profiles[0].Name);
        Assert.Single(notices);
        Assert.Single(store.Writes, write => write.Local && write.Key != RoamingSettings.BaselineKey);

        var receiver = await InMemoryConfigurationFactory.CreateAsync(_ => { });
        var otherStore = new TestSettingsManager { Enabled = true, Payload = store.Payload };
        using var reader = new RoamingSettings(receiver, otherStore, notices.Add);
        await reader.RefreshAsync();
        Assert.Equal(RoamingState.Current, reader.Status.State);
        Assert.Equal("After restart", Name(receiver));
        Assert.Empty(otherStore.Uploads);
        Assert.Single(notices);
    }

    private static PortableConfiguration WithStyle(PortableConfiguration settings, BreadcrumbStyle style)
    {
        var profile = settings.Profiles[0];
        var updated = profile with { Appearance = profile.Appearance with { DefaultBreadcrumbStyle = style } };
        return settings with { Profiles = settings.Profiles.SetItem(0, updated) };
    }

    private static Task RenameAsync(ConfigurationService device, string name) =>
        device.UpdatePortableAsync(p => ServiceTestContext.RenameProfile(p, name));

    private static string Name(ConfigurationService device) => device.Current.Configuration.Portable.Profiles[0].Name;

    private sealed class Release(string tag)
    {
        internal string Published { get; } = Load(tag, "published.json");

        internal string Edited { get; } = Load(tag, "edited.json");

        internal int Schema => (int)JObject.Parse(this.Published)["schemaVersion"]!;

        internal string Baseline => (string)JObject.Parse(this.Edited)["previous"]![0]!;

        internal TestSettingsManager SyncedStore() =>
            new() { Enabled = true, Baseline = this.Baseline, Payload = this.Published };

        internal async Task<ConfigurationService> UpgradeAsync(string? pausedLocal = null)
        {
            var context = await ServiceTestContext.CreateAsync(enabled: false);
            var store = context.Store;
            var commit = ConfigurationJsonSerializer.DeserializeCommit(store.Commit!);
            var local = pausedLocal ?? Load(tag, "local.json");
            store.Documents[(commit.Generation, ConfigurationScope.Portable)] = local;
            store.Commit = ConfigurationJsonSerializer.SerializeCommit(commit with { PortableHash = ConfigurationContentHash.Compute(local) });

            // Start the real reader on the released bytes, before any current writer can run.
            var device = context.CreateService();
            await device.InitializeAsync();
            return device;
        }

        private string? ExchangeDirectory { get; } =
            Environment.GetEnvironmentVariable("EDITORBAR_ROAMING_TEST_DIR") is { } path && Path.GetFileName(path) == tag ? path : null;

        internal string? Exchange(string reply)
        {
            var exchange = this.ExchangeDirectory;
            if (exchange == null)
            {
                return null;
            }

            var outbound = Path.Combine(exchange, "reply.json");
            var inbound = Path.Combine(exchange, this.Schema < ConfigurationSchema.Portable ? "paused-local.json" : "returned.json");
            if (!File.Exists(inbound))
            {
                File.WriteAllText(outbound, reply);
                return null;
            }

            Assert.Equal(File.ReadAllText(outbound), reply);
            return File.ReadAllText(inbound);
        }

        private static string Load(string release, string name) =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Roaming", release, name)).TrimEnd('\r', '\n');
    }
}
