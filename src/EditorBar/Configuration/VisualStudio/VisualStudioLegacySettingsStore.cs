// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using JPSoftworks.EditorBar.Configuration.Migration;
using Microsoft.VisualStudio.Settings;

namespace JPSoftworks.EditorBar.Configuration.VisualStudio;

/// <summary>
/// Wrap a read-only UserSettings store supplied by the host. Does not create collections, instantiate option models,
/// or select a Visual Studio hive. Call the synchronous capture before the legacy startup code changes either store.
/// </summary>
internal sealed class VisualStudioLegacySettingsStore : ILegacySettingsStore
{
    private readonly SettingsStore _store;

    internal VisualStudioLegacySettingsStore(SettingsStore store)
    {
        this._store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public bool CollectionExists(string collectionPath) => this._store.CollectionExists(collectionPath);

    public IEnumerable<string> GetPropertyNames(string collectionPath) => this._store.GetPropertyNames(collectionPath);

    public LegacyStoredValue ReadValue(string collectionPath, string propertyName)
    {
        var type = this._store.GetPropertyType(collectionPath, propertyName);
        switch (type)
        {
            case SettingsType.Int32:
                return LegacyStoredValue.FromInt32(unchecked((int)this._store.GetUInt32(collectionPath, propertyName)));
            case SettingsType.Int64:
                return LegacyStoredValue.FromInt64(unchecked((long)this._store.GetUInt64(collectionPath, propertyName)));
            case SettingsType.String:
                return LegacyStoredValue.FromString(this._store.GetString(collectionPath, propertyName));
            case SettingsType.Binary:
                using (var stream = this._store.GetMemoryStream(collectionPath, propertyName))
                {
                    return LegacyStoredValue.FromBinary(stream.ToArray());
                }

            default:
                // MultiString is available only in newer versions of the shell.
                if (type.ToString() == "MultiString" &&
                    typeof(SettingsStore).GetMethod("GetStrings", [typeof(string), typeof(string)])
                        ?.Invoke(this._store, [collectionPath, propertyName]) is IEnumerable<string> values)
                {
                    return LegacyStoredValue.FromStrings(values);
                }

                throw new InvalidDataException("Unsupported legacy storage type. Original settings must be retained.");
        }
    }
}
