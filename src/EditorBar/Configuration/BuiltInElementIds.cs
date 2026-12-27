// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// IDs for existing functionality. Factories and rendering are a later, separate change.
/// </summary>
internal static class BuiltInElementIds
{
    internal const string FlexibleSpace = "flexible-space";
    internal const string Separator = "separator";
    internal const string CustomLabel = "custom-label";
    internal const string LocationBreadcrumbs = "location-breadcrumbs";
    internal const string StructureBreadcrumbs = "structure-breadcrumbs";
    internal const string OutlineDialect = "outline-dialect";
    internal const string ShowDocumentOutline = "show-document-outline";
    internal const string LocateInOutline = "locate-in-outline";
    internal const string FileLabel = "file-label";
    internal const string GitBranchLabel = "git-branch-label";
    internal const string GitRepositoryLabel = "git-repository-label";
    internal const string AgentStatus = "agent-status";
    internal const string SolutionLabel = "solution-label";
    internal const string LocateInSolutionExplorer = "locate-in-solution-explorer";
    internal const string DebugInformation = "debug-information";
    internal const string OpenDefaultEditor = "open-default-editor";
    internal const string OpenExternalEditor = "open-external-editor";
    internal const string OpenContainingFolder = "open-containing-folder";
    internal const string OpenTerminal = "open-terminal";
    internal const string CopyGitBranchName = "copy-git-branch-name";
    internal const string CopyGitRepositoryPath = "copy-git-repository-path";
    internal const string CopyGitRelativePath = "copy-git-relative-path";
    internal const string OpenGitRepositoryFolder = "open-git-repository-folder";
    internal const string OpenGitRepositoryTerminal = "open-git-repository-terminal";
    internal const string ShowGitWorktrees = "show-git-worktrees";
    internal const string Options = "options";
}
