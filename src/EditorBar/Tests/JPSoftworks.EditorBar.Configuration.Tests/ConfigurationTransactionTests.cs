// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class ConfigurationTransactionTests
{
    public static IEnumerable<object[]> Interruptions()
    {
        for (var write = 1; write <= 5; write++)
        {
            yield return [write, false];
            yield return [write, true];
        }
    }

    [Theory]
    [MemberData(nameof(Interruptions))]
    public async Task InterruptedSavesKeepTheOldHeadOrConfirmTheNewHeadAndCanBeRetried(int write, bool after)
    {
        var context = await ServiceTestContext.CreateAsync();
        var original = context.Service.Current;
        var marker = context.Store.Commit;
        var backup = context.Store.Backup;
        var edit = new ConfigurationEdit(original, State: original.Configuration.State with { RatingRequests = 99 });
        context.Store.FailAtWrite = write;
        context.Store.FailAfterWrite = after;
        var committed = write == 5 && after;
        if (committed)
        {
            var saved = await context.Service.SaveAsync(edit);
            Assert.Equal(99, saved.Configuration.State.RatingRequests);
            Assert.Single(context.Changes);
        }
        else
        {
            await Assert.ThrowsAsync<IOException>(() => context.Service.SaveAsync(edit));
            Assert.Equal(marker, context.Store.Commit);
            Assert.Equal(original.Revision, context.Service.Current.Revision);
            Assert.Empty(context.Changes);
        }

        Assert.Equal(backup, context.Store.Backup);
        context.Store.FailAtWrite = null;
        var result = await context.Service.SaveAsync(edit);
        Assert.Equal(99, result.Configuration.State.RatingRequests);
        Assert.Single(context.Changes);
        Assert.Equal(marker, context.Store.History[original.Revision]);
        var restarted = await context.CreateService().InitializeAsync();
        Assert.Equal(result.Revision, restarted.Revision);
        Assert.Equal(2, context.LegacyReads);
    }

    [Fact]
    public async Task EnableProjectsBeforeCommitAndDisableProjectsAfterCommit()
    {
        var context = await ServiceTestContext.CreateAsync(false);
        context.Store.AfterWrite = name =>
        {
            Assert.True(context.Bootstrap.Enabled);
            Assert.True(context.Store.IsLocked);
        };
        var enabled = await context.Service.UpdatePortableAsync(portable => portable with { General = portable.General with { Enabled = true } });
        Assert.True(enabled.Configuration.Portable.General.Enabled);
        Assert.True(context.Bootstrap.Enabled);
        context.Bootstrap.OnEnsure = (value, _) =>
        {
            Assert.False(value);
            var stored = ConfigurationStoreReader.Read(context.Store, context.Store.Commit!);
            Assert.False(stored.Snapshot.Configuration.Portable.General.Enabled);
            return Task.CompletedTask;
        };
        var disabled = await context.Service.UpdatePortableAsync(portable => portable with { General = portable.General with { Enabled = false } });
        Assert.False(disabled.Configuration.Portable.General.Enabled);
        Assert.False(context.Bootstrap.Enabled);
        Assert.Empty(context.Reports);
    }

    [Fact]
    public async Task AFailedPreEnableDoesNotCommitAndRestoresThePreviousProjection()
    {
        var context = await ServiceTestContext.CreateAsync(false);
        var original = context.Service.Current;
        context.Bootstrap.OnEnsure = (value, _) =>
        {
            if (value)
            {
                context.Bootstrap.Enabled = true;
                throw new IOException("Failure after setting the scalar.");
            }

            return Task.CompletedTask;
        };
        await Assert.ThrowsAsync<IOException>(() => context.Service.UpdatePortableAsync(portable =>
            portable with { General = portable.General with { Enabled = true } }));
        Assert.Equal(original.Revision, context.Service.Current.Revision);
        Assert.False(context.Bootstrap.Enabled);
        Assert.Equal(new[] { true, false }, context.Bootstrap.Calls);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task FailedPostCommitProjectionIsReportedAsPendingRepairNotAFailedSave()
    {
        var context = await ServiceTestContext.CreateAsync();
        context.Bootstrap.OnEnsure = (value, _) => value ? Task.CompletedTask : throw new IOException("Projection unavailable.");
        var saved = await context.Service.UpdatePortableAsync(portable =>
            portable with { General = portable.General with { Enabled = false } });
        Assert.False(saved.Configuration.Portable.General.Enabled);
        Assert.Same(saved, context.Service.Current);
        Assert.True(context.Bootstrap.Enabled);
        Assert.True(context.Service.BootstrapRepairRequired);
        Assert.Single(context.Reports);
        Assert.Single(context.Changes);
        context.Bootstrap.OnEnsure = null;
        context.Store.Writes.Clear();
        await context.Service.RefreshAsync();
        Assert.False(context.Service.BootstrapRepairRequired);
        Assert.False(context.Bootstrap.Enabled);
        Assert.Empty(context.Store.Writes);
        Assert.Single(context.Changes);
    }

    [Fact]
    public async Task UncertainCommitBlocksReadsAndWritesUntilValidatedRefreshWithoutDisablingPotentiallyCommittedSettings()
    {
        var context = await ServiceTestContext.CreateAsync(false);
        context.Store.AfterWrite = name =>
        {
            if (name == "replace")
            {
                context.Store.FailCommitReads = true;
            }
        };
        await Assert.ThrowsAsync<ConfigurationCommitUncertainException>(() => context.Service.UpdatePortableAsync(portable =>
            portable with { General = portable.General with { Enabled = true } }));
        Assert.True(context.Service.RequiresRefresh);
        Assert.Throws<InvalidOperationException>(() => context.Service.Current);
        Assert.True(context.Bootstrap.Enabled);
        Assert.Empty(context.Changes);
        context.Store.Writes.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.UpdateApplicationStateAsync(state => state with { RatingRequests = 9 }));
        Assert.Empty(context.Store.Writes);
        context.Store.AfterWrite = null;
        context.Store.FailCommitReads = false;
        var refreshed = await context.Service.RefreshAsync();
        Assert.True(refreshed.Configuration.Portable.General.Enabled);
        Assert.False(context.Service.RequiresRefresh);
        Assert.Single(context.Changes);
    }

    [Fact]
    public async Task UnexpectedMarkerAfterReplacementIsNotReportedAsAKnownFailure()
    {
        var context = await ServiceTestContext.CreateAsync();
        string? actualCommit = null;
        context.Store.AfterWrite = name =>
        {
            if (name == "replace")
            {
                actualCommit = context.Store.Commit;
                context.Store.Commit = "{}";
            }
        };
        await Assert.ThrowsAsync<ConfigurationCommitUncertainException>(() => context.Service.UpdateApplicationStateAsync(state =>
            state with { RatingRequests = 9 }));
        await Assert.ThrowsAsync<InvalidDataException>(() => context.Service.RefreshAsync());
        Assert.True(context.Service.RequiresRefresh);
        Assert.Empty(context.Changes);
        context.Store.Commit = actualCommit;
        context.Store.AfterWrite = null;
        Assert.Equal(9, (await context.Service.RefreshAsync()).Configuration.State.RatingRequests);
    }

    [Fact]
    public async Task CancellationBeforeCommitRetainsTheHeadAndRestoresBootstrap()
    {
        var context = await ServiceTestContext.CreateAsync(false);
        var original = context.Service.Current;
        using var cancellation = new CancellationTokenSource();
        context.Store.AfterWrite = name =>
        {
            if (name == nameof(ConfigurationScope.ApplicationState))
            {
                cancellation.Cancel();
            }
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.Service.UpdatePortableAsync(portable =>
            portable with { General = portable.General with { Enabled = true } }, cancellation.Token));
        Assert.Equal(original.Revision, context.Service.Current.Revision);
        Assert.False(context.Bootstrap.Enabled);
        Assert.Empty(context.Changes);
        Assert.Empty(context.Store.History);
    }

    [Fact]
    public async Task CancellationAfterCommitReturnsTheCommittedResult()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var cancellation = new CancellationTokenSource();
        context.Store.AfterWrite = name =>
        {
            if (name == "replace")
            {
                cancellation.Cancel();
            }
        };
        var saved = await context.Service.UpdateApplicationStateAsync(state => state with { RatingRequests = 9 }, cancellation.Token);
        Assert.True(cancellation.IsCancellationRequested);
        Assert.Equal(9, saved.Configuration.State.RatingRequests);
        Assert.Single(context.Changes);
    }

    [Fact]
    public async Task AlreadyCancelledWorkDoesNotReadOrWriteTheStore()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.Service.UpdateApplicationStateAsync(state => state, cancellation.Token));
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Bootstrap.Calls);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task AsyncMigrationActuallyRecapturesTheSourceAndRejectsDrift()
    {
        var context = await ServiceTestContext.CreateAsync();
        var store = new InMemoryMigrationStore();
        var reads = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => new ConfigurationMigrationCoordinator(store).MigrateIfNeededAsync(async _ =>
        {
            Assert.True(store.IsLocked);
            await Task.Yield();
            reads++;
            return reads == 1 ? context.Backup : PersistenceTestData.Backup();
        }, CancellationToken.None));
        Assert.Equal(2, reads);
        Assert.Null(store.Commit);
        Assert.NotNull(store.Backup);
    }
}
