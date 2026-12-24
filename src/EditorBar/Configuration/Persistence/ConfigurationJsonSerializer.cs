// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using JPSoftworks.EditorBar.Configuration.Migration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal static class ConfigurationJsonSerializer
{
    internal static string SerializePortable(PortableConfiguration value)
    {
        ConfigurationValidator.Validate(value);
        return Serialize(value);
    }

    internal static PortableConfiguration DeserializePortable(string json) => ReadPortable(json, out _);

    internal static PortableConfiguration ReadPortable(string json, out string? preUpgradeRoamingHash)
    {
        if (json == null)
        {
            throw new ArgumentNullException(nameof(json));
        }

        try
        {
            var source = StrictJson.Parse(json);
            StrictJson.PreserveFractionalNumbers(source, json);
            preUpgradeRoamingHash = RoamingDocument.PreUpgradeHash(source);
            var document = PortableConfigurationDocumentMigrator.Upgrade(source);
            return DeserializeDocument<PortableConfiguration>(document, ConfigurationSchema.Portable, ConfigurationValidator.Validate);
        }
        catch (Exception exception) when (IsDocumentFormatException(exception))
        {
            // JSON exceptions can embed private profile names or unavailable element IDs in their messages.
            throw new InvalidDataException("Invalid configuration document. Original data must be retained.");
        }
    }

    internal static string SerializeMachine(MachineConfiguration value)
    {
        ConfigurationValidator.Validate(value);
        return Serialize(value);
    }

    internal static MachineConfiguration DeserializeMachine(string json) =>
        Deserialize<MachineConfiguration>(json, ConfigurationSchema.Machine, ConfigurationValidator.Validate, UpgradeMachine);

    private static void UpgradeMachine(JObject document)
    {
        if (StrictJson.Int32(document["schemaVersion"]) == 1)
        {
            document.Add("settingsSync", nameof(SettingsSyncMode.Automatic));
            document["schemaVersion"] = 2;
        }
    }

    internal static string SerializeState(ApplicationState value)
    {
        ConfigurationValidator.Validate(value);
        return Serialize(value);
    }

    internal static ApplicationState DeserializeState(string json) =>
        Deserialize<ApplicationState>(json, ConfigurationSchema.ApplicationState, ConfigurationValidator.Validate, UpgradeState);

    private static void UpgradeState(JObject document)
    {
        if (StrictJson.Int32(document["schemaVersion"]) == 1)
        {
            document.Add("collapsedToolboxGroups", new JArray());
            document["schemaVersion"] = 2;
        }
    }

    internal static string SerializeBackup(LegacySettingsBackup value)
    {
        ValidateBackup(value);
        return Serialize(value);
    }

    internal static LegacySettingsBackup DeserializeBackup(string json) =>
        Deserialize<LegacySettingsBackup>(json, LegacySettingsBackup.CurrentSchemaVersion, ValidateBackup);

    internal static bool BackupsMatch(LegacySettingsBackup original, LegacySettingsBackup current)
    {
        ValidateBackup(original);
        ValidateBackup(current);

        // Property order/JSON formatting is irrelevant; value kinds, values, names and collection identities are not.
        return JToken.DeepEquals(
            StrictJson.Parse(SerializeBackup(original)),
            StrictJson.Parse(SerializeBackup(current)));
    }

    internal static string SerializeCommit(ConfigurationCommit value)
    {
        ValidateCommit(value);
        return Serialize(value);
    }

    internal static ConfigurationCommit DeserializeCommit(string json) =>
        Deserialize<ConfigurationCommit>(json, ConfigurationCommit.CurrentSchemaVersion, ValidateCommit);

    internal static void ValidateGeneration(string generation)
    {
        ConfigurationValidator.Require(Guid.TryParseExact(generation, "N", out _), "generation identity");
    }

    internal static string Serialize<T>(T value)
    {
        using var textWriter = new StringWriter(CultureInfo.InvariantCulture);
        using (var writer = new JsonTextWriter(textWriter))
        {
            StrictJson.CreateSerializer().Serialize(writer, value);
        }

        return textWriter.ToString();
    }

    internal static T Deserialize<T>(string json, int schemaVersion, Action<T> validate, Action<JObject>? upgrade = null)
        where T : class
    {
        if (json == null)
        {
            throw new ArgumentNullException(nameof(json));
        }

        try
        {
            var document = StrictJson.Parse(json);
            upgrade?.Invoke(document);
            return DeserializeDocument(document, schemaVersion, validate);
        }
        catch (Exception exception) when (IsDocumentFormatException(exception))
        {
            // JSON exceptions can embed executable arguments or other private values in their messages.
            throw new InvalidDataException("Invalid configuration document. Original data must be retained.");
        }
    }

    private static T DeserializeDocument<T>(JObject document, int schemaVersion, Action<T> validate)
        where T : class
    {
        var version = StrictJson.Int32(document["schemaVersion"]);
        if (version != schemaVersion)
        {
            throw new InvalidDataException("Unsupported configuration document schema. Original data must be retained.");
        }

        var value = document.ToObject<T>(StrictJson.CreateSerializer());
        ConfigurationValidator.Require(value != null, "document");
        validate(value!);
        return value!;
    }

    private static bool IsDocumentFormatException(Exception exception) =>
        exception is JsonException || exception is ArgumentException || exception is FormatException ||
        exception is OverflowException || exception is InvalidCastException;

    private static void ValidateBackup(LegacySettingsBackup backup)
    {
        ConfigurationValidator.Require(backup != null && LegacySettingsBackup.IsSupportedSchema(backup.SchemaVersion), "backup schema");
        ValidateStore(backup!.Local);
        ValidateStore(backup.Profile);
        ConfigurationValidator.Require(
            !string.Equals(backup.Local.CollectionPath, backup.Profile.CollectionPath, StringComparison.OrdinalIgnoreCase), "legacy source paths");
    }

    private static void ValidateStore(LegacyStoreSnapshot store)
    {
        ConfigurationValidator.Require(store != null && !string.IsNullOrWhiteSpace(store.CollectionPath) && store.Properties != null, "legacy store");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in store!.Properties!)
        {
            ConfigurationValidator.Require(property.Key != null && names.Add(property.Key) && property.Value != null, "legacy property");
        }
    }

    private static void ValidateCommit(ConfigurationCommit commit)
    {
        ConfigurationValidator.Require(commit != null && commit.SchemaVersion == ConfigurationCommit.CurrentSchemaVersion, "commit schema");
        ValidateGeneration(commit!.Generation);
        ConfigurationValidator.Require(commit.LegacySchemaVersion >= 0 && commit.LegacySchemaVersion <= LegacySettingsCatalog.LatestSchemaVersion, "legacy schema");
        ValidateHash(commit.LegacyBackupHash);
        ValidateHash(commit.PortableHash);
        ValidateHash(commit.MachineHash);
        ValidateHash(commit.ApplicationStateHash);
        ValidateNames(commit.ConflictingSettings);
        ValidateNames(commit.UnknownLocalKeys);
        ValidateNames(commit.UnknownProfileKeys);
    }

    internal static void ValidateHash(string hash)
    {
        var valid = hash != null && hash.Length == 64 && hash.All(character =>
            (character >= '0' && character <= '9') || (character >= 'A' && character <= 'F'));
        ConfigurationValidator.Require(valid, "content hash");
    }

    private static void ValidateNames(ImmutableArray<string> names)
    {
        ConfigurationValidator.Require(!names.IsDefault && names.All(name => name != null), "migration property names");
    }
}
