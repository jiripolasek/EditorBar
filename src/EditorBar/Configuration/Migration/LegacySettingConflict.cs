// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration.Migration;

/// <summary>
/// Both persisted candidates are retained. ProfileValue wins, matching current startup behavior.
/// </summary>
internal sealed record LegacySettingConflict(
    string Name,
    object? LocalValue,
    object? ProfileValue);
