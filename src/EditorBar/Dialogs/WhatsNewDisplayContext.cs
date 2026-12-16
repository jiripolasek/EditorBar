// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;

namespace JPSoftworks.EditorBar.Dialogs;

internal sealed class WhatsNewDisplayContext
{
    private readonly SettingsSyncMode _initialSync;

    internal WhatsNewDisplayContext(
        ApplicationState state,
        string currentVersion,
        bool isAutomatic,
        SettingsSyncMode settingsSync = SettingsSyncMode.Automatic)
    {
        this._initialSync = settingsSync;
        this.CurrentVersion = Normalize(Version.Parse(currentVersion));
        this.PreviouslySeenVersion = GetPreviousVersion(state);
        this.Audience = state.WelcomeCompleted ? WhatsNewPageAudience.Upgrade : WhatsNewPageAudience.FirstRun;

        // A manual open before startup finishes must include any pending welcome or upgrade pages.
        if (!isAutomatic && !WhatsNewPageDefinition.For(this).Any())
        {
            this.Audience = WhatsNewPageAudience.Manual;
        }
    }

    internal Version? PreviouslySeenVersion { get; }

    internal Version CurrentVersion { get; }

    internal WhatsNewPageAudience Audience { get; }

    internal bool HasPendingRelease =>
        this.Audience == WhatsNewPageAudience.FirstRun || this.PreviouslySeenVersion == null || this.CurrentVersion > this.PreviouslySeenVersion;

    internal bool SyncSettings => this._initialSync != SettingsSyncMode.Disabled;

    internal MachineConfiguration ApplySyncChoice(MachineConfiguration machine, bool syncSettings)
    {
        // Preserve a newer choice made in another Visual Studio window.
        return machine.SettingsSync == this._initialSync
            ? machine with { SettingsSync = syncSettings ? SettingsSyncMode.Enabled : SettingsSyncMode.Disabled }
            : machine;
    }

    internal ApplicationState Acknowledge(ApplicationState state)
    {
        if (!state.WelcomeCompleted && this.Audience != WhatsNewPageAudience.FirstRun)
        {
            return state;
        }

        var previous = GetPreviousVersion(state);
        return state with
        {
            WelcomeCompleted = true,
            LastAcknowledgedReleaseVersion = previous == null || this.CurrentVersion > previous
                ? this.CurrentVersion.ToString()
                : state.LastAcknowledgedReleaseVersion
        };
    }

    private static Version? GetPreviousVersion(ApplicationState state) =>
        Version.TryParse(state.LastAcknowledgedReleaseVersion, out var version) ? Normalize(version) : null;

    // Legacy markers can omit the patch number (e.g. 4.5).
    private static Version Normalize(Version version) => version.Build < 0 ? new Version(version.Major, version.Minor, 0) : version;
}
