// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarSettings_DisplayCompactCommand)]
[UsedImplicitly]
internal sealed class SettingsSetDisplayCompactCommand
    : BaseMenuContextCommand<SettingsMenuContext, SettingsSetDisplayCompactCommand>
{
    protected override void BeforeQueryStatus(EventArgs e)
    {
        base.BeforeQueryStatus(e);
        var row = this.ActiveContext?.Row;
        var settings = ConfigurationHost.IsReady ? ConfigurationHost.Current.Portable : null;
        this.Command.Checked = row != null && settings != null && row.Find(settings)?.Density == DisplayStyle.Compact;
        this.Command.Enabled = row?.CanChangeDensity == true && settings != null && row.Find(settings)?.HasElements == true;
    }

    protected override Task ExecuteCoreAsync(SettingsMenuContext context) =>
        ConfigurationHost.UpdateAsync(service => service.UpdatePortableAsync(
            settings => context.Row.SetDensity(settings, DisplayStyle.Compact)));
}
