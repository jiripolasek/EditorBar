// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Text;
using JPSoftworks.EditorBar.Configuration.Persistence;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class FileConfigurationStoreTests : IDisposable
{
    private readonly string _testParent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "EditorBar.Configuration.Tests"));
    private readonly string _id = Guid.NewGuid().ToString("N");
    private readonly string _directory;

    public FileConfigurationStoreTests()
    {
        this._directory = Path.Combine(this._testParent, this._id);
    }

    [Fact]
    public void RealFilesRoundTripAcrossStoreInstances()
    {
        var first = new ConfigurationMigrationCoordinator(new FileConfigurationStore(this._directory))
            .MigrateIfNeeded(PersistenceTestData.CustomizedBackup);
        var second = new ConfigurationMigrationCoordinator(new FileConfigurationStore(this._directory))
            .MigrateIfNeeded(() => throw new InvalidOperationException("Must not capture twice."));
        Assert.Equal(first.Commit.Generation, second.Commit.Generation);
        Assert.Equal(PersistenceTestData.PortableJson(first.Configuration), PersistenceTestData.PortableJson(second.Configuration));
        Assert.False(second.WasMigrated);
        Assert.Equal(6, Directory.GetFiles(this._directory, "*", SearchOption.AllDirectories).Length);
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp", SearchOption.AllDirectories));
        var bytes = File.ReadAllBytes(Path.Combine(this._directory, "current.json"));
        Assert.Equal((byte)'{', bytes[0]);
    }

    [Fact]
    public void OnlyOneStoreCanHoldTheMigrationLeaseAndReleaseAllowsRetry()
    {
        var first = new FileConfigurationStore(this._directory);
        var second = new FileConfigurationStore(this._directory);
        using (first.AcquireWriteLock())
        {
            Assert.Throws<IOException>(() => second.AcquireWriteLock());
        }

        using (second.AcquireWriteLock())
        {
            Assert.Throws<IOException>(() => first.AcquireWriteLock());
        }

        using var lease = first.AcquireWriteLock();
        Assert.NotNull(lease);
    }

    [Fact]
    public void BackupDocumentsAndCommitAreCreateOnly()
    {
        var store = new FileConfigurationStore(this._directory);
        using var lease = store.AcquireWriteLock();
        store.WriteLegacyBackup("original");
        Assert.Throws<IOException>(() => store.WriteLegacyBackup("replacement"));
        Assert.Equal("original", store.ReadLegacyBackup());
        var generation = Guid.NewGuid().ToString("N");
        store.WriteDocument(generation, ConfigurationScope.Portable, "first document");
        Assert.Throws<IOException>(() => store.WriteDocument(generation, ConfigurationScope.Portable, "second document"));
        Assert.Equal("first document", store.ReadDocument(generation, ConfigurationScope.Portable));
        store.CreateCommit("first commit");
        Assert.Throws<IOException>(() => store.CreateCommit("second commit"));
        Assert.Equal("first commit", store.ReadCommit());
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("..\\outside")]
    [InlineData("../outside")]
    [InlineData("/absolute")]
    [InlineData("C:\\absolute")]
    [InlineData("")]
    public void UntrustedGenerationCannotEscapeTheStoreDirectory(string generation)
    {
        var store = new FileConfigurationStore(this._directory);
        using var lease = store.AcquireWriteLock();
        Assert.Throws<InvalidDataException>(() => store.ReadDocument(generation, ConfigurationScope.Portable));
        Assert.Throws<InvalidDataException>(() => store.WriteDocument(generation, ConfigurationScope.Portable, "data"));
        Assert.Equal(new[] { "migration.lock" }, Directory.GetFiles(this._directory).Select(Path.GetFileName));
    }

    [Fact]
    public void OnlyTheThreeConfigurationScopesHaveDocumentPaths()
    {
        var store = new FileConfigurationStore(this._directory);
        using var lease = store.AcquireWriteLock();
        Assert.Throws<ArgumentOutOfRangeException>(() => store.WriteDocument(Guid.NewGuid().ToString("N"), ConfigurationScope.MigrationMetadata, "data"));
    }

    [Fact]
    public void AnOrphanGenerationAndPartialTemporaryFileAreNotACommit()
    {
        var store = new FileConfigurationStore(this._directory);
        var orphan = Guid.NewGuid().ToString("N");
        var temporary = Path.Combine(this._directory, "current.json.interrupted.tmp");
        using (store.AcquireWriteLock())
        {
            store.WriteDocument(orphan, ConfigurationScope.Portable, "incomplete generation");
            File.WriteAllText(temporary, "{unfinished", Encoding.UTF8);
        }

        var result = new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(PersistenceTestData.CustomizedBackup);
        Assert.True(result.WasMigrated);
        Assert.NotEqual(orphan, result.Commit.Generation);
        Assert.Equal("incomplete generation", store.ReadDocument(orphan, ConfigurationScope.Portable));
        Assert.Equal("{unfinished", File.ReadAllText(temporary));
    }

    [Fact]
    public void MissingCommittedDocumentIsAnErrorNotAFreshInstallation()
    {
        var store = new FileConfigurationStore(this._directory);
        var result = new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(PersistenceTestData.CustomizedBackup);
        var marker = File.ReadAllBytes(Path.Combine(this._directory, "current.json"));
        File.Delete(Path.Combine(this._directory, "generations", result.Commit.Generation, "machine.json"));
        Assert.Throws<FileNotFoundException>(() => new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(() => throw new InvalidOperationException()));
        Assert.Equal(marker, File.ReadAllBytes(Path.Combine(this._directory, "current.json")));
    }

    [Fact]
    public void AnUnreadableMarkerIsNotTreatedAsAbsent()
    {
        var store = new FileConfigurationStore(this._directory);
        using (store.AcquireWriteLock())
        {
            Directory.CreateDirectory(Path.Combine(this._directory, "current.json"));
        }

        Assert.Throws<UnauthorizedAccessException>(() => new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(() => throw new InvalidOperationException()));
    }

    [Fact]
    public void MissingFilesAreTheOnlyNormalEmptyState()
    {
        var store = new FileConfigurationStore(this._directory);
        using var lease = store.AcquireWriteLock();
        Assert.Null(store.ReadCommit());
        Assert.Null(store.ReadLegacyBackup());
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative")]
    public void RootDirectoryMustBeExplicitAndAbsolute(string directory)
    {
        Assert.Throws<ArgumentException>(() => new FileConfigurationStore(directory));
    }

    [Fact]
    public void OrdinarySavesRetainPreviousHeadsAndReloadAcrossInstances()
    {
        var store = new FileConfigurationStore(this._directory);
        var migrated = new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(PersistenceTestData.CustomizedBackup);
        var backup = store.ReadLegacyBackup();
        var originalDocument = store.ReadDocument(migrated.Commit.Generation, ConfigurationScope.Portable);
        using (store.AcquireWriteLock())
        {
            var repository = new ConfigurationRepository(store);
            var first = repository.ReadCurrent();
            var second = repository.Save(first, first.Snapshot.Configuration with
            {
                State = first.Snapshot.Configuration.State with { RatingRequests = 88 },
            }, CancellationToken.None);
            var third = repository.Save(second, second.Snapshot.Configuration with
            {
                Machine = second.Snapshot.Configuration.Machine with { TerminalCommand = "changed" },
            }, CancellationToken.None);
            Assert.Equal(first.CommitJson, File.ReadAllText(Path.Combine(this._directory, "history", first.Commit.Generation + ".json")));
            Assert.Equal(second.CommitJson, File.ReadAllText(Path.Combine(this._directory, "history", second.Commit.Generation + ".json")));
            Assert.Equal(third.CommitJson, store.ReadCommit());
        }

        var reloaded = new ConfigurationMigrationCoordinator(new FileConfigurationStore(this._directory))
            .MigrateIfNeeded(() => throw new InvalidOperationException("Must not remigrate."));
        Assert.Equal(88, reloaded.Configuration.State.RatingRequests);
        Assert.Equal("changed", reloaded.Configuration.Machine.TerminalCommand);
        Assert.Equal(backup, store.ReadLegacyBackup());
        Assert.Equal(originalDocument, store.ReadDocument(migrated.Commit.Generation, ConfigurationScope.Portable));
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void ReplacingAStaleHeadDoesNotArchiveOrOverwriteAnything()
    {
        var store = new FileConfigurationStore(this._directory);
        var original = new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(PersistenceTestData.CustomizedBackup);
        using var lease = store.AcquireWriteLock();
        var marker = store.ReadCommit();
        var stale = ConfigurationJsonSerializer.SerializeCommit(original.Commit with { Generation = Guid.NewGuid().ToString("N") });
        var next = ConfigurationJsonSerializer.SerializeCommit(original.Commit with { Generation = Guid.NewGuid().ToString("N") });
        Assert.Throws<InvalidDataException>(() => store.ReplaceCommit(stale, next));
        Assert.Equal(marker, store.ReadCommit());
        Assert.False(store.HasCommitHistory());
    }

    [Fact]
    public void AConflictingArchiveIsAnErrorNotPermissionToOverwriteRecoveryData()
    {
        var store = new FileConfigurationStore(this._directory);
        var original = new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(PersistenceTestData.CustomizedBackup);
        using var lease = store.AcquireWriteLock();
        var marker = store.ReadCommit()!;
        var path = Path.Combine(this._directory, "history", original.Commit.Generation + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "existing recovery data");
        var next = ConfigurationJsonSerializer.SerializeCommit(original.Commit with { Generation = Guid.NewGuid().ToString("N") });
        Assert.Throws<InvalidDataException>(() => store.ReplaceCommit(marker, next));
        Assert.Equal(marker, store.ReadCommit());
        Assert.Equal("existing recovery data", File.ReadAllText(path));
    }

    [Fact]
    public void WindowsSharingFailureRetainsTheHeadAndAnArchivedHeadIsReusableOnRetry()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var store = new FileConfigurationStore(this._directory);
        new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(PersistenceTestData.CustomizedBackup);
        using var lease = store.AcquireWriteLock();
        var repository = new ConfigurationRepository(store);
        var original = repository.ReadCurrent();
        var proposal = original.Snapshot.Configuration with { State = original.Snapshot.Configuration.State with { RatingRequests = 99 } };
        using (var reader = new FileStream(Path.Combine(this._directory, "current.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<IOException>(() => repository.Save(original, proposal, CancellationToken.None));
            Assert.Equal(original.CommitJson, store.ReadCommit());
            Assert.True(store.HasCommitHistory());
        }

        var saved = repository.Save(original, proposal, CancellationToken.None);
        Assert.Equal(99, saved.Snapshot.Configuration.State.RatingRequests);
        Assert.Equal(saved.CommitJson, store.ReadCommit());
        Assert.Single(Directory.GetFiles(Path.Combine(this._directory, "history")));
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void MissingHeadWithHistoryRequiresRecoveryInsteadOfRemigration()
    {
        var store = new FileConfigurationStore(this._directory);
        new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(PersistenceTestData.CustomizedBackup);
        using (store.AcquireWriteLock())
        {
            var repository = new ConfigurationRepository(store);
            var original = repository.ReadCurrent();
            repository.Save(original, original.Snapshot.Configuration with
            {
                State = original.Snapshot.Configuration.State with { RatingRequests = 99 },
            }, CancellationToken.None);
            File.Delete(Path.Combine(this._directory, "current.json"));
        }

        Assert.Throws<InvalidDataException>(() => new ConfigurationMigrationCoordinator(store)
            .MigrateIfNeeded(() => throw new InvalidOperationException("Must not read legacy data.")));
        Assert.Null(store.ReadCommit());
        Assert.Single(Directory.GetFiles(Path.Combine(this._directory, "history")));
    }

    public void Dispose()
    {
        var resolved = Path.GetFullPath(this._directory);
        if (Path.GetDirectoryName(resolved) != this._testParent || Path.GetFileName(resolved) != this._id)
        {
            throw new InvalidOperationException("Refusing to remove a path outside this test's temporary directory.");
        }

        if (Directory.Exists(resolved))
        {
            Directory.Delete(resolved, true);
        }
    }
}
