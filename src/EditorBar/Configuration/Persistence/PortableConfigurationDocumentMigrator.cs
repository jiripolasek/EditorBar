// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using JPSoftworks.EditorBar.Options;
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

        // V1 and v2 also applied the profile preference to rows without Code structure.
        var popupDefaults = version is 1 or 2
            ? RequireArray(document["profiles"]).Select(profile => RequireObject(RequireObject(profile)["memberList"])).ToArray()
            : null;
        while (version < ConfigurationSchema.Portable)
        {
            document = version switch
            {
                FirstSchemaVersion => UpgradeVersionOne(document),
                2 => UpgradeVersionTwo(document),
                3 => UpgradeVersionThree(document),
                4 => UpgradeVersionFour(document),
                5 => UpgradeVersionFive(document),
                6 => UpgradeVersionSix(document),
                7 => UpgradeVersionSeven(document),
                8 => UpgradeVersionEight(document),
                9 => UpgradeVersionNine(document),
                10 => UpgradeVersionTen(document),
                11 => UpgradeVersionEleven(document),
                12 => UpgradeVersionTwelve(document),
                13 => UpgradeVersionThirteen(document, popupDefaults),
                _ => throw new InvalidDataException("Unsupported configuration document schema. Original data must be retained."),
            };

            version = StrictJson.Int32(document["schemaVersion"]);
        }

        return version == ConfigurationSchema.Portable
            ? document
            : throw new InvalidDataException("Unsupported configuration document schema. Original data must be retained.");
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

        document["schemaVersion"] = 3;
        return document;
    }

    private static JObject UpgradeVersionThree(JObject document)
    {
        var profiles = RequireArray(document["profiles"]);
        foreach (var profileToken in profiles)
        {
            var profile = RequireObject(profileToken);
            StrictJson.RequireProperties(profile, "id", "name", "appearance", "layouts");
            var appearance = RequireObject(profile["appearance"]);
            StrictJson.RequireProperties(appearance, "displayStyle", "visualStyle", "darkColors", "lightColors");
            var density = appearance["displayStyle"]?.DeepClone() ??
                throw new JsonSerializationException("A required configuration value is missing.");
            appearance.Remove("displayStyle");

            var layouts = RequireObject(profile["layouts"]);
            StrictJson.RequireProperties(layouts, "top", "bottom", "bottomControl");
            UpgradeSurfaceDensity(RequireObject(layouts["top"]), density);
            UpgradeSurfaceDensity(RequireObject(layouts["bottom"]), density);
            UpgradeSurfaceDensity(RequireObject(layouts["bottomControl"]), density);
        }

        document["schemaVersion"] = 4;
        return document;
    }

    private static JObject UpgradeVersionFour(JObject document)
    {
        var profiles = RequireArray(document["profiles"]);
        var serializer = StrictJson.CreateSerializer();
        foreach (var profileToken in profiles)
        {
            var profile = RequireObject(profileToken);
            StrictJson.RequireProperties(profile, "id", "name", "appearance", "layouts");
            var layouts = RequireObject(profile["layouts"]);
            StrictJson.RequireProperties(layouts, "top", "bottom", "bottomControl");
            var usedInstanceIds = ValidateAndFilterElements(layouts, serializer);
            UpgradeSurfaceElements(RequireObject(layouts["top"]), "top/flexible-space", usedInstanceIds);
            UpgradeSurfaceElements(RequireObject(layouts["bottom"]), "bottom/flexible-space", usedInstanceIds);
            UpgradeSurfaceElements(RequireObject(layouts["bottomControl"]), "bottom-control/flexible-space", usedInstanceIds);
            EnsureOptionsAccess(layouts, usedInstanceIds);
        }

        document["schemaVersion"] = 5;
        return document;
    }

    private static JObject UpgradeVersionFive(JObject document)
    {
        foreach (var token in RequireArray(document["profiles"]))
        {
            var layouts = RequireObject(RequireObject(token)["layouts"]);
            StrictJson.RequireProperties(layouts, "top", "bottom", "bottomControl");
            foreach (var name in new[] { "top", "bottom", "bottomControl" })
            {
                var row = RequireObject(layouts[name]);
                StrictJson.RequireProperties(row, "density", "elements");
                row.AddFirst(new JProperty("id", name == "bottomControl" ? "bottom-control" : name));
                layouts[name] = new JArray(row);
            }
        }

        document["schemaVersion"] = 6;
        return document;
    }

    private static JObject UpgradeVersionSix(JObject document)
    {
        foreach (var token in RequireArray(document["profiles"]))
        {
            var layouts = RequireObject(RequireObject(token)["layouts"]);
            AddRightControls(layouts);
        }

        document["schemaVersion"] = 7;
        return document;
    }

    private static JObject AddRightControls(JObject layouts)
    {
        StrictJson.RequireProperties(layouts, "top", "bottom", "bottomControl");
        var ids = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var property in layouts.Properties())
        {
            foreach (var row in RequireArray(property.Value))
            {
                ids.Add(StrictJson.String(RequireObject(row)["id"]));
            }
        }

        const string baseId = "bottom-control-right";
        var id = baseId;
        for (var suffix = 2; ids.Contains(id); suffix++)
        {
            id = baseId + "-" + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var right = new JObject
        {
            ["id"] = id,
            ["density"] = "Normal",
            ["elements"] = new JArray(),
        };
        layouts.Add("bottomControlRight", new JArray(right));
        return right;
    }

    private static JObject UpgradeVersionSeven(JObject document)
    {
        var general = RequireObject(document["general"]);
        var preview = general.Property("defaultBreadcrumbStyle") != null;
        if (!preview)
        {
            general.Add("defaultBreadcrumbStyle", nameof(BreadcrumbStyle.Chevrons));
        }

        foreach (var token in RequireArray(document["profiles"]))
        {
            var layouts = RequireObject(RequireObject(token)["layouts"]);
            if (preview)
            {
                // The preview and released v7 used different sets of locations.
                StrictJson.RequireProperties(layouts, "top", "bottom", "bottomControl");
                continue;
            }

            StrictJson.RequireProperties(layouts, "top", "bottom", "bottomControl", "bottomControlRight");
            foreach (var surface in layouts.Properties())
            {
                foreach (var item in RequireArray(surface.Value))
                {
                    RequireObject(item).Add("breadcrumbStyle", nameof(BreadcrumbStyle.Inherit));
                }
            }
        }

        general.Add("breadcrumbSeparator", ConfigurationDefaults.BreadcrumbSeparator);
        document["schemaVersion"] = 8;
        return document;
    }

    private static JObject UpgradeVersionEight(JObject document)
    {
        var general = RequireObject(document["general"]);
        var style = StrictJson.String(general["defaultBreadcrumbStyle"]);
        var separator = StrictJson.String(general["breadcrumbSeparator"]);
        general.Remove("defaultBreadcrumbStyle");
        general.Remove("breadcrumbSeparator");
        var defaultId = StrictJson.String(document["defaultProfileId"]);
        var profiles = RequireArray(document["profiles"]);
        JObject? defaultAppearance = null;
        foreach (var token in profiles)
        {
            var profile = RequireObject(token);
            var layouts = RequireObject(profile["layouts"]);

            // The first breadcrumb previews predated the right-hand controls location.
            if (layouts.Property("bottomControlRight") == null)
            {
                AddRightControls(layouts).Add("breadcrumbStyle", nameof(BreadcrumbStyle.Inherit));
            }

            var appearance = RequireObject(profile["appearance"]);
            appearance.Add("defaultBreadcrumbStyle", style);
            appearance.Add("breadcrumbSeparator", separator);
            if (StrictJson.String(profile["id"]) == defaultId)
            {
                defaultAppearance = appearance;
            }
        }

        // Before v9, only the background and palettes could differ between layouts.
        foreach (var token in profiles)
        {
            var profile = RequireObject(token);
            var appearance = RequireObject(profile["appearance"]);
            var inherit = defaultAppearance != null && !ReferenceEquals(appearance, defaultAppearance);
            profile.Add("inheritAppearance", InheritanceSettings(
                inherit,
                inherit && JToken.DeepEquals(appearance["visualStyle"], defaultAppearance?["visualStyle"]),
                inherit && JToken.DeepEquals(appearance["darkColors"], defaultAppearance?["darkColors"]) &&
                    JToken.DeepEquals(appearance["lightColors"], defaultAppearance?["lightColors"])));
        }

        document["schemaVersion"] = 10;
        return document;
    }

    private static JObject UpgradeVersionNine(JObject document)
    {
        foreach (var token in RequireArray(document["profiles"]))
        {
            var profile = RequireObject(token);
            RequireBoolean(profile["inheritAppearance"]);
            var inherit = (bool)profile["inheritAppearance"]!;
            profile["inheritAppearance"] = InheritanceSettings(inherit, inherit, inherit);
        }

        document["schemaVersion"] = 10;
        return document;
    }

    private static JObject UpgradeVersionTen(JObject document)
    {
        var serializer = StrictJson.CreateSerializer();
        foreach (var token in RequireArray(document["profiles"]))
        {
            var appearance = RequireObject(RequireObject(token)["appearance"]);
            var row = JObject.FromObject(RowAppearance.Default, serializer);
            row["background"] = StrictJson.String(appearance["visualStyle"]);
            appearance.Remove("visualStyle");
            appearance.Add("row", row);
        }

        document["schemaVersion"] = 11;
        return document;
    }

    private static JObject UpgradeVersionEleven(JObject document)
    {
        var serializer = StrictJson.CreateSerializer();
        foreach (var token in RequireArray(document["profiles"]))
        {
            var appearance = RequireObject(RequireObject(token)["appearance"]);
            appearance.Add("breadcrumbIcons", JObject.FromObject(BreadcrumbIconSettings.Default, serializer));
        }

        document["schemaVersion"] = 12;
        return document;
    }

    private static JObject UpgradeVersionTwelve(JObject document)
    {
        var serializer = StrictJson.CreateSerializer();
        foreach (var token in RequireArray(document["profiles"]))
        {
            var layouts = RequireObject(RequireObject(token)["layouts"]);
            foreach (var location in layouts.Properties())
            {
                foreach (var rowToken in RequireArray(location.Value))
                {
                    var row = RequireObject(rowToken);
                    var style = row["breadcrumbStyle"]?.ToObject<BreadcrumbStyle>(serializer) ??
                        throw new JsonSerializationException("A row breadcrumb style is required.");
                    foreach (var item in RequireArray(row["elements"]))
                    {
                        BreadcrumbSettings(RequireObject(item))?.Add("breadcrumbStyle", style.ToString());
                    }

                    row.Remove("breadcrumbStyle");
                }
            }
        }

        document["schemaVersion"] = 13;
        return document;
    }

    private static JObject UpgradeVersionThirteen(JObject document, JObject[]? popupDefaults)
    {
        var serializer = StrictJson.CreateSerializer();
        var profiles = RequireArray(document["profiles"]);
        for (var index = 0; index < profiles.Count; index++)
        {
            var layouts = RequireObject(RequireObject(profiles[index])["layouts"]);
            foreach (var surface in layouts.Properties())
            {
                foreach (var row in RequireArray(surface.Value))
                {
                    UpgradePopupSettings(RequireArray(RequireObject(row)["elements"]), serializer, popupDefaults?[index]);
                }
            }
        }

        document["schemaVersion"] = 14;
        return document;
    }

    private static void UpgradePopupSettings(JArray elements, JsonSerializer serializer, JObject? profileDefaults = null)
    {
        JObject? location = null;
        JObject? structure = null;
        foreach (var token in elements)
        {
            var element = RequireObject(token);
            switch (StrictJson.String(element["elementId"]))
            {
                case BuiltInElementIds.LocationBreadcrumbs:
                    location = RequireObject(element["settings"]);
                    break;
                case BuiltInElementIds.StructureBreadcrumbs:
                    structure = RequireObject(element["settings"]);
                    break;
            }
        }

        var source = structure ?? profileDefaults;
        var view = MemberTreeSearchResultView.Tree;
        if (source != null)
        {
            // Validate before removing the old field, even on a structure-only row.
            view = source["searchResultViewDefault"]?.ToObject<MemberTreeSearchResultView>(serializer) ??
                throw new JsonSerializationException("A filtered results view is required.");
            RequireBoolean(source["showFilterBoxWhenEmpty"]);
        }

        structure?.Remove("searchResultViewDefault");
        location?.Add("searchResultViewDefault", view.ToString());
        location?.Add("showFilterBoxWhenEmpty", source?["showFilterBoxWhenEmpty"]?.Value<bool>() ?? false);
    }

    private static JObject? BreadcrumbSettings(JObject element) =>
        StrictJson.String(element["elementId"]) is BuiltInElementIds.LocationBreadcrumbs or BuiltInElementIds.StructureBreadcrumbs
            ? RequireObject(element["settings"])
            : null;

    private static JObject InheritanceSettings(bool breadcrumbs, bool rowBackground, bool breadcrumbColors) => new()
    {
        ["breadcrumbs"] = breadcrumbs,
        ["rowBackground"] = rowBackground,
        ["breadcrumbColors"] = breadcrumbColors,
    };

    private static HashSet<string> ValidateAndFilterElements(JObject layouts, JsonSerializer serializer)
    {
        var instanceIds = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var surfaceName in new[] { "top", "bottom", "bottomControl" })
        {
            var surface = RequireObject(layouts[surfaceName]);
            StrictJson.RequireProperties(surface, "density", "leading", "trailing");
            var elements = ImmutableArray.CreateBuilder<LayoutElement>();
            surface["leading"] = TakeEnabledElements(RequireArray(surface["leading"]), elements, serializer);
            surface["trailing"] = TakeEnabledElements(RequireArray(surface["trailing"]), elements, serializer);
            ConfigurationValidator.ValidateElements(elements.ToImmutable(), instanceIds);
        }

        return instanceIds;
    }

    private static void UpgradeSurfaceElements(JObject surface, string spacerInstanceId, ISet<string> usedInstanceIds)
    {
        var leading = RequireArray(surface["leading"]);
        var trailing = RequireArray(surface["trailing"]);
        var elements = new JArray();
        foreach (var element in leading)
        {
            elements.Add(element);
        }

        if (trailing.Count > 0)
        {
            var candidate = spacerInstanceId;
            for (var suffix = 2; usedInstanceIds.Contains(candidate); suffix++)
            {
                candidate = spacerInstanceId + "-" + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            usedInstanceIds.Add(candidate);
            elements.Add(new JObject
            {
                ["instanceId"] = candidate,
                ["elementId"] = BuiltInElementIds.FlexibleSpace,
                ["overflowBehavior"] = JToken.FromObject(LayoutOverflowBehavior.KeepVisible, StrictJson.CreateSerializer()),
                ["settings"] = new JObject(),
            });
            foreach (var element in trailing)
            {
                elements.Add(element);
            }
        }

        surface.Remove("leading");
        surface.Remove("trailing");
        surface["elements"] = elements;
    }

    private static JArray TakeEnabledElements(
        JArray source,
        ImmutableArray<LayoutElement>.Builder elements,
        JsonSerializer serializer)
    {
        var result = new JArray();
        foreach (var elementToken in source)
        {
            var element = RequireObject(elementToken);
            StrictJson.RequireProperties(element, "instanceId", "elementId", "enabled", "overflowBehavior", "settings");
            RequireBoolean(element["enabled"]);
            var enabled = element["enabled"]!.Value<bool>();
            element.Remove("enabled");

            // Validate even disabled v4 segments without changing the later row migrations.
            var candidate = element;
            if (BreadcrumbSettings(element) != null)
            {
                candidate = (JObject)element.DeepClone();
                RequireObject(candidate["settings"]).Add("breadcrumbStyle", nameof(BreadcrumbStyle.Inherit));
                UpgradePopupSettings(new JArray(candidate), serializer);
            }

            elements.Add(candidate.ToObject<LayoutElement>(serializer) ??
                throw new JsonSerializationException("A layout element is required."));
            if (enabled)
            {
                result.Add(element);
            }
        }

        return result;
    }

    private static void EnsureOptionsAccess(JObject layouts, ISet<string> usedInstanceIds)
    {
        JObject? firstOptions = null;
        JArray? firstOptionsOwner = null;
        JArray? firstFunctionalSurface = null;
        string? firstFunctionalSurfaceId = null;
        foreach (var surfaceName in new[] { "top", "bottom", "bottomControl" })
        {
            var surface = RequireObject(layouts[surfaceName]);
            StrictJson.RequireProperties(surface, "density", "elements");
            var elements = RequireArray(surface["elements"]);
            var hasFunctionalElements = false;
            foreach (var elementToken in elements)
            {
                var element = RequireObject(elementToken);
                StrictJson.RequireProperties(element, "instanceId", "elementId", "overflowBehavior", "settings");
                var elementId = StrictJson.String(element["elementId"]);
                if (!LayoutElementCatalog.IsStructural(elementId))
                {
                    hasFunctionalElements = true;
                }

                if (firstOptions == null && string.Equals(elementId, BuiltInElementIds.Options, System.StringComparison.Ordinal))
                {
                    firstOptions = element;
                    firstOptionsOwner = elements;
                }
            }

            if (elements.Count > 0 &&
                string.Equals(
                    StrictJson.String(RequireObject(elements[elements.Count - 1])["elementId"]),
                    BuiltInElementIds.Options,
                    System.StringComparison.Ordinal))
            {
                return;
            }

            if (firstFunctionalSurface == null && hasFunctionalElements)
            {
                firstFunctionalSurface = elements;
                firstFunctionalSurfaceId = surfaceName == "bottomControl" ? "bottom-control" : surfaceName;
            }
        }

        if (firstFunctionalSurface == null)
        {
            return;
        }

        if (firstOptions != null && firstOptionsOwner != null)
        {
            firstOptions.Remove();
            firstOptionsOwner.Add(firstOptions);
            return;
        }

        var baseInstanceId = firstFunctionalSurfaceId + "/options";
        var instanceId = baseInstanceId;
        for (var suffix = 2; usedInstanceIds.Contains(instanceId); suffix++)
        {
            instanceId = baseInstanceId + "-" + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        usedInstanceIds.Add(instanceId);
        firstFunctionalSurface.Add(new JObject
        {
            ["instanceId"] = instanceId,
            ["elementId"] = BuiltInElementIds.Options,
            ["overflowBehavior"] = JToken.FromObject(LayoutOverflowBehavior.KeepVisible, StrictJson.CreateSerializer()),
            ["settings"] = new JObject(),
        });
    }

    private static void UpgradeSurfaceDensity(JObject surface, JToken density)
    {
        StrictJson.RequireProperties(surface, "enabled", "leading", "trailing");
        RequireBoolean(surface["enabled"]);
        var wasEnabled = surface["enabled"]!.Value<bool>();
        var leading = RequireArray(surface["leading"]);
        var trailing = RequireArray(surface["trailing"]);
        if (!wasEnabled)
        {
            HideElements(leading);
            HideElements(trailing);
        }

        surface.Remove("enabled");
        surface["density"] = density.DeepClone();
    }

    private static void HideElements(JArray elements)
    {
        foreach (var elementToken in elements)
        {
            var element = RequireObject(elementToken);
            RequireBoolean(element["enabled"]);
            element["enabled"] = false;
        }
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
            RequireBoolean(element["enabled"]);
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
