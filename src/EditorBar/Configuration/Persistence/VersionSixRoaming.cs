// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Generic;
using System.Linq;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

/// <summary>Builds a candidate for the released 5.0 reader. The caller must verify the round trip.</summary>
internal static class VersionSixRoaming
{
    internal const int Version = 6;

    internal static JObject? TryCreate(JObject current)
    {
        if ((int)current["schemaVersion"]! != 7)
        {
            return null;
        }

        var candidate = (JObject)current.DeepClone();
        candidate["schemaVersion"] = Version;
        foreach (var profile in candidate["profiles"]!.Children<JObject>())
        {
            profile.Remove("inheritAppearance");
            var appearance = (JObject)profile["appearance"]!;
            var background = (string)appearance["row"]!["background"]!;
            if (background is not (nameof(VisualStyle.FullRowTransparent) or nameof(VisualStyle.FullRowToolWindow)
                or nameof(VisualStyle.FullRowCommandBar)))
            {
                return null;
            }

            // Preserve the released writer's property order for its history hash.
            appearance.Property("row")!.Replace(new JProperty("visualStyle", background));
            appearance.Remove("defaultBreadcrumbStyle");
            appearance.Remove("breadcrumbSeparator");
            appearance.Remove("breadcrumbIcons");

            var layouts = (JObject)profile["layouts"]!;
            layouts.Remove("bottomControlRight");
            foreach (var row in layouts.Properties().SelectMany(surface => surface.Value))
            {
                if (!TryConvertRow((JArray)row["elements"]!))
                {
                    return null;
                }
            }
        }

        return candidate;
    }

    private static bool TryConvertRow(JArray elements)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        JObject? location = null;
        JObject? structure = null;
        foreach (var element in elements.Children<JObject>())
        {
            var id = (string)element["elementId"]!;
            if (!ids.Add(id))
            {
                return false;
            }

            switch (id)
            {
                case BuiltInElementIds.LocationBreadcrumbs:
                    location = (JObject)element["settings"]!;
                    break;

                case BuiltInElementIds.StructureBreadcrumbs:
                    structure = (JObject)element["settings"]!;
                    break;

                case BuiltInElementIds.FileLabel or BuiltInElementIds.FlexibleSpace or BuiltInElementIds.LocateInSolutionExplorer
                    or BuiltInElementIds.DebugInformation or BuiltInElementIds.OpenDefaultEditor or BuiltInElementIds.OpenExternalEditor
                    or BuiltInElementIds.OpenContainingFolder or BuiltInElementIds.OpenTerminal or BuiltInElementIds.Options:
                    break;

                default:
                    return false;
            }
        }

        if (structure != null)
        {
            structure.Remove("breadcrumbStyle");
            structure["searchResultViewDefault"] = location?["searchResultViewDefault"] ?? structure["standaloneSearchResultView"];
            structure.Remove("standaloneSearchResultView");
        }

        location?.Remove("breadcrumbStyle");
        location?.Remove("searchResultViewDefault");
        location?.Remove("showFilterBoxWhenEmpty");
        return true;
    }
}
