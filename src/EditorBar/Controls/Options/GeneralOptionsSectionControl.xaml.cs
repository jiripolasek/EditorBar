// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Windows.Controls;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Edits global visibility and document structure preferences.
/// </summary>
public partial class GeneralOptionsSectionControl
{
    private GeneralOptionsSectionEditor? _editor;
    private GeneralConfiguration? _presentedConfiguration;
    private PortableExtras? _presentedExtras;
    private bool _updatingChoices;

    /// <summary>
    /// Initializes a new instance of the <see cref="GeneralOptionsSectionControl" /> class.
    /// </summary>
    public GeneralOptionsSectionControl()
    {
        this.InitializeComponent();
        this.StructureLanguage.ItemsSource = StructurePreferences.Languages
            .Select(format => new LanguageChoice(StructurePreferences.DisplayName(format), format))
            .Prepend(new LanguageChoice("All languages (default)", null)).ToArray();
        this.StructureLanguage.SelectedIndex = 0;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar is globally enabled.
    /// </summary>
    public bool Enabled
    {
        get => this.Editor.Enabled;
        set => this.Editor.Enabled = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar may appear in comparison views.
    /// </summary>
    public bool DisplayInDiffViews
    {
        get => this.Editor.DisplayInDiffViews;
        set => this.Editor.DisplayInDiffViews = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar may appear in auxiliary document views.
    /// </summary>
    public bool DisplayInAuxiliaryDocuments
    {
        get => this.Editor.DisplayInAuxiliaryDocuments;
        set => this.Editor.DisplayInAuxiliaryDocuments = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar may appear in non-editable documents.
    /// </summary>
    public bool DisplayInNonEditableDocuments
    {
        get => this.Editor.DisplayInNonEditableDocuments;
        set => this.Editor.DisplayInNonEditableDocuments = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar may appear in annotation and blame views.
    /// </summary>
    public bool DisplayInBlame
    {
        get => this.Editor.DisplayInBlame;
        set => this.Editor.DisplayInBlame = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar may appear for temporary files.
    /// </summary>
    public bool DisplayInTempFiles
    {
        get => this.Editor.DisplayInTempFiles;
        set => this.Editor.DisplayInTempFiles = value;
    }

    private GeneralOptionsSectionEditor Editor =>
        this._editor ?? throw new InvalidOperationException("Attach the General options section before using it.");

    internal override void OnAttached()
    {
        this._editor = new GeneralOptionsSectionEditor(this.Coordinator);
        this._presentedConfiguration = null;
        this.DataContext = this;
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var settings = this.Coordinator.Draft.Portable;
        if (this._presentedConfiguration == null || this._presentedExtras != settings.Extras)
        {
            this.UpdateStructureChoices();
        }

        var configuration = settings.General;
        if (configuration == this._presentedConfiguration)
        {
            return;
        }

        this._presentedConfiguration = configuration;
        this.RaisePropertyChanged(
            nameof(this.Enabled),
            nameof(this.DisplayInDiffViews),
            nameof(this.DisplayInAuxiliaryDocuments),
            nameof(this.DisplayInNonEditableDocuments),
            nameof(this.DisplayInBlame),
            nameof(this.DisplayInTempFiles));
    }

    internal override void OnDetached()
    {
        this.DataContext = null;
        this._presentedConfiguration = null;
        this._presentedExtras = null;
        this._editor = null;
    }

    private void StructureLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (this._editor != null)
        {
            this.UpdateStructureChoices();
        }
    }

    private void UpdateStructureChoices()
    {
        if (this.StructureLanguage.SelectedItem is not LanguageChoice language)
        {
            return;
        }

        var settings = this.Coordinator.Draft.Portable;
        this._presentedExtras = settings.Extras;
        this._updatingChoices = true;
        try
        {
            ShowChoice(this.OutlineChoice, StructureFeature.Outline);
            ShowChoice(this.BreadcrumbsChoice, StructureFeature.Breadcrumbs);
            var custom = StructurePreferences.Languages.Where(format =>
                settings.Choice(StructureFeature.Outline, format) != null ||
                settings.Choice(StructureFeature.Breadcrumbs, format) != null);
            var names = string.Join(", ", custom.Select(StructurePreferences.DisplayName));
            this.StructureHint.Text = names.Length == 0
                ? "Choose a language to override the defaults. Breadcrumbs appear in layouts that include Code structure."
                : "Custom settings apply to " + names + ".";
        }
        finally
        {
            this._updatingChoices = false;
        }

        void ShowChoice(ComboBox box, StructureFeature feature)
        {
            var choices = new List<FeatureChoice> { new("On", true), new("Off", false) };
            if (language.Format != null)
            {
                var fallback = settings.IsEnabled(feature, null) ? "On" : "Off";
                choices.Insert(0, new FeatureChoice($"Use default ({fallback})", null));
            }

            box.ItemsSource = choices;
            box.SelectedItem = choices.Single(choice => choice.Value == settings.Choice(feature, language.Format));
        }
    }

    private void StructureChoiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!this._updatingChoices && this._editor != null &&
            this.StructureLanguage.SelectedItem is LanguageChoice language &&
            sender is ComboBox { SelectedItem: FeatureChoice choice })
        {
            var feature = sender == this.OutlineChoice ? StructureFeature.Outline : StructureFeature.Breadcrumbs;
            this.Editor.SetStructureChoice(feature, language.Format, choice.Value);
        }
    }

    private sealed record LanguageChoice(string Name, OutlineFormat? Format);

    private sealed record FeatureChoice(string Name, bool? Value);
}
