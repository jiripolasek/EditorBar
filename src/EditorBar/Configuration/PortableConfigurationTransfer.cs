// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// One strict, portable-only payload for settings files and future roaming transport.
/// Import requires a baseline so a received document cannot silently replace concurrent local edits.
/// </summary>
internal sealed class PortableConfigurationTransfer
{
    private readonly ConfigurationService _service;

    internal PortableConfigurationTransfer(ConfigurationService service)
    {
        this._service = service ?? throw new ArgumentNullException(nameof(service));
    }

    internal string Export() => ConfigurationJsonSerializer.SerializePortable(this._service.Current.Configuration.Portable);

    internal Task<ConfigurationSnapshot> ImportLegacyAsync(
        Func<string, string?> readSetting,
        ConfigurationSnapshot baseline,
        CancellationToken cancellationToken = default)
    {
        var values = ImmutableDictionary.CreateBuilder<string, LegacyStoredValue>();
        foreach (var setting in LegacySettingsCatalog.Settings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (setting.Scope != ConfigurationScope.Portable || setting.ProfileName is not { } name)
            {
                continue;
            }

            var value = readSetting(name);
            if (value != null)
            {
                values.Add(name, LegacyStoredValue.FromString(value));
            }
            else if (name != "MemberTreeSearchResultViewDefault")
            {
                // This was the only portable property added between the 4.0 and 4.5 exports.
                throw new InvalidDataException("Incomplete legacy Editor Bar settings. No preferences were replaced.");
            }
        }

        var backup = new LegacySettingsBackup(
            LegacySettingsBackup.CurrentSchemaVersion,
            new LegacyStoreSnapshot("Local", ImmutableDictionary<string, LegacyStoredValue>.Empty),
            new LegacyStoreSnapshot("Profile", values.ToImmutable()));
        var imported = LegacyConfigurationMigrator.Migrate(LegacySettingsDecoder.Decode(backup));
        return this._service.SaveAsync(new ConfigurationEdit(baseline, Portable: imported.Configuration.Portable), cancellationToken);
    }

    internal Task<ConfigurationSnapshot> ImportAsync(
        string contents,
        ConfigurationSnapshot baseline,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var portable = ConfigurationJsonSerializer.DeserializePortable(contents);
        return this._service.SaveAsync(new ConfigurationEdit(baseline, Portable: portable), cancellationToken);
    }
}
