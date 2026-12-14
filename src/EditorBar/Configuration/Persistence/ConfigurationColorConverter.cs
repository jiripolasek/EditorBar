// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Drawing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal sealed class ConfigurationColorConverter : JsonConverter
{
    public override bool CanConvert(Type objectType) => objectType == typeof(Color);

    public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
    {
        var color = (Color)value!;
        writer.WriteStartObject();
        writer.WritePropertyName("kind");
        if (color.IsEmpty)
        {
            writer.WriteValue("empty");
        }
        else if (color.IsKnownColor)
        {
            writer.WriteValue("known");
            writer.WritePropertyName("name");
            writer.WriteValue(color.ToKnownColor().ToString());
        }
        else if (color.IsNamedColor)
        {
            writer.WriteValue("named");
            writer.WritePropertyName("name");
            writer.WriteValue(color.Name);
        }
        else
        {
            writer.WriteValue("argb");
            writer.WritePropertyName("value");
            writer.WriteValue(color.ToArgb());
        }

        writer.WriteEndObject();
    }

    public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
    {
        var value = JObject.Load(reader);
        switch (StrictJson.String(value["kind"]))
        {
            case "empty":
                StrictJson.RequireProperties(value, "kind");
                return Color.Empty;
            case "known":
                StrictJson.RequireProperties(value, "kind", "name");
                var name = StrictJson.String(value["name"]);
                if (!Enum.TryParse<KnownColor>(name, out var known) || !Enum.IsDefined(typeof(KnownColor), known) || known.ToString() != name)
                {
                    throw new JsonSerializationException("Unknown system or named color.");
                }

                return Color.FromKnownColor(known);
            case "named":
                StrictJson.RequireProperties(value, "kind", "name");
                var color = Color.FromName(StrictJson.String(value["name"]));
                if (color.IsKnownColor)
                {
                    throw new JsonSerializationException("A known color must retain its known-color identity.");
                }

                return color;
            case "argb":
                StrictJson.RequireProperties(value, "kind", "value");
                return Color.FromArgb(StrictJson.Int32(value["value"]));
            default:
                throw new JsonSerializationException("Unsupported color encoding.");
        }
    }
}
