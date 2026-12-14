// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Controls;
using JPSoftworks.EditorBar.Services;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.TextManager.Interop;

namespace JPSoftworks.EditorBar.Commands;

internal abstract class BaseFocusBreadcrumbCommand<T> : BaseCommand<T>
    where T : class, new()
{
    protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
    {
        // Always switch to the main thread when dealing with Visual Studio services
        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();

        // 1) Get the active document view
        var docView = await VS.Documents.GetActiveDocumentViewAsync();

        // 2) Retrieve the IWpfTextViewHost from IVsUserData
        var vsTextView = docView?.TextView?.Properties!.GetProperty<IVsTextView>(typeof(IVsTextView));
        if (vsTextView == null)
        {
            return;
        }

        // get host
        var componentModel = await this.Package.GetServiceAsync(typeof(SComponentModel)) as IComponentModel;
        if (componentModel == null)
        {
            return;
        }

        var vsEditorAdaptersFactoryService = componentModel.GetService<IVsEditorAdaptersFactoryService>();
        var wpfTextViewHost = vsEditorAdaptersFactoryService.GetWpfTextViewHost(vsTextView);

        if (wpfTextViewHost?.TextView.Properties.TryGetProperty(
                typeof(EditorBarViewSession), out EditorBarViewSession session) == true)
        {
            foreach (var control in session.Controls.Where(control => control.IsVisible))
            {
                if (this.ExecuteCore(control))
                {
                    break;
                }
            }
        }
    }

    protected abstract bool ExecuteCore(EditorBarControl control);
}
