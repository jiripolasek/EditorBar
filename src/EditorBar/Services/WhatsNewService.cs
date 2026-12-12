// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Dialogs;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Services;

internal static class WhatsNewService
{
    private static bool _isShowing;

    internal static bool HasPendingRelease(ApplicationState state) =>
        !state.WelcomeCompleted ||
        (state.LastAcknowledgedReleaseVersion != Vsix.Version &&
        (!Version.TryParse(state.LastAcknowledgedReleaseVersion, out var previous) ||
         !Version.TryParse(Vsix.Version, out var current) || current > previous));

    internal static Task ShowAsync()
    {
        return ShowCoreAsync(false, isAutomatic: false);
    }

    internal static Task ShowIfPendingAsync(bool isFirstRun)
    {
        return ShowCoreAsync(isFirstRun, isAutomatic: true);
    }

    private static async Task ShowCoreAsync(bool isFirstRun, bool isAutomatic)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

        if (_isShowing || !ConfigurationHost.IsReady || (isAutomatic && !HasPendingRelease(ConfigurationHost.Current.State)))
        {
            return;
        }

        var openOptionsRequested = false;
        _isShowing = true;

        try
        {
            var context = new WhatsNewDisplayContext(ConfigurationHost.Current.State.LastAcknowledgedReleaseVersion, isFirstRun, isAutomatic);
            var dialog = new WhatsNewDialog(context);
            if (dialog.HasPages)
            {
                dialog.ShowModal();
                openOptionsRequested = dialog.OpenOptionsRequested;
            }

            if (dialog.HasPages || !isFirstRun)
            {
                await ConfigurationHost.Service.UpdateApplicationStateAsync(state =>
                    HasPendingRelease(state)
                        ? state with { WelcomeCompleted = true, LastAcknowledgedReleaseVersion = Vsix.Version }
                        : state);
            }
        }
        catch (Exception ex)
        {
            await ex.LogAsync();
        }
        finally
        {
            _isShowing = false;
        }

        if (openOptionsRequested)
        {
            await EditorBarOptionsService.ShowAsync();
        }
    }
}
