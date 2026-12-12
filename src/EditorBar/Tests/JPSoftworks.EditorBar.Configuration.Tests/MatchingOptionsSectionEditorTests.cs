// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class MatchingOptionsSectionEditorTests
{
    [Fact]
    public async Task NewRuleStartsSelectedAndRequiresAnExplicitPattern()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new MatchingOptionsSectionEditor(coordinator, () => "rule-one");
        var before = coordinator.Draft;

        Assert.Null(editor.SelectedRuleId);
        var ruleId = editor.CreateRule();

        var after = coordinator.Draft;
        var rule = Assert.Single(after.Portable.Rules);
        Assert.Equal("rule-one", ruleId);
        Assert.Equal(ruleId, editor.SelectedRuleId);
        Assert.Equal(ProfileMatchKind.FileExtension, rule.Kind);
        Assert.Equal(string.Empty, rule.Pattern);
        Assert.Equal(before.Portable.DefaultProfileId, rule.ProfileId);
        Assert.Equal(before.Portable.General, after.Portable.General);
        Assert.Equal(before.Portable.Profiles, after.Portable.Profiles);
        Assert.Equal(before.Portable.DefaultProfileId, after.Portable.DefaultProfileId);
        Assert.Same(before.Machine, after.Machine);
        Assert.Contains(coordinator.ValidationErrors, error => error.Path == "Rules[0].Pattern");
        Assert.False(coordinator.CanApply);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RuleDetailsSelectOneCompleteExistingProfile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator, () => "csharp");
        profiles.CreateProfile();
        profiles.SelectedProfileName = "C#";
        var editor = new MatchingOptionsSectionEditor(coordinator, () => "rule");
        editor.CreateRule();

        editor.SelectedMatchKind = ProfileMatchKind.ContentType;
        editor.SelectedPattern = "CSharp";
        editor.SelectedProfileId = "csharp";

        var rule = Assert.Single(coordinator.Draft.Portable.Rules);
        Assert.Equal("rule", rule.Id);
        Assert.Equal(ProfileMatchKind.ContentType, rule.Kind);
        Assert.Equal("CSharp", rule.Pattern);
        Assert.Equal("csharp", rule.ProfileId);
        Assert.Empty(ConfigurationValidator.GetErrors(coordinator.Draft.Portable));
        Assert.Equal("C#", Assert.Single(editor.RuleSummaries).ProfileName);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RefreshingProfileChoicesAfterRowEditsKeepsTheRuleTarget()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var target = coordinator.ProfilesEditor.CreateProfile();
        var matching = new MatchingOptionsSectionEditor(coordinator);
        matching.CreateRule();
        matching.SelectedPattern = ".cs";
        matching.SelectedProfileId = target;

        var layouts = new ProfileLayoutsOptionsEditor(coordinator.ProfilesEditor);
        var extra = layouts.AddRow(EditorBarSurface.Top);
        layouts.RemoveRow(extra);
        var draft = coordinator.Draft;
        matching.SelectedProfileId = null;
        matching.SelectedProfileId = "missing";

        Assert.Same(draft, coordinator.Draft);
        Assert.Equal(target, matching.SelectedProfileId);
        Assert.Empty(coordinator.ValidationErrors);
        await coordinator.ApplyAsync();
        Assert.Equal(target, Assert.Single(context.Service.Current.Configuration.Portable.Rules).ProfileId);
    }

    [Fact]
    public async Task DuplicateAndMovePreserveStableRuleIdentityAndOrder()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var identities = new Queue<string>(["first", "second"]);
        var editor = new MatchingOptionsSectionEditor(coordinator, identities.Dequeue);
        var firstId = editor.CreateRule();
        editor.SelectedPattern = ".cs";

        var secondId = editor.DuplicateSelectedRule();

        Assert.Equal([firstId, secondId], coordinator.Draft.Portable.Rules.Select(rule => rule.Id));
        Assert.Equal(".cs", editor.SelectedPattern);
        Assert.True(editor.CanMoveSelectedRuleUp);
        Assert.False(editor.CanMoveSelectedRuleDown);

        editor.MoveSelectedRuleUp();

        Assert.Equal([secondId, firstId], coordinator.Draft.Portable.Rules.Select(rule => rule.Id));
        Assert.Equal(secondId, editor.SelectedRuleId);
        Assert.False(editor.CanMoveSelectedRuleUp);
        Assert.True(editor.CanMoveSelectedRuleDown);

        editor.MoveSelectedRuleDown();

        Assert.Equal([firstId, secondId], coordinator.Draft.Portable.Rules.Select(rule => rule.Id));
        Assert.Equal(secondId, editor.SelectedRuleId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task DeleteSelectsAnAdjacentRuleAndCanRemoveTheFinalRule()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var identities = new Queue<string>(["first", "second"]);
        var editor = new MatchingOptionsSectionEditor(coordinator, identities.Dequeue);
        editor.CreateRule();
        editor.SelectedPattern = ".cs";
        editor.CreateRule();
        editor.SelectedPattern = ".xaml";

        editor.DeleteSelectedRule();

        Assert.Equal("first", editor.SelectedRuleId);
        Assert.Equal(".cs", Assert.Single(editor.Rules).Pattern);

        editor.DeleteSelectedRule();

        Assert.Empty(editor.Rules);
        Assert.Null(editor.SelectedRuleId);
        Assert.False(editor.HasSelectedRule);
        Assert.Empty(ConfigurationValidator.GetErrors(coordinator.Draft.Portable));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task NoOpRuleEditsAndBoundaryMovesDoNotInvalidateTheDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new MatchingOptionsSectionEditor(coordinator, () => "rule");
        editor.CreateRule();
        editor.SelectedPattern = ".cs";
        var notifications = 0;
        coordinator.Changed += (_, _) => notifications++;

        editor.SelectedMatchKind = editor.SelectedMatchKind;
        editor.SelectedPattern = editor.SelectedPattern;
        editor.SelectedProfileId = editor.SelectedProfileId;
        editor.MoveSelectedRuleUp();
        editor.MoveSelectedRuleDown();

        Assert.Equal(0, notifications);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RuleCollectionOperationsTransformTheLatestSharedDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var injected = false;
        var editor = new MatchingOptionsSectionEditor(
            coordinator,
            () =>
            {
                if (!injected)
                {
                    injected = true;
                    coordinator.UpdateDraft(draft => draft with
                    {
                        Portable = draft.Portable with
                        {
                            Rules = [new ProfileRule("existing", ProfileMatchKind.FileExtension, ".xaml", "default")],
                        },
                    });
                }

                return "created";
            });

        editor.CreateRule();

        Assert.Equal(["existing", "created"], coordinator.Draft.Portable.Rules.Select(rule => rule.Id));
        Assert.Equal("Pattern required", editor.RuleSummaries[1].Pattern);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task IdentityGenerationFailureLeavesRulesAndSelectionUntouched()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        coordinator.UpdateDraft(draft => draft with
        {
            Portable = draft.Portable with
            {
                Rules = [new ProfileRule("existing", ProfileMatchKind.FileExtension, ".cs", "default")],
            },
        });
        var editor = new MatchingOptionsSectionEditor(coordinator, () => "existing");
        var before = coordinator.Draft;

        Assert.Throws<InvalidOperationException>(editor.CreateRule);

        Assert.Same(before, coordinator.Draft);
        Assert.Equal("existing", editor.SelectedRuleId);
        Assert.Empty(context.Store.Writes);
    }
}
