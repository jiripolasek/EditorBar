// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.Linq;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Edits ordered, first-match-wins complete-profile assignments in the shared options draft.
/// </summary>
internal sealed class MatchingOptionsSectionEditor
{
    // Persisted rule IDs are always nonempty. The fallback is a view of DefaultProfileId.
    internal const string FallbackId = "";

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

    internal ProfileRule? ActiveRule => this._coordinator.File is { } file
        ? ProfileResolver.FindMatchingRule(this._coordinator.Draft.Portable, file.Extension, file.IsOfType)
        : null;

    internal string DefaultProfileId
    {
        get => this._coordinator.Draft.Portable.DefaultProfileId;
        set
        {
            if (FindProfile(this.Profiles, value) is { } profile)
            {
                this._coordinator.ProfilesEditor.SetDefaultProfile(profile.Id);
            }
        }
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
                    profile?.Name ?? "Missing layout"));
            }

            return builder.MoveToImmutable();
        }
    }

    internal ImmutableArray<MatchingRuleSummary> DisplayedRules => this.RuleSummaries.Add(
        new MatchingRuleSummary(FallbackId, "All other files", "Always last", FindProfile(this.Profiles, this.DefaultProfileId)?.Name ?? "Missing layout"));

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
        if ((ruleId != FallbackId && FindRuleIndex(this.Rules, ruleId) < 0) || ruleId == this._selectedRuleId)
        {
            return false;
        }

        this._selectedRuleId = ruleId;
        return true;
    }

    internal void SelectRuleForLayout()
    {
        var layoutId = this._coordinator.ProfilesEditor.SelectedProfileId;
        if (this.Rules.FirstOrDefault(rule => ProfilePatterns.Error(rule.Kind, rule.Pattern) != null) is { } incomplete)
        {
            this.TrySelectRule(incomplete.Id);
        }
        else if (this.ActiveRule is { } active && active.ProfileId == layoutId)
        {
            this.TrySelectRule(active.Id);
        }
        else if (layoutId == this.DefaultProfileId)
        {
            this.TrySelectRule(FallbackId);
        }
        else if (this.SelectedProfileId != layoutId)
        {
            this.TrySelectRule(this.Rules.FirstOrDefault(rule => rule.ProfileId == layoutId)?.Id);
        }
    }

    internal bool CanSeparateSelectedRule => this.SelectedRule is { } rule &&
        ProfilePatterns.Error(rule.Kind, rule.Pattern) == null && this.IsShared(rule) &&
        this.ShadowedValues(rule).Length < ProfilePatterns.Values(rule).Length;

    internal string AssignmentHint
    {
        get
        {
            if (this.SelectedRule is not { } rule || string.IsNullOrWhiteSpace(rule.Pattern))
            {
                return string.Empty;
            }

            var shadowed = this.ShadowedValues(rule);
            if (shadowed.Length > 0)
            {
                return $"An earlier rule takes priority for {string.Join(", ", shadowed)}. Move this rule up to use it first.";
            }

            return this.IsShared(rule)
                ? this.DescribeUsage(rule.ProfileId, rule, true)
                : "Only this rule uses the layout.";
        }
    }

    internal void SeparateSelectedRule()
    {
        if (this.CanSeparateSelectedRule)
        {
            this.CopyForRule(this.RequireSelectedRule());
        }
    }

    internal string LayoutUsage
    {
        get
        {
            var id = this._coordinator.ProfilesEditor.SelectedProfileId;
            var active = this.ActiveRule;
            var current = this._coordinator.File != null && id == (active?.ProfileId ?? this.DefaultProfileId);
            return this.DescribeUsage(id, active, current, this._coordinator.File?.Extension);
        }
    }

    internal string CurrentFileHint
    {
        get
        {
            if (this._coordinator.File is not { } file)
            {
                return string.Empty;
            }

            var active = this.ActiveRule;
            if ((active?.ProfileId ?? this.DefaultProfileId) != this._coordinator.ProfilesEditor.SelectedProfileId)
            {
                return string.Empty;
            }

            var current = file.Extension == null ? file.EditorType : "." + file.Extension;
            return active == null ? $"Current file ({current}) uses the default layout"
                : active.Kind == ProfileMatchKind.ContentType ? $"Current file ({current}) matches the {ProfileResolver.MatchingContentType(active, file.IsOfType)} content type"
                : $"Current file matches {current}";
        }
    }

    internal bool CanCustomizeExtension
    {
        get
        {
            if (this._coordinator.File?.Extension is not { } extension)
            {
                return false;
            }

            var active = this.ActiveRule;
            if ((active?.ProfileId ?? this.DefaultProfileId) != this._coordinator.ProfilesEditor.SelectedProfileId)
            {
                return false;
            }

            return active?.Kind == ProfileMatchKind.FileExtension
                ? this.IsShared(active) || ProfilePatterns.Values(active).Length > 1
                : !this.Rules.Any(rule => rule.Kind == ProfileMatchKind.FileExtension && ProfileResolver.MatchesExtension(rule.Pattern, extension));
        }
    }

    internal void CustomizeExtension()
    {
        if (!this.CanCustomizeExtension || this._coordinator.File?.Extension is not { } extension)
        {
            return;
        }

        var active = this.ActiveRule;
        if (active?.Kind == ProfileMatchKind.FileExtension)
        {
            var remaining = ProfilePatterns.Values(active)
                .Where(value => !ProfileResolver.MatchesExtension(value, extension))
                .ToArray();
            if (remaining.Length == 0)
            {
                this.CopyForRule(active);
            }
            else
            {
                var separate = new ProfileRule(this.CreateUniqueRuleId(this.Rules), active.Kind, "." + extension, active.ProfileId);
                this.CopyForRule(separate, active.Id, string.Join(", ", remaining));
            }

            return;
        }

        // Insert before a broader editor type so the new extension takes precedence.
        var rule = new ProfileRule(this.CreateUniqueRuleId(this.Rules), ProfileMatchKind.FileExtension, "." + extension, active?.ProfileId ?? this.DefaultProfileId);
        this.CopyForRule(rule, active?.Id);
    }

    internal string CreateRule() => this.CreateRule(null);

    internal string CreateRule(string? profileId) => this.AddRule(profileId, ProfileMatchKind.FileExtension, string.Empty);

    internal string? AssignToSelectedLayout(ProfileMatchKind kind, string pattern)
    {
        if (ProfilePatterns.Error(kind, pattern) is { } error)
        {
            return error;
        }

        var values = ProfilePatterns.Values(kind, pattern);
        foreach (var existing in this.Rules.Where(rule => rule.Kind == kind))
        {
            var duplicate = ProfilePatterns.Values(existing).Intersect(values, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (duplicate != null)
            {
                return $"{duplicate} is already assigned. Change its rule in File types.";
            }
        }

        this.AddRule(this._coordinator.ProfilesEditor.SelectedProfileId, kind, string.Join(", ", values));
        return null;
    }

    private string AddRule(string? profileId, ProfileMatchKind kind, string pattern)
    {
        var ruleId = this.CreateUniqueRuleId(this.Rules);
        this.UpdateRulesAndSelection(
            ruleId,
            current =>
            {
                var rules = GetRules(current);
                RequireUniqueRuleId(rules, ruleId);
                var targetProfileId = FindProfile(current.Profiles, profileId)?.Id ??
                    FindProfile(current.Profiles, current.DefaultProfileId)?.Id ??
                    (current.Profiles.IsDefaultOrEmpty ? null : current.Profiles[0]?.Id) ??
                    throw new InvalidOperationException("Create a layout before adding a matching rule.");
                var rule = new ProfileRule(ruleId, kind, pattern, targetProfileId);
                var index = kind == ProfileMatchKind.FileExtension && pattern.Length > 0
                    ? rules.TakeWhile(item => item.Kind == ProfileMatchKind.FileExtension).Count()
                    : rules.Length;
                return current with { Rules = rules.Insert(index, rule) };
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
        ProfileMatchKind.ContentType => "Content type",
        _ => "Unsupported match",
    };

    private static void RequireUniqueRuleId(ImmutableArray<ProfileRule> rules, string ruleId)
    {
        if (FindRuleIndex(rules, ruleId) >= 0)
        {
            throw new InvalidOperationException("The generated matching-rule identity is already in use.");
        }
    }

    private string DescribeUsage(string? id, ProfileRule? excludedRule, bool includeOthers, string? extension = null)
    {
        var types = this.Rules.Where(rule => rule.ProfileId == id)
            .SelectMany(rule => ProfilePatterns.Values(rule)
                .Where(value => rule.Id != excludedRule?.Id ||
                    (extension != null && rule.Kind == ProfileMatchKind.FileExtension && !ProfileResolver.MatchesExtension(value, extension)))
                .Select(value => rule.Kind == ProfileMatchKind.ContentType ? value + " editors" : value));
        var list = string.Join(", ", types);
        if (id == this.DefaultProfileId && (!includeOthers || excludedRule != null))
        {
            if (string.IsNullOrEmpty(list))
            {
                return includeOthers ? "Also the default for unmatched files" : "Default for unmatched files";
            }

            list += " and unmatched files";
        }

        if (includeOthers)
        {
            return string.IsNullOrEmpty(list) ? string.Empty : "Also used for " + list;
        }

        return string.IsNullOrEmpty(list) ? "No file types assigned" : "Used for " + list;
    }

    private bool IsShared(ProfileRule rule) =>
        rule.ProfileId == this.DefaultProfileId || this.Rules.Any(other => other.Id != rule.Id && other.ProfileId == rule.ProfileId);

    private string[] ShadowedValues(ProfileRule rule)
    {
        var earlier = this.Rules.TakeWhile(other => other.Id != rule.Id)
            .Where(other => other.Kind == rule.Kind)
            .SelectMany(ProfilePatterns.Values)
            .ToArray();
        var extension = this._coordinator.File?.Extension;
        var active = this.ActiveRule;
        return ProfilePatterns.Values(rule).Where(value =>
            earlier.Contains(value, StringComparer.OrdinalIgnoreCase) ||
            (rule.Kind == ProfileMatchKind.FileExtension && active != null && active.Id != rule.Id &&
                ProfileResolver.MatchesExtension(value, extension))).ToArray();
    }

    private void CopyForRule(ProfileRule rule, string? beforeId = null, string? remaining = null)
    {
        var name = string.Join(", ", ProfilePatterns.Values(rule)) + (rule.Kind == ProfileMatchKind.FileExtension ? " files" : " editors");
        this._coordinator.ProfilesEditor.CopyProfile(rule.ProfileId, name, (portable, id) =>
        {
            var rules = GetRules(portable);
            var assigned = rule with { ProfileId = id };
            var index = FindRuleIndex(rules, rule.Id);
            if (index >= 0)
            {
                return portable with { Rules = rules.SetItem(index, assigned) };
            }

            var before = FindRuleIndex(rules, beforeId);
            if (remaining != null)
            {
                rules = rules.SetItem(before, rules[before] with { Pattern = remaining });
            }

            return portable with { Rules = rules.Insert(before < 0 ? rules.Length : before, assigned) };
        });
        this.TrySelectRule(rule.Id);
        this._coordinator.NavigateTo(OptionsSection.Designer);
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
        if (this._selectedRuleId == FallbackId)
        {
            return null;
        }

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
