// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Drawing;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Projects the appearance and behavior of the selected complete profile onto the shared options draft.
/// </summary>
internal sealed class ProfileDetailsOptionsEditor
{
    private readonly ProfilesOptionsSectionEditor _profiles;

    internal ProfileDetailsOptionsEditor(ProfilesOptionsSectionEditor profiles)
    {
        this._profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
    }

    internal DisplayStyle DisplayStyle
    {
        get => this.Profile.Appearance.DisplayStyle;
        set => this.SetValue(
            this.Profile.Appearance.DisplayStyle,
            value,
            profile => profile with { Appearance = profile.Appearance with { DisplayStyle = value } });
    }

    internal VisualStyle VisualStyle
    {
        get => this.Profile.Appearance.VisualStyle;
        set => this.SetValue(
            this.Profile.Appearance.VisualStyle,
            value,
            profile => profile with { Appearance = profile.Appearance with { VisualStyle = value } });
    }

    internal bool ShowSolutionFolders
    {
        get => this.Profile.Breadcrumbs.ShowSolutionFolders;
        set => this.SetValue(
            this.Profile.Breadcrumbs.ShowSolutionFolders,
            value,
            profile => profile with { Breadcrumbs = profile.Breadcrumbs with { ShowSolutionFolders = value } });
    }

    internal bool ShowProjectFolders
    {
        get => this.Profile.Breadcrumbs.ShowProjectFolders;
        set => this.SetValue(
            this.Profile.Breadcrumbs.ShowProjectFolders,
            value,
            profile => profile with { Breadcrumbs = profile.Breadcrumbs with { ShowProjectFolders = value } });
    }

    internal bool ShowParentFolder
    {
        get => this.Profile.Breadcrumbs.ShowParentFolder;
        set => this.SetValue(
            this.Profile.Breadcrumbs.ShowParentFolder,
            value,
            profile => profile with { Breadcrumbs = profile.Breadcrumbs with { ShowParentFolder = value } });
    }

    internal bool ShowSolutionRoot
    {
        get => this.Profile.Breadcrumbs.ShowSolutionRoot;
        set => this.SetValue(
            this.Profile.Breadcrumbs.ShowSolutionRoot,
            value,
            profile => profile with { Breadcrumbs = profile.Breadcrumbs with { ShowSolutionRoot = value } });
    }

    internal bool ShowProject
    {
        get => this.Profile.Breadcrumbs.ShowProject;
        set => this.SetValue(
            this.Profile.Breadcrumbs.ShowProject,
            value,
            profile => profile with { Breadcrumbs = profile.Breadcrumbs with { ShowProject = value } });
    }

    internal bool ShowFileNameBreadcrumb
    {
        get => this.Profile.Breadcrumbs.ShowFileNameBreadcrumb;
        set => this.SetValue(
            this.Profile.Breadcrumbs.ShowFileNameBreadcrumb,
            value,
            profile => profile with { Breadcrumbs = profile.Breadcrumbs with { ShowFileNameBreadcrumb = value } });
    }

    internal FileLabel FileLabelStyle
    {
        get => this.Profile.FileLabel.Style;
        set => this.SetValue(
            this.Profile.FileLabel.Style,
            value,
            profile => profile with { FileLabel = profile.FileLabel with { Style = value } });
    }

    internal bool ShowPathRelativeToSolutionRoot
    {
        get => this.Profile.FileLabel.ShowPathRelativeToSolutionRoot;
        set => this.SetValue(
            this.Profile.FileLabel.ShowPathRelativeToSolutionRoot,
            value,
            profile => profile with { FileLabel = profile.FileLabel with { ShowPathRelativeToSolutionRoot = value } });
    }

    internal FileAction FileLabelAction
    {
        get => this.Profile.FileLabel.Action;
        set => this.SetValue(
            this.Profile.FileLabel.Action,
            value,
            profile => profile with { FileLabel = profile.FileLabel with { Action = value } });
    }

    internal FileAction AlternateFileLabelAction
    {
        get => this.Profile.FileLabel.AlternateAction;
        set => this.SetValue(
            this.Profile.FileLabel.AlternateAction,
            value,
            profile => profile with { FileLabel = profile.FileLabel with { AlternateAction = value } });
    }

    internal bool ShowMemberListFilterBoxWhenEmpty
    {
        get => this.Profile.MemberList.ShowFilterBoxWhenEmpty;
        set => this.SetValue(
            this.Profile.MemberList.ShowFilterBoxWhenEmpty,
            value,
            profile => profile with { MemberList = profile.MemberList with { ShowFilterBoxWhenEmpty = value } });
    }

    internal MemberTreeSearchResultView MemberTreeSearchResultViewDefault
    {
        get => this.Profile.MemberList.SearchResultViewDefault;
        set => this.SetValue(
            this.Profile.MemberList.SearchResultViewDefault,
            value,
            profile => profile with { MemberList = profile.MemberList with { SearchResultViewDefault = value } });
    }

    internal Color GetColor(EditorColorMode mode, ProfileColorField field) =>
        ProfileColorPalette.Get(this.GetColors(this.Profile, mode), field);

    internal void SetColor(EditorColorMode mode, ProfileColorField field, Color value)
    {
        if (this.GetColor(mode, field) == value)
        {
            return;
        }

        this._profiles.UpdateSelectedProfile(
            profile => SetColors(profile, mode, ProfileColorPalette.Set(this.GetColors(profile, mode), field, value)));
    }

    internal void CopyColors(EditorColorMode source, EditorColorMode destination)
    {
        if (source == destination)
        {
            return;
        }

        var sourceColors = this.GetColors(this.Profile, source);
        var destinationColors = this.GetColors(this.Profile, destination);
        if (ProfileColorPalette.ContentEquals(sourceColors, destinationColors))
        {
            return;
        }

        this._profiles.UpdateSelectedProfile(
            profile => SetColors(profile, destination, ProfileColorPalette.Clone(this.GetColors(profile, source))));
    }

    internal void ResetColors(EditorColorMode mode)
    {
        var defaults = ConfigurationDefaults.CreatePortable().Profiles[0];
        var defaultColors = this.GetColors(defaults, mode);
        if (ProfileColorPalette.ContentEquals(this.GetColors(this.Profile, mode), defaultColors))
        {
            return;
        }

        this._profiles.UpdateSelectedProfile(
            profile => SetColors(profile, mode, ProfileColorPalette.Clone(defaultColors)));
    }

    private EditorBarProfile Profile =>
        this._profiles.SelectedProfile ?? throw new InvalidOperationException("Select an existing profile first.");

    private static EditorBarProfile SetColors(EditorBarProfile profile, EditorColorMode mode, EditorBarColorSet colors) =>
        mode switch
        {
            EditorColorMode.Dark => profile with
            {
                Appearance = profile.Appearance with { DarkColors = colors },
            },
            EditorColorMode.Light => profile with
            {
                Appearance = profile.Appearance with { LightColors = colors },
            },
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };

    private EditorBarColorSet GetColors(EditorBarProfile profile, EditorColorMode mode) => mode switch
    {
        EditorColorMode.Dark => profile.Appearance.DarkColors,
        EditorColorMode.Light => profile.Appearance.LightColors,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    private void SetValue<T>(T currentValue, T newValue, Func<EditorBarProfile, EditorBarProfile> update)
    {
        if (EqualityComparer<T>.Default.Equals(currentValue, newValue))
        {
            return;
        }

        this._profiles.UpdateSelectedProfile(update);
    }
}
