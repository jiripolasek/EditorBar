// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class ConfigurationMigrationCoordinatorTests
{
    public static IEnumerable<object[]> Interruptions()
    {
        for (var write = 1; write <= 5; write++)
        {
            yield return [write, false];
            yield return [write, true];
        }
    }

    [Fact]
    public async Task BackupAndAllThreeDocumentsPrecedeTheCommitMarker()
    {
        var store = new InMemoryMigrationStore();
        var coordinator = new ConfigurationMigrationCoordinator(store);
        var outcome = await coordinator.MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        Assert.True(outcome.WasMigrated);
        Assert.Equal(new[] { "backup", "Portable", "Machine", "ApplicationState", "commit" }, store.Writes);
        Assert.Equal(9, outcome.Commit.LegacySchemaVersion);
        Assert.Equal(PersistenceTestData.PortableJson(PersistenceTestData.Configuration()), PersistenceTestData.PortableJson(outcome.Configuration));
        Assert.NotNull(store.Backup);
        Assert.NotNull(store.Commit);
        Assert.Equal(3, store.Documents.Count);
    }

    [Theory]
    [MemberData(nameof(Interruptions))]
    public async Task InterruptionAtAnyWriteCanBeRetriedFromTheLatestStableLegacySettings(int write, bool after)
    {
        var store = new InMemoryMigrationStore { FailAtWrite = write, FailAfterWrite = after };
        var reads = 0;
        LegacySettingsBackup Capture()
        {
            reads++;
            return PersistenceTestData.CustomizedBackup();
        }

        await Assert.ThrowsAsync<IOException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(Capture));
        var backupAfterFailure = store.Backup;
        var committedAfterFailure = store.Commit;
        Assert.Equal(write == 5 && after, committedAfterFailure != null);
        store.FailAtWrite = null;
        var result = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(Capture);
        Assert.Equal(committedAfterFailure == null, result.WasMigrated);
        var expectedReads = (write == 5 ? 2 : 1) + (committedAfterFailure == null ? 2 : 0);
        Assert.Equal(expectedReads, reads);
        if (backupAfterFailure != null)
        {
            Assert.Equal(backupAfterFailure, store.Backup);
        }

        if (committedAfterFailure != null)
        {
            Assert.Equal(committedAfterFailure, store.Commit);
        }

        Assert.Equal(PersistenceTestData.PortableJson(PersistenceTestData.Configuration()), PersistenceTestData.PortableJson(result.Configuration));
    }

    [Fact]
    public async Task CompletedMigrationNeverReadsLegacySettingsAgainOrWritesAnything()
    {
        var store = new InMemoryMigrationStore();
        var first = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        var originalCommit = store.Commit;
        var originalBackup = store.Backup;
        store.Writes.Clear();
        var second = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => throw new InvalidOperationException("Legacy capture must not run."));
        Assert.False(second.WasMigrated);
        Assert.Equal(first.Commit.Generation, second.Commit.Generation);
        Assert.Equal(originalCommit, store.Commit);
        Assert.Equal(originalBackup, store.Backup);
        Assert.Empty(store.Writes);
    }

    [Fact]
    public async Task CommittedConfigurationMayDifferFromLegacyAndIsNotReprojected()
    {
        var store = new InMemoryMigrationStore();
        var outcome = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        var portable = outcome.Configuration.Portable;
        portable = portable with { General = portable.General with { Enabled = !portable.General.Enabled } };
        var json = ConfigurationJsonSerializer.SerializePortable(portable);
        store.Documents[(outcome.Commit.Generation, ConfigurationScope.Portable)] = json;
        store.Commit = ConfigurationJsonSerializer.SerializeCommit(outcome.Commit with { PortableHash = ConfigurationContentHash.Compute(json) });
        store.Writes.Clear();
        var current = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => throw new InvalidOperationException());
        Assert.Equal(portable.General.Enabled, current.Configuration.Portable.General.Enabled);
        Assert.Empty(store.Writes);
    }

    [Fact]
    public async Task RetryUsesTheSameDurableBackupWhenLegacyInputStillMatches()
    {
        var store = new InMemoryMigrationStore { FailAtWrite = 2 };
        await Assert.ThrowsAsync<IOException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup));
        store.FailAtWrite = null;
        var original = store.Backup;
        var current = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        Assert.Equal(original, store.Backup);
        Assert.Equal(PersistenceTestData.PortableJson(PersistenceTestData.Configuration()), PersistenceTestData.PortableJson(current.Configuration));
    }

    [Fact]
    public async Task PendingMigrationRefreshesItsBackupAndMigratesNewerStableLegacyEdits()
    {
        var store = new InMemoryMigrationStore { FailAtWrite = 2 };
        await Assert.ThrowsAsync<IOException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup));
        var original = store.Backup;
        store.FailAtWrite = null;
        var latest = PersistenceTestData.Backup();
        var outcome = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => latest);
        Assert.NotEqual(original, store.Backup);
        Assert.Equal(ConfigurationJsonSerializer.SerializeBackup(latest), store.Backup);
        Assert.NotNull(store.Commit);
        Assert.Contains("replace-backup", store.Writes);
        Assert.Equal(PersistenceTestData.PortableJson(LegacyConfigurationMigrator.Migrate(LegacySettingsDecoder.Decode(latest)).Configuration),
            PersistenceTestData.PortableJson(outcome.Configuration));
    }

    [Fact]
    public async Task LegacyChangesDuringAnInitialMigrationAreDetectedBeforeCommit()
    {
        var store = new InMemoryMigrationStore();
        var reads = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() =>
            ++reads == 1 ? PersistenceTestData.CustomizedBackup() : PersistenceTestData.Backup()));
        Assert.NotNull(store.Backup);
        Assert.Null(store.Commit);
        Assert.DoesNotContain("commit", store.Writes);
    }

    [Theory]
    [InlineData("decode")]
    [InlineData("enum")]
    [InlineData("newer-schema")]
    public async Task InvalidLegacySettingsAreBackedUpAndANewerValidCaptureCanBeRetried(string failure)
    {
        var bad = failure switch
        {
            "decode" => new Dictionary<string, LegacyStoredValue> { ["Enabled"] = LegacyStoredValue.FromString("secret-token") },
            "enum" => new Dictionary<string, LegacyStoredValue> { ["BarPosition"] = LegacyStoredValue.FromInt32(999) },
            _ => new Dictionary<string, LegacyStoredValue> { ["Version"] = LegacyStoredValue.FromInt32(10) },
        };
        var backup = PersistenceTestData.Backup(bad);
        var store = new InMemoryMigrationStore();
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => backup));
        Assert.NotNull(store.Backup);
        Assert.Null(store.Commit);
        Assert.Empty(store.Documents);
        Assert.DoesNotContain("secret-token", error.ToString());
        var original = store.Backup;
        var valid = PersistenceTestData.CustomizedBackup();
        var outcome = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => valid);
        Assert.NotEqual(original, store.Backup);
        Assert.Equal(ConfigurationJsonSerializer.SerializeBackup(valid), store.Backup);
        Assert.True(outcome.WasMigrated);
    }

    [Theory]
    [InlineData("commit")]
    [InlineData("schema")]
    [InlineData("generation")]
    [InlineData("portable")]
    [InlineData("machine")]
    [InlineData("state")]
    [InlineData("newer-portable")]
    public async Task CorruptOrUnsupportedCommittedDataNeverTriggersRemigration(string damage)
    {
        var store = new InMemoryMigrationStore();
        var result = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        switch (damage)
        {
            case "commit": store.Commit = "{"; break;
            case "schema":
            case "generation":
                var commit = JObject.Parse(store.Commit!);
                if (damage == "schema") commit["schemaVersion"] = 999;
                else commit["generation"] = "..\\..\\elsewhere";
                store.Commit = commit.ToString();
                break;
            case "portable": store.Documents[(result.Commit.Generation, ConfigurationScope.Portable)] += " "; break;
            case "machine": store.Documents[(result.Commit.Generation, ConfigurationScope.Machine)] += " "; break;
            case "state": store.Documents[(result.Commit.Generation, ConfigurationScope.ApplicationState)] += " "; break;
            case "newer-portable":
                var portable = JObject.Parse(store.Documents[(result.Commit.Generation, ConfigurationScope.Portable)]);
                portable["schemaVersion"] = 999;
                var contents = portable.ToString();
                store.Documents[(result.Commit.Generation, ConfigurationScope.Portable)] = contents;
                store.Commit = ConfigurationJsonSerializer.SerializeCommit(result.Commit with { PortableHash = ConfigurationContentHash.Compute(contents) });
                break;
        }

        store.Writes.Clear();
        await Assert.ThrowsAsync<InvalidDataException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => throw new InvalidOperationException()));
        Assert.Empty(store.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommittedConfigurationLoadsWithoutItsRecoveryBackup(bool corrupt)
    {
        var store = new InMemoryMigrationStore();
        var migrated = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        store.Backup = corrupt ? "unreadable recovery data" : null;
        store.Writes.Clear();
        var loaded = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => throw new InvalidOperationException("Must not remigrate."));
        Assert.Equal(migrated.Commit.Generation, loaded.Commit.Generation);
        Assert.False(loaded.WasMigrated);
        Assert.Empty(store.Writes);
    }

    [Fact]
    public async Task CorruptPendingBackupIsReplacedByTheCurrentLegacyCapture()
    {
        var store = new InMemoryMigrationStore { Backup = "unreadable pending data" };
        var outcome = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        Assert.True(outcome.WasMigrated);
        Assert.Equal(ConfigurationJsonSerializer.SerializeBackup(PersistenceTestData.CustomizedBackup()), store.Backup);
        Assert.Contains("replace-backup", store.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadbackMismatchPreventsCommit(bool backup)
    {
        var store = new InMemoryMigrationStore { CorruptBackupReadback = backup, CorruptDocumentReadback = !backup };
        await Assert.ThrowsAsync<InvalidDataException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup));
        Assert.Null(store.Commit);
        Assert.DoesNotContain("commit", store.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecoveryBackupMustRemainValidUntilTheInitialCommit(bool missing)
    {
        var store = new InMemoryMigrationStore();
        store.AfterWrite = name =>
        {
            if (name == nameof(ConfigurationScope.ApplicationState))
            {
                store.Backup = missing ? null : store.Backup + " damaged";
            }
        };
        await Assert.ThrowsAsync<InvalidDataException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup));
        Assert.Null(store.Commit);
        Assert.DoesNotContain("commit", store.Writes);
    }

    [Fact]
    public async Task LockFailureDoesNotReadLegacyOrWriteAnything()
    {
        var store = new InMemoryMigrationStore { RefuseLock = true };
        await Assert.ThrowsAsync<IOException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => throw new InvalidOperationException()));
        Assert.Empty(store.Writes);
    }

    [Fact]
    public async Task ConflictsAndUnknownKeysRemainDiscoverableInTheCommitAndBackup()
    {
        var backup = PersistenceTestData.Backup(
            new Dictionary<string, LegacyStoredValue> { ["Version"] = LegacyStoredValue.FromInt32(9), ["Enabled"] = LegacyStoredValue.FromInt32(1), ["future-local"] = LegacyStoredValue.FromBinary([0, 255]) },
            new Dictionary<string, LegacyStoredValue> { ["Enabled"] = LegacyStoredValue.FromString("False"), ["future-profile"] = LegacyStoredValue.FromString("original") });
        var store = new InMemoryMigrationStore();
        var result = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => backup);
        Assert.False(result.Configuration.Portable.General.Enabled);
        Assert.Equal(new[] { "Enabled" }, result.Commit.ConflictingSettings);
        Assert.Equal(new[] { "future-local" }, result.Commit.UnknownLocalKeys);
        Assert.Equal(new[] { "future-profile" }, result.Commit.UnknownProfileKeys);
        var retained = ConfigurationJsonSerializer.DeserializeBackup(store.Backup!);
        Assert.Equal(1, retained.Local.Properties["Enabled"].Value);
        Assert.Equal("False", retained.Profile.Properties["Enabled"].Value);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task InstallClassificationSurvivesPersistenceWithoutAdvancingSeenRelease(bool local, bool profile)
    {
        var backup = PersistenceTestData.Backup(
            local ? new Dictionary<string, LegacyStoredValue> { ["Version"] = LegacyStoredValue.FromInt32(9), ["VsixVersion"] = LegacyStoredValue.FromString("4.2.0") } : null,
            profile ? new Dictionary<string, LegacyStoredValue> { ["Enabled"] = LegacyStoredValue.FromString("False") } : null);
        var store = new InMemoryMigrationStore();
        await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => backup);
        var result = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => throw new InvalidOperationException());
        Assert.Equal(local, result.Configuration.State.WelcomeCompleted);
        Assert.Equal(local ? "4.2.0" : null, result.Configuration.State.LastAcknowledgedReleaseVersion);
    }
}
