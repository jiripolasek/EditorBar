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
    internal static LegacySettingsBackup Read(ILegacySettingsStore localStore, ILegacySettingsStore profileStore)
    {
        if (localStore == null)
        {
            throw new ArgumentNullException(nameof(localStore));
        }

        if (profileStore == null)
        {
            throw new ArgumentNullException(nameof(profileStore));
        }

        return new LegacySettingsBackup(
            LegacySettingsBackup.CurrentSchemaVersion,
            ReadCollection(localStore, LegacySettingsKeys.LocalCollectionPath),
            ReadCollection(profileStore, LegacySettingsKeys.ProfileCollectionPath));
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
