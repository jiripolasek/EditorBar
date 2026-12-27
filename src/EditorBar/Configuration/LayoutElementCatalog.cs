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
            BuiltInElementIds.Separator,
            "Separator",
            "|",
            "Draw a vertical divider between groups of elements. Add as many as you need.",
            LayoutOverflowBehavior.KeepVisible,
            true),
        new(
            BuiltInElementIds.CustomLabel,
            "Custom label",
            "Label",
            "Show a line of text with optional file, solution, Git and environment variables.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.LocationBreadcrumbs,
            "Location breadcrumbs",
            "SampleProject > Views",
            "Navigate the solution, project, folders, and current file.",
            LayoutOverflowBehavior.KeepVisible),
        new(
            BuiltInElementIds.StructureBreadcrumbs,
            "Code structure",
            "SampleDocument > Text",
            "Navigate types and members in the current document.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.OutlineDialect,
            "Outline dialect",
            "PostgreSQL",
            "Choose the SQL dialect, PowerShell version or C/C++ header language for this file's outline. Hidden for other files.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.ShowDocumentOutline,
            "Show Editor Bar Outline",
            "Outline",
            "Open the Editor Bar Outline tool window and focus the filter for the current document.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.LocateInOutline,
            "Locate in Outline",
            "Locate in Outline",
            "Select the symbol at the caret in the Editor Bar Outline tool window.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.FileLabel,
            "File name or path",
            "File",
            "Show the file name, a relative path, or the full path. Assign double-click actions to copy a path or open a folder. Right-click for more file actions.",
            LayoutOverflowBehavior.OverflowFirst),
        new(
            BuiltInElementIds.GitBranchLabel,
            "Git branch",
            "feature/search",
            "Show the current branch. Click to open the Git menu. Right-click to edit branch rules.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.GitRepositoryLabel,
            "Git repository",
            "Repository",
            "Show the Git working folder name. Click to open its folder.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.AgentStatus,
            "Agent status",
            "Working",
            "Show the agent icon with optional activity text for this file's worktree. Click to open its chat. Hidden when no chat is associated.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.SolutionLabel,
            "Solution",
            "Solution",
            "Show the current solution name. Click to open its folder.",
            LayoutOverflowBehavior.Automatic),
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
            BuiltInElementIds.CopyGitBranchName,
            "Copy Git branch name",
            "Branch",
            "Copy the current branch name for the file.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.CopyGitRepositoryPath,
            "Copy Git repository path",
            "Repo path",
            "Copy the full path of the Git working tree.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.CopyGitRelativePath,
            "Copy file path relative to Git root",
            "Git path",
            "Copy the file path from the Git root using forward slashes.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.OpenGitRepositoryFolder,
            "Open Git repository folder",
            "Repo folder",
            "Open the Git working tree in File Explorer.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.OpenGitRepositoryTerminal,
            "Open Git repository in terminal",
            "Repo terminal",
            "Open the configured terminal at the Git root.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.ShowGitWorktrees,
            "Git worktrees",
            "Worktrees",
            "Open or compare this file in another worktree, copy its root path, or open a folder or terminal.",
            LayoutOverflowBehavior.Automatic),
        new(
            BuiltInElementIds.Options,
            "Editor Bar options",
            "Options",
            "Open the settings menu. You can also right-click empty space on the bar.",
            LayoutOverflowBehavior.KeepVisible));

    internal static ImmutableArray<LayoutElementDefinition> All { get; } = FeatureFlags.AgentIntegration
        ? Definitions
        : Definitions.RemoveAll(definition => definition.ElementId == BuiltInElementIds.AgentStatus);

    private static readonly ImmutableArray<LayoutElementDefinition> ToolboxItems = CreateToolboxItems().ToImmutableArray();

    private static IEnumerable<LayoutElementDefinition> CreateToolboxItems()
    {
        foreach (var definition in All)
        {
            if (definition.ElementId != BuiltInElementIds.FileLabel)
            {
                yield return definition;
                continue;
            }

            // Only the Toolbox expands the single persisted file label into presets.
            var defaults = (FileLabelElementSettings)CreateDefaultSettings(definition.ElementId);
            yield return definition with
            {
                DisplayName = "File name",
                Description = "Show just the file name, including its extension. Customize double-click actions in Properties.",
                InitialSettings = defaults with { Display = FileLabelDisplay.FileName },
            };
            yield return definition with
            {
                DisplayName = "Relative path",
                Description = "Show the path from the solution folder. Switch to the project folder in Properties.",
                InitialSettings = defaults with { Display = FileLabelDisplay.RelativePathInSolution },
            };
            yield return definition with
            {
                DisplayName = "Full path",
                Description = "Show the full path to the file, including its name and extension.",
                InitialSettings = defaults with { Display = FileLabelDisplay.AbsolutePath },
            };
        }
    }

    internal static IEnumerable<IGrouping<ToolboxCategory, LayoutElementDefinition>> GetToolboxGroups(string search)
    {
        var terms = search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return ToolboxItems.Where(element => terms.All(element.MatchesSearch))
            .GroupBy(element => element.ToolboxGroup)
            .OrderBy(group => group.Key);
    }

    internal static bool CanRepeat(string elementId) =>
        elementId is not (BuiltInElementIds.FlexibleSpace or BuiltInElementIds.LocationBreadcrumbs or BuiltInElementIds.StructureBreadcrumbs)
        && Definitions.Any(definition => definition.ElementId == elementId);

    internal static LayoutElementDefinition? Find(string? elementId)
    {
        if (elementId == null)
        {
            return null;
        }

        foreach (var definition in All)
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
        BuiltInElementIds.ShowDocumentOutline or
        BuiltInElementIds.LocateInOutline or
        BuiltInElementIds.LocateInSolutionExplorer or
        BuiltInElementIds.DebugInformation or
        BuiltInElementIds.OpenDefaultEditor or
        BuiltInElementIds.OpenExternalEditor or
        BuiltInElementIds.OpenContainingFolder or
        BuiltInElementIds.OpenTerminal or
        BuiltInElementIds.CopyGitBranchName or
        BuiltInElementIds.CopyGitRepositoryPath or
        BuiltInElementIds.CopyGitRelativePath or
        BuiltInElementIds.OpenGitRepositoryFolder or
        BuiltInElementIds.OpenGitRepositoryTerminal or
        BuiltInElementIds.ShowGitWorktrees or
        BuiltInElementIds.Options => true,
        _ => false,
    };

    internal static LayoutElementSettings CreateDefaultSettings(string? elementId) => elementId switch
    {
        BuiltInElementIds.CustomLabel => new CustomLabelElementSettings("Label"),
        BuiltInElementIds.LocationBreadcrumbs => new LocationBreadcrumbElementSettings(
            true,
            true,
            true,
            true,
            true,
            true),
        BuiltInElementIds.StructureBreadcrumbs => new StructureBreadcrumbElementSettings(),
        BuiltInElementIds.GitRepositoryLabel or BuiltInElementIds.SolutionLabel =>
            new ContextLabelSettings(ImmutableArray<LabelStyleRule>.Empty),
        BuiltInElementIds.AgentStatus => new AgentStatusElementSettings(ShowText: true),
        BuiltInElementIds.FileLabel => new FileLabelElementSettings(
            FileLabelDisplay.FileName,
            FileAction.OpenContainingFolder,
            FileAction.OpenInExternalEditor),
        _ when Find(elementId) != null => NoLayoutElementSettings.Instance,
        _ => new UnavailableLayoutElementSettings(new JObject()),
    };
}
