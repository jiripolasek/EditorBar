// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Edits ordered, first-match-wins complete-profile assignments in the shared options draft.
/// </summary>
internal sealed class MatchingOptionsSectionEditor
{
    private const int MaximumIdentityAttempts = 32;

    private readonly OptionsDialogCoordinator _coordinator;
    private readonly Func<string> _createRuleId;
    private string? _selectedRuleId;

    internal MatchingOptionsSectionEditor(
        OptionsDialogCoordinator coordinator,
        Func<string>? createRuleId = null)
    {
        this._coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        this._createRuleId = createRuleId ?? (() => Guid.NewGuid().ToString("N"));
    }

    internal ImmutableArray<ProfileRule> Rules => GetRules(this._coordinator.Draft.Portable);

    internal ImmutableArray<EditorBarProfile> Profiles
    {
        get
        {
            var profiles = this._coordinator.Draft.Portable.Profiles;
            return profiles.IsDefault ? ImmutableArray<EditorBarProfile>.Empty : profiles;
        }
    }

    internal ImmutableArray<MatchingRuleSummary> RuleSummaries
    {
        get
        {
            var portable = this._coordinator.Draft.Portable;
            var rules = GetRules(portable);
            var builder = ImmutableArray.CreateBuilder<MatchingRuleSummary>(rules.Length);
            foreach (var rule in rules)
            {
                if (rule == null)
                {
                    continue;
                }

                var profile = FindProfile(portable.Profiles, rule.ProfileId);
                builder.Add(new MatchingRuleSummary(
                    rule.Id,
                    string.IsNullOrWhiteSpace(rule.Pattern) ? "Pattern required" : rule.Pattern,
                    GetKindLabel(rule.Kind),
                    profile?.Name ?? "Missing profile"));
            }

            return builder.MoveToImmutable();
        }
    }

    internal string? SelectedRuleId => this.ResolveSelectedRuleId(this._coordinator.Draft.Portable);

    internal ProfileRule? SelectedRule
    {
        get
        {
            var portable = this._coordinator.Draft.Portable;
            var rules = GetRules(portable);
            var index = FindRuleIndex(rules, this.ResolveSelectedRuleId(portable));
            return index >= 0 ? rules[index] : null;
        }
    }

    internal bool HasSelectedRule => this.SelectedRule != null;

    internal bool CanDuplicateSelectedRule => this.HasSelectedRule;

    internal bool CanDeleteSelectedRule => this.HasSelectedRule;

    internal bool CanMoveSelectedRuleUp => this.GetSelectedRuleIndex() > 0;

    internal bool CanMoveSelectedRuleDown
    {
        get
        {
            var index = this.GetSelectedRuleIndex();
            return index >= 0 && index < this.Rules.Length - 1;
        }
    }

    internal ProfileMatchKind SelectedMatchKind
    {
        get => this.SelectedRule?.Kind ?? ProfileMatchKind.FileExtension;
        set
        {
            var selected = this.SelectedRule;
            if (selected == null)
            {
                return;
            }

            if (selected.Kind != value)
            {
                this.UpdateRule(selected.Id, rule => rule with { Kind = value });
            }
        }
    }

    internal string SelectedPattern
    {
        get => this.SelectedRule?.Pattern ?? string.Empty;
        set
        {
            var selected = this.SelectedRule;
            if (selected == null)
            {
                return;
            }

            var pattern = value ?? string.Empty;
            if (!string.Equals(selected.Pattern, pattern, StringComparison.Ordinal))
            {
                this.UpdateRule(selected.Id, rule => rule with { Pattern = pattern });
            }
        }
    }

    internal string? SelectedProfileId
    {
        get => this.SelectedRule?.ProfileId;
        set
        {
            // Refreshing the profile list can temporarily clear the combo box selection.
            if (this.SelectedRule is { } selected &&
                !string.Equals(selected.ProfileId, value, StringComparison.Ordinal) &&
                FindProfile(this.Profiles, value) is { } profile)
            {
                this.UpdateRule(selected.Id, rule => rule with { ProfileId = profile.Id });
            }
        }
    }

    internal bool TrySelectRule(string? ruleId)
    {
        if (FindRuleIndex(this.Rules, ruleId) < 0 || string.Equals(this._selectedRuleId, ruleId, StringComparison.Ordinal))
        {
            return false;
        }

        this._selectedRuleId = ruleId;
        return true;
    }

    internal string CreateRule()
    {
        var ruleId = this.CreateUniqueRuleId(this.Rules);
        this.UpdateRulesAndSelection(
            ruleId,
            current =>
            {
                var rules = GetRules(current);
                RequireUniqueRuleId(rules, ruleId);
                var targetProfileId = FindProfile(current.Profiles, current.DefaultProfileId)?.Id ??
                    (current.Profiles.IsDefaultOrEmpty ? null : current.Profiles[0]?.Id) ??
                    throw new InvalidOperationException("Create a profile before adding a matching rule.");
                return current with
                {
                    Rules = rules.Add(new ProfileRule(ruleId, ProfileMatchKind.FileExtension, string.Empty, targetProfileId)),
                };
            });
        return ruleId;
    }

    internal string DuplicateSelectedRule()
    {
        var selected = this.RequireSelectedRule();
        var ruleId = this.CreateUniqueRuleId(this.Rules);
        this.UpdateRulesAndSelection(
            ruleId,
            portable =>
            {
                var rules = GetRules(portable);
                var sourceIndex = FindRuleIndex(rules, selected.Id);
                if (sourceIndex < 0)
                {
                    throw new InvalidOperationException("The selected matching rule no longer exists.");
                }

                RequireUniqueRuleId(rules, ruleId);
                return portable with
                {
                    Rules = rules.Insert(sourceIndex + 1, rules[sourceIndex] with { Id = ruleId }),
                };
            });
        return ruleId;
    }

    internal void DeleteSelectedRule()
    {
        var selected = this.RequireSelectedRule();
        var rules = this.Rules;
        var selectedIndex = FindRuleIndex(rules, selected.Id);
        var remaining = rules.RemoveAt(selectedIndex);
        var nextSelection = remaining.IsEmpty ? null : remaining[Math.Min(selectedIndex, remaining.Length - 1)].Id;
        this.UpdateRulesAndSelection(
            nextSelection,
            portable =>
            {
                var latestRules = GetRules(portable);
                var latestIndex = FindRuleIndex(latestRules, selected.Id);
                if (latestIndex < 0)
                {
                    throw new InvalidOperationException("The selected matching rule no longer exists.");
                }

                return portable with { Rules = latestRules.RemoveAt(latestIndex) };
            });
    }

    internal void MoveSelectedRuleUp() => this.MoveSelectedRule(-1);

    internal void MoveSelectedRuleDown() => this.MoveSelectedRule(1);

    private static ImmutableArray<ProfileRule> GetRules(PortableConfiguration portable) =>
        portable.Rules.IsDefault ? ImmutableArray<ProfileRule>.Empty : portable.Rules;

    private static int FindRuleIndex(ImmutableArray<ProfileRule> rules, string? ruleId)
    {
        if (ruleId == null)
        {
            return -1;
        }

        for (var index = 0; index < rules.Length; index++)
        {
            var rule = rules[index];
            if (rule != null && string.Equals(rule.Id, ruleId, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private static EditorBarProfile? FindProfile(ImmutableArray<EditorBarProfile> profiles, string? profileId)
    {
        if (profiles.IsDefault || profileId == null)
        {
            return null;
        }

        foreach (var profile in profiles)
        {
            if (profile != null && string.Equals(profile.Id, profileId, StringComparison.Ordinal))
            {
                return profile;
            }
        }

        return null;
    }

    private static string GetKindLabel(ProfileMatchKind kind) => kind switch
    {
        ProfileMatchKind.FileExtension => "File extension",
        ProfileMatchKind.ContentType => "Editor type",
        _ => "Unsupported match",
    };

    private static void RequireUniqueRuleId(ImmutableArray<ProfileRule> rules, string ruleId)
    {
        if (FindRuleIndex(rules, ruleId) >= 0)
        {
            throw new InvalidOperationException("The generated matching-rule identity is already in use.");
        }
    }

    private int GetSelectedRuleIndex() => FindRuleIndex(this.Rules, this.SelectedRuleId);

    private ProfileRule RequireSelectedRule() =>
        this.SelectedRule ?? throw new InvalidOperationException("Select an existing matching rule first.");

    private string CreateUniqueRuleId(ImmutableArray<ProfileRule> rules)
    {
        for (var attempt = 0; attempt < MaximumIdentityAttempts; attempt++)
        {
            var candidate = this._createRuleId();
            if (!string.IsNullOrWhiteSpace(candidate) && FindRuleIndex(rules, candidate) < 0)
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("A unique matching-rule identity could not be created.");
    }

    private string? ResolveSelectedRuleId(PortableConfiguration portable)
    {
        var rules = GetRules(portable);
        if (FindRuleIndex(rules, this._selectedRuleId) >= 0)
        {
            return this._selectedRuleId;
        }

        this._selectedRuleId = rules.IsEmpty ? null : rules[0]?.Id;
        return this._selectedRuleId;
    }

    private void UpdateRule(string ruleId, Func<ProfileRule, ProfileRule> update)
    {
        this._coordinator.UpdateDraft(
            draft =>
            {
                var rules = GetRules(draft.Portable);
                var index = FindRuleIndex(rules, ruleId);
                if (index < 0)
                {
                    throw new InvalidOperationException("The selected matching rule no longer exists.");
                }

                return draft with
                {
                    Portable = draft.Portable with { Rules = rules.SetItem(index, update(rules[index])) },
                };
            });
    }

    private void MoveSelectedRule(int offset)
    {
        var selected = this.RequireSelectedRule();
        var currentIndex = FindRuleIndex(this.Rules, selected.Id);
        var targetIndex = currentIndex + offset;
        if (targetIndex < 0 || targetIndex >= this.Rules.Length)
        {
            return;
        }

        this._coordinator.UpdateDraft(
            draft =>
            {
                var rules = GetRules(draft.Portable);
                var latestIndex = FindRuleIndex(rules, selected.Id);
                var latestTarget = latestIndex + offset;
                if (latestIndex < 0 || latestTarget < 0 || latestTarget >= rules.Length)
                {
                    return draft;
                }

                var moved = rules[latestIndex];
                return draft with
                {
                    Portable = draft.Portable with
                    {
                        Rules = rules.RemoveAt(latestIndex).Insert(latestTarget, moved),
                    },
                };
            });
    }

    private void UpdateRulesAndSelection(
        string? selectedRuleId,
        Func<PortableConfiguration, PortableConfiguration> update)
    {
        var previousSelection = this._selectedRuleId;
        this._selectedRuleId = selectedRuleId;
        try
        {
            this._coordinator.UpdateDraft(draft => draft with { Portable = update(draft.Portable) });
        }
        catch (Exception)
        {
            this._selectedRuleId = previousSelection;
            throw;
        }
    }
}
