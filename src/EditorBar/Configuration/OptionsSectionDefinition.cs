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
            OptionsSection.General,
            "General",
            "Global enable and document eligibility."),
        new OptionsSectionDefinition(
            OptionsSection.Profiles,
            "Appearance",
            "Manage profiles and their shared visual appearance."),
        new OptionsSectionDefinition(
            OptionsSection.Designer,
            "Designer",
            "Stack rows above or below the editor and drag elements into place."),
        new OptionsSectionDefinition(
            OptionsSection.Matching,
            "Matching",
            "Choose a complete profile by editor type or file extension."),
        new OptionsSectionDefinition(
            OptionsSection.Integrations,
            "Integrations",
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
