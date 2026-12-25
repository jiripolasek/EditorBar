// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarSettings_PositionStatusBarCommand)]
[UsedImplicitly]
internal sealed class SettingsSetPositionStatusBarCommand
    : BaseMenuContextCommand<SettingsMenuContext, SettingsSetPositionStatusBarCommand>
{
    protected override void BeforeQueryStatus(EventArgs e)
    {
        base.BeforeQueryStatus(e);
        var row = this.ActiveContext?.Row;
        var settings = ConfigurationHost.IsReady ? ConfigurationHost.Current.Portable : null;
        this.Command.Checked = row != null && settings != null && row.Surface == EditorBarSurface.StatusBar;
        this.Command.Enabled = row != null && settings != null && row.CanMoveTo(settings, EditorBarSurface.StatusBar);
    }

    protected override Task ExecuteCoreAsync(SettingsMenuContext context) =>
        ConfigurationHost.UpdateAsync(service => service.UpdatePortableAsync(
            settings => context.Row.MoveTo(settings, EditorBarSurface.StatusBar)));
}
