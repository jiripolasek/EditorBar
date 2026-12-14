// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JPSoftworks.EditorBar.Configuration.Migration;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed class ConfigurationMigrationCoordinator
{
    private readonly IConfigurationStore _store;

    internal ConfigurationMigrationCoordinator(IConfigurationStore store)
    {
        this._store = store ?? throw new ArgumentNullException(nameof(store));
    }

    internal async Task<ConfigurationMigrationOutcome> MigrateIfNeededAsync(
        Func<CancellationToken, Task<LegacySettingsBackup>> readLegacySettings,
        CancellationToken cancellationToken)
    {
        if (readLegacySettings == null)
        {
            throw new ArgumentNullException(nameof(readLegacySettings));
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var migrationLock = await this._store.AcquireWriteLockAsync(cancellationToken).ConfigureAwait(false);
        var committed = this._store.ReadCommit();
        if (committed != null)
        {
            // A malformed/newer commit is an error, never permission to remigrate or replace the user's configuration.
            return ReadCommitted(this._store, committed, false);
        }

        if (this._store.HasCommitHistory())
        {
            throw new InvalidDataException("The current marker is missing but committed history exists. Recover it instead of remigrating.");
        }

        // Until a current marker exists, the live legacy stores remain authoritative. Refresh a prior
        // interrupted attempt's backup so a stable, newer user edit can be migrated on the next retry.
        var backupJson = ConfigurationJsonSerializer.SerializeBackup(await readLegacySettings(cancellationToken).ConfigureAwait(false));
        cancellationToken.ThrowIfCancellationRequested();
        var pendingBackup = this._store.ReadLegacyBackup();
        if (pendingBackup == null)
        {
            this._store.WriteLegacyBackup(backupJson);
        }
        else if (!string.Equals(pendingBackup, backupJson, StringComparison.Ordinal))
        {
            this._store.ReplaceLegacyBackup(pendingBackup, backupJson);
        }

        ConfigurationStoreReader.RequireEqual(this._store.ReadLegacyBackup(), backupJson);

        // Decode the verified durable bytes, not the host object, so the backup is the exact migration input.
        var backup = ConfigurationJsonSerializer.DeserializeBackup(backupJson);
        var proposal = LegacyConfigurationMigrator.Migrate(LegacySettingsDecoder.Decode(backup));
        var freshInstall = backup.Local.Properties.IsEmpty && backup.Profile.Properties.IsEmpty;
        var portable = ConfigurationJsonSerializer.SerializePortable(freshInstall ? ConfigurationDefaults.CreatePortable() : proposal.Configuration.Portable);
        var machine = ConfigurationJsonSerializer.SerializeMachine(freshInstall ? ConfigurationDefaults.CreateMachine() : proposal.Configuration.Machine);
        var state = ConfigurationJsonSerializer.SerializeState(proposal.Configuration.State);
        var generation = Guid.NewGuid().ToString("N");

        cancellationToken.ThrowIfCancellationRequested();
        ConfigurationStoreReader.WriteAndVerify(this._store, generation, ConfigurationScope.Portable, portable);
        cancellationToken.ThrowIfCancellationRequested();
        ConfigurationStoreReader.WriteAndVerify(this._store, generation, ConfigurationScope.Machine, machine);
        cancellationToken.ThrowIfCancellationRequested();
        ConfigurationStoreReader.WriteAndVerify(this._store, generation, ConfigurationScope.ApplicationState, state);

        var commit = new ConfigurationCommit(
            ConfigurationCommit.CurrentSchemaVersion,
            generation,
            proposal.SourceSchemaVersion,
            ConfigurationContentHash.Compute(backupJson),
            ConfigurationContentHash.Compute(portable),
            ConfigurationContentHash.Compute(machine),
            ConfigurationContentHash.Compute(state),
            proposal.Conflicts.Select(conflict => conflict.Name).ToImmutableArray(),
            proposal.UnknownLocalKeys,
            proposal.UnknownProfileKeys);
        var commitJson = ConfigurationJsonSerializer.SerializeCommit(commit);

        // Validate the exact recovery input and on-disk generation before publishing its marker.
        ConfigurationStoreReader.ValidateLegacyBackup(this._store, commit);
        ReadCommitted(this._store, commitJson, true);
        if (!ConfigurationJsonSerializer.BackupsMatch(backup, await readLegacySettings(cancellationToken).ConfigureAwait(false)))
        {
            throw new InvalidDataException(
                "Legacy settings changed during migration capture. Retry after the source is stable; no settings were replaced.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        this._store.CreateCommit(commitJson);
        ConfigurationStoreReader.RequireEqual(this._store.ReadCommit(), commitJson);
        return ReadCommitted(this._store, commitJson, true);
    }

    private static ConfigurationMigrationOutcome ReadCommitted(IConfigurationStore store, string commitJson, bool wasMigrated)
    {
        var stored = ConfigurationStoreReader.Read(store, commitJson);
        return new ConfigurationMigrationOutcome(stored.Snapshot.Configuration, stored.Commit, wasMigrated);
    }
}
