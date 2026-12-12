// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections;
using System.Collections.Immutable;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using JPSoftworks.EditorBar.Configuration;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Presents profile selection and safe collection operations over the shared options draft.
/// </summary>
public partial class ProfilesOptionsSectionControl
{
    private ProfilesOptionsSectionEditor? _editor;
    private ImmutableArray<EditorBarProfile> _presentedProfiles;
    private ImmutableArray<ProfileRule> _presentedRules;
    private string? _presentedDefaultProfileId;
    private string? _presentedSelectedProfileId;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfilesOptionsSectionControl" /> class.
    /// </summary>
    public ProfilesOptionsSectionControl()
    {
        this.InitializeComponent();
    }

    /// <summary>
    /// Gets the ordered profiles presented by this section.
    /// </summary>
    public IEnumerable Profiles => this.Editor.ProfileChoices;

    /// <summary>
    /// Gets or sets the dialog-local selected profile identity.
    /// </summary>
    public string? SelectedProfileId
    {
        get => this.Editor.SelectedProfileId;
        set
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (this.Editor.TrySelectProfile(value))
            {
                this.RaiseSelectionProperties();
            }
        }
    }

    /// <summary>
    /// Gets or sets the selected profile's user-visible name.
    /// </summary>
    public string SelectedProfileName
    {
        get => this.Editor.SelectedProfileName;
        set => this.Editor.SelectedProfileName = value;
    }

    /// <summary>
    /// Gets a value indicating whether a profile is selected.
    /// </summary>
    public bool HasSelectedProfile => this.Editor.HasSelectedProfile;

    /// <summary>
    /// Gets a value indicating whether the selected profile can be duplicated.
    /// </summary>
    public bool CanDuplicateSelectedProfile => this.Editor.CanDuplicateSelectedProfile;

    /// <summary>
    /// Gets a value indicating whether the selected profile can be deleted without orphaning another contract.
    /// </summary>
    public bool CanDeleteSelectedProfile => this.Editor.CanDeleteSelectedProfile;

    /// <summary>
    /// Gets the explanation shown for the selected profile's delete operation.
    /// </summary>
    public string DeleteHelpText => this.Editor.DeleteHelpText;

    /// <summary>
    /// Gets a value indicating whether the selected profile can become the default profile.
    /// </summary>
    public bool CanSetSelectedProfileAsDefault => this.Editor.CanSetSelectedProfileAsDefault;

    /// <summary>
    /// Gets text describing the selected profile's fallback role.
    /// </summary>
    public string DefaultProfileStatus => this.Editor.SelectedProfileIsDefault
        ? "This is the default profile used when no matching rule applies."
        : "This profile is used only when a matching rule selects it.";

    private ProfilesOptionsSectionEditor Editor =>
        this._editor ?? throw new InvalidOperationException("Attach the Profiles options section before using it.");

    internal override void OnAttached()
    {
        this._editor = this.Coordinator.ProfilesEditor;
        this.AttachProfileDetails(this._editor);
        this._presentedProfiles = default;
        this._presentedRules = default;
        this._presentedDefaultProfileId = null;
        this.DataContext = this;
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var portable = this.Coordinator.Draft.Portable;
        if (this._presentedProfiles.Equals(portable.Profiles) &&
            this._presentedRules.Equals(portable.Rules) &&
            string.Equals(this._presentedSelectedProfileId, this.SelectedProfileId, StringComparison.Ordinal) &&
            string.Equals(this._presentedDefaultProfileId, portable.DefaultProfileId, StringComparison.Ordinal))
        {
            return;
        }

        this._presentedProfiles = portable.Profiles;
        this._presentedRules = portable.Rules;
        this._presentedDefaultProfileId = portable.DefaultProfileId;
        this.RaisePropertyChanged(nameof(this.Profiles));
        this.RaiseSelectionProperties();
    }

    internal override void OnDetached()
    {
        this.DataContext = null;
        this.DetachProfileDetails();
        this._presentedProfiles = default;
        this._presentedRules = default;
        this._presentedDefaultProfileId = null;
        this._presentedSelectedProfileId = null;
        this._editor = null;
    }

    private void AddButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.Editor.CreateProfile();
    }

    private void ProfileActionsButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (sender is not Button button || button.ContextMenu is not { } menu)
        {
            return;
        }

        menu.DataContext = this;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void DuplicateButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanDuplicateSelectedProfile)
        {
            this.Editor.DuplicateSelectedProfile();
        }
    }

    private void DeleteButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanDeleteSelectedProfile)
        {
            this.Editor.DeleteSelectedProfile();
        }
    }

    private void SetDefaultButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanSetSelectedProfileAsDefault)
        {
            this.Editor.SetSelectedProfileAsDefault();
        }
    }

    private void RaiseSelectionProperties()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._presentedSelectedProfileId = this.SelectedProfileId;
        this.RaisePropertyChanged(
            nameof(this.SelectedProfileId),
            nameof(this.SelectedProfileName),
            nameof(this.HasSelectedProfile),
            nameof(this.CanDuplicateSelectedProfile),
            nameof(this.CanDeleteSelectedProfile),
            nameof(this.DeleteHelpText),
            nameof(this.CanSetSelectedProfileAsDefault),
            nameof(this.DefaultProfileStatus));
        this.RaiseProfileDetailsProperties();
    }
}
