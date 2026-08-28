// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Drawing;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration.Migration;

/// <summary>
/// An immutable raw value from the legacy store. No CLR type names or arbitrary object deserialization.
/// </summary>
internal sealed class LegacyStoredValue
{
    private static readonly object NullValue = new();

    private LegacyStoredValue(LegacyStorageType type, object value)
    {
        this.Type = type;
        this.Value = value;
    }

    internal LegacyStorageType Type { get; }

    internal object Value { get; }

    internal static LegacyStoredValue FromInt32(int value) => new(LegacyStorageType.Int32, value);

    internal static LegacyStoredValue FromInt64(long value) => new(LegacyStorageType.Int64, value);

    internal static LegacyStoredValue FromBoolean(bool value) => new(LegacyStorageType.Boolean, value);

    internal static LegacyStoredValue FromColor(Color value) => new(LegacyStorageType.Color, value);

    internal static LegacyStoredValue FromNull() => new(LegacyStorageType.Null, NullValue);

    internal static LegacyStoredValue FromString(string value)
    {
        if (value == null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        return new LegacyStoredValue(LegacyStorageType.String, value);
    }

    internal static LegacyStoredValue FromBinary(IEnumerable<byte> value)
    {
        if (value == null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        return new LegacyStoredValue(LegacyStorageType.Binary, value.ToImmutableArray());
    }

    internal static LegacyStoredValue FromStrings(IEnumerable<string> value)
    {
        if (value == null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        var strings = value.ToImmutableArray();
        if (strings.Any(item => item == null))
        {
            throw new ArgumentException("A multi-string value cannot contain null entries.", nameof(value));
        }

        return new LegacyStoredValue(LegacyStorageType.MultiString, strings);
    }
}
