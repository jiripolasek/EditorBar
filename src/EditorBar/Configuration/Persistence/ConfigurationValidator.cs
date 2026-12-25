// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration.Persistence;

internal static class ConfigurationValidator
{
    internal static void Validate(PortableConfiguration configuration) => ThrowIfInvalid(GetErrors(configuration));

    internal static void Validate(MachineConfiguration configuration) => ThrowIfInvalid(GetErrors(configuration));

    internal static void ValidateElements(ImmutableArray<LayoutElement> elements, HashSet<string> instanceIds)
    {
        var errors = new ValidationContext(ConfigurationScope.Portable);
        ValidateElements(elements, "Elements", instanceIds, errors);
        ThrowIfInvalid(errors.ToImmutable());
    }

    internal static ImmutableArray<ConfigurationValidationError> GetErrors(PortableConfiguration? configuration)
    {
        var errors = new ValidationContext(ConfigurationScope.Portable);
        if (!errors.Check(configuration != null, string.Empty, "Portable settings are required."))
        {
            return errors.ToImmutable();
        }

        errors.Check(configuration!.SchemaVersion == ConfigurationSchema.Portable, "SchemaVersion", "Unsupported portable settings schema.");
        errors.Check(configuration.General != null, "General", "General settings are required.");
        ValidateLabelRules(configuration.GitBranch, "GitBranch", errors);
        errors.Check(!configuration.Profiles.IsDefaultOrEmpty, "Profiles", "At least one layout is required.");
        errors.Check(!configuration.Rules.IsDefault, "Rules", "The file type rules collection is required.");
        var profileIds = new HashSet<string>(StringComparer.Ordinal);
        if (!configuration.Profiles.IsDefault)
        {
            for (var index = 0; index < configuration.Profiles.Length; index++)
            {
                var profile = configuration.Profiles[index];
                var path = IndexedPath("Profiles", index);
                ValidateProfile(profile, path, profileIds, errors);
                if (profile != null && profile.Id == configuration.DefaultProfileId && profile.InheritAppearance != AppearanceInheritance.None)
                {
                    errors.Check(false, path + ".InheritAppearance", "The default layout cannot inherit its own appearance.");
                }
            }
        }

        errors.Check(configuration.DefaultProfileId != null && profileIds.Contains(configuration.DefaultProfileId), "DefaultProfileId", "Select an existing default layout.");
        var ruleIds = new HashSet<string>(StringComparer.Ordinal);
        if (!configuration.Rules.IsDefault)
        {
            for (var index = 0; index < configuration.Rules.Length; index++)
            {
                var rule = configuration.Rules[index];
                var path = IndexedPath("Rules", index);
                if (!errors.Check(rule != null, path, "A file type rule is required."))
                {
                    continue;
                }

                errors.Check(!string.IsNullOrWhiteSpace(rule!.Id) && ruleIds.Add(rule.Id), path + ".Id", "Rule IDs must be nonempty and unique.");
                if (ProfilePatterns.Error(rule.Kind, rule.Pattern) is { } error)
                {
                    errors.Check(false, path + ".Pattern", error);
                }

                errors.Check(rule.ProfileId != null && profileIds.Contains(rule.ProfileId), path + ".ProfileId", "Select an existing layout for this rule.");
                errors.CheckEnum(rule.Kind, path + ".Kind");
            }
        }

        return errors.ToImmutable();
    }

    internal static ImmutableArray<ConfigurationValidationError> GetErrors(MachineConfiguration? configuration)
    {
        var errors = new ValidationContext(ConfigurationScope.Machine);
        if (errors.Check(configuration != null, string.Empty, "Machine settings are required."))
        {
            errors.Check(configuration!.SchemaVersion == ConfigurationSchema.Machine, "SchemaVersion", "Unsupported machine settings schema.");
            errors.CheckEnum(configuration.TerminalProfile, "TerminalProfile");
            errors.CheckEnum(configuration.SettingsSync, "SettingsSync");
        }

        return errors.ToImmutable();
    }

    internal static void Validate(ApplicationState state)
    {
        Require(state != null && state.SchemaVersion == ConfigurationSchema.ApplicationState, "application state schema");
        Require(state!.CollapsedToolboxGroups != null, "collapsed Toolbox groups");
        foreach (var group in state.CollapsedToolboxGroups!)
        {
            Require(Enum.IsDefined(typeof(ToolboxCategory), group), "Toolbox category");
        }
    }

    internal static void Require(bool condition, string field)
    {
        if (!condition)
        {
            // Field names are fixed strings supplied by code, never private configuration values.
            throw new InvalidDataException("Invalid configuration " + field + ". Original data must be retained.");
        }
    }

    private static void ThrowIfInvalid(ImmutableArray<ConfigurationValidationError> errors)
    {
        if (!errors.IsEmpty)
        {
            Require(false, errors[0].Path);
        }
    }

    private static void ValidateProfile(EditorBarProfile? profile, string path, HashSet<string> profileIds, ValidationContext errors)
    {
        if (!errors.Check(profile != null, path, "A layout is required."))
        {
            return;
        }

        errors.Check(!string.IsNullOrWhiteSpace(profile!.Id) && profileIds.Add(profile.Id), path + ".Id", "Layout IDs must be nonempty and unique.");
        errors.Check(!string.IsNullOrWhiteSpace(profile.Name), path + ".Name", "A layout name is required.");
        if (errors.Check(profile.Appearance != null, path + ".Appearance", "Appearance settings are required."))
        {
            errors.Check(profile.Appearance!.DarkColors != null, path + ".Appearance.DarkColors", "The dark color palette is required.");
            errors.Check(profile.Appearance.LightColors != null, path + ".Appearance.LightColors", "The light color palette is required.");
            errors.CheckEnum(profile.Appearance.Row.Background, path + ".Appearance.Row.Background");
            errors.Check(
                BreadcrumbStyleChoices.ForLayouts.Contains(profile.Appearance.DefaultBreadcrumbStyle),
                path + ".Appearance.DefaultBreadcrumbStyle",
                "Choose a default breadcrumb style.");
            errors.Check(
                IsSingleLine(profile.Appearance.BreadcrumbSeparator),
                path + ".Appearance.BreadcrumbSeparator",
                "Use a single line of text for the breadcrumb separator.");
            var icons = profile.Appearance.BreadcrumbIcons;
            errors.CheckEnum(icons.Mode, path + ".Appearance.BreadcrumbIcons.Mode");
            errors.Check(
                !icons.Custom.IsDefault && icons.Custom.All(kind => Enum.IsDefined(typeof(BreadcrumbIconKind), kind)) &&
                icons.Custom.Distinct().Count() == icons.Custom.Length,
                path + ".Appearance.BreadcrumbIcons.Custom",
                "Choose each supported breadcrumb icon at most once.");
        }

        if (errors.Check(profile.Layouts != null, path + ".Layouts", "Surface layouts are required."))
        {
            var instanceIds = new HashSet<string>(StringComparer.Ordinal);
            var rowIds = new HashSet<string>(StringComparer.Ordinal);
            var validRows = true;
            foreach (var location in EditorBarLayouts.Locations)
            {
                var rows = profile.Layouts!.GetRows(location);
                var locationPath = path + ".Layouts." + location;
                if (!errors.Check(!rows.IsDefaultOrEmpty, locationPath, "At least one row is required at each location."))
                {
                    validRows = false;
                    continue;
                }

                if (location == EditorBarSurface.StatusBar)
                {
                    errors.Check(rows.Length == 1 && rows[0]?.Density == DisplayStyle.Compact, locationPath, "The status bar requires one compact row.");
                }

                for (var index = 0; index < rows.Length; index++)
                {
                    var row = rows[index];
                    var rowPath = IndexedPath(locationPath, index);
                    if (!errors.Check(row != null, rowPath, "A row is required."))
                    {
                        validRows = false;
                        continue;
                    }

                    errors.Check(!string.IsNullOrWhiteSpace(row!.Id) && rowIds.Add(row.Id), rowPath + ".Id", "Row IDs must be nonempty and unique in a layout.");
                    errors.CheckEnum(row.Density, rowPath + ".Density");
                    if (row is StatusBarLayout statusBar)
                    {
                        errors.CheckEnum(statusBar.Placement, rowPath + ".Placement");
                    }

                    ValidateElements(row.Elements, rowPath + ".Elements", instanceIds, errors);
                }
            }

            if (validRows)
            {
                errors.Check(
                    profile.Layouts!.HasRequiredOptionsAccess,
                    path + ".Layouts",
                    "At least one populated Editor Bar row must end with Editor Bar options.");
            }
        }
    }

    private static void ValidateElements(
        ImmutableArray<LayoutElement> elements,
        string path,
        HashSet<string> instanceIds,
        ValidationContext errors)
    {
        if (!errors.Check(!elements.IsDefault, path, "The layout elements collection is required."))
        {
            return;
        }

        var elementIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < elements.Length; index++)
        {
            var element = elements[index];
            var elementPath = IndexedPath(path, index);
            if (!errors.Check(element != null, elementPath, "A layout element is required."))
            {
                continue;
            }

            errors.Check(!string.IsNullOrWhiteSpace(element!.InstanceId) && instanceIds.Add(element.InstanceId), elementPath + ".InstanceId", "Element instance IDs must be nonempty and unique within a layout.");

            // An unavailable element is not a malformed document. Keep its stable ID for a future renderer/version.
            errors.Check(
                !string.IsNullOrWhiteSpace(element.ElementId) && (LayoutElementCatalog.CanRepeat(element.ElementId) || elementIds.Add(element.ElementId)),
                elementPath + ".ElementId",
                "Element types must be nonempty. Flexible space, each breadcrumb type and unavailable elements can appear only once per row.");
            errors.CheckEnum(element.OverflowBehavior, elementPath + ".OverflowBehavior");
            if (LayoutElementCatalog.IsStructural(element.ElementId))
            {
                errors.Check(
                    element.OverflowBehavior == LayoutOverflowBehavior.KeepVisible,
                    elementPath + ".OverflowBehavior",
                    "Layout elements cannot move into overflow.");
            }

            ValidateElementSettings(element, elementPath + ".Settings", errors);
        }
    }

    private static void ValidateElementSettings(LayoutElement element, string path, ValidationContext errors)
    {
        if (!errors.Check(element.Settings != null, path, "Element settings are required."))
        {
            return;
        }

        if (element.Settings is BreadcrumbElementSettings breadcrumb)
        {
            errors.CheckEnum(breadcrumb.BreadcrumbStyle, path + ".BreadcrumbStyle");
        }

        switch (element.ElementId)
        {
            case BuiltInElementIds.CustomLabel:
                errors.Check(
                    element.Settings is CustomLabelElementSettings customLabel &&
                    !string.IsNullOrWhiteSpace(customLabel.Text) && IsSingleLine(customLabel.Text),
                    path + ".Text",
                    "Enter a single line of text for the custom label.");
                break;

            case BuiltInElementIds.LocationBreadcrumbs:
                if (element.Settings is LocationBreadcrumbElementSettings location)
                {
                    errors.CheckEnum(location.SearchResultViewDefault, path + ".SearchResultViewDefault");
                }
                else
                {
                    errors.Check(false, path, "Choose Location breadcrumb settings.");
                }

                break;

            case BuiltInElementIds.StructureBreadcrumbs:
                if (element.Settings is StructureBreadcrumbElementSettings structure)
                {
                    errors.CheckEnum(structure.StandaloneSearchResultView, path + ".StandaloneSearchResultView");
                }
                else
                {
                    errors.Check(false, path, "Choose Code structure settings.");
                }

                break;

            case BuiltInElementIds.GitRepositoryLabel or BuiltInElementIds.SolutionLabel:
                ValidateLabelRules(element.Settings as ContextLabelSettings, path, errors);
                break;

            case BuiltInElementIds.AgentStatus:
                errors.Check(element.Settings is AgentStatusElementSettings, path, "Choose Agent status settings.");
                break;

            case BuiltInElementIds.FileLabel:
                if (element.Settings is FileLabelElementSettings fileLabel)
                {
                    errors.CheckEnum(fileLabel.Display, path + ".Display");
                    errors.CheckEnum(fileLabel.DoubleClickAction, path + ".DoubleClickAction");
                    errors.CheckEnum(fileLabel.ControlDoubleClickAction, path + ".ControlDoubleClickAction");
                }
                else
                {
                    errors.Check(false, path, "Choose File label settings.");
                }

                break;

            default:
                errors.Check(
                    LayoutElementCatalog.Find(element.ElementId) == null
                        ? element.Settings is UnavailableLayoutElementSettings
                        : element.Settings is NoLayoutElementSettings,
                    path,
                    "The settings must match the element type.");
                break;
        }
    }

    private static void ValidateLabelRules(ContextLabelSettings? label, string path, ValidationContext errors)
    {
        if (label == null || label.Rules.IsDefault)
        {
            errors.Check(false, path, "Label rules are required.");
            return;
        }

        for (var index = 0; index < label.Rules.Length; index++)
        {
            var rule = label.Rules[index];
            var rulePath = IndexedPath(path + ".Rules", index);
            if (rule == null)
            {
                errors.Check(false, rulePath, "A label rule is required.");
                continue;
            }

            errors.Check(!string.IsNullOrWhiteSpace(rule.Pattern), rulePath + ".Pattern", "Enter a name or pattern.");
            errors.Check(LabelStyleRule.IsValidIcon(rule.Icon), rulePath + ".Icon", "Choose a shape or enter an emoji on one line.");
        }
    }

    private static bool IsSingleLine(string? text) =>
        text != null && !text.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029');

    private static string IndexedPath(string path, int index) => path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";

    private sealed class ValidationContext(ConfigurationScope scope)
    {
        private readonly ImmutableArray<ConfigurationValidationError>.Builder _errors = ImmutableArray.CreateBuilder<ConfigurationValidationError>();

        internal bool Check(bool condition, string path, string message)
        {
            if (!condition)
            {
                this._errors.Add(new ConfigurationValidationError(scope, path, message));
            }

            return condition;
        }

        internal void CheckEnum<T>(T value, string path)
            where T : struct, Enum => this.Check(Enum.IsDefined(typeof(T), value), path, "Choose a supported value.");

        internal ImmutableArray<ConfigurationValidationError> ToImmutable() => this._errors.ToImmutable();
    }
}
