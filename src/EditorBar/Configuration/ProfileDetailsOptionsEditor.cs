// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Drawing;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Projects appearance shared by every surface of the selected profile onto the options draft.
/// </summary>
internal sealed class ProfileDetailsOptionsEditor
{
    private readonly ProfilesOptionsSectionEditor _profiles;

    internal ProfileDetailsOptionsEditor(ProfilesOptionsSectionEditor profiles)
    {
        this._profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
    }

    internal AppearanceInheritance InheritAppearance
    {
        get => this._profiles.SelectedProfile?.InheritAppearance ?? AppearanceInheritance.None;
        set
        {
            if (value == this.InheritAppearance || this._profiles.SelectedProfileIsDefault)
            {
                return;
            }

            this.Save(value, this.Appearance);
        }
    }

    internal RowAppearance Row
    {
        get => this.Appearance.Row;
        set => this.Update(this.InheritAppearance with { RowBackground = false }, appearance => appearance with { Row = value });
    }

    internal VisualStyle VisualStyle
    {
        get => this.Row.Background;
        set => this.Row = this.Row with { Background = value };
    }

    internal BreadcrumbStyle DefaultBreadcrumbStyle
    {
        get => this.Appearance.DefaultBreadcrumbStyle;
        set
        {
            if (!BreadcrumbStyleChoices.ForLayouts.Contains(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            this.Update(this.InheritAppearance with { Breadcrumbs = false }, appearance => appearance with { DefaultBreadcrumbStyle = value });
        }
    }

    internal BreadcrumbIconSettings BreadcrumbIcons
    {
        get => this.Appearance.BreadcrumbIcons;
        set => this.Update(this.InheritAppearance with { Breadcrumbs = false }, appearance => appearance with { BreadcrumbIcons = value });
    }

    internal string BreadcrumbSeparator
    {
        get => this.Appearance.BreadcrumbSeparator;
        set => this.Update(this.InheritAppearance with { Breadcrumbs = false }, appearance => appearance with { BreadcrumbSeparator = value });
    }

    private AppearanceConfiguration Appearance => this._profiles.SelectedAppearance;

    internal Color GetColor(EditorColorMode mode, ProfileColorField field) =>
        ProfileColorPalette.Get(this.Appearance.GetColorSet(mode), field);

    internal void SetColor(EditorColorMode mode, ProfileColorField field, Color value)
    {
        if (this.GetColor(mode, field) != value)
        {
            this.SetPalette(mode, ProfileColorPalette.Set(this.Appearance.GetColorSet(mode), field, value));
        }
    }

    internal void CopyColors(EditorColorMode source, EditorColorMode destination)
    {
        if (source != destination)
        {
            this.SetColors(destination, this.Appearance.GetColorSet(source));
        }
    }

    internal void ResetColors(EditorColorMode mode) =>
        this.SetColors(mode, ConfigurationDefaults.CreatePortable().Profiles[0].Appearance.GetColorSet(mode));

    private void SetColors(EditorColorMode mode, EditorBarColorSet colors)
    {
        if (ProfileColorPalette.ContentEquals(this.Appearance.GetColorSet(mode), colors))
        {
            return;
        }

        this.SetPalette(mode, ProfileColorPalette.Clone(colors));
    }

    private void SetPalette(EditorColorMode mode, EditorBarColorSet colors) =>
        this.Update(this.InheritAppearance with { BreadcrumbColors = false }, appearance => mode switch
        {
            EditorColorMode.Dark => appearance with { DarkColors = colors },
            EditorColorMode.Light => appearance with { LightColors = colors },
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        });

    private void Update(AppearanceInheritance inheritance, Func<AppearanceConfiguration, AppearanceConfiguration> update)
    {
        var current = this.Appearance;
        var edited = update(current);
        if (edited != current)
        {
            this.Save(inheritance, edited);
        }
    }

    // Keep stored values for sections that still follow the default.
    private void Save(AppearanceInheritance inheritance, AppearanceConfiguration appearance) =>
        this._profiles.UpdateSelectedProfile(profile => profile with
        {
            InheritAppearance = inheritance,
            Appearance = appearance.WithSectionsFrom(profile.Appearance, inheritance),
        });
}
