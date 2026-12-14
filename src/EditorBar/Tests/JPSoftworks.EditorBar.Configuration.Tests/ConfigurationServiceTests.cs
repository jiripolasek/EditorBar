// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class ConfigurationServiceTests
{
    [Fact]
    public async Task InitializationIsIdempotentAndDoesNotAdvanceOnboardingState()
    {
        var context = await ServiceTestContext.CreateAsync();
        var original = context.Service.Current;
        var second = await context.Service.InitializeAsync();
        Assert.Same(original, second);
        Assert.Equal(2, context.LegacyReads);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Changes);
        Assert.True(original.Configuration.State.WelcomeCompleted);
        Assert.Equal("4.5.0", original.Configuration.State.LastAcknowledgedReleaseVersion);
        Assert.Equal(7, original.Configuration.State.RatingRequests);
        Assert.False(context.Service.RequiresRefresh);
        Assert.False(context.Service.BootstrapRepairRequired);
    }

    [Fact]
    public async Task RestartWithCommittedSettingsDoesNotRequireLegacyServices()
    {
        var context = await ServiceTestContext.CreateAsync();
        var saved = await context.Service.UpdatePortableAsync(portable =>
            portable with { General = portable.General with { Enabled = false } });
        context.Bootstrap.Enabled = true;
        var restarted = new ConfigurationService(
            context.Store,
            _ => throw new InvalidOperationException("Legacy settings are unavailable."),
            context.Bootstrap,
            context.Reports.Enqueue,
            threadingContext: null);

        var loaded = await restarted.InitializeAsync();
        Assert.Equal(saved.Revision, loaded.Revision);
        Assert.False(loaded.Configuration.Portable.General.Enabled);
        Assert.False(context.Bootstrap.Enabled);
        Assert.Empty(context.Reports);
    }

    [Fact]
    public async Task ReadingOrEditingBeforeInitializationFailsWithoutPersistence()
    {
        var store = new InMemoryMigrationStore();
        var bootstrap = new ServiceTestContext.TestBootstrap(store, true);
        var service = new ConfigurationService(store, _ => Task.FromResult(PersistenceTestData.Backup()), bootstrap, _ => { }, threadingContext: null);
        Assert.Throws<InvalidOperationException>(() => service.Current);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateApplicationStateAsync(state => state));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RefreshAsync());
        Assert.Empty(store.Writes);
        Assert.Empty(bootstrap.Calls);
    }

    [Fact]
    public async Task NoOpUsesDocumentContentNotRecordOrColorObjectEquality()
    {
        var context = await ServiceTestContext.CreateAsync();
        var original = context.Service.Current;
        var configuration = original.Configuration;
        var clone = new EditorBarConfiguration(
            ConfigurationJsonSerializer.DeserializePortable(ConfigurationJsonSerializer.SerializePortable(configuration.Portable)),
            ConfigurationJsonSerializer.DeserializeMachine(ConfigurationJsonSerializer.SerializeMachine(configuration.Machine)),
            ConfigurationJsonSerializer.DeserializeState(ConfigurationJsonSerializer.SerializeState(configuration.State)));
        Assert.NotSame(configuration.Portable.Profiles[0].Appearance.DarkColors, clone.Portable.Profiles[0].Appearance.DarkColors);
        var result = await context.Service.SaveAsync(new ConfigurationEdit(original, clone.Portable, clone.Machine, clone.State));
        Assert.Equal(original.Revision, result.Revision);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task OneTransactionPublishesAllEditedDocumentsAndRetainsOriginalProvenance()
    {
        var context = await ServiceTestContext.CreateAsync();
        var original = context.Service.Current;
        var backup = context.Store.Backup;
        var marker = context.Store.Commit!;
        var before = ConfigurationJsonSerializer.DeserializeCommit(marker);
        var saved = await context.Service.SaveAsync(new ConfigurationEdit(
            original,
            Portable: ServiceTestContext.RenameProfile(original.Configuration.Portable, "My profile"),
            Machine: original.Configuration.Machine with { TerminalCommand = @"C:\my terminal.exe" }));
        Assert.NotEqual(original.Revision, saved.Revision);
        Assert.Equal("My profile", saved.Configuration.Portable.Profiles[0].Name);
        Assert.Equal(@"C:\my terminal.exe", saved.Configuration.Machine.TerminalCommand);
        Assert.Equal(original.Configuration.State, saved.Configuration.State);
        var change = Assert.Single(context.Changes);
        Assert.Equal(original.Revision, change.Previous!.Revision);
        Assert.Same(saved, change.Current);
        Assert.Same(saved, context.Service.Current);
        Assert.Equal(backup, context.Store.Backup);
        Assert.Equal(marker, context.Store.History[original.Revision]);
        var after = ConfigurationJsonSerializer.DeserializeCommit(context.Store.Commit!);
        Assert.Equal(ConfigurationJsonSerializer.SerializeCommit(before with
        {
            Generation = after.Generation,
            PortableHash = after.PortableHash,
            MachineHash = after.MachineHash,
        }), ConfigurationJsonSerializer.SerializeCommit(after));
        var restarted = await context.CreateService().InitializeAsync();
        Assert.Equal(saved.Revision, restarted.Revision);
        Assert.Equal(2, context.LegacyReads);
    }

    [Fact]
    public async Task AStalePreferencesDraftPreservesNewerLifecycleAndMachineDocuments()
    {
        var context = await ServiceTestContext.CreateAsync();
        var baseline = context.Service.Current;
        var other = context.CreateService();
        await other.InitializeAsync();
        await other.UpdateApplicationStateAsync(state => state with { RatingRequests = 8, LastAcknowledgedReleaseVersion = "5.0.0" });
        await other.UpdateMachineAsync(machine => machine with { TerminalCommand = "new-terminal" });
        var saved = await context.Service.SaveAsync(new ConfigurationEdit(
            baseline, Portable: ServiceTestContext.RenameProfile(baseline.Configuration.Portable, "My draft")));
        Assert.Equal("My draft", saved.Configuration.Portable.Profiles[0].Name);
        Assert.Equal("new-terminal", saved.Configuration.Machine.TerminalCommand);
        Assert.Equal(8, saved.Configuration.State.RatingRequests);
        Assert.Equal("5.0.0", saved.Configuration.State.LastAcknowledgedReleaseVersion);
        Assert.Equal(baseline.Revision, Assert.Single(context.Changes).Previous!.Revision);
    }

    [Theory]
    [InlineData((int)ConfigurationScope.Portable)]
    [InlineData((int)ConfigurationScope.Machine)]
    [InlineData((int)ConfigurationScope.ApplicationState)]
    public async Task ConflictingDocumentEditsFailWithoutWritingAnyScope(int scopeValue)
    {
        var scope = (ConfigurationScope)scopeValue;
        var context = await ServiceTestContext.CreateAsync();
        var baseline = context.Service.Current;
        var other = context.CreateService();
        await other.InitializeAsync();
        var external = await other.SaveAsync(Change(baseline, scope, 1));
        var marker = context.Store.Commit;
        context.Store.Writes.Clear();
        context.Bootstrap.Calls.Clear();
        var exception = await Assert.ThrowsAsync<ConfigurationConflictException>(() =>
            context.Service.SaveAsync(Change(baseline, scope, 2)));
        Assert.Equal(scope, exception.Scope);
        Assert.Equal(marker, context.Store.Commit);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Bootstrap.Calls);
        Assert.Equal(external.Revision, context.Service.Current.Revision);
        Assert.Equal(external.Revision, Assert.Single(context.Changes).Current.Revision);
    }

    [Fact]
    public async Task AnUnchangedDocumentInAStaleDraftIsNotAnInstructionToRevertIt()
    {
        var context = await ServiceTestContext.CreateAsync();
        var baseline = context.Service.Current;
        var latest = await context.Service.UpdatePortableAsync(portable => ServiceTestContext.RenameProfile(portable, "Newer"));
        context.Store.Writes.Clear();
        context.Changes.Clear();
        var saved = await context.Service.SaveAsync(new ConfigurationEdit(baseline, Portable: baseline.Configuration.Portable));
        Assert.Equal(latest.Revision, saved.Revision);
        Assert.Equal("Newer", saved.Configuration.Portable.Profiles[0].Name);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task AnAlreadyAppliedStaleProposalIsANoOp()
    {
        var context = await ServiceTestContext.CreateAsync();
        var baseline = context.Service.Current;
        var proposal = Change(baseline, ConfigurationScope.Portable, 1);
        var first = await context.Service.SaveAsync(proposal);
        context.Store.Writes.Clear();
        context.Changes.Clear();
        var second = await context.Service.SaveAsync(proposal);
        Assert.Equal(first.Revision, second.Revision);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task InProcessAtomicUpdatesDoNotLoseConcurrentIncrements()
    {
        var context = await ServiceTestContext.CreateAsync();
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            context.Service.UpdateApplicationStateAsync(state => state with { RatingRequests = state.RatingRequests + 1 })));
        Assert.Equal(27, context.Service.Current.Configuration.State.RatingRequests);
        Assert.Equal(Enumerable.Range(8, 20), context.Changes.Select(change => change.Current.Configuration.State.RatingRequests));
        Assert.Single(context.Store.History);
        Assert.Equal(6, context.Store.Documents.Count);
    }

    [Fact]
    public async Task InvalidProposalsAndNullMutatorResultsDoNotWriteOrChangeBootstrap()
    {
        var context = await ServiceTestContext.CreateAsync(false);
        var original = context.Service.Current;
        var invalid = original.Configuration.Portable with
        {
            SchemaVersion = 999,
            General = original.Configuration.Portable.General with { Enabled = true },
        };
        await Assert.ThrowsAsync<InvalidDataException>(() => context.Service.SaveAsync(new ConfigurationEdit(original, Portable: invalid)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.UpdateMachineAsync(_ => null!));
        Assert.Equal(original.Revision, context.Service.Current.Revision);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Bootstrap.Calls);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task SubscriberAndDiagnosticFailuresDoNotChangeACommittedSave()
    {
        var context = await ServiceTestContext.CreateAsync();
        context.Service.Changed += (_, _) => throw new InvalidOperationException("Broken subscriber.");
        var delivered = false;
        context.Service.Changed += (_, _) => delivered = true;
        var result = await context.Service.UpdateApplicationStateAsync(state => state with { RatingRequests = 9 });
        Assert.True(delivered);
        Assert.Equal(9, result.Configuration.State.RatingRequests);
        Assert.Single(context.Reports);
        var second = new ConfigurationService(context.Store, _ => throw new InvalidOperationException(), context.Bootstrap,
            _ => throw new InvalidOperationException("Broken diagnostics."), threadingContext: null);
        await second.InitializeAsync();
        second.Changed += (_, _) => throw new InvalidOperationException("Broken subscriber.");
        var next = await second.UpdateApplicationStateAsync(state => state with { RatingRequests = 10 });
        Assert.Equal(10, next.Configuration.State.RatingRequests);
    }

    [Fact]
    public async Task ReentrantSubscribersRunOutsideWriteLocksAndKeepEventOrder()
    {
        var context = await ServiceTestContext.CreateAsync();
        var observed = new List<int>();
        context.Service.Changed += (_, args) =>
        {
            Assert.False(context.Store.IsLocked);
            if (args.Current.Configuration.State.RatingRequests == 8)
            {
                // Deliberate synchronous reentrancy tests the notification lock boundary.
#pragma warning disable xUnit1031, VSTHRD002
                context.Service.UpdateApplicationStateAsync(state => state with { RatingRequests = 9 }).GetAwaiter().GetResult();
#pragma warning restore xUnit1031, VSTHRD002
            }
        };
        context.Service.Changed += (_, args) => observed.Add(args.Current.Configuration.State.RatingRequests);
        await context.Service.UpdateApplicationStateAsync(state => state with { RatingRequests = 8 }).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(new[] { 8, 9 }, observed);
        Assert.Equal(9, context.Service.Current.Configuration.State.RatingRequests);
    }

    [Fact]
    public async Task RefreshPublishesExternalCommitsWithoutWritingOrRecapturingLegacy()
    {
        var context = await ServiceTestContext.CreateAsync();
        var other = context.CreateService();
        await other.InitializeAsync();
        var saved = await other.UpdateMachineAsync(machine => machine with { DebugMode = !machine.DebugMode });
        context.Store.Writes.Clear();
        var refreshed = await context.Service.RefreshAsync();
        Assert.Equal(saved.Revision, refreshed.Revision);
        Assert.Single(context.Changes);
        await context.Service.RefreshAsync();
        Assert.Single(context.Changes);
        Assert.Empty(context.Store.Writes);
        Assert.Equal(2, context.LegacyReads);
    }

    [Fact]
    public async Task RecoverySignalsWaitingViewsExactlyOnceEvenWhenTheGenerationIsUnchanged()
    {
        var context = await ServiceTestContext.CreateAsync();
        var original = context.Service.Current;
        context.Store.FailCommitReads = true;
        await Assert.ThrowsAsync<IOException>(() => context.Service.RefreshAsync());
        Assert.True(context.Service.RequiresRefresh);
        Assert.Empty(context.Changes);

        context.Store.FailCommitReads = false;
        var recovered = await context.Service.RefreshAsync();
        await context.Service.RefreshAsync();
        Assert.False(context.Service.RequiresRefresh);
        Assert.Equal(original.Revision, recovered.Revision);
        var change = Assert.Single(context.Changes);
        Assert.True(change.Recovered);
        Assert.Same(recovered, change.Current);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task CorruptCurrentDocumentsBlockReadsAndFurtherSavesUntilRefreshSucceeds()
    {
        var context = await ServiceTestContext.CreateAsync();
        var snapshot = context.Service.Current;
        var key = (snapshot.Revision, ConfigurationScope.Portable);
        var original = context.Store.Documents[key];
        context.Store.Documents[key] = "{}";
        await Assert.ThrowsAsync<InvalidDataException>(() => context.Service.RefreshAsync());
        Assert.True(context.Service.RequiresRefresh);
        Assert.Throws<InvalidOperationException>(() => context.Service.Current);
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.UpdateMachineAsync(machine => machine));
        context.Store.Documents[key] = original;
        await context.Service.RefreshAsync();
        Assert.False(context.Service.RequiresRefresh);
        Assert.Equal(snapshot.Revision, context.Service.Current.Revision);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task MissingCurrentMarkerAfterOrdinarySavesMustNotRemigrate()
    {
        var context = await ServiceTestContext.CreateAsync();
        await context.Service.UpdateApplicationStateAsync(state => state with { RatingRequests = 9 });
        context.Store.Commit = null;
        context.Store.Writes.Clear();
        await Assert.ThrowsAsync<InvalidDataException>(() => context.Service.RefreshAsync());
        await Assert.ThrowsAsync<InvalidDataException>(() => context.CreateService().InitializeAsync());
        Assert.Equal(2, context.LegacyReads);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ACompetingLeaseFailsWithoutPublishingOrWriting()
    {
        var context = await ServiceTestContext.CreateAsync();
        var original = context.Service.Current;
        using (context.Store.AcquireWriteLock())
        {
            await Assert.ThrowsAsync<IOException>(() => context.Service.UpdateApplicationStateAsync(state => state with { RatingRequests = 9 }));
        }

        Assert.Equal(original.Revision, context.Service.Current.Revision);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Changes);
    }

    private static ConfigurationEdit Change(ConfigurationSnapshot baseline, ConfigurationScope scope, int version) => scope switch
    {
        ConfigurationScope.Portable => new(baseline, Portable: ServiceTestContext.RenameProfile(baseline.Configuration.Portable, "Profile " + version)),
        ConfigurationScope.Machine => new(baseline, Machine: baseline.Configuration.Machine with { ExternalEditorCommand = "Editor " + version }),
        ConfigurationScope.ApplicationState => new(baseline, State: baseline.Configuration.State with { RatingRequests = 100 + version }),
        _ => throw new ArgumentOutOfRangeException(nameof(scope)),
    };
}
