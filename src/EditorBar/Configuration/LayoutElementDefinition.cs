// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

internal enum ToolboxCategory
{
    Layout,
    Navigation,
    FileActions,
    Git,
    Tools,
}

/// <summary>
/// Describes one functionality that can be placed on an Editor Bar surface.
/// </summary>
internal sealed record LayoutElementDefinition(
    string ElementId,
    string DisplayName,
    string PreviewName,
    string Description,
    LayoutOverflowBehavior DefaultOverflowBehavior,
    bool IsStructural = false)
{
    internal LayoutElementSettings? InitialSettings { get; init; }

    /// <summary>Gets a value indicating whether the element is rendered as an icon-only command on the Editor Bar.</summary>
    public bool IsIconButton => LayoutElementCatalog.IsIconButton(this.ElementId);

    public string ToolboxKind => this.IsIconButton ? "Button" : this.ElementId switch
    {
        BuiltInElementIds.LocationBreadcrumbs or BuiltInElementIds.StructureBreadcrumbs or BuiltInElementIds.OutlineDialect => "Dropdown",
        BuiltInElementIds.FlexibleSpace or BuiltInElementIds.Separator => "Layout",
        _ => "Label",
    };

    internal ToolboxCategory ToolboxGroup => this.ElementId switch
    {
        BuiltInElementIds.FlexibleSpace or BuiltInElementIds.Separator or BuiltInElementIds.CustomLabel => ToolboxCategory.Layout,
        BuiltInElementIds.LocationBreadcrumbs or BuiltInElementIds.StructureBreadcrumbs or BuiltInElementIds.OutlineDialect or
            BuiltInElementIds.ShowDocumentOutline or BuiltInElementIds.LocateInOutline or BuiltInElementIds.FileLabel or
            BuiltInElementIds.SolutionLabel or BuiltInElementIds.LocateInSolutionExplorer => ToolboxCategory.Navigation,
        BuiltInElementIds.GitBranchLabel or BuiltInElementIds.GitRepositoryLabel or BuiltInElementIds.AgentStatus or
            BuiltInElementIds.CopyGitBranchName or BuiltInElementIds.CopyGitRepositoryPath or BuiltInElementIds.CopyGitRelativePath or
            BuiltInElementIds.OpenGitRepositoryFolder or BuiltInElementIds.OpenGitRepositoryTerminal or BuiltInElementIds.ShowGitWorktrees => ToolboxCategory.Git,
        BuiltInElementIds.OpenDefaultEditor or BuiltInElementIds.OpenExternalEditor or
            BuiltInElementIds.OpenContainingFolder or BuiltInElementIds.OpenTerminal => ToolboxCategory.FileActions,
        _ => ToolboxCategory.Tools,
    };

    internal string ToolboxTitle => this.ToolboxGroup == ToolboxCategory.FileActions ? "FILE ACTIONS" : this.ToolboxGroup.ToString().ToUpperInvariant();

    internal bool MatchesSearch(string term) =>
        this.DisplayName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
        this.ToolboxKind.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
        this.ToolboxTitle.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
        this.SearchAliases.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;

    private string SearchAliases => this.ElementId switch
    {
        BuiltInElementIds.FlexibleSpace => "spacer",
        BuiltInElementIds.Separator => "divider",
        BuiltInElementIds.CustomLabel => "text message variables environment template",
        BuiltInElementIds.AgentStatus => "chat activity",
        BuiltInElementIds.StructureBreadcrumbs => "breadcrumbs members",
        BuiltInElementIds.OutlineDialect => "sql powershell version parser language header c++",
        BuiltInElementIds.ShowDocumentOutline => "document outline structure symbols tool window",
        BuiltInElementIds.LocateInOutline => "current symbol caret reveal",
        BuiltInElementIds.FileLabel => this.InitialSettings switch
        {
            FileLabelElementSettings { Display: FileLabelDisplay.RelativePathInSolution } => "file filepath project solution copy double-click ctrl",
            FileLabelElementSettings { Display: FileLabelDisplay.AbsolutePath } => "file filepath absolute copy double-click ctrl",
            _ => "filename copy double-click ctrl",
        },
        BuiltInElementIds.ShowGitWorktrees => "browse worktree",
        BuiltInElementIds.Options => "settings",
        _ => string.Empty,
    };
}
