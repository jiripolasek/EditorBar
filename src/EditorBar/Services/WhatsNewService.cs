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
        new WhatsNewDisplayContext(state, Vsix.Version, isAutomatic: true).HasPendingRelease;

    internal static Task ShowAsync()
    {
        return ShowCoreAsync(isAutomatic: false);
    }

    internal static Task ShowIfPendingAsync()
    {
        return ShowCoreAsync(isAutomatic: true);
    }

    private static async Task ShowCoreAsync(bool isAutomatic)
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
            var context = new WhatsNewDisplayContext(ConfigurationHost.Current.State, Vsix.Version, isAutomatic);
            var dialog = new WhatsNewDialog(context);
            if (dialog.HasPages)
            {
                dialog.ShowModal();
                openOptionsRequested = dialog.OpenOptionsRequested;
            }

            if (context.HasPendingRelease && (dialog.HasPages || context.Audience != WhatsNewPageAudience.FirstRun))
            {
                await ConfigurationHost.Service.UpdateApplicationStateAsync(context.Acknowledge);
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
