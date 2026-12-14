// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class LegacyFileActionTests
{
    [Theory]
    [InlineData(2, 0, FileAction.None)]
    [InlineData(3, 1, FileAction.OpenContainingFolder)]
    [InlineData(3, 2, FileAction.OpenInExternalEditor)]
    [InlineData(0, 3, FileAction.CopyRelativePath)]
    [InlineData(0, 4, FileAction.CopyAbsolutePath)]
    [InlineData(2, 3, FileAction.CopyRelativePath)]
    [InlineData(2, 4, FileAction.CopyAbsolutePath)]
    [InlineData(2, 5, FileAction.OpenInDefaultEditor)]
    [InlineData(3, 3, FileAction.CopyRelativePath)]
    [InlineData(3, 4, FileAction.CopyAbsolutePath)]
    [InlineData(3, 5, FileAction.OpenInDefaultEditor)]
    [InlineData(8, 3, FileAction.OpenInTerminal)]
    [InlineData(8, 4, FileAction.CopyRelativePath)]
    [InlineData(9, 5, FileAction.CopyAbsolutePath)]
    [InlineData(9, 6, FileAction.OpenInDefaultEditor)]
    public async Task LegacyFileActionRetainsOriginalMeaning(int schema, int wireValue, FileAction expected)
    {
        var local = new Dictionary<string, LegacyStoredValue>
        {
            ["ShowPathRelativeToSolutionRoot"] = LegacyStoredValue.FromInt32(0),
            ["FileAction"] = LegacyStoredValue.FromInt32(wireValue),
            ["AlternateFileAction"] = LegacyStoredValue.FromInt32(wireValue),
        };

        if (schema > 0)
        {
            local["FileLabelStyle"] = LegacyStoredValue.FromInt32(0);
            local["Version"] = LegacyStoredValue.FromInt32(schema);
        }

        var backup = PersistenceTestData.Backup(local);
        var store = new InMemoryMigrationStore();
        var migrator = new ConfigurationMigrationCoordinator(store);
        await migrator.MigrateForTestAsync(() => backup);
        var persisted = await migrator.MigrateForTestAsync(() => throw new InvalidOperationException());
        var profile = persisted.Configuration.Portable.Profiles.Single();
        var label = LayoutElementTestData.Settings<FileLabelElementSettings>(profile, BuiltInElementIds.FileLabel);
        Assert.Equal(expected, label.DoubleClickAction);
        Assert.Equal(expected, label.ControlDoubleClickAction);
        Assert.Equal(wireValue, ConfigurationJsonSerializer.DeserializeBackup(store.Backup!).Local.Properties["FileAction"].Value);
    }

    [Fact]
    public void SharedActionsKeepModernValuesAndOverrideOnlyTheirLocalCounterpart()
    {
        var backup = PersistenceTestData.Backup(
            new Dictionary<string, LegacyStoredValue>
            {
                ["Version"] = LegacyStoredValue.FromInt32(3),
                ["FileAction"] = LegacyStoredValue.FromInt32(3),
                ["alternatefileaction"] = LegacyStoredValue.FromInt32(5),
                ["FileLabelStyle"] = LegacyStoredValue.FromInt32(0),
            },
            new Dictionary<string, LegacyStoredValue> { ["FileAction"] = LegacyStoredValue.FromInt32(3) });

        var result = LegacyConfigurationMigrator.Migrate(LegacySettingsDecoder.Decode(backup));
        var profile = Assert.Single(result.Configuration.Portable.Profiles);
        var label = LayoutElementTestData.Settings<FileLabelElementSettings>(profile, BuiltInElementIds.FileLabel);
        Assert.Equal(FileAction.OpenInTerminal, label.DoubleClickAction);
        Assert.Equal(FileAction.OpenInDefaultEditor, label.ControlDoubleClickAction);
        Assert.Equal(FileAction.CopyRelativePath, Assert.Single(result.Conflicts).LocalValue);
    }

    [Fact]
    public void NewerReleaseMetadataPreventsRemappingIfTheSchemaKeyWasLost()
    {
        var backup = PersistenceTestData.Backup(new Dictionary<string, LegacyStoredValue>
        {
            ["VsixVersion"] = LegacyStoredValue.FromString("4.5.0"),
            ["FileAction"] = LegacyStoredValue.FromInt32(3),
        });

        Assert.Equal(FileAction.OpenInTerminal, LegacySettingsDecoder.Decode(backup).LocalValues["FileAction"]);
    }

    [Fact]
    public void UnknownHistoricalOrdinalCannotBecomeANewerAction()
    {
        var backup = PersistenceTestData.Backup(new Dictionary<string, LegacyStoredValue>
        {
            ["Version"] = LegacyStoredValue.FromInt32(3),
            ["AlternateFileAction"] = LegacyStoredValue.FromInt32(6),
        });

        Assert.Throws<InvalidDataException>(() => LegacySettingsDecoder.Decode(backup));
    }
}
