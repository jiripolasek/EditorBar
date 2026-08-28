// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Text;
using JPSoftworks.EditorBar.Configuration.Persistence;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class FileConfigurationMigrationStoreTests : IDisposable
{
    private readonly string _testParent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "EditorBar.Configuration.Tests"));
    private readonly string _id = Guid.NewGuid().ToString("N");
    private readonly string _directory;

    public FileConfigurationMigrationStoreTests()
    {
        this._directory = Path.Combine(this._testParent, this._id);
    }

    [Fact]
    public void RealFilesRoundTripAcrossStoreInstances()
    {
        var first = new ConfigurationMigrationCoordinator(new FileConfigurationMigrationStore(this._directory))
            .MigrateIfNeeded(PersistenceTestData.CustomizedBackup);
        var second = new ConfigurationMigrationCoordinator(new FileConfigurationMigrationStore(this._directory))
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
        var first = new FileConfigurationMigrationStore(this._directory);
        var second = new FileConfigurationMigrationStore(this._directory);
        using (first.AcquireMigrationLock())
        {
            Assert.Throws<IOException>(() => second.AcquireMigrationLock());
        }

        using (second.AcquireMigrationLock())
        {
            Assert.Throws<IOException>(() => first.AcquireMigrationLock());
        }

        using var lease = first.AcquireMigrationLock();
        Assert.NotNull(lease);
    }

    [Fact]
    public void BackupDocumentsAndCommitAreCreateOnly()
    {
        var store = new FileConfigurationMigrationStore(this._directory);
        using var lease = store.AcquireMigrationLock();
        store.WriteLegacyBackup("original");
        Assert.Throws<IOException>(() => store.WriteLegacyBackup("replacement"));
        Assert.Equal("original", store.ReadLegacyBackup());
        var generation = Guid.NewGuid().ToString("N");
        store.WriteDocument(generation, ConfigurationScope.Portable, "first document");
        Assert.Throws<IOException>(() => store.WriteDocument(generation, ConfigurationScope.Portable, "second document"));
        Assert.Equal("first document", store.ReadDocument(generation, ConfigurationScope.Portable));
        store.WriteCommit("first commit");
        Assert.Throws<IOException>(() => store.WriteCommit("second commit"));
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
        var store = new FileConfigurationMigrationStore(this._directory);
        using var lease = store.AcquireMigrationLock();
        Assert.Throws<InvalidDataException>(() => store.ReadDocument(generation, ConfigurationScope.Portable));
        Assert.Throws<InvalidDataException>(() => store.WriteDocument(generation, ConfigurationScope.Portable, "data"));
        Assert.Equal(new[] { "migration.lock" }, Directory.GetFiles(this._directory).Select(Path.GetFileName));
    }

    [Fact]
    public void OnlyTheThreeConfigurationScopesHaveDocumentPaths()
    {
        var store = new FileConfigurationMigrationStore(this._directory);
        using var lease = store.AcquireMigrationLock();
        Assert.Throws<ArgumentOutOfRangeException>(() => store.WriteDocument(Guid.NewGuid().ToString("N"), ConfigurationScope.MigrationMetadata, "data"));
    }

    [Fact]
    public void AnOrphanGenerationAndPartialTemporaryFileAreNotACommit()
    {
        var store = new FileConfigurationMigrationStore(this._directory);
        var orphan = Guid.NewGuid().ToString("N");
        var temporary = Path.Combine(this._directory, "current.json.interrupted.tmp");
        using (store.AcquireMigrationLock())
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
        var store = new FileConfigurationMigrationStore(this._directory);
        var result = new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(PersistenceTestData.CustomizedBackup);
        var marker = File.ReadAllBytes(Path.Combine(this._directory, "current.json"));
        File.Delete(Path.Combine(this._directory, "generations", result.Commit.Generation, "machine.json"));
        Assert.Throws<FileNotFoundException>(() => new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(() => throw new InvalidOperationException()));
        Assert.Equal(marker, File.ReadAllBytes(Path.Combine(this._directory, "current.json")));
    }

    [Fact]
    public void AnUnreadableMarkerIsNotTreatedAsAbsent()
    {
        var store = new FileConfigurationMigrationStore(this._directory);
        using (store.AcquireMigrationLock())
        {
            Directory.CreateDirectory(Path.Combine(this._directory, "current.json"));
        }

        Assert.Throws<UnauthorizedAccessException>(() => new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(() => throw new InvalidOperationException()));
    }

    [Fact]
    public void MissingFilesAreTheOnlyNormalEmptyState()
    {
        var store = new FileConfigurationMigrationStore(this._directory);
        using var lease = store.AcquireMigrationLock();
        Assert.Null(store.ReadCommit());
        Assert.Null(store.ReadLegacyBackup());
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative")]
    public void RootDirectoryMustBeExplicitAndAbsolute(string directory)
    {
        Assert.Throws<ArgumentException>(() => new FileConfigurationMigrationStore(directory));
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
