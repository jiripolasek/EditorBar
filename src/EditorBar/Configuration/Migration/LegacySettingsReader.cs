// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;

namespace JPSoftworks.EditorBar.Configuration.Migration;

internal static class LegacySettingsReader
{
    internal const string LocalCollectionPath = "JPSoftworks.EditorBar.Options.GeneralPage";

    // The caller must supply the actual DialogPage.SettingsRegistryPath. Do not infer it from the UI page label.
    internal static LegacySettingsBackup Read(ILegacySettingsStore store, string profileCollectionPath)
    {
        if (store == null)
        {
            throw new ArgumentNullException(nameof(store));
        }

        if (string.IsNullOrWhiteSpace(profileCollectionPath) ||
            string.Equals(profileCollectionPath, LocalCollectionPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The separate legacy profile collection path is required.", nameof(profileCollectionPath));
        }

        return new LegacySettingsBackup(
            LegacySettingsBackup.CurrentSchemaVersion,
            ReadCollection(store, LocalCollectionPath),
            ReadCollection(store, profileCollectionPath));
    }

    private static LegacyStoreSnapshot ReadCollection(ILegacySettingsStore store, string collectionPath)
    {
        var properties = ImmutableDictionary.CreateBuilder<string, LegacyStoredValue>(StringComparer.Ordinal);
        if (store.CollectionExists(collectionPath))
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in store.GetPropertyNames(collectionPath))
            {
                if (name == null || !names.Add(name))
                {
                    throw new InvalidDataException("The legacy store contains ambiguous property names.");
                }

                properties.Add(name, store.ReadValue(collectionPath, name));
            }
        }

        return new LegacyStoreSnapshot(collectionPath, properties.ToImmutable());
    }
}
