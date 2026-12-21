// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>Edits the selected layout's appearance and section overrides.</summary>
public partial class ProfilesOptionsSectionControl
{
    private static readonly EnumViewModel<int>[] BreadcrumbStyleOptions = BreadcrumbStyleChoices.ForLayouts
        .Select(style => new EnumViewModel<int>((int)style, style.ToString())).ToArray();

    private static readonly EnumViewModel<int>[] IconModeOptions =
    [
        new((int)BreadcrumbIconMode.StyleDefault, "Style default"),
        new((int)BreadcrumbIconMode.All, "Show all"),
        new((int)BreadcrumbIconMode.None, "Show none"),
        new((int)BreadcrumbIconMode.Last, "Show last"),
        new((int)BreadcrumbIconMode.Location, "Show location"),
        new((int)BreadcrumbIconMode.Custom, "Custom"),
    ];

    private static readonly (BreadcrumbIconKind Kind, string Label)[] IconChoices =
    [
        (BreadcrumbIconKind.SolutionRoot, "Solution root"),
        (BreadcrumbIconKind.NonSolutionRoot, "Non-solution root"),
        (BreadcrumbIconKind.SolutionFolder, "Solution folders"),
        (BreadcrumbIconKind.Project, "Project"),
        (BreadcrumbIconKind.ProjectFolder, "Project folders"),
        (BreadcrumbIconKind.ParentFolder, "Parent folder"),
        (BreadcrumbIconKind.File, "File name"),
        (BreadcrumbIconKind.Type, "Types"),
        (BreadcrumbIconKind.Member, "Members"),
    ];

    private static readonly EnumViewModel<string>[] SeparatorOptions =
    [
        new(ConfigurationDefaults.BreadcrumbSeparator, "Small greater-than"),
        new("\u203A", "Single chevron"),
        new("\u00BB", "Double chevron"),
        new(">", "Greater-than"),
        new("\u2192", "Right arrow"),
        new("/", "Slash"),
        new("\\", "Backslash"),
        new("\u2022", "Bullet"),
        new("\u00B7", "Middle dot"),
        new("-", "Dash"),
        new("\u2013", "En dash"),
        new("|", "Vertical bar"),
        new(string.Empty, "Spacing only"),
    ];

    private EditorBarProfile? _presentedDefault;
    private EditorBarProfile? _presentedProfile;

    /// <summary>Initializes a new instance of the <see cref="ProfilesOptionsSectionControl"/> class.</summary>
    public ProfilesOptionsSectionControl()
    {
        this.InitializeComponent();
    }

    public Visibility InheritanceVisibility => this.Coordinator.ProfilesEditor.SelectedProfileIsDefault
        ? Visibility.Collapsed
        : Visibility.Visible;

    public string DefaultLayoutName => this.Coordinator.ProfilesEditor.DefaultProfile.Name;

    public bool OverrideBreadcrumbs
    {
        get => !this.DetailsEditor.InheritAppearance.Breadcrumbs;
        set => this.DetailsEditor.InheritAppearance = this.DetailsEditor.InheritAppearance with { Breadcrumbs = !value };
    }

    public bool OverrideRowBackground
    {
        get => !this.DetailsEditor.InheritAppearance.RowBackground;
        set => this.DetailsEditor.InheritAppearance = this.DetailsEditor.InheritAppearance with { RowBackground = !value };
    }

    public bool OverrideBreadcrumbColors
    {
        get => !this.DetailsEditor.InheritAppearance.BreadcrumbColors;
        set => this.DetailsEditor.InheritAppearance = this.DetailsEditor.InheritAppearance with { BreadcrumbColors = !value };
    }

    /// <summary>Gets the available layout breadcrumb styles.</summary>
    public IEnumerable BreadcrumbStyles => BreadcrumbStyleOptions;

    /// <summary>Gets or sets the style inherited by Editor Bar rows.</summary>
    public int DefaultBreadcrumbStyle
    {
        get => (int)this.DetailsEditor.DefaultBreadcrumbStyle;
        set => this.DetailsEditor.DefaultBreadcrumbStyle = (BreadcrumbStyle)value;
    }

    public IEnumerable IconModes => IconModeOptions;

    public int IconMode
    {
        get => (int)this.DetailsEditor.BreadcrumbIcons.Mode;
        set => this.DetailsEditor.BreadcrumbIcons = this.DetailsEditor.BreadcrumbIcons with { Mode = (BreadcrumbIconMode)value };
    }

    public string IconModeHint => this.DetailsEditor.BreadcrumbIcons.Mode switch
    {
        BreadcrumbIconMode.All => "Show icons for every breadcrumb.",
        BreadcrumbIconMode.None => "Hide all breadcrumb icons.",
        BreadcrumbIconMode.Last => "Show an icon only on the last breadcrumb in each path.",
        BreadcrumbIconMode.Location => "Show icons for the location path through the file name.",
        BreadcrumbIconMode.Custom => "Choose which kinds of breadcrumbs show icons.",
        _ => "Chevrons and Tags show file and code icons. Text and Underline hide icons.",
    };

    public bool IsCustomIconMode => this.DetailsEditor.BreadcrumbIcons.Mode == BreadcrumbIconMode.Custom;

    public string ChooseIconsLabel => $"Choose icons ({this.DetailsEditor.BreadcrumbIcons.Custom.Length})";

    public string SelectedIconNames
    {
        get
        {
            var selected = this.DetailsEditor.BreadcrumbIcons.Custom;
            return selected.IsEmpty
                ? "No icons selected"
                : string.Join(", ", IconChoices.Where(choice => selected.Contains(choice.Kind)).Select(choice => choice.Label));
        }
    }

    public IEnumerable SeparatorSuggestions => SeparatorOptions;

    /// <summary>Gets or sets the separator for this layout's text paths.</summary>
    public string BreadcrumbSeparator
    {
        get => this.DetailsEditor.BreadcrumbSeparator;
        set => this.DetailsEditor.BreadcrumbSeparator = value;
    }

    private void ChooseIcons_OnClick(object sender, RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var menu = this.CreateIconMenu();
        menu.PlacementTarget = this.ChooseIconsButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private ContextMenu CreateIconMenu()
    {
        var menu = new ContextMenu();
        var selected = this.DetailsEditor.BreadcrumbIcons.Custom;
        foreach (var (kind, label) in IconChoices)
        {
            if (kind is BreadcrumbIconKind.Project or BreadcrumbIconKind.Type)
            {
                menu.Items.Add(new Separator());
            }

            var item = new MenuItem { Header = label, IsCheckable = true, IsChecked = selected.Contains(kind), StaysOpenOnClick = true };
            item.Click += (_, _) => this.DetailsEditor.BreadcrumbIcons = this.DetailsEditor.BreadcrumbIcons.WithIcon(kind, item.IsChecked);
            menu.Items.Add(item);
        }

        return menu;
    }

    private void ResetSeparatorButton_OnClick(object sender, RoutedEventArgs e) =>
        this.BreadcrumbSeparator = ConfigurationDefaults.BreadcrumbSeparator;

    internal override void OnAttached()
    {
        this.AttachProfileDetails(this.Coordinator.ProfilesEditor);
        this.DataContext = this;
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var profile = this.Coordinator.ProfilesEditor.SelectedProfile;
        var source = this.Coordinator.ProfilesEditor.DefaultProfile;
        if (ReferenceEquals(this._presentedProfile, profile) && ReferenceEquals(this._presentedDefault, source))
        {
            return;
        }

        this._presentedProfile = profile;
        this._presentedDefault = source;
        this.RaisePropertyChanged(
            nameof(this.InheritanceVisibility),
            nameof(this.DefaultLayoutName),
            nameof(this.OverrideBreadcrumbs),
            nameof(this.OverrideRowBackground),
            nameof(this.OverrideBreadcrumbColors),
            nameof(this.DefaultBreadcrumbStyle),
            nameof(this.BreadcrumbSeparator),
            nameof(this.IconMode),
            nameof(this.IconModeHint),
            nameof(this.IsCustomIconMode),
            nameof(this.ChooseIconsLabel),
            nameof(this.SelectedIconNames));
        this.RaiseProfileDetailsProperties();
    }

    internal override void OnDetached()
    {
        this.DataContext = null;
        this.DetachProfileDetails();
        this._presentedDefault = null;
        this._presentedProfile = null;
    }
}
