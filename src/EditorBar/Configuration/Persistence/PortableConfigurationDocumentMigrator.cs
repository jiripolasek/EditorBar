// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>
/// Upgrades previously published portable documents without weakening strict current-schema parsing.
/// </summary>
internal static class PortableConfigurationDocumentMigrator
{
    private const int FirstSchemaVersion = 1;

    internal static JObject Upgrade(JObject document)
    {
        var version = StrictJson.Int32(document["schemaVersion"]);
        return version switch
        {
            ConfigurationSchema.Portable => document,
            FirstSchemaVersion => UpgradeVersionOne(document),
            _ => throw new InvalidDataException("Unsupported configuration document schema. Original data must be retained."),
        };
    }

    private static JObject UpgradeVersionOne(JObject document)
    {
        var profiles = RequireArray(document["profiles"]);
        foreach (var profileToken in profiles)
        {
            var profile = RequireObject(profileToken);
            var layouts = RequireObject(profile["layouts"]);
            AddOverflowBehavior(RequireObject(layouts["top"]));
            AddOverflowBehavior(RequireObject(layouts["bottom"]));
            AddOverflowBehavior(RequireObject(layouts["bottomControl"]));
        }

        document["schemaVersion"] = ConfigurationSchema.Portable;
        return document;
    }

    private static void AddOverflowBehavior(JObject surface)
    {
        AddOverflowBehavior(RequireArray(surface["leading"]));
        AddOverflowBehavior(RequireArray(surface["trailing"]));
    }

    private static void AddOverflowBehavior(JArray elements)
    {
        foreach (var elementToken in elements)
        {
            var element = RequireObject(elementToken);
            StrictJson.RequireProperties(element, "instanceId", "elementId", "enabled");
            var elementId = StrictJson.String(element["elementId"]);
            element["overflowBehavior"] = JToken.FromObject(
                LayoutElementCatalog.GetDefaultOverflowBehavior(elementId),
                StrictJson.CreateSerializer());
        }
    }

    private static JArray RequireArray(JToken? token) =>
        token as JArray ?? throw new JsonSerializationException("Expected a JSON array.");

    private static JObject RequireObject(JToken? token) =>
        token as JObject ?? throw new JsonSerializationException("Expected a JSON object.");
}
