// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Drawing;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Current product defaults reserved for fresh-install initialization. Keep these independent of frozen legacy migration defaults.
/// Application lifecycle state is intentionally not part of preference defaults.
/// </summary>
internal static class ConfigurationDefaults
{
    internal const string BuiltInProfileId = "default";
    internal const string BreadcrumbSeparator = "\uFE65";

    internal static PortableConfiguration CreatePortable() => new(
        ConfigurationSchema.Portable,
        new GeneralConfiguration(true, false, false, false, false, false),
        BuiltInProfileId,
        ImmutableArray.Create(new EditorBarProfile(
            BuiltInProfileId,
            "Default",
            new AppearanceConfiguration(RowAppearance.Default, CreateDarkColors(), CreateLightColors()),
            new EditorBarLayouts(
                ImmutableArray.Create(CreateLayout("top", true)),
                ImmutableArray.Create(CreateLayout("bottom", false)),
                ImmutableArray.Create(CreateLayout("bottom-control", false)),
                ImmutableArray.Create(CreateLayout("bottom-control-right", false)),
                ImmutableArray.Create(StatusBarLayout.Empty)))),
        ImmutableArray<ProfileRule>.Empty);

    internal static MachineConfiguration CreateMachine() => new(
        ConfigurationSchema.Machine,
        "notepad.exe",
        "$(FilePath)",
        TerminalProfile.WindowsTerminal,
        "wt.exe",
        "-d \"$(WorkingDirectory)\"",
        false);

    private static SurfaceLayout CreateLayout(string surfaceId, bool populated)
    {
        if (!populated)
        {
            return new SurfaceLayout(
                surfaceId,
                DisplayStyle.Normal,
                ImmutableArray<LayoutElement>.Empty);
        }

        LayoutElement Element(string id) => new(
            surfaceId + "/" + id,
            id,
            LayoutElementCatalog.GetDefaultOverflowBehavior(id));

        return new SurfaceLayout(
            surfaceId,
            DisplayStyle.Normal,
            ImmutableArray.Create(
                Element(BuiltInElementIds.LocationBreadcrumbs),
                Element(BuiltInElementIds.StructureBreadcrumbs),
                Element(BuiltInElementIds.FlexibleSpace),
                Element(BuiltInElementIds.ShowDocumentOutline),
                Element(BuiltInElementIds.LocateInSolutionExplorer),
                Element(BuiltInElementIds.DebugInformation),
                Element(BuiltInElementIds.OpenDefaultEditor),
                Element(BuiltInElementIds.OpenExternalEditor),
                Element(BuiltInElementIds.OpenContainingFolder),
                Element(BuiltInElementIds.OpenTerminal),
                Element(BuiltInElementIds.Options)));
    }

    private static EditorBarColorSet CreateDarkColors() => new()
    {
        SolutionBackground = Color.FromArgb(92, 58, 145),
        SolutionForeground = Color.WhiteSmoke,
        NonSolutionRootBackground = Color.FromArgb(96, 96, 96),
        NonSolutionRootForeground = Color.WhiteSmoke,
        ProjectBackground = Color.FromArgb(48, 111, 160),
        ProjectForeground = Color.WhiteSmoke,
        SolutionFolderBackground = Color.FromArgb(173, 131, 40),
        SolutionFolderForeground = Color.WhiteSmoke,
        ParentFolderBackground = Color.FromArgb(102, 134, 57),
        ParentFolderForeground = Color.WhiteSmoke,
        ProjectFoldersBackground = Color.FromArgb(92, 120, 69),
        ProjectFoldersForeground = Color.WhiteSmoke,
        FileBreadcrumbBackground = Color.FromArgb(0, 255, 255, 255),
        FileBreadcrumbForeground = Color.Gainsboro,
        StructureBreadcrumbBackground = Color.FromArgb(0, 255, 255, 255),
        StructureBreadcrumbForeground = Color.Gainsboro,
    };

    private static EditorBarColorSet CreateLightColors() => new()
    {
        SolutionBackground = Color.Purple,
        SolutionForeground = SystemColors.ControlText,
        NonSolutionRootBackground = Color.Silver,
        NonSolutionRootForeground = SystemColors.ControlText,
        ProjectBackground = Color.LightSkyBlue,
        ProjectForeground = SystemColors.ControlText,
        SolutionFolderBackground = Color.Gold,
        SolutionFolderForeground = SystemColors.ControlText,
        ParentFolderBackground = Color.YellowGreen,
        ParentFolderForeground = SystemColors.ControlText,
        ProjectFoldersBackground = Color.FromArgb(192, 218, 138),
        ProjectFoldersForeground = SystemColors.ControlText,
        FileBreadcrumbBackground = Color.FromArgb(0, 255, 255, 255),
        FileBreadcrumbForeground = SystemColors.ControlText,
        StructureBreadcrumbBackground = Color.FromArgb(0, 255, 255, 255),
        StructureBreadcrumbForeground = SystemColors.ControlText,
    };
}
