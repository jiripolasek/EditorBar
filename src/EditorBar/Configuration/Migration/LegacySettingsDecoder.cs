// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration.Migration;

internal static class LegacySettingsDecoder
{
    internal static LegacySettingsSnapshot Decode(LegacySettingsBackup backup)
    {
        if (backup == null)
        {
            throw new ArgumentNullException(nameof(backup));
        }

        if (!LegacySettingsBackup.IsSupportedSchema(backup.SchemaVersion))
        {
            throw new InvalidDataException("Unsupported legacy backup schema.");
        }

        return new LegacySettingsSnapshot(DecodeStore(backup.Local, false), DecodeStore(backup.Profile, true));
    }

    private static Dictionary<string, object?> DecodeStore(LegacyStoreSnapshot source, bool profile)
    {
        var definitions = LegacySettingsCatalog.Settings
            .Where(setting => !profile || setting.ProfileName != null)
            .ToDictionary(setting => profile ? setting.ProfileName! : setting.Name, StringComparer.OrdinalIgnoreCase);
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in source.Properties)
        {
            if (!definitions.TryGetValue(property.Key, out var definition))
            {
                values.Add(property.Key, property.Value);
                continue;
            }

            var name = profile ? definition.ProfileName! : definition.Name;
            try
            {
                // Both legacy stores have case-insensitive names; keep canonical names at the pure migration boundary.
                var decoded = profile
                    ? DecodeProfileValue(definition.ValueType, property.Value)
                    : DecodeLocalValue(definition.ValueType, property.Value);
                values.Add(name, decoded);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is FormatException ||
                exception is OverflowException || exception is NotSupportedException || exception is InvalidCastException)
            {
                // Converters may include the private value in their exception. Do not retain it as an inner exception.
                throw new InvalidDataException("Cannot decode " + (profile ? "profile" : "local") + " legacy setting '" + name + "'.");
            }
        }

        return values;
    }

    private static object DecodeLocalValue(Type type, LegacyStoredValue stored)
    {
        if (type == typeof(string) && stored.Type == LegacyStorageType.String)
        {
            return stored.Value;
        }

        if (stored.Type != LegacyStorageType.Int32)
        {
            throw new InvalidCastException();
        }

        var value = (int)stored.Value;
        if (type == typeof(bool))
        {
            return value != 0;
        }

        if (type == typeof(int))
        {
            return value;
        }

        if (type == typeof(Color))
        {
            // The old toolkit stored only ARGB. Empty/named identity already lost there cannot be reconstructed.
            return Color.FromArgb(value);
        }

        if (type.IsEnum)
        {
            return Enum.ToObject(type, value);
        }

        throw new NotSupportedException();
    }

    private static object? DecodeProfileValue(Type type, LegacyStoredValue stored)
    {
        if (stored.Type == LegacyStorageType.String)
        {
            // Old string persistence and .vssettings values use invariant converters.
            return TypeDescriptor.GetConverter(type).ConvertFromInvariantString((string)stored.Value);
        }

        // Current DialogPage uses ISettingsManager and retains native property values unless a custom
        // property converter is specified. These legacy automation properties have no such attributes.
        if ((type == typeof(bool) && stored.Type == LegacyStorageType.Boolean) ||
            (type == typeof(Color) && stored.Type == LegacyStorageType.Color) ||
            (type == typeof(int) && stored.Type == LegacyStorageType.Int32))
        {
            return stored.Value;
        }

        if (type.IsEnum && stored.Type == LegacyStorageType.Int32)
        {
            return Enum.ToObject(type, (int)stored.Value);
        }

        if (type == typeof(string) && stored.Type == LegacyStorageType.Null)
        {
            return null;
        }

        throw new InvalidCastException();
    }
}
