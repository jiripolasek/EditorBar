// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;

namespace JPSoftworks.EditorBar.Dialogs;

internal sealed class WhatsNewDisplayContext
{
    internal WhatsNewDisplayContext(ApplicationState state, string currentVersion, bool isAutomatic)
    {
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
