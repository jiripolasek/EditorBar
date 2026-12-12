// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections;
using System.Collections.Immutable;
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
        new((int)ProfileMatchKind.ContentType, "Editor/content type"),
    ];

    private MatchingOptionsSectionEditor? _editor;
    private ImmutableArray<ProfileRule> _presentedRules;
    private ImmutableArray<EditorBarProfile> _presentedProfiles;

    /// <summary>
    /// Initializes a new instance of the <see cref="MatchingOptionsSectionControl" /> class.
    /// </summary>
    public MatchingOptionsSectionControl()
    {
        this.InitializeComponent();
    }

    /// <summary>Gets the ordered matching-rule summaries.</summary>
    public IEnumerable Rules => this.Editor.RuleSummaries;

    /// <summary>Gets the complete profiles available as rule targets.</summary>
    public IEnumerable Profiles => this.Coordinator.ProfilesEditor.ProfileChoices;

    /// <summary>Gets the available matching dimensions.</summary>
    public IEnumerable MatchKinds => MatchKindOptions;

    /// <summary>Gets or sets the dialog-local selected rule identity.</summary>
    public string? SelectedRuleId
    {
        get => this.Editor.SelectedRuleId;
        set
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (this.Editor.TrySelectRule(value))
            {
                this.RaiseRuleProperties();
            }
        }
    }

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

    /// <summary>Gets the label for the selected rule's pattern.</summary>
    public string PatternLabel => this.Editor.SelectedMatchKind == ProfileMatchKind.FileExtension
        ? "_Extension"
        : "_Editor type";

    /// <summary>Gets concise guidance for the selected rule's pattern.</summary>
    public string PatternHint => this.Editor.SelectedMatchKind == ProfileMatchKind.FileExtension
        ? "Use an extension including the leading dot, for example .cs or .xaml."
        : "Use the Visual Studio content type name exposed by the editor.";

    private MatchingOptionsSectionEditor Editor =>
        this._editor ?? throw new InvalidOperationException("Attach the Matching options section before using it.");

    internal override void OnAttached()
    {
        this._editor = new MatchingOptionsSectionEditor(this.Coordinator);
        this._presentedRules = default;
        this._presentedProfiles = default;
        this.DataContext = this;
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var portable = this.Coordinator.Draft.Portable;
        if (this._presentedRules.Equals(portable.Rules) && this._presentedProfiles.Equals(portable.Profiles))
        {
            return;
        }

        this._presentedRules = portable.Rules;
        this._presentedProfiles = portable.Profiles;
        this.RaisePropertyChanged(nameof(this.Rules), nameof(this.Profiles));
        this.RaiseRuleProperties();
    }

    internal override void OnDetached()
    {
        this.DataContext = null;
        this._presentedRules = default;
        this._presentedProfiles = default;
        this._editor = null;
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
        this.RaisePropertyChanged(
            nameof(this.SelectedRuleId),
            nameof(this.HasSelectedRule),
            nameof(this.CanDuplicateSelectedRule),
            nameof(this.CanDeleteSelectedRule),
            nameof(this.CanMoveSelectedRuleUp),
            nameof(this.CanMoveSelectedRuleDown),
            nameof(this.SelectedMatchKind),
            nameof(this.SelectedPattern),
            nameof(this.SelectedProfileId),
            nameof(this.PatternLabel),
            nameof(this.PatternHint));
    }
}
