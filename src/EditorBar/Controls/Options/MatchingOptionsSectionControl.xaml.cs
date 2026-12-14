// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections;
using System.Collections.Immutable;
using System.Windows.Controls;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Presents ordered complete-profile matching rules over the shared options draft.
/// </summary>
public partial class MatchingOptionsSectionControl
{
    private static readonly EnumViewModel<int>[] MatchKindOptions =
    [
        new((int)ProfileMatchKind.FileExtension, "File extension"),
        new((int)ProfileMatchKind.ContentType, "Content type"),
    ];

    private MatchingOptionsSectionEditor? _editor;
    private ImmutableArray<ProfileRule> _presentedRules;
    private ImmutableArray<EditorBarProfile> _presentedProfiles;
    private string? _presentedDefaultProfileId;

    /// <summary>
    /// Initializes a new instance of the <see cref="MatchingOptionsSectionControl" /> class.
    /// </summary>
    public MatchingOptionsSectionControl()
    {
        this.InitializeComponent();
    }

    /// <summary>Gets the complete profiles available as rule targets.</summary>
    public IEnumerable Profiles => this.Coordinator.ProfilesEditor.ProfileChoices;

    /// <summary>Gets the available matching dimensions.</summary>
    public IEnumerable MatchKinds => MatchKindOptions;

    /// <summary>Gets a value indicating whether a rule is selected.</summary>
    public bool HasSelectedRule => this.Editor.HasSelectedRule;

    /// <summary>Gets a value indicating whether the selected rule can be duplicated.</summary>
    public bool CanDuplicateSelectedRule => this.Editor.CanDuplicateSelectedRule;

    /// <summary>Gets a value indicating whether the selected rule can be deleted.</summary>
    public bool CanDeleteSelectedRule => this.Editor.CanDeleteSelectedRule;

    /// <summary>Gets a value indicating whether the selected rule can move earlier.</summary>
    public bool CanMoveSelectedRuleUp => this.Editor.CanMoveSelectedRuleUp;

    /// <summary>Gets a value indicating whether the selected rule can move later.</summary>
    public bool CanMoveSelectedRuleDown => this.Editor.CanMoveSelectedRuleDown;

    /// <summary>Gets or sets the selected rule's matching dimension.</summary>
    public int SelectedMatchKind
    {
        get => (int)this.Editor.SelectedMatchKind;
        set => this.Editor.SelectedMatchKind = (ProfileMatchKind)value;
    }

    /// <summary>Gets or sets the selected rule's matching pattern.</summary>
    public string SelectedPattern
    {
        get => this.Editor.SelectedPattern;
        set => this.Editor.SelectedPattern = value;
    }

    /// <summary>Gets or sets the complete profile selected by the rule.</summary>
    public string? SelectedProfileId
    {
        get => this.Editor.SelectedProfileId;
        set => this.Editor.SelectedProfileId = value;
    }

    /// <summary>Gets or sets the fallback layout.</summary>
    public string DefaultProfileId
    {
        get => this.Editor.DefaultProfileId;
        set => this.Editor.DefaultProfileId = value;
    }

    /// <summary>Gets a value indicating whether this rule can use its own copy.</summary>
    public bool CanSeparateSelectedRule => this.Editor.CanSeparateSelectedRule;

    /// <summary>Gets the scope of changes to the chosen layout.</summary>
    public string AssignmentHint => this.Editor.AssignmentHint;

    /// <summary>Gets the label for the selected rule's pattern.</summary>
    public string PatternLabel => this.Editor.SelectedMatchKind == ProfileMatchKind.FileExtension
        ? "_Extensions"
        : "_Content types";

    /// <summary>Gets concise guidance for the selected rule's pattern.</summary>
    public string PatternHint => this.Editor.SelectedMatchKind == ProfileMatchKind.FileExtension
        ? "Separate extensions with commas, such as .cs, .csx. Press Ctrl+Space for suggestions."
        : "Separate content types with commas, such as CSharp, Basic. Press Ctrl+Space for suggestions.";

    private MatchingOptionsSectionEditor Editor =>
        this._editor ?? throw new InvalidOperationException("Attach the Matching options section before using it.");

    internal override void OnAttached()
    {
        this._editor = this.Coordinator.MatchingEditor;
        this.PatternTextBox.Catalog = this.Coordinator.Catalog;
        this._presentedRules = default;
        this._presentedProfiles = default;
        this.DataContext = this;
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var portable = this.Coordinator.Draft.Portable;
        var selectedId = this.Editor.SelectedRuleId ?? MatchingOptionsSectionEditor.FallbackId;
        var selectionChanged = !Equals(this.RulesListBox.SelectedValue, selectedId);
        if (!selectionChanged &&
            this._presentedRules.Equals(portable.Rules) &&
            this._presentedProfiles.Equals(portable.Profiles) &&
            this._presentedDefaultProfileId == portable.DefaultProfileId)
        {
            return;
        }

        this._presentedRules = portable.Rules;
        this._presentedProfiles = portable.Profiles;
        this._presentedDefaultProfileId = portable.DefaultProfileId;

        // WPF clears selection when an edit replaces the selected summary.
        this.RulesListBox.ItemsSource = this.Editor.DisplayedRules;
        this.RulesListBox.SelectedValue = selectedId;
        if (this.RulesListBox.SelectedItem is { } selected)
        {
            this.RulesListBox.ScrollIntoView(selected);
        }

        this.RaisePropertyChanged(nameof(this.Profiles), nameof(this.DefaultProfileId));
        this.RaiseRuleProperties();
        if (selectionChanged && this.HasSelectedRule && this.Coordinator.SelectedSection == OptionsSection.Matching &&
            string.IsNullOrEmpty(this.SelectedPattern))
        {
            this.PatternTextBox.Focus();
        }
    }

    internal override void OnDetached()
    {
        this.DataContext = null;
        this.RulesListBox.ItemsSource = null;
        this._presentedRules = default;
        this._presentedProfiles = default;
        this._presentedDefaultProfileId = null;
        this._editor = null;
    }

    private void RulesListBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.RulesListBox.SelectedItem is MatchingRuleSummary rule && this.Editor.TrySelectRule(rule.Id))
        {
            this.RaiseRuleProperties();
        }
    }

    private void EditLayoutButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.Coordinator.SelectLayout(this.Editor.SelectedProfileId);
        this.Coordinator.NavigateTo(OptionsSection.Designer);
    }

    private void EditDefaultLayoutButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.Coordinator.SelectLayout(this.Editor.DefaultProfileId);
        this.Coordinator.NavigateTo(OptionsSection.Designer);
    }

    private void SeparateLayoutButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.Editor.SeparateSelectedRule();
    }

    private void AddButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.Editor.CreateRule();
    }

    private void DuplicateButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanDuplicateSelectedRule)
        {
            this.Editor.DuplicateSelectedRule();
        }
    }

    private void DeleteButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanDeleteSelectedRule)
        {
            this.Editor.DeleteSelectedRule();
        }
    }

    private void MoveUpButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanMoveSelectedRuleUp)
        {
            this.Editor.MoveSelectedRuleUp();
        }
    }

    private void MoveDownButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this.CanMoveSelectedRuleDown)
        {
            this.Editor.MoveSelectedRuleDown();
        }
    }

    private void RaiseRuleProperties()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.PatternTextBox.Kind = this.Editor.SelectedMatchKind;
        this.RaisePropertyChanged(
            nameof(this.HasSelectedRule),
            nameof(this.CanDuplicateSelectedRule),
            nameof(this.CanDeleteSelectedRule),
            nameof(this.CanMoveSelectedRuleUp),
            nameof(this.CanMoveSelectedRuleDown),
            nameof(this.SelectedMatchKind),
            nameof(this.SelectedPattern),
            nameof(this.SelectedProfileId),
            nameof(this.CanSeparateSelectedRule),
            nameof(this.AssignmentHint),
            nameof(this.PatternLabel),
            nameof(this.PatternHint));
    }
}
