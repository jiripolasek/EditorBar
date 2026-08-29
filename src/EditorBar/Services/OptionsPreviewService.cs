// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Dialogs;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Services;

internal static class OptionsPreviewService
{
    private static bool _isShowing;

    internal static async Task ShowAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (_isShowing)
        {
            return;
        }

        _isShowing = true;
        try
        {
            var service = await OptionsPreviewConfigurationFactory.CreateAsync(static exception => exception.Log());
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            new OptionsPreviewDialog(service, static exception => exception.Log()).ShowModal();
        }
        catch (Exception exception)
        {
            await exception.LogAsync();
            await VS.MessageBox.ShowErrorAsync(
                "Editor Bar options preview",
                "The v5 options preview could not be opened. See the Visual Studio Activity Log for details.");
        }
        finally
        {
            _isShowing = false;
        }
    }
}
