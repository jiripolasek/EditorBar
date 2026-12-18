// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Catalogs the existing Editor Bar functionality available to profile layouts.
/// </summary>
internal static class LayoutElementCatalog
{
    private static readonly ImmutableArray<LayoutElementDefinition> Definitions = ImmutableArray.Create<LayoutElementDefinition>(
        new(
            BuiltInElementIds.FlexibleSpace,
            "Flexible space",
            "Flexible space",
            "Fills the available width. Move it to decide where trailing elements begin.",
            LayoutOverflowBehavior.KeepVisible,
            true),
        new(
            BuiltInElementIds.LocationBreadcrumbs,
            "Location breadcrumbs",
            "Location",
            "Navigate the solution, project, folders, and current file.",
            LayoutOverflowBehavior.KeepVisible),
        new(
            BuiltInElementIds.StructureBreadcrumbs,
            "Code structure",
            "Structure",
            "Navigate types and members in the current document.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.FileLabel,
            "File label",
            "File",
            "Show the configured file name or path and its actions.",
            LayoutOverflowBehavior.OverflowFirst),
        new(
            BuiltInElementIds.LocateInSolutionExplorer,
            "Locate in Solution Explorer",
            "Locate",
            "Select the current document in Solution Explorer.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.DebugInformation,
            "Debug information",
            "Debug",
            "Show Editor Bar diagnostics when debug mode is enabled.",
            LayoutOverflowBehavior.OverflowFirst),
        new(
            BuiltInElementIds.OpenDefaultEditor,
            "Open in default editor",
            "Default",
            "Open the current file with its Windows default application.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.OpenExternalEditor,
            "Open in external editor",
            "External",
            "Open the current file with the executable configured on this machine.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.OpenContainingFolder,
            "Open containing folder",
            "Folder",
            "Open the current file's containing folder.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.OpenTerminal,
            "Open terminal",
            "Terminal",
            "Open the configured terminal at the current file or project.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.Options,
            "Editor Bar options",
            "Options",
            "Open the settings menu. You can also right-click empty space on the bar.",
            LayoutOverflowBehavior.KeepVisible));

    internal static ImmutableArray<LayoutElementDefinition> All => Definitions;

    internal static LayoutElementDefinition? Find(string? elementId)
    {
        if (elementId == null)
        {
            return null;
        }

        foreach (var definition in Definitions)
        {
            if (string.Equals(definition.ElementId, elementId, System.StringComparison.Ordinal))
            {
                return definition;
            }
        }

        return null;
    }

    internal static LayoutOverflowBehavior GetDefaultOverflowBehavior(string? elementId) =>
        Find(elementId)?.DefaultOverflowBehavior ?? LayoutOverflowBehavior.Automatic;

    internal static bool IsStructural(string? elementId) => Find(elementId)?.IsStructural == true;

    internal static bool IsIconButton(string? elementId) => elementId switch
    {
        BuiltInElementIds.LocateInSolutionExplorer or
        BuiltInElementIds.DebugInformation or
        BuiltInElementIds.OpenDefaultEditor or
        BuiltInElementIds.OpenExternalEditor or
        BuiltInElementIds.OpenContainingFolder or
        BuiltInElementIds.OpenTerminal or
        BuiltInElementIds.Options => true,
        _ => false,
    };

    internal static LayoutElementSettings CreateDefaultSettings(string? elementId) => elementId switch
    {
        BuiltInElementIds.LocationBreadcrumbs => new LocationBreadcrumbElementSettings(
            true,
            true,
            true,
            true,
            true,
            true),
        BuiltInElementIds.StructureBreadcrumbs => new StructureBreadcrumbElementSettings(
            false,
            MemberTreeSearchResultView.Tree),
        BuiltInElementIds.FileLabel => new FileLabelElementSettings(
            FileLabelDisplay.FileName,
            FileAction.OpenContainingFolder,
            FileAction.OpenInExternalEditor),
        _ when Find(elementId) != null => NoLayoutElementSettings.Instance,
        _ => new UnavailableLayoutElementSettings(new JObject()),
    };
}
