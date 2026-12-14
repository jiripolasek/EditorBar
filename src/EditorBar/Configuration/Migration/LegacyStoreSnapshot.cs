// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration.Migration;

internal sealed record LegacyStoreSnapshot(
    string CollectionPath,
    ImmutableDictionary<string, LegacyStoredValue> Properties);
