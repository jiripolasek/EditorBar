// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration.Migration;

/// <summary>
/// A migration proposal, not a committed migration. Source must be backed up before activation.
/// </summary>
internal sealed record LegacyMigrationResult(
    EditorBarConfiguration Configuration,
    int SourceSchemaVersion,
    LegacySettingsSnapshot Source,
    ImmutableArray<LegacySettingConflict> Conflicts,
    ImmutableArray<string> UnknownLocalKeys,
    ImmutableArray<string> UnknownProfileKeys);
