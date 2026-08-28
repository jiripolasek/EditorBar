// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using JPSoftworks.EditorBar.Configuration.Migration;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed class ConfigurationMigrationCoordinator
{
    private readonly IConfigurationMigrationStore _store;

    internal ConfigurationMigrationCoordinator(IConfigurationMigrationStore store)
    {
        this._store = store ?? throw new ArgumentNullException(nameof(store));
    }

    internal ConfigurationMigrationOutcome MigrateIfNeeded(Func<LegacySettingsBackup> readLegacySettings)
    {
        if (readLegacySettings == null)
        {
            throw new ArgumentNullException(nameof(readLegacySettings));
        }

        using var migrationLock = this._store.AcquireMigrationLock();
        var committed = this._store.ReadCommit();
        if (committed != null)
        {
            // A malformed/newer commit is an error, never permission to remigrate or replace the user's configuration.
            return this.ReadCommitted(committed, false);
        }

        var backupJson = this._store.ReadLegacyBackup();
        if (backupJson == null)
        {
            backupJson = ConfigurationJsonSerializer.SerializeBackup(readLegacySettings());
            this._store.WriteLegacyBackup(backupJson);
            RequireEqual(this._store.ReadLegacyBackup(), backupJson);
        }

        // The first durable backup is the retry input, even if a previous run failed during decoding/validation.
        var backup = ConfigurationJsonSerializer.DeserializeBackup(backupJson);
        var proposal = LegacyConfigurationMigrator.Migrate(LegacySettingsDecoder.Decode(backup));
        var portable = ConfigurationJsonSerializer.SerializePortable(proposal.Configuration.Portable);
        var machine = ConfigurationJsonSerializer.SerializeMachine(proposal.Configuration.Machine);
        var state = ConfigurationJsonSerializer.SerializeState(proposal.Configuration.State);
        var generation = Guid.NewGuid().ToString("N");

        this.WriteAndVerify(generation, ConfigurationScope.Portable, portable);
        this.WriteAndVerify(generation, ConfigurationScope.Machine, machine);
        this.WriteAndVerify(generation, ConfigurationScope.ApplicationState, state);

        var commit = new ConfigurationMigrationCommit(
            ConfigurationMigrationCommit.CurrentSchemaVersion,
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
        this.ReadCommitted(commitJson, true);
        if (!ConfigurationJsonSerializer.BackupsMatch(backup, readLegacySettings()))
        {
            throw new InvalidDataException(
                "Legacy settings changed after migration capture. Resolve the pending migration before committing; no settings were replaced.");
        }

        this._store.WriteCommit(commitJson);
        RequireEqual(this._store.ReadCommit(), commitJson);
        return this.ReadCommitted(commitJson, true);
    }

    private static void RequireEqual(string? actual, string expected)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Configuration persistence verification failed. Original data must be retained.");
        }
    }

    private static void VerifyHash(string contents, string expectedHash)
    {
        RequireEqual(ConfigurationContentHash.Compute(contents), expectedHash);
    }

    private ConfigurationMigrationOutcome ReadCommitted(string commitJson, bool wasMigrated)
    {
        var commit = ConfigurationJsonSerializer.DeserializeCommit(commitJson);
        var backup = this._store.ReadLegacyBackup();
        if (backup == null)
        {
            throw new InvalidDataException("The committed legacy backup is missing. Configuration must not be remigrated.");
        }

        VerifyHash(backup, commit.LegacyBackupHash);
        ConfigurationJsonSerializer.DeserializeBackup(backup);
        var portable = this.ReadAndVerify(commit.Generation, ConfigurationScope.Portable, commit.PortableHash);
        var machine = this.ReadAndVerify(commit.Generation, ConfigurationScope.Machine, commit.MachineHash);
        var state = this.ReadAndVerify(commit.Generation, ConfigurationScope.ApplicationState, commit.ApplicationStateHash);
        var configuration = new EditorBarConfiguration(
            ConfigurationJsonSerializer.DeserializePortable(portable),
            ConfigurationJsonSerializer.DeserializeMachine(machine),
            ConfigurationJsonSerializer.DeserializeState(state));
        return new ConfigurationMigrationOutcome(configuration, commit, wasMigrated);
    }

    private string ReadAndVerify(string generation, ConfigurationScope scope, string hash)
    {
        var contents = this._store.ReadDocument(generation, scope);
        VerifyHash(contents, hash);
        return contents;
    }

    private void WriteAndVerify(string generation, ConfigurationScope scope, string contents)
    {
        this._store.WriteDocument(generation, scope, contents);
        RequireEqual(this._store.ReadDocument(generation, scope), contents);
    }
}
