// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Describes one internal options section in navigation order.
/// </summary>
internal sealed class OptionsSectionDefinition
{
    private static readonly ImmutableArray<OptionsSectionDefinition> OrderedDefinitions = ImmutableArray.Create(
        new OptionsSectionDefinition(
            OptionsSection.Designer,
            "Editor bars",
            "Arrange rows and customize their elements."),
        new OptionsSectionDefinition(
            OptionsSection.Profiles,
            "Appearance",
            "Choose breadcrumb style, icons, row background and colors for this layout."),
        new OptionsSectionDefinition(
            OptionsSection.Matching,
            "File types",
            "Rules run from top to bottom. The first match chooses the layout."),
        new OptionsSectionDefinition(
            OptionsSection.General,
            "General",
            "Choose when Editor Bar appears."),
        new OptionsSectionDefinition(
            OptionsSection.Languages,
            "Languages",
            "Choose which languages support document structure. Layouts control where code breadcrumbs appear."),
        new OptionsSectionDefinition(
            OptionsSection.Integrations,
            "External tools",
            "External editor and terminal commands for this machine."),
        new OptionsSectionDefinition(
            OptionsSection.Advanced,
            "Advanced",
            "Diagnostics, transfer, and configuration maintenance."));

    private OptionsSectionDefinition(OptionsSection section, string title, string description)
    {
        this.Section = section;
        this.Title = title;
        this.Description = description;
    }

    /// <summary>
    /// Gets the section identity.
    /// </summary>
    public OptionsSection Section { get; }

    /// <summary>
    /// Gets the user-visible section title.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets the short section description.
    /// </summary>
    public string Description { get; }

    internal static ImmutableArray<OptionsSectionDefinition> MainNavigation { get; } = ImmutableArray.Create<OptionsSectionDefinition>(
        Get(OptionsSection.Designer),
        Get(OptionsSection.Profiles),
        Get(OptionsSection.Matching),
        new OptionsSectionDefinition(OptionsSection.General, "Settings", "General settings, languages, external tools, and advanced options."));

    internal bool IsGlobal => this.Section is
        OptionsSection.General or OptionsSection.Languages or OptionsSection.Integrations or OptionsSection.Advanced;

    internal static ImmutableArray<OptionsSectionDefinition> Ordered => OrderedDefinitions;

    internal static OptionsSectionDefinition Get(OptionsSection section)
    {
        foreach (var definition in OrderedDefinitions)
        {
            if (definition.Section == section)
            {
                return definition;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(section));
    }
}
