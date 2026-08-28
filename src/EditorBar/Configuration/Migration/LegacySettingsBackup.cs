// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration.Migration;

/// <summary>
/// Local recovery data, including machine paths, conflicts and unknown keys. Never export or roam this document.
/// </summary>
internal sealed record LegacySettingsBackup(
    int SchemaVersion,
    LegacyStoreSnapshot Local,
    LegacyStoreSnapshot Profile)
{
    internal const int CurrentSchemaVersion = 2;

    internal static bool IsSupportedSchema(int version) => version == 1 || version == CurrentSchemaVersion;
}
