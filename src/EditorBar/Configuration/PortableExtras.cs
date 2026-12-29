// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Independent settings scoped to the document or one layout.</summary>
internal sealed class PortableExtras
{
    private readonly JObject _value;

    private PortableExtras(JObject value) => this._value = (JObject)value.DeepClone();

    internal bool HasUnknownSettings => this._value.Properties().Any(property =>
        !StructurePreferences.IsKnown(property.Name) || property.Value.Type != JTokenType.Boolean);

    internal bool? GetBoolean(string key) =>
        this._value[key] is { Type: JTokenType.Boolean } value ? (bool)value : null;

    internal static PortableExtras? WithBoolean(PortableExtras? original, string key, bool? value)
    {
        if (original?.GetBoolean(key) == value)
        {
            return original;
        }

        var copy = new PortableExtras(original?._value ?? new JObject());
        if (value.HasValue)
        {
            copy._value[key] = value.Value;
        }
        else
        {
            copy._value.Remove(key);
        }

        return copy._value.HasValues ? copy : null;
    }

    internal sealed class Converter : JsonConverter<PortableExtras>
    {
        public override PortableExtras? ReadJson(
            JsonReader reader,
            Type objectType,
            PortableExtras? existingValue,
            bool hasExistingValue,
            JsonSerializer serializer)
        {
            // Keep the validated tokens, including the original digits of fractional numbers.
            if (reader is not JTokenReader { CurrentToken: JObject value })
            {
                throw new JsonSerializationException("Expected an extras object.");
            }

            reader.Skip();
            return value.HasValues ? new PortableExtras(value) : null;
        }

        public override void WriteJson(JsonWriter writer, PortableExtras? value, JsonSerializer serializer) =>
            value!._value.WriteTo(writer);
    }
}
