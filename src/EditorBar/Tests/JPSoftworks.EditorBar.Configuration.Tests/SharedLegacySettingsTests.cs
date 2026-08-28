// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using Microsoft.VisualStudio.Settings;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class SharedLegacySettingsTests
{
    private const string ProfilePath = "Actual.Host.AutomationObject";

    public static IEnumerable<object[]> ProfileSettings() => LegacySettingsCatalog.Settings
        .Where(setting => setting.ProfileName != null).Select(setting => new object[] { setting.Name });

    [Theory]
    [MemberData(nameof(ProfileSettings))]
    public void EveryNativeProfileValueSurvivesCaptureBackupAndDecoding(string settingName)
    {
        var definition = LegacySettingsCatalog.Settings.Single(setting => setting.Name == settingName);
        var expected = MigrationTestData.Customized(definition);
        var manager = new TestSettingsManager();
        manager.Values.Add(ProfilePath + "." + definition.ProfileName, expected);
        var captured = Capture(manager);
        var restored = ConfigurationJsonSerializer.DeserializeBackup(ConfigurationJsonSerializer.SerializeBackup(captured));
        var decoded = LegacySettingsDecoder.Decode(restored);
        Assert.Equal(expected, decoded.ProfileValues[definition.ProfileName!]);
        Assert.Single(restored.Profile.Properties);
        Assert.Empty(restored.Local.Properties);
        Assert.Equal(ProfilePath, restored.Profile.CollectionPath);
        Assert.Equal(1, manager.ReadCount);
    }

    [Fact]
    public void AbsentValuesStayAbsentAndFalseIsNotMissing()
    {
        var manager = new TestSettingsManager();
        Assert.Empty(Capture(manager).Profile.Properties);
        manager.Values.Add(ProfilePath + ".Enabled", false);
        manager.Values.Add(ProfilePath + "Other.Enabled", true);
        var backup = Capture(manager);
        Assert.Single(backup.Profile.Properties);
        Assert.False((bool)LegacySettingsDecoder.Decode(backup).ProfileValues["Enabled"]!);
        Assert.Equal(LegacyStorageType.Boolean, backup.Profile.Properties["Enabled"].Type);
    }

    [Theory]
    [InlineData((int)GetValueResult.Missing)]
    [InlineData((int)GetValueResult.Corrupt)]
    [InlineData((int)GetValueResult.IncompatibleType)]
    [InlineData((int)GetValueResult.ObsoleteFormat)]
    [InlineData((int)GetValueResult.UnknownError)]
    public void FailedReadsOfEnumeratedKeysDoNotBecomeDefaults(int result)
    {
        var manager = new TestSettingsManager { ReadResult = (GetValueResult)result };
        manager.Values.Add(ProfilePath + ".Enabled", false);
        Assert.Throws<InvalidDataException>(() => Capture(manager));
    }

    [Theory]
    [InlineData("outside.Enabled")]
    [InlineData(ProfilePath + ".")]
    public void UnexpectedNamesFromTheBackendAreRejected(string name)
    {
        var manager = new TestSettingsManager { EnumeratedNames = [name] };
        Assert.Throws<InvalidDataException>(() => Capture(manager));
    }

    [Fact]
    public void CaseInsensitiveDuplicatesAreNotSilentlyCollapsed()
    {
        var manager = new TestSettingsManager { EnumeratedNames = [ProfilePath + ".Enabled", ProfilePath + ".enabled"] };
        manager.Values.Add(ProfilePath + ".Enabled", true);
        Assert.Throws<InvalidDataException>(() => Capture(manager));
    }

    [Fact]
    public void UnknownSupportedValuesAndExplicitNullRemainInTheBackup()
    {
        var manager = new TestSettingsManager();
        manager.Values.Add(ProfilePath + ".FutureNull", null);
        manager.Values.Add(ProfilePath + ".FutureBinary", new byte[] { 0, 127, 255 });
        manager.Values.Add(ProfilePath + ".FutureStrings", new[] { "", "hello" });
        manager.Values.Add(ProfilePath + ".FutureInteger", ulong.MaxValue);
        var backup = Capture(manager);
        var restored = ConfigurationJsonSerializer.DeserializeBackup(ConfigurationJsonSerializer.SerializeBackup(backup));
        Assert.True(ConfigurationJsonSerializer.BackupsMatch(backup, restored));
        Assert.Equal(LegacyStorageType.Null, restored.Profile.Properties["FutureNull"].Type);
        Assert.Equal(-1L, restored.Profile.Properties["FutureInteger"].Value);
        var migration = LegacyConfigurationMigrator.Migrate(LegacySettingsDecoder.Decode(restored));
        Assert.Equal(4, migration.UnknownProfileKeys.Length);
    }

    [Fact]
    public void NativeColorsKeepAllIdentityKindsIncludingEverySystemColor()
    {
        var colors = Enum.GetValues<KnownColor>().Select(Color.FromKnownColor)
            .Concat(new[] { Color.Empty, Color.FromArgb(0), Color.FromArgb(12345678), Color.FromName("custom-name") });
        foreach (var color in colors)
        {
            var manager = new TestSettingsManager();
            var setting = LegacySettingsCatalog.Settings.First(setting => setting.ProfileName != null && setting.ValueType == typeof(Color));
            manager.Values.Add(ProfilePath + "." + setting.ProfileName, color);
            var backup = Capture(manager);
            var restored = ConfigurationJsonSerializer.DeserializeBackup(ConfigurationJsonSerializer.SerializeBackup(backup));
            Assert.Equal(color, LegacySettingsDecoder.Decode(restored).ProfileValues[setting.ProfileName!]);
        }
    }

    [Fact]
    public void ArbitraryObjectsAndUnrecognizedEnumsCannotEnterTheBackup()
    {
        var manager = new TestSettingsManager();
        manager.Values.Add(ProfilePath + ".FutureObject", new object());
        Assert.Throws<InvalidDataException>(() => Capture(manager));
        manager.Values[ProfilePath + ".FutureObject"] = DayOfWeek.Monday;
        Assert.Throws<InvalidDataException>(() => Capture(manager));
    }

    [Fact]
    public void VersionOnePendingBackupsRemainReadableAndAreNotRewrittenOnRetry()
    {
        var source = PersistenceTestData.CustomizedBackup();
        var originalJson = ConfigurationJsonSerializer.SerializeBackup(source with { SchemaVersion = 1 });
        var store = new InMemoryMigrationStore { Backup = originalJson };
        var outcome = new ConfigurationMigrationCoordinator(store).MigrateIfNeeded(() => source);
        Assert.True(outcome.WasMigrated);
        Assert.Equal(originalJson, store.Backup);
        Assert.DoesNotContain("backup", store.Writes);
        Assert.Equal(1, ConfigurationJsonSerializer.DeserializeBackup(store.Backup!).SchemaVersion);
    }

    [Theory]
    [InlineData("Boolean", "\"false\"")]
    [InlineData("Boolean", "0")]
    [InlineData("Null", "0")]
    [InlineData("Color", "null")]
    [InlineData("Color", "\"red\"")]
    public void NewValueKindsRemainStrictlyTyped(string type, string value)
    {
        var manager = new TestSettingsManager();
        manager.Values.Add(ProfilePath + ".Enabled", false);
        var json = JObject.Parse(ConfigurationJsonSerializer.SerializeBackup(Capture(manager)));
        json["profile"]!["properties"]!["Enabled"] = new JObject { ["type"] = type, ["value"] = JToken.Parse(value) };
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializeBackup(json.ToString()));
    }

    [Fact]
    public void NewKindsCannotMasqueradeAsVersionOneBackups()
    {
        var manager = new TestSettingsManager();
        manager.Values.Add(ProfilePath + ".Enabled", false);
        var json = JObject.Parse(ConfigurationJsonSerializer.SerializeBackup(Capture(manager)));
        json["schemaVersion"] = 1;
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializeBackup(json.ToString()));
    }

    private static LegacySettingsBackup Capture(TestSettingsManager manager) =>
        LegacySettingsReader.Read(new EmptyLocalStore(), new VisualStudioSharedSettingsStore(manager), ProfilePath);

    private sealed class EmptyLocalStore : ILegacySettingsStore
    {
        public bool CollectionExists(string collectionPath) => false;

        public IEnumerable<string> GetPropertyNames(string collectionPath) => throw new InvalidOperationException();

        public LegacyStoredValue ReadValue(string collectionPath, string propertyName) => throw new InvalidOperationException();
    }

    private sealed class TestSettingsManager : ISettingsManager
    {
        internal Dictionary<string, object?> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        internal GetValueResult ReadResult { get; set; } = GetValueResult.Success;

        internal string[]? EnumeratedNames { get; set; }

        internal int ReadCount { get; private set; }

        public string[] NamesStartingWith(string prefix) =>
            this.EnumeratedNames ?? this.Values.Keys.Where(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();

        public GetValueResult TryGetValue<T>(string name, out T value)
        {
            this.ReadCount++;
            value = (T)this.Values[name]!;
            return this.ReadResult;
        }

        public T GetValueOrDefault<T>(string name, T defaultValue = default!) => throw new InvalidOperationException("Defaults are forbidden during capture.");

        public Task SetValueAsync(string name, object value, bool isMachineLocal) => throw new InvalidOperationException("Read-only capture.");

        public ISettingsList GetOrCreateList(string name, bool isMachineLocal) => throw new InvalidOperationException("Read-only capture.");

        public ISettingsSubset GetSubset(string namePattern) => throw new InvalidOperationException("No subscriptions during capture.");

        public void SetSharedStore(IAsyncStringStorage store) => throw new InvalidOperationException("Read-only capture.");

        public void SetOnlineStore(IAsyncStringStorage store) => throw new InvalidOperationException("Read-only capture.");
    }
}
