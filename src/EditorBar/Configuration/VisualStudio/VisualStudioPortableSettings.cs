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
/// Writes one portable payload and accepts previous per-property settings files.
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

        string? ReadSetting(string name)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var result = reader.ReadSettingString(name, out var value);

            // VS returns E_FAIL for absent keys. Only a complete 4.x export may use the fallback.
            if (value == null && (result == VSConstants.S_FALSE || result == VSConstants.E_FAIL))
            {
                return null;
            }

            ErrorHandler.ThrowOnFailure(result);
            return result == VSConstants.S_OK && value != null
                ? value
                : throw new System.IO.InvalidDataException("Could not read the Editor Bar settings file.");
        }

        // A present but invalid versioned payload must never fall back to individual properties.
        var contents = ReadSetting(SettingName);
        var import = contents == null
            ? this._transfer.ImportLegacyAsync(ReadSetting, baseline, cancellationToken)
            : this._transfer.ImportAsync(contents, baseline, cancellationToken);
        return await import.ConfigureAwait(false);
    }
}
