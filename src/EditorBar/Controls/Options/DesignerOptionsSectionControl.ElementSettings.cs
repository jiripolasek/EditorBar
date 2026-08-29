// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Options;
using JPSoftworks.EditorBar.ViewModels;

namespace JPSoftworks.EditorBar.Controls;

public partial class DesignerOptionsSectionControl
{
    private static readonly EnumViewModel<int>[] FileLabelDisplayOptions =
    [
        new((int)FileLabelDisplay.FileName, "File name"),
        new((int)FileLabelDisplay.RelativePathInProject, "Relative path in project"),
        new((int)FileLabelDisplay.RelativePathInSolution, "Relative path in solution"),
        new((int)FileLabelDisplay.AbsolutePath, "Absolute path"),
    ];

    private static readonly EnumViewModel<int>[] FileActionOptions =
    [
        new((int)FileAction.None, "Do nothing"),
        new((int)FileAction.OpenContainingFolder, "Open containing folder"),
        new((int)FileAction.OpenInTerminal, "Open in terminal"),
        new((int)FileAction.OpenInExternalEditor, "Open in external editor"),
        new((int)FileAction.OpenInDefaultEditor, "Open in default editor"),
        new((int)FileAction.CopyRelativePath, "Copy relative path"),
        new((int)FileAction.CopyAbsolutePath, "Copy full path"),
    ];

    private static readonly EnumViewModel<int>[] MemberResultViewOptions =
    [
        new((int)MemberTreeSearchResultView.Tree, "Tree"),
        new((int)MemberTreeSearchResultView.List, "List"),
        new((int)MemberTreeSearchResultView.RememberLastUsed, "Remember last used"),
    ];

    /// <summary>Gets the available File label presentations.</summary>
    public IEnumerable FileLabelDisplays => FileLabelDisplayOptions;

    /// <summary>Gets the available File label activation actions.</summary>
    public IEnumerable FileLabelActions => FileActionOptions;

    /// <summary>Gets the available Code structure result presentations.</summary>
    public IEnumerable MemberResultViews => MemberResultViewOptions;

    /// <summary>Gets a value indicating whether the selected element owns Location breadcrumb settings.</summary>
    public bool HasSelectedLocationBreadcrumbSettings =>
        this.LayoutsEditor.SelectedElementSettings is LocationBreadcrumbElementSettings;

    /// <summary>Gets a value indicating whether the selected element owns File label settings.</summary>
    public bool HasSelectedFileLabelSettings =>
        this.LayoutsEditor.SelectedElementSettings is FileLabelElementSettings;

    /// <summary>Gets a value indicating whether the selected element owns Code structure settings.</summary>
    public bool HasSelectedStructureBreadcrumbSettings =>
        this.LayoutsEditor.SelectedElementSettings is StructureBreadcrumbElementSettings;

    /// <summary>Gets or sets a value indicating whether the selected Location element shows the solution root.</summary>
    public bool SelectedLocationShowSolutionRoot
    {
        get => this.LocationSettings?.ShowSolutionRoot ?? false;
        set => this.UpdateLocation(settings => settings with { ShowSolutionRoot = value });
    }

    /// <summary>Gets or sets a value indicating whether the selected Location element shows solution folders.</summary>
    public bool SelectedLocationShowSolutionFolders
    {
        get => this.LocationSettings?.ShowSolutionFolders ?? false;
        set => this.UpdateLocation(settings => settings with { ShowSolutionFolders = value });
    }

    /// <summary>Gets or sets a value indicating whether the selected Location element shows the project.</summary>
    public bool SelectedLocationShowProject
    {
        get => this.LocationSettings?.ShowProject ?? false;
        set => this.UpdateLocation(settings => settings with { ShowProject = value });
    }

    /// <summary>Gets or sets a value indicating whether the selected Location element shows project folders.</summary>
    public bool SelectedLocationShowProjectFolders
    {
        get => this.LocationSettings?.ShowProjectFolders ?? false;
        set => this.UpdateLocation(settings => settings with { ShowProjectFolders = value });
    }

    /// <summary>Gets or sets a value indicating whether the selected Location element shows a parent folder.</summary>
    public bool SelectedLocationShowParentFolder
    {
        get => this.LocationSettings?.ShowParentFolder ?? false;
        set => this.UpdateLocation(settings => settings with { ShowParentFolder = value });
    }

    /// <summary>Gets or sets a value indicating whether the selected Location element shows the file name.</summary>
    public bool SelectedLocationShowFileName
    {
        get => this.LocationSettings?.ShowFileName ?? false;
        set => this.UpdateLocation(settings => settings with { ShowFileName = value });
    }

    /// <summary>Gets or sets the selected File label presentation.</summary>
    public int SelectedFileLabelDisplay
    {
        get => (int)(this.FileLabelSettings?.Display ?? FileLabelDisplay.FileName);
        set => this.UpdateFileLabel(settings => settings with { Display = (FileLabelDisplay)value });
    }

    /// <summary>Gets or sets the selected File label's double-click action.</summary>
    public int SelectedFileLabelDoubleClickAction
    {
        get => (int)(this.FileLabelSettings?.DoubleClickAction ?? FileAction.None);
        set => this.UpdateFileLabel(settings => settings with { DoubleClickAction = (FileAction)value });
    }

    /// <summary>Gets or sets the selected File label's modified double-click action.</summary>
    public int SelectedFileLabelControlDoubleClickAction
    {
        get => (int)(this.FileLabelSettings?.ControlDoubleClickAction ?? FileAction.None);
        set => this.UpdateFileLabel(settings => settings with { ControlDoubleClickAction = (FileAction)value });
    }

    /// <summary>Gets or sets the selected Code structure element's filtered-result presentation.</summary>
    public int SelectedStructureSearchResultView
    {
        get => (int)(this.StructureSettings?.SearchResultViewDefault ?? MemberTreeSearchResultView.Tree);
        set => this.UpdateStructure(settings => settings with { SearchResultViewDefault = (MemberTreeSearchResultView)value });
    }

    /// <summary>Gets or sets a value indicating whether the selected Code structure element shows its empty filter box.</summary>
    public bool SelectedStructureShowFilterBoxWhenEmpty
    {
        get => this.StructureSettings?.ShowFilterBoxWhenEmpty ?? false;
        set => this.UpdateStructure(settings => settings with { ShowFilterBoxWhenEmpty = value });
    }

    private LocationBreadcrumbElementSettings? LocationSettings =>
        this.LayoutsEditor.SelectedElementSettings as LocationBreadcrumbElementSettings;

    private FileLabelElementSettings? FileLabelSettings =>
        this.LayoutsEditor.SelectedElementSettings as FileLabelElementSettings;

    private StructureBreadcrumbElementSettings? StructureSettings =>
        this.LayoutsEditor.SelectedElementSettings as StructureBreadcrumbElementSettings;

    private void UpdateLocation(System.Func<LocationBreadcrumbElementSettings, LocationBreadcrumbElementSettings> update) =>
        this.LayoutsEditor.UpdateSelectedElementSettings(update);

    private void UpdateFileLabel(System.Func<FileLabelElementSettings, FileLabelElementSettings> update) =>
        this.LayoutsEditor.UpdateSelectedElementSettings(update);

    private void UpdateStructure(System.Func<StructureBreadcrumbElementSettings, StructureBreadcrumbElementSettings> update) =>
        this.LayoutsEditor.UpdateSelectedElementSettings(update);
}
