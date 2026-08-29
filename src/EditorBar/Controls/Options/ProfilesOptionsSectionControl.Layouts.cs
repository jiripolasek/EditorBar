// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

public partial class ProfilesOptionsSectionControl
{
    private static readonly EnumViewModel<int>[] OverflowBehaviorOptions =
    [
        new((int)LayoutOverflowBehavior.KeepVisible, "Keep visible"),
        new((int)LayoutOverflowBehavior.Automatic, "Automatic"),
        new((int)LayoutOverflowBehavior.OverflowFirst, "Overflow first"),
    ];

    private ProfileLayoutsOptionsEditor? _layoutsEditor;

    /// <summary>Gets the responsive overflow choices for a selected layout element.</summary>
    public IEnumerable OverflowBehaviors => OverflowBehaviorOptions;

    /// <summary>Gets or sets a value indicating whether the Top surface is selected for editing.</summary>
    public bool IsTopSurfaceSelected
    {
        get => this.LayoutsEditor.SelectedSurface == EditorBarSurface.Top;
        set
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            this.SelectSurfaceWhenChecked(value, EditorBarSurface.Top);
        }
    }

    /// <summary>Gets or sets a value indicating whether the Bottom surface is selected for editing.</summary>
    public bool IsBottomSurfaceSelected
    {
        get => this.LayoutsEditor.SelectedSurface == EditorBarSurface.Bottom;
        set
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            this.SelectSurfaceWhenChecked(value, EditorBarSurface.Bottom);
        }
    }

    /// <summary>Gets or sets a value indicating whether the Bottom Control surface is selected for editing.</summary>
    public bool IsBottomControlSurfaceSelected
    {
        get => this.LayoutsEditor.SelectedSurface == EditorBarSurface.BottomControl;
        set
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            this.SelectSurfaceWhenChecked(value, EditorBarSurface.BottomControl);
        }
    }

    /// <summary>Gets the Top surface status.</summary>
    public string TopSurfaceStatus => this.GetSurfaceStatus(EditorBarSurface.Top);

    /// <summary>Gets the Bottom surface status.</summary>
    public string BottomSurfaceStatus => this.GetSurfaceStatus(EditorBarSurface.Bottom);

    /// <summary>Gets the Bottom Control surface status.</summary>
    public string BottomControlSurfaceStatus => this.GetSurfaceStatus(EditorBarSurface.BottomControl);

    /// <summary>Gets the selected permanent surface name.</summary>
    public string SelectedSurfaceName => this.LayoutsEditor.SelectedSurface switch
    {
        EditorBarSurface.Top => "Top surface",
        EditorBarSurface.Bottom => "Bottom surface",
        EditorBarSurface.BottomControl => "Bottom Control surface",
        _ => "Surface",
    };

    /// <summary>Gets or sets a value indicating whether the selected surface is shown.</summary>
    public bool SelectedSurfaceEnabled
    {
        get => this.LayoutsEditor.SurfaceEnabled;
        set => this.LayoutsEditor.SurfaceEnabled = value;
    }

    /// <summary>Gets the leading-side layout elements.</summary>
    public IEnumerable LeadingLayoutElements => this.LayoutsEditor.LeadingElements;

    /// <summary>Gets the trailing-side layout elements.</summary>
    public IEnumerable TrailingLayoutElements => this.LayoutsEditor.TrailingElements;

    /// <summary>Gets the known elements not currently placed on the selected surface.</summary>
    public IEnumerable AvailableLayoutElements => this.LayoutsEditor.AvailableElements;

    /// <summary>Gets or sets the selected layout element identity.</summary>
    public string? SelectedLayoutElementInstanceId
    {
        get => this.LayoutsEditor.SelectedElementInstanceId;
        set
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (value != null && this.LayoutsEditor.TrySelectElement(value))
            {
                this.RaiseSelectedLayoutElementProperties();
            }
        }
    }

    /// <summary>Gets or sets the selected available element type.</summary>
    public string? SelectedAvailableLayoutElementId
    {
        get => this.LayoutsEditor.SelectedAvailableElementId;
        set
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (value != null && this.LayoutsEditor.TrySelectAvailableElement(value))
            {
                this.RaisePropertyChanged(
                    nameof(this.SelectedAvailableLayoutElementId),
                    nameof(this.CanAddAvailableLayoutElement));
            }
        }
    }

    /// <summary>Gets a value indicating whether a catalog element can be added.</summary>
    public bool CanAddAvailableLayoutElement => this.LayoutsEditor.HasSelectedAvailableElement;

    /// <summary>Gets a value indicating whether a layout element is selected.</summary>
    public bool HasSelectedLayoutElement => this.LayoutsEditor.HasSelectedElement;

    /// <summary>Gets a value indicating whether the selected element can move earlier.</summary>
    public bool CanMoveLayoutElementEarlier => this.LayoutsEditor.CanMoveSelectedElementEarlier;

    /// <summary>Gets a value indicating whether the selected element can move later.</summary>
    public bool CanMoveLayoutElementLater => this.LayoutsEditor.CanMoveSelectedElementLater;

    /// <summary>Gets a value indicating whether the selected element can move to the other anchored side.</summary>
    public bool CanMoveLayoutElementToOtherSide =>
        this.LayoutsEditor.CanMoveSelectedElementToLeading || this.LayoutsEditor.CanMoveSelectedElementToTrailing;

    /// <summary>Gets the move-to-other-side action label.</summary>
    public string MoveLayoutElementToOtherSideText => this.LayoutsEditor.CanMoveSelectedElementToLeading
        ? "Move to leading"
        : "Move to trailing";

    /// <summary>Gets or sets a value indicating whether the selected element participates in the surface.</summary>
    public bool SelectedLayoutElementEnabled
    {
        get => this.LayoutsEditor.SelectedElementEnabled;
        set => this.LayoutsEditor.SelectedElementEnabled = value;
    }

    /// <summary>Gets or sets when the selected element moves into responsive overflow.</summary>
    public int SelectedLayoutElementOverflowBehavior
    {
        get => (int)this.LayoutsEditor.SelectedElementOverflowBehavior;
        set => this.LayoutsEditor.SelectedElementOverflowBehavior = (LayoutOverflowBehavior)value;
    }

    /// <summary>Gets the selected layout element name.</summary>
    public string SelectedLayoutElementDisplayName => this.LayoutsEditor.SelectedElementDisplayName;

    /// <summary>Gets the selected layout element description.</summary>
    public string SelectedLayoutElementDescription => this.LayoutsEditor.SelectedElementDescription;

    /// <summary>Gets the selected layout element's anchored side.</summary>
    public string SelectedLayoutElementAlignment => this.LayoutsEditor.SelectedElementAlignment;

    /// <summary>Gets guidance for the selected responsive behavior.</summary>
    public string SelectedLayoutElementOverflowHelpText => this.LayoutsEditor.SelectedOverflowHelpText;

    private ProfileLayoutsOptionsEditor LayoutsEditor =>
        this._layoutsEditor ?? throw new InvalidOperationException("Attach the Profiles options section before using profile layouts.");

    private void AttachProfileLayouts(ProfilesOptionsSectionEditor profiles)
    {
        this._layoutsEditor = new ProfileLayoutsOptionsEditor(profiles);
    }

    private void DetachProfileLayouts()
    {
        this._layoutsEditor = null;
    }

    private void SelectSurfaceWhenChecked(bool isChecked, EditorBarSurface surface)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (isChecked && this.LayoutsEditor.TrySelectSurface(surface))
        {
            this.RaiseLayoutProperties();
        }
    }

    private string GetSurfaceStatus(EditorBarSurface surface)
    {
        var layouts = this.Editor.SelectedProfile?.Layouts;
        var enabled = surface switch
        {
            EditorBarSurface.Top => layouts?.Top.Enabled,
            EditorBarSurface.Bottom => layouts?.Bottom.Enabled,
            EditorBarSurface.BottomControl => layouts?.BottomControl.Enabled,
            _ => throw new ArgumentOutOfRangeException(nameof(surface)),
        };
        return enabled == true ? "Enabled" : "Disabled";
    }

    private void AddLeadingLayoutElementButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanAddAvailableLayoutElement)
        {
            this.LayoutsEditor.AddSelectedElement(LayoutAlignment.Leading);
        }
    }

    private void AddTrailingLayoutElementButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanAddAvailableLayoutElement)
        {
            this.LayoutsEditor.AddSelectedElement(LayoutAlignment.Trailing);
        }
    }

    private void MoveLayoutElementEarlierButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanMoveLayoutElementEarlier)
        {
            this.LayoutsEditor.MoveSelectedElementEarlier();
        }
    }

    private void MoveLayoutElementLaterButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanMoveLayoutElementLater)
        {
            this.LayoutsEditor.MoveSelectedElementLater();
        }
    }

    private void MoveLayoutElementToOtherSideButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.LayoutsEditor.CanMoveSelectedElementToLeading)
        {
            this.LayoutsEditor.MoveSelectedElementToLeading();
        }
        else if (this.LayoutsEditor.CanMoveSelectedElementToTrailing)
        {
            this.LayoutsEditor.MoveSelectedElementToTrailing();
        }
    }

    private void RemoveLayoutElementButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.HasSelectedLayoutElement)
        {
            this.LayoutsEditor.RemoveSelectedElement();
        }
    }

    private void RaiseLayoutProperties()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.RaisePropertyChanged(
            nameof(this.IsTopSurfaceSelected),
            nameof(this.IsBottomSurfaceSelected),
            nameof(this.IsBottomControlSurfaceSelected),
            nameof(this.TopSurfaceStatus),
            nameof(this.BottomSurfaceStatus),
            nameof(this.BottomControlSurfaceStatus),
            nameof(this.SelectedSurfaceName),
            nameof(this.SelectedSurfaceEnabled),
            nameof(this.LeadingLayoutElements),
            nameof(this.TrailingLayoutElements),
            nameof(this.AvailableLayoutElements),
            nameof(this.SelectedAvailableLayoutElementId),
            nameof(this.CanAddAvailableLayoutElement));
        this.RaiseSelectedLayoutElementProperties();
    }

    private void RaiseSelectedLayoutElementProperties()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.RaisePropertyChanged(
            nameof(this.SelectedLayoutElementInstanceId),
            nameof(this.HasSelectedLayoutElement),
            nameof(this.CanMoveLayoutElementEarlier),
            nameof(this.CanMoveLayoutElementLater),
            nameof(this.CanMoveLayoutElementToOtherSide),
            nameof(this.MoveLayoutElementToOtherSideText),
            nameof(this.SelectedLayoutElementEnabled),
            nameof(this.SelectedLayoutElementOverflowBehavior),
            nameof(this.SelectedLayoutElementDisplayName),
            nameof(this.SelectedLayoutElementDescription),
            nameof(this.SelectedLayoutElementAlignment),
            nameof(this.SelectedLayoutElementOverflowHelpText));
    }
}
