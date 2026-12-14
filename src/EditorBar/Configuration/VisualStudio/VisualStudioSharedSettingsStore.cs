// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JPSoftworks.EditorBar.Configuration.Migration;
using Microsoft.VisualStudio.Settings;

namespace JPSoftworks.EditorBar.Configuration.VisualStudio;

/// <summary>
/// Current DialogPage persistence uses ISettingsManager with dot-separated property monikers,
/// not the old SettingsRegistryPath. This adapter never fills absent properties from defaults.
/// </summary>
internal sealed class VisualStudioSharedSettingsStore : ILegacySettingsStore
{
    private readonly ISettingsManager _store;

    internal VisualStudioSharedSettingsStore(ISettingsManager store)
    {
        this._store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public bool CollectionExists(string collectionPath) => this.GetPropertyNames(collectionPath).Any();

    public IEnumerable<string> GetPropertyNames(string collectionPath)
    {
        var prefix = collectionPath + ".";
        foreach (var name in this._store.NamesStartingWith(prefix))
        {
            if (name == null || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || name.Length == prefix.Length)
            {
                throw new InvalidDataException("The shared legacy store returned an invalid property name.");
            }

            yield return name.Substring(prefix.Length);
        }
    }

    public LegacyStoredValue ReadValue(string collectionPath, string propertyName)
    {
        var result = this._store.TryGetValue<object>(collectionPath + "." + propertyName, out var value);
        if (result != GetValueResult.Success)
        {
            // Even Missing here means that an enumerated key disappeared during capture, not "use a default".
            throw new InvalidDataException("A persisted shared legacy setting could not be read. Original settings must be retained.");
        }

        return LegacySharedValueEncoder.Encode(value);
    }
}
