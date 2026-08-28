// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;

namespace JPSoftworks.EditorBar.Configuration.Migration;

/// <summary>
/// Exhaustive migration inventory. ProfileName is null for values absent from the old automation object.
/// </summary>
internal sealed record LegacySettingDefinition(
    string Name,
    Type ValueType,
    object? DefaultValue,
    ConfigurationScope Scope,
    string Destination,
    string OptionsPage,
    string? ProfileName);
