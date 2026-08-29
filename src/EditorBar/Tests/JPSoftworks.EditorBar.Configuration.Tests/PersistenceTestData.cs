// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.ComponentModel;
using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration.Tests;

internal static class PersistenceTestData
{
    internal const string ProfilePath = "DialogPage\\JPSoftworks.EditorBar.Options.GeneralOptionPageSettings";

    internal static LegacySettingsBackup Backup(
        IReadOnlyDictionary<string, LegacyStoredValue>? local = null,
        IReadOnlyDictionary<string, LegacyStoredValue>? profile = null)
    {
        return new LegacySettingsBackup(
            LegacySettingsBackup.CurrentSchemaVersion,
            new LegacyStoreSnapshot(LegacySettingsReader.LocalCollectionPath,
                (local ?? new Dictionary<string, LegacyStoredValue>()).ToImmutableDictionary(StringComparer.Ordinal)),
            new LegacyStoreSnapshot(ProfilePath,
                (profile ?? new Dictionary<string, LegacyStoredValue>()).ToImmutableDictionary(StringComparer.Ordinal)));
    }

    internal static LegacySettingsBackup CustomizedBackup()
    {
        return Backup(LegacySettingsCatalog.Settings.ToDictionary(setting => setting.Name, setting => LocalValue(MigrationTestData.Customized(setting))));
    }

    internal static LegacyStoredValue LocalValue(object? value) => value switch
    {
        null => LegacyStoredValue.FromString(string.Empty),
        string text => LegacyStoredValue.FromString(text),
        bool enabled => LegacyStoredValue.FromInt32(enabled ? 1 : 0),
        int number => LegacyStoredValue.FromInt32(number),
        Color color => LegacyStoredValue.FromInt32(color.ToArgb()),
        Enum enumeration => LegacyStoredValue.FromInt32(Convert.ToInt32(enumeration)),
        _ => throw new NotSupportedException(),
    };

    internal static LegacyStoredValue ProfileValue(object value) =>
        LegacyStoredValue.FromString(TypeDescriptor.GetConverter(value.GetType()).ConvertToInvariantString(value)!);

    internal static EditorBarConfiguration Configuration() =>
        LegacyConfigurationMigrator.Migrate(LegacySettingsDecoder.Decode(CustomizedBackup())).Configuration;

    internal static string PortableJson(EditorBarConfiguration configuration) => ConfigurationJsonSerializer.SerializePortable(configuration.Portable);
}

internal static class ConfigurationMigrationCoordinatorTestExtensions
{
    internal static Task<ConfigurationMigrationOutcome> MigrateForTestAsync(
        this ConfigurationMigrationCoordinator coordinator,
        Func<LegacySettingsBackup> readLegacySettings) =>
        coordinator.MigrateIfNeededAsync(
            _ => Task.FromResult(readLegacySettings()),
            CancellationToken.None);
}
