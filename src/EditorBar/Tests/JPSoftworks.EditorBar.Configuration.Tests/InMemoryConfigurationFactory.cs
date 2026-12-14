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

/// <summary>Creates a test service with the current defaults and no Visual Studio dependencies.</summary>
internal static class InMemoryConfigurationFactory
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
                new InvalidOperationException("A seeded test configuration must not read legacy settings.")),
            TestBootstrap.Instance,
            reportFailure,
            threadingContext: null);
        await service.InitializeAsync(cancellationToken).ConfigureAwait(false);
        return service;
    }

    private sealed class TestBootstrap : IConfigurationBootstrap
    {
        internal static TestBootstrap Instance { get; } = new();

        public Task EnsureEnabledAsync(bool enabled, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }
}
