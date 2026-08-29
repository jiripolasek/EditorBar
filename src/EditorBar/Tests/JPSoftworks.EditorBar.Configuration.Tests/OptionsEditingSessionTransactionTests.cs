// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class OptionsEditingSessionTransactionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConflictingApplyRetainsEveryDraftAndDoesNotPartiallySave(bool machineConflict)
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = CreateEditedSession(context);
        var baseline = session.Baseline;
        var draft = session.Draft;
        var otherService = context.CreateService();
        await otherService.InitializeAsync();
        var latest = machineConflict
            ? await otherService.UpdateMachineAsync(machine => machine with { ExternalEditorCommand = "external.exe" })
            : await otherService.UpdatePortableAsync(portable => ServiceTestContext.RenameProfile(portable, "External"));
        context.Store.Writes.Clear();
        var failure = await Assert.ThrowsAsync<ConfigurationConflictException>(() => session.ApplyAsync());
        Assert.Equal(machineConflict ? ConfigurationScope.Machine : ConfigurationScope.Portable, failure.Scope);
        Assert.Same(baseline, session.Baseline);
        Assert.Same(draft, session.Draft);
        Assert.True(session.IsPortableDirty);
        Assert.True(session.IsMachineDirty);
        Assert.False(session.IsBusy);
        Assert.Empty(context.Store.Writes);
        Assert.Equal(latest.Revision, context.Service.Current.Revision);
        Assert.Equal(ConfigurationJsonSerializer.SerializePortable(latest.Configuration.Portable), ConfigurationJsonSerializer.SerializePortable(context.Service.Current.Configuration.Portable));
        Assert.Equal(latest.Configuration.Machine, context.Service.Current.Configuration.Machine);

        // Merely checking storage must not rebase this stale proposal into an unconditional overwrite.
        await session.RefreshAsync();
        Assert.Same(baseline, session.Baseline);
        Assert.Same(draft, session.Draft);
        await Assert.ThrowsAsync<ConfigurationConflictException>(() => session.ApplyAsync());
        Assert.Empty(context.Store.Writes);

        var reloaded = await session.ReloadAndDiscardChangesAsync();
        Assert.Equal(latest.Revision, reloaded.Revision);
        Assert.Same(reloaded, session.Baseline);
        Assert.False(session.IsDirty);
        Assert.Empty(session.ValidationErrors);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RevertingAConflictingDocumentAllowsOtherEditsWithoutOverwritingIt()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = CreateEditedSession(context);
        await context.Service.UpdatePortableAsync(portable => ServiceTestContext.RenameProfile(portable, "External"));
        await Assert.ThrowsAsync<ConfigurationConflictException>(() => session.ApplyAsync());
        session.UpdateDraft(draft => draft with { Portable = session.Baseline.Configuration.Portable });
        Assert.False(session.IsPortableDirty);
        Assert.True(session.IsMachineDirty);
        var saved = await session.ApplyAsync();
        Assert.Equal("External", saved.Configuration.Portable.Profiles[0].Name);
        Assert.True(saved.Configuration.Machine.DebugMode);
        Assert.False(session.IsDirty);
    }

    [Fact]
    public async Task IdenticalExternallyCommittedProposalIsAcceptedWithoutAnotherCommit()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = CreateEditedSession(context);
        var latest = await context.Service.SaveAsync(new ConfigurationEdit(session.Baseline, session.Draft.Portable, session.Draft.Machine));
        context.Store.Writes.Clear();
        context.Changes.Clear();
        var saved = await session.ApplyAsync();
        Assert.Equal(latest.Revision, saved.Revision);
        Assert.Same(saved, session.Baseline);
        Assert.False(session.IsDirty);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Changes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedRefreshOrReloadRetainsInvalidWorkUntilExplicitSuccessfulDiscard(bool discardChanges)
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = CreateEditedSession(context);
        session.UpdateDraft(draft => draft with { Portable = ServiceTestContext.RenameProfile(draft.Portable, string.Empty) });
        var baseline = session.Baseline;
        var draft = session.Draft;
        var errors = session.ValidationErrors;
        context.Store.FailCommitReads = true;
        await Assert.ThrowsAsync<IOException>(() => discardChanges ? session.ReloadAndDiscardChangesAsync() : session.RefreshAsync());
        Assert.Same(baseline, session.Baseline);
        Assert.Same(draft, session.Draft);
        Assert.Equal(errors, session.ValidationErrors);
        Assert.True(session.IsDirty);
        Assert.False(session.IsBusy);
        Assert.False(session.CanApply);
        Assert.True(context.Service.RequiresRefresh);
        context.Store.FailCommitReads = false;
        await session.RefreshAsync();
        Assert.False(context.Service.RequiresRefresh);
        Assert.Same(draft, session.Draft);
        Assert.Equal(errors, session.ValidationErrors);
        Assert.Same(baseline, session.Baseline);
        await session.ReloadAndDiscardChangesAsync();
        Assert.False(session.IsDirty);
        Assert.Empty(session.ValidationErrors);
        Assert.Empty(context.Store.Writes);
    }

    [Theory]
    [MemberData(nameof(ConfigurationTransactionTests.Interruptions), MemberType = typeof(ConfigurationTransactionTests))]
    public async Task InterruptedApplyRetainsTheDraftUnlessTheCommitWasConfirmed(int write, bool after)
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = CreateEditedSession(context);
        var baseline = session.Baseline;
        var draft = session.Draft;
        var marker = context.Store.Commit;
        context.Store.FailAtWrite = write;
        context.Store.FailAfterWrite = after;
        if (write == 5 && after)
        {
            var committed = await session.ApplyAsync();
            Assert.Same(committed, session.Baseline);
            Assert.False(session.IsDirty);
        }
        else
        {
            await Assert.ThrowsAsync<IOException>(() => session.ApplyAsync());
            Assert.Same(baseline, session.Baseline);
            Assert.Same(draft, session.Draft);
            Assert.True(session.CanApply);
            Assert.Equal(marker, context.Store.Commit);
            Assert.Empty(context.Changes);
        }

        Assert.False(session.IsBusy);
        context.Store.FailAtWrite = null;
        var saved = await session.ApplyAsync();
        Assert.Equal("Edited", saved.Configuration.Portable.Profiles[0].Name);
        Assert.True(saved.Configuration.Machine.DebugMode);
        Assert.Equal(baseline.Configuration.State, saved.Configuration.State);
        Assert.False(session.IsDirty);
        Assert.Equal(marker, context.Store.History[baseline.Revision]);
        Assert.Single(context.Changes);
    }

    [Fact]
    public async Task UncertainApplyCanBeReconciledWithoutDiscardingTheDraftOrSavingTwice()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = CreateEditedSession(context);
        var baseline = session.Baseline;
        var draft = session.Draft;
        context.Store.AfterWrite = name =>
        {
            if (name == "replace")
            {
                context.Store.FailCommitReads = true;
            }
        };
        await Assert.ThrowsAsync<ConfigurationCommitUncertainException>(() => session.ApplyAsync());
        Assert.Same(baseline, session.Baseline);
        Assert.Same(draft, session.Draft);
        Assert.False(session.IsBusy);
        Assert.True(session.IsDirty);
        Assert.False(session.CanApply);
        Assert.True(context.Service.RequiresRefresh);
        context.Store.Writes.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ApplyAsync());
        await Assert.ThrowsAsync<IOException>(() => session.RefreshAsync());
        Assert.Same(draft, session.Draft);
        Assert.Empty(context.Store.Writes);
        context.Store.AfterWrite = null;
        context.Store.FailCommitReads = false;
        var latest = await session.RefreshAsync();
        Assert.Equal("Edited", latest.Configuration.Portable.Profiles[0].Name);
        Assert.True(latest.Configuration.Machine.DebugMode);
        Assert.Same(baseline, session.Baseline);
        Assert.Same(draft, session.Draft);
        Assert.True(session.CanApply);
        var saved = await session.ApplyAsync();
        Assert.Equal(latest.Revision, saved.Revision);
        Assert.Same(saved, session.Baseline);
        Assert.False(session.IsDirty);
        Assert.Empty(context.Store.Writes);
        Assert.Single(context.Changes);
    }

    [Theory]
    [InlineData("apply")]
    [InlineData("refresh")]
    [InlineData("discard")]
    public async Task AnInFlightOperationRejectsEditsCancelAndDuplicateApply(string operation)
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = CreateEditedSession(context);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Bootstrap.OnEnsure = async (_, cancellationToken) =>
        {
            entered.TrySetResult(true);
            await release.Task.WaitAsync(cancellationToken);
        };
        var pending = operation switch
        {
            "apply" => session.ApplyAsync(),
            "refresh" => session.RefreshAsync(),
            _ => session.ReloadAndDiscardChangesAsync(),
        };
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(session.IsBusy);
            Assert.False(session.CanApply);
            Assert.Throws<InvalidOperationException>(() => session.UpdateDraft(draft => draft));
            Assert.Throws<InvalidOperationException>(() => session.Cancel());
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.ApplyAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.RefreshAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.ReloadAndDiscardChangesAsync());
            Assert.True(session.IsBusy);
        }
        finally
        {
            release.TrySetResult(true);
            await pending;
        }

        Assert.False(session.IsBusy);
        Assert.Equal(operation == "refresh", session.IsDirty);
        Assert.Equal(operation == "apply", context.Service.Current.Configuration.Machine.DebugMode);
    }

    [Theory]
    [InlineData("apply")]
    [InlineData("refresh")]
    [InlineData("discard")]
    public async Task AlreadyCancelledOperationsDoNotReadWriteOrDiscard(string operation)
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = CreateEditedSession(context);
        var draft = session.Draft;
        var notifications = 0;
        session.Changed += (_, _) => notifications++;
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation switch
        {
            "apply" => session.ApplyAsync(cancellation.Token),
            "refresh" => session.RefreshAsync(cancellation.Token),
            _ => session.ReloadAndDiscardChangesAsync(cancellation.Token),
        });
        Assert.Same(draft, session.Draft);
        Assert.True(session.IsDirty);
        Assert.False(session.IsBusy);
        Assert.Equal(0, notifications);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Bootstrap.Calls);
        Assert.Empty(context.Changes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationOnlyDiscardsTheOperationBeforeCommitNotAfterCommit(bool afterCommit)
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = CreateEditedSession(context);
        var baseline = session.Baseline;
        var draft = session.Draft;
        using var cancellation = new CancellationTokenSource();
        context.Store.AfterWrite = name =>
        {
            if (name == (afterCommit ? "replace" : "ApplicationState"))
            {
                cancellation.Cancel();
            }
        };
        if (afterCommit)
        {
            var saved = await session.ApplyAsync(cancellation.Token);
            Assert.Same(saved, session.Baseline);
            Assert.True(saved.Configuration.Machine.DebugMode);
            Assert.False(session.IsDirty);
            Assert.Single(context.Changes);
        }
        else
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ApplyAsync(cancellation.Token));
            Assert.Same(baseline, session.Baseline);
            Assert.Same(draft, session.Draft);
            Assert.True(session.CanApply);
            Assert.Equal(baseline.Revision, context.Service.Current.Revision);
            Assert.Empty(context.Changes);
            context.Store.AfterWrite = null;
            Assert.True((await session.ApplyAsync()).Configuration.Machine.DebugMode);
        }

        Assert.True(cancellation.IsCancellationRequested);
        Assert.False(session.IsBusy);
    }

    [Fact]
    public async Task PostCommitBootstrapRepairFailureStillCompletesTheApply()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        context.Bootstrap.OnEnsure = (enabled, _) => enabled ? Task.CompletedTask : throw new IOException("Projection unavailable.");
        session.UpdateDraft(draft => draft with { Portable = draft.Portable with { General = draft.Portable.General with { Enabled = false } } });
        var saved = await session.ApplyAsync();
        Assert.False(saved.Configuration.Portable.General.Enabled);
        Assert.Same(saved, session.Baseline);
        Assert.False(session.IsDirty);
        Assert.False(session.IsBusy);
        Assert.True(context.Service.BootstrapRepairRequired);
        Assert.Single(context.Reports);
        Assert.Single(context.Changes);
    }

    private static OptionsEditingSession CreateEditedSession(ServiceTestContext context)
    {
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        session.UpdateDraft(draft => draft with
        {
            Portable = ServiceTestContext.RenameProfile(draft.Portable, "Edited"),
            Machine = draft.Machine with { DebugMode = true },
        });
        return session;
    }
}
