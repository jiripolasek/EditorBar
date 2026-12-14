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
    internal const string LocationBreadcrumbs = "location-breadcrumbs";
    internal const string StructureBreadcrumbs = "structure-breadcrumbs";
    internal const string FileLabel = "file-label";
    internal const string LocateInSolutionExplorer = "locate-in-solution-explorer";
    internal const string DebugInformation = "debug-information";
    internal const string OpenDefaultEditor = "open-default-editor";
    internal const string OpenExternalEditor = "open-external-editor";
    internal const string OpenContainingFolder = "open-containing-folder";
    internal const string OpenTerminal = "open-terminal";
    internal const string Options = "options";
}
