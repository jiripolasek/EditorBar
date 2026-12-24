// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>Independent settings from newer writers, scoped to the document or one layout.</summary>
internal sealed class PortableExtras
{
    private readonly JObject _value;

    private PortableExtras(JObject value) => this._value = (JObject)value.DeepClone();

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
