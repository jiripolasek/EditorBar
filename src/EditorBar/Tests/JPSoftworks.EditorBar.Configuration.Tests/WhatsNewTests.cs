// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Dialogs;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class WhatsNewTests
{
    [Theory]
    [InlineData("5.0")]
    [InlineData("5.0.0")]
    [InlineData("5.0.0.0")]
    [InlineData("5.0.1")]
    public void UpgradeFrom50ShowsBothReleasesOnce(string previous)
    {
        var state = new ApplicationState(ConfigurationSchema.ApplicationState, true, previous, 0, false);
        var automatic = new WhatsNewDisplayContext(state, "5.2.1", isAutomatic: true);
        var manual = new WhatsNewDisplayContext(state, "5.2.1", isAutomatic: false);

        Assert.Equal(
            [WhatsNewPage.Outline, WhatsNewPage.Languages, WhatsNewPage.Git, WhatsNewPage.CustomLabels],
            WhatsNewPageDefinition.For(automatic));
        Assert.Equal(WhatsNewPageDefinition.For(automatic), WhatsNewPageDefinition.For(manual));

        var seen = automatic.Acknowledge(state);
        Assert.Equal("5.2.1", seen.LastAcknowledgedReleaseVersion);
        Assert.Empty(WhatsNewPageDefinition.For(new WhatsNewDisplayContext(seen, "5.2.1", isAutomatic: true)));
    }

    [Theory]
    [InlineData("5.1")]
    [InlineData("5.1.0")]
    [InlineData("5.1.0.0")]
    [InlineData("5.2.0")]
    [InlineData("5.2.0.0")]
    public void UpgradeShowsOutlineAndLanguagesOnce(string previous)
    {
        var state = new ApplicationState(ConfigurationSchema.ApplicationState, true, previous, 0, false);
        var automatic = new WhatsNewDisplayContext(state, "5.2.1", isAutomatic: true);
        var manual = new WhatsNewDisplayContext(state, "5.2.1", isAutomatic: false);

        Assert.True(automatic.HasPendingRelease);
        Assert.Equal([WhatsNewPage.Outline, WhatsNewPage.Languages], WhatsNewPageDefinition.For(automatic));
        Assert.Equal(WhatsNewPageDefinition.For(automatic), WhatsNewPageDefinition.For(manual));

        var seen = manual.Acknowledge(state);
        Assert.Equal("5.2.1", seen.LastAcknowledgedReleaseVersion);
        var next = new WhatsNewDisplayContext(seen, "5.2.1", isAutomatic: true);
        Assert.False(next.HasPendingRelease);
        Assert.Empty(WhatsNewPageDefinition.For(next));
        Assert.Empty(WhatsNewPageDefinition.For(new WhatsNewDisplayContext(seen, "5.2.2", isAutomatic: true)));
    }

    [Fact]
    public void WelcomeIntroducesBreadcrumbsBeforeTheOutline()
    {
        var context = CreateContext(null, welcomeCompleted: false, current: "5.2.1");

        Assert.Equal(
            [WhatsNewPage.Breadcrumbs, WhatsNewPage.Outline, WhatsNewPage.Languages, WhatsNewPage.Layouts, WhatsNewPage.Customization],
            WhatsNewPageDefinition.For(context));
    }

    [Fact]
    public void ReopeningWhatsNewLeadsWithTheOutlineAndKeepsSyncLast()
    {
        var context = CreateContext("5.2.1", isAutomatic: false, current: "5.2.1");

        Assert.Equal(WhatsNewPageAudience.Manual, context.Audience);
        Assert.Equal(
            [
                WhatsNewPage.Outline, WhatsNewPage.Languages, WhatsNewPage.Git, WhatsNewPage.CustomLabels,
                WhatsNewPage.Layouts, WhatsNewPage.Customization, WhatsNewPage.Sync
            ],
            WhatsNewPageDefinition.For(context));
    }

    [Fact]
    public void FirstRunStartsWithNavigationAndSkipsOlderReleaseNotes()
    {
        var context = CreateContext(null, welcomeCompleted: false);

        Assert.True(context.HasPendingRelease);
        Assert.Equal(WhatsNewPageAudience.FirstRun, context.Audience);
        Assert.Equal(
            [WhatsNewPage.Breadcrumbs, WhatsNewPage.Layouts, WhatsNewPage.Customization],
            WhatsNewPageDefinition.For(context));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("3.0.0")]
    [InlineData("4.4.9")]
    public void OlderInstallationsCatchUpOnMissedHighlights(string? previous)
    {
        var context = CreateContext(previous);

        Assert.True(context.HasPendingRelease);
        Assert.Equal(WhatsNewPageAudience.Upgrade, context.Audience);
        Assert.Equal(
            [WhatsNewPage.CompactPosition, WhatsNewPage.SearchResults, WhatsNewPage.Layouts, WhatsNewPage.Customization, WhatsNewPage.Sync],
            WhatsNewPageDefinition.For(context));
    }

    [Theory]
    [InlineData("4.5")]
    [InlineData("4.5.0")]
    [InlineData("4.5.0.0")]
    [InlineData("4.5.1")]
    public void UpgradesFrom45SeeOnlyVersionFivePages(string previous)
    {
        var context = CreateContext(previous);

        Assert.True(context.HasPendingRelease);
        Assert.Equal([WhatsNewPage.Layouts, WhatsNewPage.Customization, WhatsNewPage.Sync], WhatsNewPageDefinition.For(context));
    }

    [Theory]
    [InlineData("5.0")]
    [InlineData("5.0.0")]
    [InlineData("5.0.0.0")]
    [InlineData("5.1.0")]
    public void AcknowledgedReleasesAndDowngradesDoNotReopen(string previous)
    {
        var context = CreateContext(previous);

        Assert.False(context.HasPendingRelease);
        Assert.Empty(WhatsNewPageDefinition.For(context));
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(true, "4.4.0")]
    [InlineData(true, "4.5.0")]
    public void ManualOpenBeforeStartupShowsPendingPagesOnce(bool welcomeCompleted, string? previous)
    {
        var state = new ApplicationState(ConfigurationSchema.ApplicationState, welcomeCompleted, previous, 0, false);
        var manual = new WhatsNewDisplayContext(state, "5.0.0", isAutomatic: false);
        var automatic = new WhatsNewDisplayContext(state, "5.0.0", isAutomatic: true);

        Assert.Equal(automatic.Audience, manual.Audience);
        Assert.NotEmpty(WhatsNewPageDefinition.For(manual));
        Assert.Equal(WhatsNewPageDefinition.For(automatic), WhatsNewPageDefinition.For(manual));

        var dismissed = manual.Acknowledge(state with { RatingRequests = 1 });
        Assert.True(dismissed.WelcomeCompleted);
        Assert.Equal("5.0.0", dismissed.LastAcknowledgedReleaseVersion);
        Assert.Equal(1, dismissed.RatingRequests);
        Assert.False(new WhatsNewDisplayContext(dismissed, "5.0.0", isAutomatic: true).HasPendingRelease);
    }

    [Theory]
    [InlineData("5.0.0", "5.0.0")]
    [InlineData("5.1.0", "5.0.0")]
    [InlineData("5.0.0", "5.0.1")]
    public void ManualOpenWithNoPendingPagesShowsTheCurrentTour(string previous, string current)
    {
        var context = CreateContext(previous, isAutomatic: false, current: current);

        Assert.Equal(WhatsNewPageAudience.Manual, context.Audience);
        Assert.Equal([WhatsNewPage.Layouts, WhatsNewPage.Customization, WhatsNewPage.Sync], WhatsNewPageDefinition.For(context));
    }

    [Fact]
    public void TheUpgradeOffersSyncAndTheManualTourRespectsThisDevicesChoice()
    {
        var upgrade = CreateContext("4.5.0");
        var machine = ConfigurationDefaults.CreateMachine();
        Assert.True(upgrade.SyncSettings);
        var disabled = upgrade.ApplySyncChoice(machine, false);
        Assert.Equal(machine with { SettingsSync = SettingsSyncMode.Disabled }, disabled);

        var state = new ApplicationState(ConfigurationSchema.ApplicationState, true, "5.0.0", 0, false);
        var manual = new WhatsNewDisplayContext(state, "5.0.0", false, disabled.SettingsSync);
        Assert.False(manual.SyncSettings);
        Assert.Equal(disabled, manual.ApplySyncChoice(disabled, false));
        Assert.Equal(SettingsSyncMode.Enabled, manual.ApplySyncChoice(disabled, true).SettingsSync);
    }

    [Fact]
    public void FinishingTheTourPreservesNewerMachinePreferences()
    {
        var context = CreateContext("4.5.0");
        var machine = ConfigurationDefaults.CreateMachine() with { DebugMode = true };
        Assert.Equal(machine with { SettingsSync = SettingsSyncMode.Enabled }, context.ApplySyncChoice(machine, true));
        var disabledElsewhere = machine with { SettingsSync = SettingsSyncMode.Disabled };
        Assert.Equal(disabledElsewhere, context.ApplySyncChoice(disabledElsewhere, true));
    }

    [Fact]
    public void DismissingTheTourPreservesANewerAcknowledgmentFromAnotherInstance()
    {
        var context = CreateContext("4.5.0");
        var state = new ApplicationState(ConfigurationSchema.ApplicationState, true, "5.1.0", 0, false);

        Assert.Equal(state, context.Acknowledge(state));
    }

    [Fact]
    public void PatchWithoutHighlightsHasNoPagesToDisplay()
    {
        var context = CreateContext("5.0.0", current: "5.0.1");

        Assert.True(context.HasPendingRelease);
        Assert.Empty(WhatsNewPageDefinition.For(context));
    }

    private static WhatsNewDisplayContext CreateContext(
        string? previous,
        bool welcomeCompleted = true,
        bool isAutomatic = true,
        string current = "5.0.0") =>
        new(new ApplicationState(ConfigurationSchema.ApplicationState, welcomeCompleted, previous, 0, false), current, isAutomatic);
}
