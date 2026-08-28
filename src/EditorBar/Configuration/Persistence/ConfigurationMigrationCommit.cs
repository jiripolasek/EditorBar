// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// The last file published by migration. A generation is not authoritative without this marker.
/// </summary>
internal sealed record ConfigurationMigrationCommit(
    int SchemaVersion,
    string Generation,
    int LegacySchemaVersion,
    string LegacyBackupHash,
    string PortableHash,
    string MachineHash,
    string ApplicationStateHash,
    ImmutableArray<string> ConflictingSettings,
    ImmutableArray<string> UnknownLocalKeys,
    ImmutableArray<string> UnknownProfileKeys)
{
    internal const int CurrentSchemaVersion = 1;
}
