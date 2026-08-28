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

    internal ConfigurationMigrationOutcome MigrateIfNeeded(Func<LegacySettingsBackup> readLegacySettings)
    {
        if (readLegacySettings == null)
        {
            throw new ArgumentNullException(nameof(readLegacySettings));
        }

        // This pure synchronous entry point supplies only already-completed tasks. It never dispatches to a host thread.
        // Visual Studio uses MigrateIfNeededAsync directly.
#pragma warning disable VSTHRD002
        return this.MigrateIfNeededAsync(_ => Task.FromResult(readLegacySettings()), CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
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
        using var migrationLock = this._store.AcquireWriteLock();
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

        var backupJson = this._store.ReadLegacyBackup();
        if (backupJson == null)
        {
            backupJson = ConfigurationJsonSerializer.SerializeBackup(await readLegacySettings(cancellationToken).ConfigureAwait(false));
            cancellationToken.ThrowIfCancellationRequested();
            this._store.WriteLegacyBackup(backupJson);
            ConfigurationStoreReader.RequireEqual(this._store.ReadLegacyBackup(), backupJson);
        }

        // The first durable backup is the retry input, even if a previous run failed during decoding/validation.
        var backup = ConfigurationJsonSerializer.DeserializeBackup(backupJson);
        var proposal = LegacyConfigurationMigrator.Migrate(LegacySettingsDecoder.Decode(backup));
        var portable = ConfigurationJsonSerializer.SerializePortable(proposal.Configuration.Portable);
        var machine = ConfigurationJsonSerializer.SerializeMachine(proposal.Configuration.Machine);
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

        // Validate the exact on-disk generation before publishing its marker.
        ReadCommitted(this._store, commitJson, true);
        if (!ConfigurationJsonSerializer.BackupsMatch(backup, await readLegacySettings(cancellationToken).ConfigureAwait(false)))
        {
            throw new InvalidDataException(
                "Legacy settings changed after migration capture. Resolve the pending migration before committing; no settings were replaced.");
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
