// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class LegacyStorageTests
{
    public static IEnumerable<object[]> LocalKeys() => LegacySettingsCatalog.Settings.Select(setting => new object[] { setting.Name });

    public static IEnumerable<object[]> ProfileKeys() => LegacySettingsCatalog.Settings.Where(setting => setting.ProfileName != null).Select(setting => new object[] { setting.Name });

    [Theory]
    [MemberData(nameof(LocalKeys))]
    public void EveryKnownLocalStorageTypeDecodes(string name)
    {
        var definition = LegacySettingsCatalog.ByName[name];
        var expected = MigrationTestData.Customized(definition);
        var backup = PersistenceTestData.Backup(new Dictionary<string, LegacyStoredValue> { [name] = PersistenceTestData.LocalValue(expected) });
        var decoded = LegacySettingsDecoder.Decode(backup);
        Assert.Equal(expected, decoded.LocalValues[name]);
        Assert.Single(decoded.LocalValues);
        Assert.Empty(decoded.ProfileValues);
    }

    [Theory]
    [MemberData(nameof(ProfileKeys))]
    public void EveryKnownProfileStringDecodesUsingItsActualTypeConverter(string name)
    {
        var definition = LegacySettingsCatalog.ByName[name];
        var expected = MigrationTestData.Customized(definition)!;
        var backup = PersistenceTestData.Backup(profile: new Dictionary<string, LegacyStoredValue> { [definition.ProfileName!] = PersistenceTestData.ProfileValue(expected) });
        var decoded = LegacySettingsDecoder.Decode(backup);
        Assert.Equal(expected, decoded.ProfileValues[definition.ProfileName!]);
        Assert.Empty(decoded.LocalValues);
        Assert.Single(decoded.ProfileValues);
    }

    [Fact]
    public void CaptureReadsOnlyPersistedKeysAndPreservesUnknownData()
    {
        var backup = PersistenceTestData.Backup(
            new Dictionary<string, LegacyStoredValue> { ["Version"] = LegacyStoredValue.FromInt32(9), ["unknown"] = LegacyStoredValue.FromBinary([0, 255]) },
            new Dictionary<string, LegacyStoredValue> { ["Enabled"] = LegacyStoredValue.FromString("False") });
        var store = new ReadOnlyStore(backup);
        var captured = LegacySettingsReader.Read(store, store);
        Assert.Equal(3, store.ReadCount);
        Assert.Equal(2, captured.Local.Properties.Count);
        Assert.Single(captured.Profile.Properties);
        var decoded = LegacySettingsDecoder.Decode(captured);
        Assert.DoesNotContain("Enabled", decoded.LocalValues.Keys);
        Assert.False((bool)decoded.ProfileValues["Enabled"]!);
        Assert.IsType<LegacyStoredValue>(decoded.LocalValues["unknown"]);
    }

    [Fact]
    public void MissingCollectionsRemainMissingWithoutFillingDefaults()
    {
        var store = new ReadOnlyStore(PersistenceTestData.Backup()) { Exists = false };
        var captured = LegacySettingsReader.Read(store, store);
        Assert.Empty(captured.Local.Properties);
        Assert.Empty(captured.Profile.Properties);
        Assert.Equal(0, store.ReadCount);
        Assert.False(LegacySettingsDecoder.Decode(captured).HasPriorLocalInstallation);
    }

    [Fact]
    public void UnreadableStoresDoNotLookLikeFreshInstalls()
    {
        var store = new ReadOnlyStore(PersistenceTestData.CustomizedBackup()) { Error = new UnauthorizedAccessException("unavailable") };
        Assert.Throws<UnauthorizedAccessException>(() => LegacySettingsReader.Read(store, store));
    }

    [Fact]
    public void CaptureAndAutoloadUseTheOriginalStorageKeys()
    {
        var store = new ReadOnlyStore(PersistenceTestData.Backup());
        var captured = LegacySettingsReader.Read(store, store);
        Assert.Equal("JPSoftworks.EditorBar.Options.GeneralPage", captured.Local.CollectionPath);
        Assert.Equal("JPSoftworks.EditorBar.Options.GeneralOptionPageSettings", captured.Profile.CollectionPath);
        Assert.Equal("Enabled", LegacySettingsKeys.Enabled);
        Assert.Equal(@"JPSoftworks.EditorBar.Options.GeneralPage\Enabled", LegacySettingsKeys.EnabledPath);
    }

    [Fact]
    public void RegistryNameMatchingIsCaseInsensitiveButTheBackupRetainsOriginalNames()
    {
        var backup = PersistenceTestData.Backup(
            new Dictionary<string, LegacyStoredValue> { ["eNaBlEd"] = LegacyStoredValue.FromInt32(0) },
            new Dictionary<string, LegacyStoredValue> { ["dArKsOlUtIoNbAcKgRoUnD"] = LegacyStoredValue.FromString("Red") });
        var decoded = LegacySettingsDecoder.Decode(backup);
        Assert.False((bool)decoded.LocalValues["Enabled"]!);
        Assert.Equal(Color.Red, decoded.ProfileValues["DarkSolutionBackground"]);
        Assert.Contains("eNaBlEd", backup.Local.Properties.Keys);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(-1, true)]
    [InlineData(123, true)]
    public void BooleanDecodingMatchesSettingsStoreNonZeroSemantics(int value, bool expected)
    {
        var source = PersistenceTestData.Backup(new Dictionary<string, LegacyStoredValue> { ["Enabled"] = LegacyStoredValue.FromInt32(value) });
        Assert.Equal(expected, LegacySettingsDecoder.Decode(source).LocalValues["Enabled"]);
    }

    [Fact]
    public void OldArgbOnlyStorageDoesNotInventNamedOrEmptyColorIdentity()
    {
        var source = PersistenceTestData.Backup(new Dictionary<string, LegacyStoredValue> { ["SolutionBackground"] = LegacyStoredValue.FromInt32(0) });
        var color = (Color)LegacySettingsDecoder.Decode(source).LocalValues["SolutionBackground"]!;
        Assert.Equal(Color.FromArgb(0), color);
        Assert.False(color.IsEmpty);
    }

    [Theory]
    [InlineData("", true, false)]
    [InlineData("Red", false, true)]
    [InlineData("Control", false, true)]
    public void ProfileColorsPreserveTypeConverterIdentity(string value, bool empty, bool known)
    {
        var source = PersistenceTestData.Backup(profile: new Dictionary<string, LegacyStoredValue> { ["DarkSolutionBackground"] = LegacyStoredValue.FromString(value) });
        var color = (Color)LegacySettingsDecoder.Decode(source).ProfileValues["DarkSolutionBackground"]!;
        Assert.Equal(empty, color.IsEmpty);
        Assert.Equal(known, color.IsKnownColor);
    }

    [Fact]
    public void EveryRawStorageKindRoundTripsIncludingUnknownKeysAndFullWidthIntegers()
    {
        var data = new Dictionary<string, LegacyStoredValue>
        {
            ["negative"] = LegacyStoredValue.FromInt32(int.MinValue),
            ["positive"] = LegacyStoredValue.FromInt32(int.MaxValue),
            ["wide-negative"] = LegacyStoredValue.FromInt64(long.MinValue),
            ["wide-positive"] = LegacyStoredValue.FromInt64(long.MaxValue),
            ["empty"] = LegacyStoredValue.FromString(string.Empty),
            ["unicode"] = LegacyStoredValue.FromString("Žluťoučký 🦊\r\n\t\0 quoted \"data\""),
            ["binary"] = LegacyStoredValue.FromBinary([0, 127, 255]),
            ["empty-binary"] = LegacyStoredValue.FromBinary([]),
            ["strings"] = LegacyStoredValue.FromStrings(["one", "", "český"]),
            ["empty-strings"] = LegacyStoredValue.FromStrings([]),
        };
        var original = PersistenceTestData.Backup(data, data);
        var restored = ConfigurationJsonSerializer.DeserializeBackup(ConfigurationJsonSerializer.SerializeBackup(original));
        Assert.Equal(original.Local.CollectionPath, restored.Local.CollectionPath);
        Assert.Equal(original.Profile.CollectionPath, restored.Profile.CollectionPath);
        foreach (var property in data)
        {
            Assert.Equal(property.Value.Type, restored.Local.Properties[property.Key].Type);
            AssertRawEqual(property.Value, restored.Local.Properties[property.Key]);
            AssertRawEqual(property.Value, restored.Profile.Properties[property.Key]);
        }
    }

    [Fact]
    public void RawSnapshotsDoNotRetainMutableArrays()
    {
        var bytes = new byte[] { 1, 2 };
        var strings = new[] { "one", "two" };
        var binary = LegacyStoredValue.FromBinary(bytes);
        var multiString = LegacyStoredValue.FromStrings(strings);
        bytes[0] = 255;
        strings[0] = "changed";
        Assert.Equal(new byte[] { 1, 2 }, (ImmutableArray<byte>)binary.Value);
        Assert.Equal(new[] { "one", "two" }, (ImmutableArray<string>)multiString.Value);
    }

    [Fact]
    public void DriftComparisonUsesRawValuesRatherThanArrayIdentityOrPropertyOrder()
    {
        var first = PersistenceTestData.Backup(new Dictionary<string, LegacyStoredValue>
        {
            ["one"] = LegacyStoredValue.FromBinary([1, 2]),
            ["two"] = LegacyStoredValue.FromStrings(["value", ""]),
        });
        var second = PersistenceTestData.Backup(new Dictionary<string, LegacyStoredValue>
        {
            ["two"] = LegacyStoredValue.FromStrings(["value", ""]),
            ["one"] = LegacyStoredValue.FromBinary([1, 2]),
        });
        Assert.True(ConfigurationJsonSerializer.BackupsMatch(first, second));
        Assert.False(ConfigurationJsonSerializer.BackupsMatch(first, second with
        {
            Local = second.Local with { Properties = second.Local.Properties.SetItem("one", LegacyStoredValue.FromBinary([2, 1])) },
        }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BadKnownValuesFailWithoutLeakingThePrivateValue(bool profile)
    {
        var bad = new Dictionary<string, LegacyStoredValue> { ["Enabled"] = LegacyStoredValue.FromString("secret-token-from-command") };
        var source = profile ? PersistenceTestData.Backup(profile: bad) : PersistenceTestData.Backup(bad);
        var error = Assert.Throws<InvalidDataException>(() => LegacySettingsDecoder.Decode(source));
        Assert.DoesNotContain("secret-token", error.ToString());
    }

    [Theory]
    [InlineData("schema")]
    [InlineData("unknown-kind")]
    [InlineData("null")]
    [InlineData("wrong-type")]
    [InlineData("missing-value")]
    [InlineData("duplicate-name")]
    public void InvalidBackupDocumentsAreNotPartiallyAccepted(string damage)
    {
        var json = JObject.Parse(ConfigurationJsonSerializer.SerializeBackup(PersistenceTestData.CustomizedBackup()));
        var properties = (JObject)json["local"]!["properties"]!;
        var enabled = properties["Enabled"]!;
        switch (damage)
        {
            case "schema": json["schemaVersion"] = LegacySettingsBackup.CurrentSchemaVersion + 1; break;
            case "unknown-kind": enabled["type"] = "ClrObject"; break;
            case "null": properties["Enabled"] = null; break;
            case "wrong-type": enabled["value"] = "1"; break;
            case "missing-value": ((JObject)enabled).Remove("value"); break;
            case "duplicate-name": properties["ENABLED"] = enabled.DeepClone(); break;
        }

        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializeBackup(json.ToString()));
    }

    private static void AssertRawEqual(LegacyStoredValue expected, LegacyStoredValue actual)
    {
        if (expected.Type == LegacyStorageType.Binary)
        {
            Assert.Equal(((ImmutableArray<byte>)expected.Value).ToArray(), ((ImmutableArray<byte>)actual.Value).ToArray());
        }
        else if (expected.Type == LegacyStorageType.MultiString)
        {
            Assert.Equal(((ImmutableArray<string>)expected.Value).ToArray(), ((ImmutableArray<string>)actual.Value).ToArray());
        }
        else
        {
            Assert.Equal(expected.Value, actual.Value);
        }
    }

    private sealed class ReadOnlyStore(LegacySettingsBackup backup) : ILegacySettingsStore
    {
        internal int ReadCount { get; private set; }

        internal bool Exists { get; init; } = true;

        internal Exception? Error { get; init; }

        public bool CollectionExists(string collectionPath)
        {
            if (this.Error != null)
            {
                throw this.Error;
            }

            return this.Exists;
        }

        public IEnumerable<string> GetPropertyNames(string collectionPath) => this.Collection(collectionPath).Properties.Keys;

        public LegacyStoredValue ReadValue(string collectionPath, string propertyName)
        {
            this.ReadCount++;
            return this.Collection(collectionPath).Properties[propertyName];
        }

        private LegacyStoreSnapshot Collection(string collectionPath) =>
            collectionPath == LegacySettingsKeys.LocalCollectionPath ? backup.Local : backup.Profile;
    }
}
