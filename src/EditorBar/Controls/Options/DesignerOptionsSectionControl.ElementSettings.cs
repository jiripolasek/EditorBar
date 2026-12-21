// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections;
using System.Linq;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Options;
using JPSoftworks.EditorBar.ViewModels;

namespace JPSoftworks.EditorBar.Controls;

public partial class DesignerOptionsSectionControl
{
    private static readonly EnumViewModel<int>[] BreadcrumbStyleOptions = BreadcrumbStyleChoices.ForSegments
        .Select(style => new EnumViewModel<int>((int)style, style.ToString())).ToArray();

    private static readonly EnumViewModel<bool>[] AgentStatusDisplayOptions =
    [
        new(true, "Icon and text"),
        new(false, "Icon only"),
    ];

    private static readonly EnumViewModel<int>[] FileLabelDisplayOptions =
    [
        new((int)FileLabelDisplay.FileName, "File name"),
        new((int)FileLabelDisplay.RelativePathInProject, "Relative path in project"),
        new((int)FileLabelDisplay.RelativePathInSolution, "Relative path in solution"),
        new((int)FileLabelDisplay.AbsolutePath, "Full path"),
    ];

    private static readonly EnumViewModel<int>[] FileActionOptions =
    [
        FileActionOption(FileAction.None),
        FileActionOption(FileAction.OpenContainingFolder),
        FileActionOption(FileAction.OpenInTerminal),
        FileActionOption(FileAction.OpenInExternalEditor),
        FileActionOption(FileAction.OpenInDefaultEditor),
        FileActionOption(FileAction.CopyRelativePath),
        FileActionOption(FileAction.CopyAbsolutePath),
    ];

    private static EnumViewModel<int> FileActionOption(FileAction action) =>
        new((int)action, FileLabelElementSettings.GetActionName(action));

    private static readonly EnumViewModel<int>[] MemberResultViewOptions =
    [
        new((int)MemberTreeSearchResultView.Tree, "Tree"),
        new((int)MemberTreeSearchResultView.List, "List"),
        new((int)MemberTreeSearchResultView.RememberLastUsed, "Remember last used"),
    ];

    /// <summary>Gets the breadcrumb styles, including inheritance from Appearance.</summary>
    public IEnumerable BreadcrumbStyles => BreadcrumbStyleOptions;

    /// <summary>Gets a value indicating whether the selection is a breadcrumb segment.</summary>
    public bool HasSelectedBreadcrumbSettings => this.LayoutsEditor.SelectedElementSettings is BreadcrumbElementSettings;

    /// <summary>Gets or sets the style shared by the selected trail.</summary>
    public int SelectedBreadcrumbStyle
    {
        get => (int)this.LayoutsEditor.SelectedBreadcrumbStyle;
        set => this.LayoutsEditor.SelectedBreadcrumbStyle = (BreadcrumbStyle)value;
    }

    /// <summary>Gets the label for the adjacent segment sharing this style.</summary>
    public string? BreadcrumbLinkText =>
        this.LayoutsEditor.LinkedBreadcrumbName is { } name ? "Linked to " + name : null;

    /// <summary>Gets the available Agent status presentations.</summary>
    public IEnumerable AgentStatusDisplays => AgentStatusDisplayOptions;

    /// <summary>Gets the available File label presentations.</summary>
    public IEnumerable FileLabelDisplays => FileLabelDisplayOptions;

    /// <summary>Gets the available File label activation actions.</summary>
    public IEnumerable FileLabelActions => FileActionOptions;

    /// <summary>Gets the available views for filtered popup results.</summary>
    public IEnumerable MemberResultViews => MemberResultViewOptions;

    /// <summary>Gets a value indicating whether the selected element owns Location breadcrumb settings.</summary>
    public bool HasSelectedLocationBreadcrumbSettings =>
        this.LayoutsEditor.SelectedElementSettings is LocationBreadcrumbElementSettings;

    /// <summary>Gets a value indicating whether Agent status is selected.</summary>
    public bool HasSelectedAgentStatusSettings =>
        this.LayoutsEditor.SelectedElementSettings is AgentStatusElementSettings;

    /// <summary>Gets a value indicating whether a custom label is selected.</summary>
    public bool HasSelectedCustomLabelSettings =>
        this.LayoutsEditor.SelectedElementSettings is CustomLabelElementSettings;

    /// <summary>Gets a value indicating whether the selected element owns File label settings.</summary>
    public bool HasSelectedFileLabelSettings =>
        this.LayoutsEditor.SelectedElementSettings is FileLabelElementSettings;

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

    /// <summary>Gets or sets a value indicating whether to show activity text beside the agent icon.</summary>
    public bool SelectedAgentShowText
    {
        get => this.LayoutsEditor.SelectedElementSettings is AgentStatusElementSettings { ShowText: true };
        set => this.LayoutsEditor.UpdateSelectedElementSettings<AgentStatusElementSettings>(settings => settings with { ShowText = value });
    }

    /// <summary>Gets or sets the text of the selected custom label.</summary>
    public string SelectedCustomLabelText
    {
        get => (this.LayoutsEditor.SelectedElementSettings as CustomLabelElementSettings)?.Text ?? string.Empty;
        set => this.LayoutsEditor.UpdateSelectedElementSettings<CustomLabelElementSettings>(settings => settings with { Text = value });
    }

    /// <summary>Gets or sets a value indicating whether to expand variables in the selected label.</summary>
    public bool SelectedCustomLabelExpandVariables
    {
        get => this.LayoutsEditor.SelectedElementSettings is CustomLabelElementSettings { ExpandVariables: true };
        set => this.LayoutsEditor.UpdateSelectedElementSettings<CustomLabelElementSettings>(settings => settings with { ExpandVariables = value });
    }

    /// <summary>Gets the label preview for the sample document.</summary>
    public string SelectedCustomLabelPreview =>
        (this.LayoutsEditor.SelectedElementSettings as CustomLabelElementSettings)?.Preview() ?? string.Empty;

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

    /// <summary>Gets or sets the selected location segment's view for filtered files and folders.</summary>
    public int SelectedLocationResultView
    {
        get => (int)(this.LocationSettings?.SearchResultViewDefault ?? MemberTreeSearchResultView.Tree);
        set => this.UpdateLocation(settings => settings with { SearchResultViewDefault = (MemberTreeSearchResultView)value });
    }

    /// <summary>Gets or sets a value indicating whether this segment shows its filter box before typing.</summary>
    public bool SelectedPopupShowFilterBoxWhenEmpty
    {
        get => this.LayoutsEditor.SelectedElementSettings is BreadcrumbElementSettings { ShowFilterBoxWhenEmpty: true };
        set => this.LayoutsEditor.UpdateSelectedElementSettings<BreadcrumbElementSettings>(settings => settings with { ShowFilterBoxWhenEmpty = value });
    }

    private LocationBreadcrumbElementSettings? LocationSettings =>
        this.LayoutsEditor.SelectedElementSettings as LocationBreadcrumbElementSettings;

    private FileLabelElementSettings? FileLabelSettings =>
        this.LayoutsEditor.SelectedElementSettings as FileLabelElementSettings;

    private void UpdateLocation(System.Func<LocationBreadcrumbElementSettings, LocationBreadcrumbElementSettings> update) =>
        this.LayoutsEditor.UpdateSelectedElementSettings(update);

    private void UpdateFileLabel(System.Func<FileLabelElementSettings, FileLabelElementSettings> update) =>
        this.LayoutsEditor.UpdateSelectedElementSettings(update);
}
