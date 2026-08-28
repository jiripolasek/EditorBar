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

    internal static LegacySettingsBackup Read(ILegacySettingsStore store, string profileCollectionPath) =>
        Read(store, store, profileCollectionPath);

    // The caller supplies the actual backend and path, not a UI label or a default-initialized automation object.
    internal static LegacySettingsBackup Read(ILegacySettingsStore localStore, ILegacySettingsStore profileStore, string profileCollectionPath)
    {
        if (localStore == null)
        {
            throw new ArgumentNullException(nameof(localStore));
        }

        if (profileStore == null)
        {
            throw new ArgumentNullException(nameof(profileStore));
        }

        if (string.IsNullOrWhiteSpace(profileCollectionPath) ||
            string.Equals(profileCollectionPath, LocalCollectionPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The separate legacy profile collection path is required.", nameof(profileCollectionPath));
        }

        return new LegacySettingsBackup(
            LegacySettingsBackup.CurrentSchemaVersion,
            ReadCollection(localStore, LocalCollectionPath),
            ReadCollection(profileStore, profileCollectionPath));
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
