// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// The current generation and original migration provenance. Only the current marker makes a generation authoritative.
/// </summary>
internal sealed record ConfigurationCommit(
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
