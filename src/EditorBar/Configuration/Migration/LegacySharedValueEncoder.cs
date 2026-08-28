// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration.Migration;

/// <summary>
/// Captures values materialized by the host settings API without putting arbitrary CLR objects/types in the backup.
/// Known option enums retain their underlying integer; their declared type is fixed by the legacy catalog.
/// Unsupported values stop migration instead of being dropped.
/// </summary>
internal static class LegacySharedValueEncoder
{
    private static readonly HashSet<Type> EnumTypes = new(LegacySettingsCatalog.Settings.Select(setting => setting.ValueType).Where(type => type.IsEnum));

    internal static LegacyStoredValue Encode(object? value) => value switch
    {
        null => LegacyStoredValue.FromNull(),
        bool boolean => LegacyStoredValue.FromBoolean(boolean),
        int number => LegacyStoredValue.FromInt32(number),
        uint number => LegacyStoredValue.FromInt32(unchecked((int)number)),
        long number => LegacyStoredValue.FromInt64(number),
        ulong number => LegacyStoredValue.FromInt64(unchecked((long)number)),
        string text => LegacyStoredValue.FromString(text),
        Color color => LegacyStoredValue.FromColor(color),
        byte[] bytes => LegacyStoredValue.FromBinary(bytes),
        string[] strings => LegacyStoredValue.FromStrings(strings),
        Enum enumeration when EnumTypes.Contains(enumeration.GetType()) => LegacyStoredValue.FromInt32(Convert.ToInt32(enumeration)),
        _ => throw new InvalidDataException("Unsupported shared legacy value type. Original settings must be retained."),
    };
}
