// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// Shared validation for migration, ordinary loads, staged saves, and recovery. Caller holds the store lease.
/// </summary>
internal static class ConfigurationStoreReader
{
    internal static async Task<IDisposable> AcquireWriteLockAsync(this IConfigurationStore store, CancellationToken cancellationToken)
    {
        const int sharingViolation = unchecked((int)0x80070020);
        const int lockViolation = unchecked((int)0x80070021);

        // A writer may still be projecting Enabled on the UI thread after publishing the marker.
        for (var attempt = 0; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return store.AcquireWriteLock();
            }
            catch (IOException exception) when (attempt < 12 && exception.HResult is sharingViolation or lockViolation)
            {
                await Task.Delay(Math.Min(50 << attempt, 500), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal static StoredConfiguration Read(IConfigurationStore store, string commitJson)
    {
        var commit = ConfigurationJsonSerializer.DeserializeCommit(commitJson);
        var portable = ReadAndVerify(store, commit.Generation, ConfigurationScope.Portable, commit.PortableHash);
        var machine = ReadAndVerify(store, commit.Generation, ConfigurationScope.Machine, commit.MachineHash);
        var state = ReadAndVerify(store, commit.Generation, ConfigurationScope.ApplicationState, commit.ApplicationStateHash);
        var configuration = new EditorBarConfiguration(
            ConfigurationJsonSerializer.ReadPortable(portable, out var preUpgradeHash),
            ConfigurationJsonSerializer.DeserializeMachine(machine),
            ConfigurationJsonSerializer.DeserializeState(state));
        var snapshot = new ConfigurationSnapshot(commit.Generation, configuration) { PreUpgradeRoamingHash = preUpgradeHash };
        return new StoredConfiguration(commitJson, commit, snapshot, preUpgradeHash == null ? null : portable);
    }

    internal static void ValidateLegacyBackup(IConfigurationStore store, ConfigurationCommit commit)
    {
        var backup = store.ReadLegacyBackup();
        if (backup == null)
        {
            throw new InvalidDataException("The migration recovery backup is missing. Configuration migration cannot be committed.");
        }

        RequireEqual(ConfigurationContentHash.Compute(backup), commit.LegacyBackupHash);
        ConfigurationJsonSerializer.DeserializeBackup(backup);
    }

    internal static void RequireEqual(string? actual, string expected)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Configuration persistence verification failed. Original data must be retained.");
        }
    }

    internal static void WriteAndVerify(IConfigurationStore store, string generation, ConfigurationScope scope, string contents)
    {
        store.WriteDocument(generation, scope, contents);
        RequireEqual(store.ReadDocument(generation, scope), contents);
    }

    private static string ReadAndVerify(IConfigurationStore store, string generation, ConfigurationScope scope, string hash)
    {
        var contents = store.ReadDocument(generation, scope);
        RequireEqual(ConfigurationContentHash.Compute(contents), hash);
        return contents;
    }
}
