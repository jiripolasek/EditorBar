// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;

namespace JPSoftworks.EditorBar.Configuration.VisualStudio;

/// <summary>
/// A single versioned portable payload for the future profile page's XML callbacks.
/// Registration and old-format imports remain on the legacy page until the coordinated cutover.
/// </summary>
internal sealed class VisualStudioPortableSettings
{
    internal const string SettingName = "PortableConfiguration";
    private readonly PortableConfigurationTransfer _transfer;
    private readonly JoinableTaskFactory _taskFactory;

    internal VisualStudioPortableSettings(ConfigurationService service, JoinableTaskFactory taskFactory)
    {
        this._transfer = new PortableConfigurationTransfer(service);
        this._taskFactory = taskFactory ?? throw new ArgumentNullException(nameof(taskFactory));
    }

    internal void Export(IVsSettingsWriter writer)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (writer == null)
        {
            throw new ArgumentNullException(nameof(writer));
        }

        ErrorHandler.ThrowOnFailure(writer.WriteSettingString(SettingName, this._transfer.Export()));
    }

    internal async Task<ConfigurationSnapshot> ImportAsync(
        IVsSettingsReader reader,
        ConfigurationSnapshot baseline,
        CancellationToken cancellationToken = default)
    {
        await this._taskFactory.SwitchToMainThreadAsync(cancellationToken);
        if (reader == null)
        {
            throw new ArgumentNullException(nameof(reader));
        }

        ErrorHandler.ThrowOnFailure(reader.ReadSettingString(SettingName, out var contents));
        return await this._transfer.ImportAsync(contents, baseline, cancellationToken).ConfigureAwait(false);
    }
}
