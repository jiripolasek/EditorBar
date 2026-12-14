// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class OptionsEditingSessionTests
{
    [Fact]
    public async Task OpeningCapturesOneBaselineWithoutWritingOrExposingEditableLifecycleState()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        Assert.Same(context.Service.Current, session.Baseline);
        Assert.Same(session.Baseline.Configuration.Portable, session.Draft.Portable);
        Assert.Same(session.Baseline.Configuration.Machine, session.Draft.Machine);
        Assert.Equal(new[] { "Machine", "Portable" }, typeof(ConfigurationDraft).GetProperties().Select(property => property.Name).Order());
        Assert.False(session.IsDirty);
        Assert.False(session.IsBusy);
        Assert.False(session.CanApply);
        Assert.Empty(session.ValidationErrors);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Bootstrap.Calls);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task OpeningRequiresAnInitializedReadableService()
    {
        var context = await ServiceTestContext.CreateAsync();
        Assert.Throws<InvalidOperationException>(() => new OptionsEditingSession(context.CreateService(), context.Reports.Enqueue));
        context.Store.FailCommitReads = true;
        await Assert.ThrowsAsync<IOException>(() => context.Service.RefreshAsync());
        Assert.Throws<InvalidOperationException>(() => new OptionsEditingSession(context.Service, context.Reports.Enqueue));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task PagesEditTheSameDraftWithoutPublishingOrSavingOnNavigation()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        var baseline = session.Baseline;
        session.UpdateDraft(draft => draft with { Portable = draft.Portable with { General = draft.Portable.General with { DisplayInBlame = true } } });
        session.UpdateDraft(draft => draft with { Machine = draft.Machine with { ExternalEditorCommand = "my-editor.exe" } });
        session.UpdateDraft(draft => draft with { Portable = ServiceTestContext.RenameProfile(draft.Portable, "My profile") });
        Assert.True(session.Draft.Portable.General.DisplayInBlame);
        Assert.Equal("My profile", session.Draft.Portable.Profiles[0].Name);
        Assert.Equal("my-editor.exe", session.Draft.Machine.ExternalEditorCommand);
        Assert.True(session.IsPortableDirty);
        Assert.True(session.IsMachineDirty);
        Assert.True(session.CanApply);
        Assert.Same(baseline, session.Baseline);
        Assert.Same(baseline, context.Service.Current);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Bootstrap.Calls);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task DirtinessUsesDocumentContentAndClearsWhenEditsAreReverted()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        session.UpdateDraft(draft => draft with { Portable = ServiceTestContext.RenameProfile(draft.Portable, "Edited") });
        Assert.True(session.IsPortableDirty);
        Assert.False(session.IsMachineDirty);
        var configuration = session.Baseline.Configuration;
        var clone = new ConfigurationDraft(
            ConfigurationJsonSerializer.DeserializePortable(ConfigurationJsonSerializer.SerializePortable(configuration.Portable)),
            ConfigurationJsonSerializer.DeserializeMachine(ConfigurationJsonSerializer.SerializeMachine(configuration.Machine)));
        Assert.NotSame(configuration.Portable.Profiles[0].Appearance.DarkColors, clone.Portable.Profiles[0].Appearance.DarkColors);
        session.UpdateDraft(_ => clone);
        Assert.Same(clone, session.Draft);
        Assert.False(session.IsDirty);
        Assert.False(session.CanApply);
        await session.ApplyAsync();
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task ApplyCommitsAllPagesOnceAndKeepsNewerLifecycleState()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        session.UpdateDraft(draft => draft with { Portable = ServiceTestContext.RenameProfile(draft.Portable, "Edited") });
        session.UpdateDraft(draft => draft with { Machine = draft.Machine with { DebugMode = true } });
        var latest = await context.Service.UpdateApplicationStateAsync(state => state with
        {
            WelcomeCompleted = false,
            LastAcknowledgedReleaseVersion = "5.0.0",
            RatingRequests = 99,
            LastUsedMemberTreeSearchResultViewIsList = true,
        });
        context.Store.Writes.Clear();
        context.Changes.Clear();
        var saved = await session.ApplyAsync();
        Assert.Equal("Edited", saved.Configuration.Portable.Profiles[0].Name);
        Assert.True(saved.Configuration.Machine.DebugMode);
        Assert.Equal(latest.Configuration.State, saved.Configuration.State);
        Assert.Equal(new[] { "Portable", "Machine", "ApplicationState", "history", "replace" }, context.Store.Writes);
        Assert.Single(context.Changes);
        Assert.Same(saved, session.Baseline);
        Assert.Same(saved.Configuration.Portable, session.Draft.Portable);
        Assert.Same(saved.Configuration.Machine, session.Draft.Machine);
        Assert.False(session.IsDirty);
        Assert.False(session.IsBusy);
        Assert.False(session.CanApply);
        context.Store.Writes.Clear();
        context.Changes.Clear();
        Assert.Equal(saved.Revision, (await session.ApplyAsync()).Revision);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task ApplyAdoptsAnExternallyChangedUntouchedDocument()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        session.UpdateDraft(draft => draft with { Portable = ServiceTestContext.RenameProfile(draft.Portable, "Edited") });
        var otherService = context.CreateService();
        await otherService.InitializeAsync();
        var external = await otherService.UpdateMachineAsync(machine => machine with { ExternalEditorCommand = "external.exe" });
        var saved = await session.ApplyAsync();
        Assert.Equal(external.Configuration.Machine, saved.Configuration.Machine);
        Assert.Equal("external.exe", session.Draft.Machine.ExternalEditorCommand);
        Assert.Equal("Edited", session.Draft.Portable.Profiles[0].Name);
        Assert.False(session.IsDirty);
    }

    [Fact]
    public async Task ARepeatedCleanApplyRefreshesWithoutRevertingExternalPreferences()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        var latest = await context.Service.UpdatePortableAsync(portable => ServiceTestContext.RenameProfile(portable, "External"));
        context.Store.Writes.Clear();
        context.Changes.Clear();
        var saved = await session.ApplyAsync();
        Assert.Equal(latest.Revision, saved.Revision);
        Assert.Equal("External", session.Draft.Portable.Profiles[0].Name);
        Assert.False(session.IsDirty);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Changes);
    }

    [Fact]
    public async Task CancelDiscardsAllPagesWithoutRollingBackExternalChanges()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        var baseline = session.Baseline;
        session.UpdateDraft(draft => draft with
        {
            Portable = ServiceTestContext.RenameProfile(draft.Portable, string.Empty),
            Machine = draft.Machine with { DebugMode = true },
        });
        var latest = await context.Service.UpdatePortableAsync(portable => ServiceTestContext.RenameProfile(portable, "External"));
        context.Store.Writes.Clear();
        context.Bootstrap.Calls.Clear();
        context.Changes.Clear();
        session.Cancel();
        Assert.Same(baseline, session.Baseline);
        Assert.Same(baseline.Configuration.Portable, session.Draft.Portable);
        Assert.Same(baseline.Configuration.Machine, session.Draft.Machine);
        Assert.False(session.IsDirty);
        Assert.Empty(session.ValidationErrors);
        Assert.Same(latest, context.Service.Current);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Bootstrap.Calls);
        Assert.Empty(context.Changes);
        var reopened = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        Assert.Equal("External", reopened.Draft.Portable.Profiles[0].Name);
    }

    [Fact]
    public async Task CancelAfterApplyDiscardsOnlySubsequentEdits()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        session.UpdateDraft(draft => draft with { Portable = ServiceTestContext.RenameProfile(draft.Portable, "Applied") });
        var applied = await session.ApplyAsync();
        session.UpdateDraft(draft => draft with
        {
            Portable = ServiceTestContext.RenameProfile(draft.Portable, "Cancelled"),
            Machine = draft.Machine with { DebugMode = true },
        });
        context.Store.Writes.Clear();
        session.Cancel();
        Assert.Same(applied, session.Baseline);
        Assert.Equal("Applied", session.Draft.Portable.Profiles[0].Name);
        Assert.False(session.Draft.Machine.DebugMode);
        Assert.False(session.IsDirty);
        Assert.Same(applied, context.Service.Current);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task InvalidDraftAggregatesErrorsAcrossPagesAndCannotPartiallyApply()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        session.UpdateDraft(draft => draft with
        {
            Portable = ServiceTestContext.RenameProfile(draft.Portable, string.Empty) with
            {
                Rules = [new ProfileRule("rule", ProfileMatchKind.FileExtension, string.Empty, "missing")],
            },
            Machine = draft.Machine with { TerminalProfile = (TerminalProfile)999 },
        });
        var invalidDraft = session.Draft;
        Assert.Equal(4, session.ValidationErrors.Length);
        Assert.Contains(session.ValidationErrors, error => error.Scope == ConfigurationScope.Portable && error.Path == "Profiles[0].Name");
        Assert.Contains(session.ValidationErrors, error => error.Scope == ConfigurationScope.Portable && error.Path == "Rules[0].Pattern");
        Assert.Contains(session.ValidationErrors, error => error.Scope == ConfigurationScope.Portable && error.Path == "Rules[0].ProfileId");
        Assert.Contains(session.ValidationErrors, error => error.Scope == ConfigurationScope.Machine && error.Path == "TerminalProfile");
        Assert.True(session.IsDirty);
        Assert.False(session.CanApply);
        var failure = await Assert.ThrowsAsync<ConfigurationValidationException>(() => session.ApplyAsync());
        Assert.Equal(session.ValidationErrors, failure.Errors);
        Assert.Same(invalidDraft, session.Draft);
        Assert.False(session.IsBusy);
        Assert.Empty(context.Store.Writes);
        Assert.Empty(context.Bootstrap.Calls);
        Assert.Empty(context.Changes);
        session.UpdateDraft(draft => draft with
        {
            Portable = ServiceTestContext.RenameProfile(draft.Portable, "Fixed") with { Rules = [] },
            Machine = draft.Machine with { TerminalProfile = TerminalProfile.WindowsTerminal },
        });
        Assert.Empty(session.ValidationErrors);
        Assert.True(session.CanApply);
        Assert.True(session.IsPortableDirty);
        Assert.False(session.IsMachineDirty);
        Assert.Equal("Fixed", (await session.ApplyAsync()).Configuration.Portable.Profiles[0].Name);
    }

    [Fact]
    public async Task FailingOrReentrantMutatorsDoNotLeavePartialChangesOrAStrandedSession()
    {
        var context = await ServiceTestContext.CreateAsync();
        var session = new OptionsEditingSession(context.Service, context.Reports.Enqueue);
        var original = session.Draft;
        Assert.Throws<ArgumentNullException>(() => session.UpdateDraft(null!));
        Assert.Throws<InvalidOperationException>(() => session.UpdateDraft(_ => null!));
        Assert.Throws<InvalidOperationException>(() => session.UpdateDraft(draft =>
        {
            session.UpdateDraft(inner => inner);
            return draft;
        }));
        Assert.Same(original, session.Draft);
        Assert.False(session.IsBusy);
        Assert.False(session.IsDirty);
        session.UpdateDraft(draft => draft with { Machine = draft.Machine with { DebugMode = true } });
        Assert.True((await session.ApplyAsync()).Configuration.Machine.DebugMode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SubscriberAndDiagnosticFailuresCannotTurnCommittedApplyIntoFailure(bool diagnosticThrows)
    {
        var context = await ServiceTestContext.CreateAsync();
        var reports = 0;
        var notifications = 0;
        var session = new OptionsEditingSession(context.Service, _ =>
        {
            reports++;
            if (diagnosticThrows)
            {
                throw new InvalidOperationException("Diagnostic failure.");
            }
        });
        session.Changed += (_, _) => throw new InvalidOperationException("Subscriber failure.");
        session.Changed += (_, _) => notifications++;
        session.UpdateDraft(draft => draft with { Machine = draft.Machine with { DebugMode = true } });
        var saved = await session.ApplyAsync();
        Assert.True(saved.Configuration.Machine.DebugMode);
        Assert.Same(saved, session.Baseline);
        Assert.False(session.IsDirty);
        Assert.False(session.IsBusy);
        Assert.Equal(3, notifications);
        Assert.Equal(3, reports);
        Assert.Single(context.Changes);
    }
}
