// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Creates an isolated configuration authority for the in-Visual-Studio options preview.
/// </summary>
internal static class OptionsPreviewConfigurationFactory
{
    internal static async Task<ConfigurationService> CreateAsync(
        Action<Exception> reportFailure,
        CancellationToken cancellationToken = default)
    {
        if (reportFailure == null)
        {
            throw new ArgumentNullException(nameof(reportFailure));
        }

        var configuration = new EditorBarConfiguration(
            ConfigurationDefaults.CreatePortable(),
            ConfigurationDefaults.CreateMachine(),
            new ApplicationState(
                ConfigurationSchema.ApplicationState,
                true,
                null,
                0,
                false));
        var service = new ConfigurationService(
            new InMemoryConfigurationStore(configuration),
            static _ => Task.FromException<LegacySettingsBackup>(
                new InvalidOperationException("A seeded preview configuration must not read legacy settings.")),
            PreviewBootstrap.Instance,
            reportFailure);
        await service.InitializeAsync(cancellationToken).ConfigureAwait(false);
        return service;
    }

    private sealed class PreviewBootstrap : IConfigurationBootstrap
    {
        internal static PreviewBootstrap Instance { get; } = new();

        public Task EnsureEnabledAsync(bool enabled, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }
}
