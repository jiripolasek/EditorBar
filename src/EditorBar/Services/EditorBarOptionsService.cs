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

internal static class EditorBarOptionsService
{
    private static bool _isShowing;

    internal static async Task ShowAsync(bool preview = false)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (_isShowing)
        {
            return;
        }

        _isShowing = true;
        try
        {
            var service = preview
                ? await OptionsPreviewConfigurationFactory.CreateAsync(static exception => exception.Log())
                : await ConfigurationHost.GetRefreshedServiceAsync();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            new EditorBarOptionsDialog(service, ConfigurationHost.ReportFailure, preview).ShowModal();
        }
        catch (Exception exception)
        {
            await exception.LogAsync();
            await VS.MessageBox.ShowErrorAsync(
                "Editor Bar Settings",
                "Settings could not be opened. Existing settings have been retained. Check the Activity Log and retry.");
        }
        finally
        {
            _isShowing = false;
        }
    }
}
