// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Generic;

namespace JPSoftworks.EditorBar.Configuration.Migration;

/// <summary>
/// Read-only access to actually persisted legacy values. Errors must propagate, not appear as an empty store.
/// </summary>
internal interface ILegacySettingsStore
{
    bool CollectionExists(string collectionPath);

    IEnumerable<string> GetPropertyNames(string collectionPath);

    LegacyStoredValue ReadValue(string collectionPath, string propertyName);
}
