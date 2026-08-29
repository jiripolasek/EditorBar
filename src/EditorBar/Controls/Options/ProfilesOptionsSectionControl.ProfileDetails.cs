// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Helpers.Presentation;
using JPSoftworks.EditorBar.Options;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Shell;
using MediaColor = System.Windows.Media.Color;

namespace JPSoftworks.EditorBar.Controls;

public partial class ProfilesOptionsSectionControl
{
    private static readonly EnumViewModel<DisplayStyle>[] DisplayStyleOptions =
    [
        new(DisplayStyle.Normal, "Normal"),
        new(DisplayStyle.Compact, "Compact"),
    ];

    private static readonly EnumViewModel<VisualStyle>[] VisualStyleOptions =
    [
        new(VisualStyle.FullRowTransparent, "Transparent"),
        new(VisualStyle.FullRowCommandBar, "Command bar"),
        new(VisualStyle.FullRowToolWindow, "Tool window"),
    ];

    private static readonly EnumViewModel<FileLabel>[] FileLabelStyleOptions =
    [
        new(FileLabel.Hidden, "Hidden"),
        new(FileLabel.FileName, "File name"),
        new(FileLabel.RelativePathInProject, "Relative path in project"),
        new(FileLabel.RelativePathInSolution, "Relative path in solution"),
        new(FileLabel.AbsolutePath, "Absolute path"),
    ];

    private static readonly EnumViewModel<FileAction>[] FileActionOptions =
    [
        new(FileAction.None, "Do nothing"),
        new(FileAction.OpenContainingFolder, "Open containing folder"),
        new(FileAction.OpenInTerminal, "Open in terminal"),
        new(FileAction.OpenInExternalEditor, "Open in external editor"),
        new(FileAction.OpenInDefaultEditor, "Open in default editor"),
        new(FileAction.CopyRelativePath, "Copy relative path"),
        new(FileAction.CopyAbsolutePath, "Copy full path"),
    ];

    private static readonly EnumViewModel<MemberTreeSearchResultView>[] MemberResultViewOptions =
    [
        new(MemberTreeSearchResultView.Tree, "Tree"),
        new(MemberTreeSearchResultView.List, "List"),
        new(MemberTreeSearchResultView.RememberLastUsed, "Remember last used"),
    ];

    private ProfileDetailsOptionsEditor? _detailsEditor;
    private EditorColorMode _selectedColorMode = EditorColorMode.Dark;

    /// <summary>
    /// Gets the available profile density choices.
    /// </summary>
    public IEnumerable DisplayStyles => DisplayStyleOptions;

    /// <summary>
    /// Gets the available profile background choices.
    /// </summary>
    public IEnumerable VisualStyles => VisualStyleOptions;

    /// <summary>
    /// Gets the available file-label presentation choices.
    /// </summary>
    public IEnumerable FileLabelStyles => FileLabelStyleOptions;

    /// <summary>
    /// Gets the available file-label interaction choices.
    /// </summary>
    public IEnumerable FileLabelActions => FileActionOptions;

    /// <summary>
    /// Gets the available filtered member-result presentations.
    /// </summary>
    public IEnumerable MemberResultViews => MemberResultViewOptions;

    /// <summary>
    /// Gets or sets the selected profile's display density.
    /// </summary>
    public DisplayStyle DisplayStyle
    {
        get => this.DetailsEditor.DisplayStyle;
        set => this.DetailsEditor.DisplayStyle = value;
    }

    /// <summary>
    /// Gets or sets the selected profile's background treatment.
    /// </summary>
    public VisualStyle VisualStyle
    {
        get => this.DetailsEditor.VisualStyle;
        set => this.DetailsEditor.VisualStyle = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether solution folders appear in location breadcrumbs.
    /// </summary>
    public bool ShowSolutionFolders
    {
        get => this.DetailsEditor.ShowSolutionFolders;
        set => this.DetailsEditor.ShowSolutionFolders = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether project folders appear in location breadcrumbs.
    /// </summary>
    public bool ShowProjectFolders
    {
        get => this.DetailsEditor.ShowProjectFolders;
        set => this.DetailsEditor.ShowProjectFolders = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether a parent folder appears for non-solution documents.
    /// </summary>
    public bool ShowParentFolder
    {
        get => this.DetailsEditor.ShowParentFolder;
        set => this.DetailsEditor.ShowParentFolder = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether the solution root appears in location breadcrumbs.
    /// </summary>
    public bool ShowSolutionRoot
    {
        get => this.DetailsEditor.ShowSolutionRoot;
        set => this.DetailsEditor.ShowSolutionRoot = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether the project appears in location breadcrumbs.
    /// </summary>
    public bool ShowProject
    {
        get => this.DetailsEditor.ShowProject;
        set => this.DetailsEditor.ShowProject = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether the file name appears in location breadcrumbs.
    /// </summary>
    public bool ShowFileNameBreadcrumb
    {
        get => this.DetailsEditor.ShowFileNameBreadcrumb;
        set => this.DetailsEditor.ShowFileNameBreadcrumb = value;
    }

    /// <summary>
    /// Gets or sets the selected profile's file-label presentation.
    /// </summary>
    public FileLabel FileLabelStyle
    {
        get => this.DetailsEditor.FileLabelStyle;
        set => this.DetailsEditor.FileLabelStyle = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether the retained legacy solution-relative path preference is enabled.
    /// </summary>
    public bool ShowPathRelativeToSolutionRoot
    {
        get => this.DetailsEditor.ShowPathRelativeToSolutionRoot;
        set => this.DetailsEditor.ShowPathRelativeToSolutionRoot = value;
    }

    /// <summary>
    /// Gets or sets the file label's primary action.
    /// </summary>
    public FileAction FileLabelAction
    {
        get => this.DetailsEditor.FileLabelAction;
        set => this.DetailsEditor.FileLabelAction = value;
    }

    /// <summary>
    /// Gets or sets the file label's modified action.
    /// </summary>
    public FileAction AlternateFileLabelAction
    {
        get => this.DetailsEditor.AlternateFileLabelAction;
        set => this.DetailsEditor.AlternateFileLabelAction = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether an empty member list shows its filter box.
    /// </summary>
    public bool ShowMemberListFilterBoxWhenEmpty
    {
        get => this.DetailsEditor.ShowMemberListFilterBoxWhenEmpty;
        set => this.DetailsEditor.ShowMemberListFilterBoxWhenEmpty = value;
    }

    /// <summary>
    /// Gets or sets the default filtered member-result presentation.
    /// </summary>
    public MemberTreeSearchResultView MemberTreeSearchResultViewDefault
    {
        get => this.DetailsEditor.MemberTreeSearchResultViewDefault;
        set => this.DetailsEditor.MemberTreeSearchResultViewDefault = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether the dark palette is being edited.
    /// </summary>
    public bool IsEditingDarkColors
    {
        get => this._selectedColorMode == EditorColorMode.Dark;
        set
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (value)
            {
                this.SelectColorMode(EditorColorMode.Dark);
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the light palette is being edited.
    /// </summary>
    public bool IsEditingLightColors
    {
        get => this._selectedColorMode == EditorColorMode.Light;
        set
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (value)
            {
                this.SelectColorMode(EditorColorMode.Light);
            }
        }
    }

    /// <summary>
    /// Gets text describing the currently edited color palette.
    /// </summary>
    public string CurrentColorPaletteText => this._selectedColorMode == EditorColorMode.Dark
        ? "Editing colors used with dark editor backgrounds."
        : "Editing colors used with light editor backgrounds.";

    /// <summary>
    /// Gets the label for copying the other palette into the currently edited palette.
    /// </summary>
    public string CopyColorsButtonText => this._selectedColorMode == EditorColorMode.Dark
        ? "Copy from light"
        : "Copy from dark";

    /// <summary>Gets or sets the solution-root background in the selected palette.</summary>
    public MediaColor SolutionBackground
    {
        get => this.GetColor(ProfileColorField.SolutionBackground);
        set => this.SetColor(ProfileColorField.SolutionBackground, value);
    }

    /// <summary>Gets or sets the solution-root foreground in the selected palette.</summary>
    public MediaColor SolutionForeground
    {
        get => this.GetColor(ProfileColorField.SolutionForeground);
        set => this.SetColor(ProfileColorField.SolutionForeground, value);
    }

    /// <summary>Gets or sets the non-solution-root background in the selected palette.</summary>
    public MediaColor NonSolutionRootBackground
    {
        get => this.GetColor(ProfileColorField.NonSolutionRootBackground);
        set => this.SetColor(ProfileColorField.NonSolutionRootBackground, value);
    }

    /// <summary>Gets or sets the non-solution-root foreground in the selected palette.</summary>
    public MediaColor NonSolutionRootForeground
    {
        get => this.GetColor(ProfileColorField.NonSolutionRootForeground);
        set => this.SetColor(ProfileColorField.NonSolutionRootForeground, value);
    }

    /// <summary>Gets or sets the project background in the selected palette.</summary>
    public MediaColor ProjectBackground
    {
        get => this.GetColor(ProfileColorField.ProjectBackground);
        set => this.SetColor(ProfileColorField.ProjectBackground, value);
    }

    /// <summary>Gets or sets the project foreground in the selected palette.</summary>
    public MediaColor ProjectForeground
    {
        get => this.GetColor(ProfileColorField.ProjectForeground);
        set => this.SetColor(ProfileColorField.ProjectForeground, value);
    }

    /// <summary>Gets or sets the solution-folder background in the selected palette.</summary>
    public MediaColor SolutionFolderBackground
    {
        get => this.GetColor(ProfileColorField.SolutionFolderBackground);
        set => this.SetColor(ProfileColorField.SolutionFolderBackground, value);
    }

    /// <summary>Gets or sets the solution-folder foreground in the selected palette.</summary>
    public MediaColor SolutionFolderForeground
    {
        get => this.GetColor(ProfileColorField.SolutionFolderForeground);
        set => this.SetColor(ProfileColorField.SolutionFolderForeground, value);
    }

    /// <summary>Gets or sets the parent-folder background in the selected palette.</summary>
    public MediaColor ParentFolderBackground
    {
        get => this.GetColor(ProfileColorField.ParentFolderBackground);
        set => this.SetColor(ProfileColorField.ParentFolderBackground, value);
    }

    /// <summary>Gets or sets the parent-folder foreground in the selected palette.</summary>
    public MediaColor ParentFolderForeground
    {
        get => this.GetColor(ProfileColorField.ParentFolderForeground);
        set => this.SetColor(ProfileColorField.ParentFolderForeground, value);
    }

    /// <summary>Gets or sets the project-folder background in the selected palette.</summary>
    public MediaColor ProjectFoldersBackground
    {
        get => this.GetColor(ProfileColorField.ProjectFoldersBackground);
        set => this.SetColor(ProfileColorField.ProjectFoldersBackground, value);
    }

    /// <summary>Gets or sets the project-folder foreground in the selected palette.</summary>
    public MediaColor ProjectFoldersForeground
    {
        get => this.GetColor(ProfileColorField.ProjectFoldersForeground);
        set => this.SetColor(ProfileColorField.ProjectFoldersForeground, value);
    }

    /// <summary>Gets or sets the file-breadcrumb background in the selected palette.</summary>
    public MediaColor FileBreadcrumbBackground
    {
        get => this.GetColor(ProfileColorField.FileBreadcrumbBackground);
        set => this.SetColor(ProfileColorField.FileBreadcrumbBackground, value);
    }

    /// <summary>Gets or sets the file-breadcrumb foreground in the selected palette.</summary>
    public MediaColor FileBreadcrumbForeground
    {
        get => this.GetColor(ProfileColorField.FileBreadcrumbForeground);
        set => this.SetColor(ProfileColorField.FileBreadcrumbForeground, value);
    }

    /// <summary>Gets or sets the structure-breadcrumb background in the selected palette.</summary>
    public MediaColor StructureBreadcrumbBackground
    {
        get => this.GetColor(ProfileColorField.StructureBreadcrumbBackground);
        set => this.SetColor(ProfileColorField.StructureBreadcrumbBackground, value);
    }

    /// <summary>Gets or sets the structure-breadcrumb foreground in the selected palette.</summary>
    public MediaColor StructureBreadcrumbForeground
    {
        get => this.GetColor(ProfileColorField.StructureBreadcrumbForeground);
        set => this.SetColor(ProfileColorField.StructureBreadcrumbForeground, value);
    }

    private ProfileDetailsOptionsEditor DetailsEditor =>
        this._detailsEditor ?? throw new InvalidOperationException("Attach the Profiles options section before using profile details.");

    private void AttachProfileDetails(ProfilesOptionsSectionEditor profiles)
    {
        this._detailsEditor = new ProfileDetailsOptionsEditor(profiles);
        this._selectedColorMode = EditorColorMode.Dark;
    }

    private void DetachProfileDetails()
    {
        this._detailsEditor = null;
        this._selectedColorMode = EditorColorMode.Dark;
    }

    private MediaColor GetColor(ProfileColorField field) =>
        this.DetailsEditor.GetColor(this._selectedColorMode, field).ToMediaColor();

    private void SetColor(ProfileColorField field, MediaColor value) =>
        this.DetailsEditor.SetColor(this._selectedColorMode, field, value.ToDrawingColor());

    private void SelectColorMode(EditorColorMode mode)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._selectedColorMode == mode)
        {
            return;
        }

        this._selectedColorMode = mode;
        this.RaiseColorProperties();
    }

    private void CopyColorsButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var source = this._selectedColorMode == EditorColorMode.Dark ? EditorColorMode.Light : EditorColorMode.Dark;
        this.DetailsEditor.CopyColors(source, this._selectedColorMode);
    }

    private void ResetColorsButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.DetailsEditor.ResetColors(this._selectedColorMode);
    }

    private void RaiseProfileDetailsProperties()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.RaisePropertyChanged(
            nameof(this.DisplayStyle),
            nameof(this.VisualStyle),
            nameof(this.ShowSolutionFolders),
            nameof(this.ShowProjectFolders),
            nameof(this.ShowParentFolder),
            nameof(this.ShowSolutionRoot),
            nameof(this.ShowProject),
            nameof(this.ShowFileNameBreadcrumb),
            nameof(this.FileLabelStyle),
            nameof(this.ShowPathRelativeToSolutionRoot),
            nameof(this.FileLabelAction),
            nameof(this.AlternateFileLabelAction),
            nameof(this.ShowMemberListFilterBoxWhenEmpty),
            nameof(this.MemberTreeSearchResultViewDefault));
        this.RaiseColorProperties();
    }

    private void RaiseColorProperties()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.RaisePropertyChanged(
            nameof(this.IsEditingDarkColors),
            nameof(this.IsEditingLightColors),
            nameof(this.CurrentColorPaletteText),
            nameof(this.CopyColorsButtonText),
            nameof(this.SolutionBackground),
            nameof(this.SolutionForeground),
            nameof(this.NonSolutionRootBackground),
            nameof(this.NonSolutionRootForeground),
            nameof(this.ProjectBackground),
            nameof(this.ProjectForeground),
            nameof(this.SolutionFolderBackground),
            nameof(this.SolutionFolderForeground),
            nameof(this.ParentFolderBackground),
            nameof(this.ParentFolderForeground),
            nameof(this.ProjectFoldersBackground),
            nameof(this.ProjectFoldersForeground),
            nameof(this.FileBreadcrumbBackground),
            nameof(this.FileBreadcrumbForeground),
            nameof(this.StructureBreadcrumbBackground),
            nameof(this.StructureBreadcrumbForeground));
    }
}
