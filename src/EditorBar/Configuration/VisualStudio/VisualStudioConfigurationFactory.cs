// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Microsoft.Internal.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Settings;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Settings;

namespace JPSoftworks.EditorBar.Configuration.VisualStudio;

/// <summary>
/// Builds the service for the current Visual Studio instance before any legacy writes.
/// </summary>
internal static class VisualStudioConfigurationFactory
{
    internal static string GetDirectory(AsyncPackage package) =>
        Path.Combine(package.UserLocalDataPath, "JPSoftworks.EditorBar", "Configuration");

    internal static ConfigurationService Create(AsyncPackage package, Action<Exception> reportFailure)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (package == null)
        {
            throw new ArgumentNullException(nameof(package));
        }

        var manager = new ShellSettingsManager(package);
        var bootstrap = new VisualStudioConfigurationBootstrap(manager.GetWritableSettingsStore(SettingsScope.UserSettings), package.JoinableTaskFactory);

        async Task<LegacySettingsBackup> ReadLegacyAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var sharedSettings = await package.GetServiceAsync(typeof(SVsSettingsPersistenceManager)).ConfigureAwait(false) as ISettingsManager
                ?? throw new InvalidOperationException("Visual Studio shared settings are unavailable; migration cannot treat them as empty.");
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);

            // Only a migration needs to drain pending page saves before taking each snapshot.
            await package.GetDialogPage(typeof(GeneralOptionPage)).FinishPendingWorkAsync();
            token.ThrowIfCancellationRequested();
            return LegacySettingsReader.Read(
                new VisualStudioLegacySettingsStore(manager.GetReadOnlySettingsStore(SettingsScope.UserSettings)),
                new VisualStudioSharedSettingsStore(sharedSettings));
        }

        return new ConfigurationService(
            new FileConfigurationStore(GetDirectory(package)), ReadLegacyAsync, bootstrap, reportFailure, package.JoinableTaskFactory.Context);
    }
}
