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
    private static readonly EnumViewModel<VisualStyle>[] VisualStyleOptions =
    [
        new(VisualStyle.FullRowTransparent, "Transparent"),
        new(VisualStyle.FullRowCommandBar, "Command bar"),
        new(VisualStyle.FullRowToolWindow, "Tool window"),
        new(VisualStyle.FullRowCustom, "Custom"),
    ];

    private static readonly EnumViewModel<bool>[] EdgeColorOptions =
    [
        new(false, "Theme color"),
        new(true, "Custom"),
    ];

    private ProfileDetailsOptionsEditor? _detailsEditor;
    private EditorColorMode _selectedColorMode = EditorColorMode.Dark;

    /// <summary>
    /// Gets the available profile background choices.
    /// </summary>
    public IEnumerable VisualStyles => VisualStyleOptions;

    /// <summary>
    /// Gets or sets the selected profile's background treatment.
    /// </summary>
    public VisualStyle VisualStyle
    {
        get => this.DetailsEditor.VisualStyle;
        set => this.DetailsEditor.VisualStyle = value;
    }

    public IEnumerable EdgeColors => EdgeColorOptions;

    public bool ShowEdge
    {
        get => this.DetailsEditor.Row.ShowEdge;
        set => this.DetailsEditor.Row = this.DetailsEditor.Row with { ShowEdge = value };
    }

    public bool UseCustomEdgeColor
    {
        get => this.DetailsEditor.Row.UseCustomEdgeColor;
        set => this.DetailsEditor.Row = this.DetailsEditor.Row with { UseCustomEdgeColor = value };
    }

    public MediaColor DarkRowBackground
    {
        get => this.DetailsEditor.Row.DarkBackground.ToMediaColor();
        set => this.DetailsEditor.Row = this.DetailsEditor.Row with { DarkBackground = value.ToDrawingColor() };
    }

    public MediaColor LightRowBackground
    {
        get => this.DetailsEditor.Row.LightBackground.ToMediaColor();
        set => this.DetailsEditor.Row = this.DetailsEditor.Row with { LightBackground = value.ToDrawingColor() };
    }

    public MediaColor DarkRowEdge
    {
        get => this.DetailsEditor.Row.DarkEdge.ToMediaColor();
        set => this.DetailsEditor.Row = this.DetailsEditor.Row with { DarkEdge = value.ToDrawingColor() };
    }

    public MediaColor LightRowEdge
    {
        get => this.DetailsEditor.Row.LightEdge.ToMediaColor();
        set => this.DetailsEditor.Row = this.DetailsEditor.Row with { LightEdge = value.ToDrawingColor() };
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
        ? "Colors used with dark editor backgrounds."
        : "Colors used with light editor backgrounds.";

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
            nameof(this.VisualStyle),
            nameof(this.ShowEdge),
            nameof(this.UseCustomEdgeColor),
            nameof(this.DarkRowBackground),
            nameof(this.LightRowBackground),
            nameof(this.DarkRowEdge),
            nameof(this.LightRowEdge));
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
