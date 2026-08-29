// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal static class StrictJson
{
    internal static JsonSerializer CreateSerializer()
    {
        // Do not use JsonConvert.DefaultSettings: other extensions share the host process.
        var serializer = new JsonSerializer
        {
            ContractResolver = new RequiredPropertiesResolver(),
            TypeNameHandling = TypeNameHandling.None,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            MissingMemberHandling = MissingMemberHandling.Error,
            NullValueHandling = NullValueHandling.Include,
            DefaultValueHandling = DefaultValueHandling.Include,
            Culture = CultureInfo.InvariantCulture,
            DateParseHandling = DateParseHandling.None,
            MaxDepth = 64,
            Formatting = Formatting.Indented,
        };
        serializer.Converters.Add(new ScalarConverter());
        serializer.Converters.Add(new StringEnumConverter { AllowIntegerValues = false });
        serializer.Converters.Add(new ConfigurationColorConverter());
        serializer.Converters.Add(new LegacyStoredValueConverter());
        serializer.Converters.Add(new LayoutElementJsonConverter());
        return serializer;
    }

    internal static JObject Parse(string json)
    {
        using var textReader = new StringReader(json);
        using var reader = new JsonTextReader(textReader) { DateParseHandling = DateParseHandling.None, MaxDepth = 64 };
        var document = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read())
        {
            throw new JsonSerializationException("Unexpected trailing JSON content.");
        }

        ValidateNames(document);
        return document;
    }

    internal static void RequireProperties(JObject value, params string[] names)
    {
        if (value.Count != names.Length || names.Any(name => value.Property(name, StringComparison.Ordinal) == null))
        {
            throw new JsonSerializationException("Unexpected JSON object shape.");
        }
    }

    internal static string String(JToken? token)
    {
        if (token?.Type != JTokenType.String)
        {
            throw new JsonSerializationException("Expected a JSON string.");
        }

        return token.Value<string>()!;
    }

    internal static int Int32(JToken? token)
    {
        if (token?.Type != JTokenType.Integer)
        {
            throw new JsonSerializationException("Expected a JSON integer.");
        }

        return checked((int)token);
    }

    private static void ValidateNames(JToken token)
    {
        if (token is JObject value)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in value.Properties())
            {
                if (!names.Add(property.Name))
                {
                    throw new JsonSerializationException("Ambiguous JSON property names.");
                }

                ValidateNames(property.Value);
            }
        }
        else if (token is JArray array)
        {
            foreach (var item in array)
            {
                ValidateNames(item);
            }
        }
    }

    private sealed class RequiredPropertiesResolver : DefaultContractResolver
    {
        internal RequiredPropertiesResolver()
        {
            this.NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false };
        }

        protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
        {
            var property = base.CreateProperty(member, memberSerialization);

            // The wire format is a complete document, not a patch. Null strings are deliberately retained.
            property.Required = property.PropertyType == typeof(string) ? Required.AllowNull : Required.Always;
            return property;
        }
    }

    private sealed class ScalarConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == typeof(bool) || objectType == typeof(int) || objectType == typeof(string);

        public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
        {
            writer.WriteValue(value);
        }

        public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
        {
            if (objectType == typeof(string) && (reader.TokenType == JsonToken.String || reader.TokenType == JsonToken.Null))
            {
                return reader.Value;
            }

            if (objectType == typeof(bool) && reader.TokenType == JsonToken.Boolean)
            {
                return reader.Value;
            }

            if (objectType == typeof(int) && reader.TokenType == JsonToken.Integer)
            {
                return Convert.ToInt32(reader.Value, CultureInfo.InvariantCulture);
            }

            throw new JsonSerializationException("Unexpected JSON scalar type.");
        }
    }
}
