// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal static class ConfigurationValidator
{
    internal static void Validate(PortableConfiguration configuration)
    {
        Require(configuration != null && configuration.SchemaVersion == ConfigurationSchema.Portable, "portable schema");
        Require(configuration!.General != null, "general settings");
        Require(!configuration.Profiles.IsDefaultOrEmpty, "profiles");
        Require(!configuration.Rules.IsDefault, "rules");
        var profileIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var profile in configuration.Profiles)
        {
            Require(profile != null && !string.IsNullOrWhiteSpace(profile.Id) && profileIds.Add(profile.Id), "profile identity");
            Require(!string.IsNullOrWhiteSpace(profile!.Name), "profile name");
            Require(profile.Appearance != null && profile.Appearance.DarkColors != null && profile.Appearance.LightColors != null, "appearance");
            Require(profile.Breadcrumbs != null && profile.FileLabel != null && profile.MemberList != null, "profile settings");
            Require(profile.Layouts != null, "layouts");
            ValidateEnum(profile.Appearance!.DisplayStyle);
            ValidateEnum(profile.Appearance.VisualStyle);
            ValidateEnum(profile.FileLabel!.Style);
            ValidateEnum(profile.FileLabel.Action);
            ValidateEnum(profile.FileLabel.AlternateAction);
            ValidateEnum(profile.MemberList!.SearchResultViewDefault);
            var instanceIds = new HashSet<string>(StringComparer.Ordinal);
            ValidateSurface(profile.Layouts!.Top, instanceIds);
            ValidateSurface(profile.Layouts.Bottom, instanceIds);
            ValidateSurface(profile.Layouts.BottomControl, instanceIds);
        }

        Require(configuration.DefaultProfileId != null && profileIds.Contains(configuration.DefaultProfileId), "default profile");
        var ruleIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in configuration.Rules)
        {
            Require(rule != null && !string.IsNullOrWhiteSpace(rule.Id) && ruleIds.Add(rule.Id), "rule identity");
            Require(!string.IsNullOrWhiteSpace(rule!.Pattern), "rule pattern");
            Require(rule.ProfileId != null && profileIds.Contains(rule.ProfileId), "rule profile");
            ValidateEnum(rule.Kind);
        }
    }

    internal static void Validate(MachineConfiguration configuration)
    {
        Require(configuration != null && configuration.SchemaVersion == ConfigurationSchema.Machine, "machine schema");
        ValidateEnum(configuration!.TerminalProfile);
    }

    internal static void Validate(ApplicationState state)
    {
        Require(state != null && state.SchemaVersion == ConfigurationSchema.ApplicationState, "application state schema");
    }

    internal static void Require(bool condition, string field)
    {
        if (!condition)
        {
            // Field names are fixed strings supplied by code, never private configuration values.
            throw new InvalidDataException("Invalid configuration " + field + ". Original data must be retained.");
        }
    }

    internal static void ValidateEnum<T>(T value)
        where T : struct, Enum
    {
        Require(Enum.IsDefined(typeof(T), value), "enum value");
    }

    private static void ValidateSurface(SurfaceLayout surface, HashSet<string> instanceIds)
    {
        Require(surface != null && !surface.Leading.IsDefault && !surface.Trailing.IsDefault, "surface");
        foreach (var element in surface!.Leading)
        {
            ValidateElement(element, instanceIds);
        }

        foreach (var element in surface.Trailing)
        {
            ValidateElement(element, instanceIds);
        }
    }

    private static void ValidateElement(LayoutElement element, HashSet<string> instanceIds)
    {
        Require(element != null && !string.IsNullOrWhiteSpace(element.InstanceId) && instanceIds.Add(element.InstanceId), "element identity");

        // An unavailable element is not a malformed document. Keep its stable ID for a future renderer/version.
        Require(!string.IsNullOrWhiteSpace(element!.ElementId), "element type");
    }
}
