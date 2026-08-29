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
            2 => UpgradeVersionTwo(document),
            FirstSchemaVersion => UpgradeVersionTwo(UpgradeVersionOne(document)),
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

        document["schemaVersion"] = 2;
        return document;
    }

    private static JObject UpgradeVersionTwo(JObject document)
    {
        var profiles = RequireArray(document["profiles"]);
        foreach (var profileToken in profiles)
        {
            var profile = RequireObject(profileToken);
            StrictJson.RequireProperties(profile, "id", "name", "appearance", "breadcrumbs", "fileLabel", "memberList", "layouts");
            var breadcrumbs = RequireObject(profile["breadcrumbs"]);
            var fileLabel = RequireObject(profile["fileLabel"]);
            var memberList = RequireObject(profile["memberList"]);
            StrictJson.RequireProperties(
                breadcrumbs,
                "showSolutionFolders",
                "showProjectFolders",
                "showParentFolder",
                "showSolutionRoot",
                "showProject",
                "showFileNameBreadcrumb");
            StrictJson.RequireProperties(
                fileLabel,
                "style",
                "showPathRelativeToSolutionRoot",
                "action",
                "alternateAction");
            RequireBoolean(fileLabel["showPathRelativeToSolutionRoot"]);
            StrictJson.RequireProperties(memberList, "showFilterBoxWhenEmpty", "searchResultViewDefault");
            var layouts = RequireObject(profile["layouts"]);
            AddElementSettings(RequireObject(layouts["top"]), breadcrumbs, fileLabel, memberList);
            AddElementSettings(RequireObject(layouts["bottom"]), breadcrumbs, fileLabel, memberList);
            AddElementSettings(RequireObject(layouts["bottomControl"]), breadcrumbs, fileLabel, memberList);
            profile.Remove("breadcrumbs");
            profile.Remove("fileLabel");
            profile.Remove("memberList");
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

    private static void AddElementSettings(
        JObject surface,
        JObject breadcrumbs,
        JObject fileLabel,
        JObject memberList)
    {
        AddElementSettings(RequireArray(surface["leading"]), breadcrumbs, fileLabel, memberList);
        AddElementSettings(RequireArray(surface["trailing"]), breadcrumbs, fileLabel, memberList);
    }

    private static void AddElementSettings(
        JArray elements,
        JObject breadcrumbs,
        JObject fileLabel,
        JObject memberList)
    {
        foreach (var elementToken in elements)
        {
            var element = RequireObject(elementToken);
            StrictJson.RequireProperties(element, "instanceId", "elementId", "enabled", "overflowBehavior");
            var elementId = StrictJson.String(element["elementId"]);
            element["settings"] = elementId switch
            {
                BuiltInElementIds.LocationBreadcrumbs => new JObject
                {
                    ["showSolutionFolders"] = Copy(breadcrumbs, "showSolutionFolders"),
                    ["showProjectFolders"] = Copy(breadcrumbs, "showProjectFolders"),
                    ["showParentFolder"] = Copy(breadcrumbs, "showParentFolder"),
                    ["showSolutionRoot"] = Copy(breadcrumbs, "showSolutionRoot"),
                    ["showProject"] = Copy(breadcrumbs, "showProject"),
                    ["showFileName"] = Copy(breadcrumbs, "showFileNameBreadcrumb"),
                },
                BuiltInElementIds.StructureBreadcrumbs => new JObject
                {
                    ["showFilterBoxWhenEmpty"] = Copy(memberList, "showFilterBoxWhenEmpty"),
                    ["searchResultViewDefault"] = Copy(memberList, "searchResultViewDefault"),
                },
                BuiltInElementIds.FileLabel => CreateFileLabelSettings(element, fileLabel),
                _ => new JObject(),
            };
        }
    }

    private static JObject CreateFileLabelSettings(JObject element, JObject fileLabel)
    {
        var style = StrictJson.String(fileLabel["style"]);
        if (string.Equals(style, "Hidden", System.StringComparison.Ordinal))
        {
            element["enabled"] = false;
            style = "FileName";
        }

        return new JObject
        {
            ["display"] = style,
            ["doubleClickAction"] = Copy(fileLabel, "action"),
            ["controlDoubleClickAction"] = Copy(fileLabel, "alternateAction"),
        };
    }

    private static JToken Copy(JObject source, string propertyName) =>
        source[propertyName]?.DeepClone() ?? throw new JsonSerializationException("A required configuration value is missing.");

    private static JArray RequireArray(JToken? token) =>
        token as JArray ?? throw new JsonSerializationException("Expected a JSON array.");

    private static JObject RequireObject(JToken? token) =>
        token as JObject ?? throw new JsonSerializationException("Expected a JSON object.");

    private static void RequireBoolean(JToken? token)
    {
        if (token?.Type != JTokenType.Boolean)
        {
            throw new JsonSerializationException("Expected a JSON Boolean.");
        }
    }
}
