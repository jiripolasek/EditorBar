// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>Edits appearance for the layout selected in the shared header.</summary>
public partial class ProfilesOptionsSectionControl
{
    private EditorBarProfile? _presentedProfile;

    /// <summary>Initializes a new instance of the <see cref="ProfilesOptionsSectionControl"/> class.</summary>
    public ProfilesOptionsSectionControl()
    {
        this.InitializeComponent();
    }

    /// <summary>Gets a value indicating whether a layout is selected.</summary>
    public bool HasSelectedProfile => this.Coordinator.ProfilesEditor.HasSelectedProfile;

    internal override void OnAttached()
    {
        this.AttachProfileDetails(this.Coordinator.ProfilesEditor);
        this.DataContext = this;
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var profile = this.Coordinator.ProfilesEditor.SelectedProfile;
        if (ReferenceEquals(this._presentedProfile, profile))
        {
            return;
        }

        this._presentedProfile = profile;
        this.RaisePropertyChanged(nameof(this.HasSelectedProfile));
        this.RaiseProfileDetailsProperties();
    }

    internal override void OnDetached()
    {
        this.DataContext = null;
        this.DetachProfileDetails();
        this._presentedProfile = null;
    }
}
