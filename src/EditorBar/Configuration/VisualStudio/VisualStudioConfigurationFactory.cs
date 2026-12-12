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

    internal static async Task<ConfigurationService> CreateAsync(
        AsyncPackage package,
        GeneralOptionPage legacyPage,
        Action<Exception> reportFailure,
        CancellationToken cancellationToken = default)
    {
        if (package == null)
        {
            throw new ArgumentNullException(nameof(package));
        }

        if (legacyPage == null)
        {
            throw new ArgumentNullException(nameof(legacyPage));
        }

        var sharedSettings = await package.GetServiceAsync(typeof(SVsSettingsPersistenceManager)).ConfigureAwait(false) as ISettingsManager
            ?? throw new InvalidOperationException("Visual Studio shared settings are unavailable; migration cannot treat them as empty.");
        await package.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
        var manager = new ShellSettingsManager(package);
        var local = new VisualStudioLegacySettingsStore(manager.GetReadOnlySettingsStore(SettingsScope.UserSettings));
        var profile = new VisualStudioSharedSettingsStore(sharedSettings);

        // DialogPage used the previous automation type's full name as its shared store path.
        var profilePath = typeof(GeneralOptionPageSettings).FullName;
        var directory = GetDirectory(package);
        var bootstrap = new VisualStudioConfigurationBootstrap(manager.GetWritableSettingsStore(SettingsScope.UserSettings), package.JoinableTaskFactory);

        async Task<LegacySettingsBackup> ReadLegacyAsync(CancellationToken token)
        {
            await package.JoinableTaskFactory.SwitchToMainThreadAsync(token);

            // Complete already queued DialogPage saves, without loading/upgrading/saving an options model.
            await legacyPage.FinishPendingWorkAsync();
            token.ThrowIfCancellationRequested();
            return LegacySettingsReader.Read(local, profile, profilePath);
        }

        return new ConfigurationService(new FileConfigurationStore(directory), ReadLegacyAsync, bootstrap, reportFailure);
    }
}
