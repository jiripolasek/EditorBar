// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.ToggleEditorBarCommand)]
[UsedImplicitly]
internal sealed class ToggleEditorBarCommand : BaseCommand<ToggleEditorBarCommand>
{
    protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
    {
        await ConfigurationHost.ToggleAsync();
    }

    protected override Task InitializeCompletedAsync()
    {
        this.Command.Checked = ConfigurationHost.IsReady && ConfigurationHost.Current.Portable.General.Enabled;
        return base.InitializeCompletedAsync();
    }

    protected override void BeforeQueryStatus(EventArgs e)
    {
        base.BeforeQueryStatus(e);
        this.Command.Checked = ConfigurationHost.IsReady && ConfigurationHost.Current.Portable.General.Enabled;
    }
}
