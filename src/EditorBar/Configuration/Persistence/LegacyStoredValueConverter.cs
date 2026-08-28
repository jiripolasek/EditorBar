// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.Linq;
using JPSoftworks.EditorBar.Configuration.Migration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed class LegacyStoredValueConverter : JsonConverter
{
    public override bool CanConvert(Type objectType) => objectType == typeof(LegacyStoredValue);

    public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
    {
        var stored = (LegacyStoredValue)value!;
        writer.WriteStartObject();
        writer.WritePropertyName("type");
        writer.WriteValue(stored.Type.ToString());
        writer.WritePropertyName("value");
        switch (stored.Type)
        {
            case LegacyStorageType.Int32:
                writer.WriteValue((int)stored.Value);
                break;
            case LegacyStorageType.Int64:
                // A string avoids loss of precision when a recovery tool reads JSON numbers as doubles.
                writer.WriteValue(((long)stored.Value).ToString(System.Globalization.CultureInfo.InvariantCulture));
                break;
            case LegacyStorageType.String:
                writer.WriteValue((string)stored.Value);
                break;
            case LegacyStorageType.Binary:
                writer.WriteValue(Convert.ToBase64String(((ImmutableArray<byte>)stored.Value).ToArray()));
                break;
            case LegacyStorageType.MultiString:
                writer.WriteStartArray();
                foreach (var item in (ImmutableArray<string>)stored.Value)
                {
                    writer.WriteValue(item);
                }

                writer.WriteEndArray();
                break;
            default:
                throw new JsonSerializationException("Unsupported legacy storage type.");
        }

        writer.WriteEndObject();
    }

    public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
    {
        var value = JObject.Load(reader);
        StrictJson.RequireProperties(value, "type", "value");
        switch (StrictJson.String(value["type"]))
        {
            case nameof(LegacyStorageType.Int32):
                return LegacyStoredValue.FromInt32(StrictJson.Int32(value["value"]));
            case nameof(LegacyStorageType.Int64):
                return LegacyStoredValue.FromInt64(long.Parse(StrictJson.String(value["value"]), System.Globalization.CultureInfo.InvariantCulture));
            case nameof(LegacyStorageType.String):
                return LegacyStoredValue.FromString(StrictJson.String(value["value"]));
            case nameof(LegacyStorageType.Binary):
                return LegacyStoredValue.FromBinary(Convert.FromBase64String(StrictJson.String(value["value"])));
            case nameof(LegacyStorageType.MultiString):
                if (value["value"] is not JArray array)
                {
                    throw new JsonSerializationException("Expected a multi-string array.");
                }

                return LegacyStoredValue.FromStrings(array.Select(StrictJson.String));
            default:
                throw new JsonSerializationException("Unsupported legacy storage type.");
        }
    }
}
