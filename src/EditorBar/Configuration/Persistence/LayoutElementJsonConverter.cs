// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// Uses the semantic element ID as the discriminator for its typed settings while preserving unavailable settings verbatim.
/// </summary>
internal sealed class LayoutElementJsonConverter : JsonConverter
{
    public override bool CanConvert(Type objectType) => objectType == typeof(LayoutElement);

    public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
    {
        if (value is not LayoutElement element)
        {
            throw new JsonSerializationException("A layout element is required.");
        }

        writer.WriteStartObject();
        WriteProperty(writer, serializer, "instanceId", element.InstanceId);
        WriteProperty(writer, serializer, "elementId", element.ElementId);
        WriteProperty(writer, serializer, "overflowBehavior", element.OverflowBehavior);
        writer.WritePropertyName("settings");
        WriteSettings(writer, serializer, element);
        writer.WriteEndObject();
    }

    public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
    {
        if (reader.TokenType == JsonToken.Null)
        {
            throw new JsonSerializationException("A layout element is required.");
        }

        // Consume the validated object directly. Reloading it would lose opaque numeric tokens.
        if (reader is not JTokenReader { CurrentToken: JObject document })
        {
            throw new JsonSerializationException("Expected a validated layout element.");
        }

        reader.Skip();
        StrictJson.RequireProperties(document, "instanceId", "elementId", "overflowBehavior", "settings");
        var instanceId = StrictJson.String(document["instanceId"]);
        var elementId = StrictJson.String(document["elementId"]);
        var overflowBehavior = Deserialize<LayoutOverflowBehavior>(document["overflowBehavior"], serializer);
        var settings = document["settings"] as JObject ??
            throw new JsonSerializationException("Expected an element settings object.");

        return new LayoutElement(
            instanceId,
            elementId,
            overflowBehavior,
            ReadSettings(elementId, settings, serializer));
    }

    private static LayoutElementSettings ReadSettings(string elementId, JObject settings, JsonSerializer serializer)
    {
        switch (elementId)
        {
            case BuiltInElementIds.CustomLabel:
                if (settings.Count == 1)
                {
                    StrictJson.RequireProperties(settings, "text");
                    return new CustomLabelElementSettings(StrictJson.String(settings["text"]));
                }

                StrictJson.RequireProperties(settings, "text", "expandVariables");
                return Deserialize<CustomLabelElementSettings>(settings, serializer);

            case BuiltInElementIds.LocationBreadcrumbs:
                StrictJson.RequireProperties(
                    settings,
                    "showSolutionFolders",
                    "showProjectFolders",
                    "showParentFolder",
                    "showSolutionRoot",
                    "showProject",
                    "showFileName",
                    "showFilterBoxWhenEmpty",
                    "searchResultViewDefault",
                    "breadcrumbStyle");
                return Deserialize<LocationBreadcrumbElementSettings>(settings, serializer);

            case BuiltInElementIds.GitBranchLabel or BuiltInElementIds.GitRepositoryLabel or BuiltInElementIds.SolutionLabel:
                StrictJson.RequireProperties(settings, "rules");
                return Deserialize<ContextLabelSettings>(settings, serializer);

            case BuiltInElementIds.AgentStatus:
                if (settings.Count == 0)
                {
                    // Earlier layouts had no display setting.
                    return LayoutElementCatalog.CreateDefaultSettings(elementId);
                }

                StrictJson.RequireProperties(settings, "showText");
                return Deserialize<AgentStatusElementSettings>(settings, serializer);

            case BuiltInElementIds.FileLabel:
                StrictJson.RequireProperties(
                    settings,
                    "display",
                    "doubleClickAction",
                    "controlDoubleClickAction");
                return Deserialize<FileLabelElementSettings>(settings, serializer);

            case BuiltInElementIds.StructureBreadcrumbs:
                StrictJson.RequireProperties(settings, "showFilterBoxWhenEmpty", "breadcrumbStyle", "standaloneSearchResultView");
                return Deserialize<StructureBreadcrumbElementSettings>(settings, serializer);

            default:
                if (LayoutElementCatalog.Find(elementId) != null)
                {
                    StrictJson.RequireProperties(settings);
                    return NoLayoutElementSettings.Instance;
                }

                return new UnavailableLayoutElementSettings(settings);
        }
    }

    private static void WriteSettings(JsonWriter writer, JsonSerializer serializer, LayoutElement element)
    {
        switch (element.ElementId)
        {
            case BuiltInElementIds.CustomLabel when element.Settings is CustomLabelElementSettings customLabel:
                serializer.Serialize(writer, customLabel);
                return;

            case BuiltInElementIds.LocationBreadcrumbs when element.Settings is LocationBreadcrumbElementSettings location:
                serializer.Serialize(writer, location);
                return;

            case BuiltInElementIds.GitBranchLabel or BuiltInElementIds.GitRepositoryLabel or BuiltInElementIds.SolutionLabel
                when element.Settings is ContextLabelSettings label:
                serializer.Serialize(writer, label);
                return;

            case BuiltInElementIds.AgentStatus when element.Settings is AgentStatusElementSettings agent:
                serializer.Serialize(writer, agent);
                return;

            case BuiltInElementIds.FileLabel when element.Settings is FileLabelElementSettings fileLabel:
                serializer.Serialize(writer, fileLabel);
                return;

            case BuiltInElementIds.StructureBreadcrumbs when element.Settings is StructureBreadcrumbElementSettings structure:
                serializer.Serialize(writer, structure);
                return;

            default:
                if (LayoutElementCatalog.Find(element.ElementId) != null && element.Settings is NoLayoutElementSettings)
                {
                    writer.WriteStartObject();
                    writer.WriteEndObject();
                    return;
                }

                if (LayoutElementCatalog.Find(element.ElementId) == null && element.Settings is UnavailableLayoutElementSettings unavailable)
                {
                    unavailable.WriteTo(writer);
                    return;
                }

                throw new JsonSerializationException("The element settings do not match the element type.");
        }
    }

    private static T Deserialize<T>(JToken? token, JsonSerializer serializer)
    {
        if (token == null)
        {
            throw new JsonSerializationException("A required configuration value is missing.");
        }

        var value = token.ToObject<T>(serializer);
        return value ?? throw new JsonSerializationException("A required configuration value is null.");
    }

    private static void WriteProperty(JsonWriter writer, JsonSerializer serializer, string name, object value)
    {
        writer.WritePropertyName(name);
        serializer.Serialize(writer, value);
    }
}
