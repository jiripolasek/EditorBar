// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class FileTypeRuleTests
{
    private static readonly EditorFileContext CSharp = new("cs", "CSharp", type => type is "CSharp" or "code");

    [Fact]
    public async Task InlineAssignmentStaysOnTheCurrentTabAndPreservesGroupedRulesAcrossReload()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var rules = dialog.MatchingEditor;
        var editorLayout = dialog.ProfilesEditor.CreateProfile();
        Assert.Null(rules.AssignToSelectedLayout(ProfileMatchKind.ContentType, "Basic, code; Custom Language"));
        Assert.Equal(OptionsSection.Designer, dialog.SelectedSection);
        var extensionLayout = dialog.ProfilesEditor.CreateProfile();
        dialog.NavigateTo(OptionsSection.Profiles);
        Assert.Null(rules.AssignToSelectedLayout(ProfileMatchKind.FileExtension, "cs; .csx, XAML"));
        Assert.Equal(OptionsSection.Profiles, dialog.SelectedSection);
        Assert.Equal(extensionLayout, dialog.ProfilesEditor.SelectedProfileId);
        Assert.Equal(extensionLayout, rules.ActiveRule!.ProfileId);
        Assert.Equal("Also used for .csx, .XAML", rules.LayoutUsage);
        Assert.Empty(context.Store.Writes);

        await dialog.ApplyAsync();
        using var reopened = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var portable = ConfigurationJsonSerializer.DeserializePortable(ConfigurationJsonSerializer.SerializePortable(reopened.Draft.Portable));
        Assert.Equal(2, portable.Rules.Length);
        Assert.Equal(".cs, .csx, .XAML", portable.Rules[0].Pattern);
        Assert.Equal(extensionLayout, ProfileResolver.Resolve(portable, "a.CS", CSharp.IsOfType).Id);
        Assert.Equal(extensionLayout, ProfileResolver.Resolve(portable, "a.csx", _ => false).Id);
        Assert.Equal(extensionLayout, ProfileResolver.Resolve(portable, "a.g.xaml", _ => false).Id);
        Assert.Equal(editorLayout, ProfileResolver.Resolve(portable, "a.vb", name => name == "Basic").Id);
        Assert.Equal(editorLayout, ProfileResolver.Resolve(portable, null, name => name == "Custom Language").Id);
        Assert.Equal(portable.DefaultProfileId, ProfileResolver.Resolve(portable, "a.txt", _ => false).Id);
    }

    [Fact]
    public async Task SplittingOneExtensionPreservesTheGroupIdentityAndOtherMatches()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var original = dialog.ProfilesEditor.CreateProfile();
        var rules = dialog.MatchingEditor;
        var group = rules.CreateRule(original);
        rules.SelectedPattern = "csx, .CS; .vb";
        rules.CreateRule();
        rules.SelectedPattern = ".txt";
        var unrelated = rules.SelectedRule;
        Assert.True(rules.CanCustomizeExtension);

        rules.CustomizeExtension();

        Assert.Equal(3, rules.Rules.Length);
        Assert.Equal(".cs", rules.Rules[0].Pattern);
        Assert.Equal(dialog.ProfilesEditor.SelectedProfileId, rules.ActiveRule!.ProfileId);
        Assert.NotEqual(original, rules.ActiveRule.ProfileId);
        Assert.Equal(group, rules.Rules[1].Id);
        Assert.Equal(".csx, .vb", rules.Rules[1].Pattern);
        Assert.Equal(original, ProfileResolver.Resolve(dialog.Draft.Portable, "a.csx", CSharp.IsOfType).Id);
        Assert.Equal(unrelated, rules.Rules[2]);
        Assert.False(rules.CanCustomizeExtension);
        Assert.Empty(dialog.ValidationErrors);
    }

    [Fact]
    public async Task PermanentFallbackDoesNotEnterTheOrderedRulesOrBecomeMovableOrDeletable()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var rules = dialog.MatchingEditor;
        var layouts = dialog.ProfilesEditor;
        Assert.True(Assert.Single(rules.DisplayedRules).IsFallback);
        var original = rules.DefaultProfileId;
        rules.CreateRule();
        rules.SelectedPattern = ".cs";
        Assert.True(rules.TrySelectRule(rules.DisplayedRules.Last().Id));
        Assert.False(rules.HasSelectedRule);
        Assert.False(rules.CanDeleteSelectedRule);
        Assert.False(rules.CanDuplicateSelectedRule);
        Assert.False(rules.CanMoveSelectedRuleDown);
        Assert.False(rules.CanMoveSelectedRuleUp);
        Assert.Throws<InvalidOperationException>(rules.DeleteSelectedRule);
        Assert.Single(dialog.Draft.Portable.Rules);
        Assert.True(rules.TrySelectRule(rules.Rules[0].Id));
        rules.DeleteSelectedRule();
        Assert.Empty(rules.Rules);
        Assert.True(Assert.Single(rules.DisplayedRules).IsFallback);
        var replacement = layouts.CreateProfile();
        rules.DefaultProfileId = replacement;
        Assert.False(layouts.CanDeleteSelectedProfile);
        Assert.True(layouts.TrySelectProfile(original));
        Assert.Equal(ProfileDeletionBlockReason.BuiltInProfile, layouts.DeletionBlockReason);
        Assert.Throws<InvalidOperationException>(layouts.DeleteSelectedProfile);
        Assert.Equal(replacement, ProfileResolver.Resolve(dialog.Draft.Portable, "a.txt", _ => false).Id);
    }

    [Theory]
    [InlineData(".cs, cs")]
    [InlineData(".xaml,")]
    [InlineData("  ; .vb")]
    [InlineData(".cs,, .vb")]
    [InlineData(".cs, .")]
    public async Task InvalidAlternativesCannotBeAssignedOrSaved(string pattern)
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var rules = dialog.MatchingEditor;
        Assert.NotNull(rules.AssignToSelectedLayout(ProfileMatchKind.FileExtension, pattern));
        Assert.False(dialog.IsDirty);
        rules.CreateRule();
        rules.SelectedPattern = pattern;
        Assert.Contains(dialog.ValidationErrors, error => error.Path == "Rules[0].Pattern");
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ConflictsAndPartialShadowingAreReportedPerEntry()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var rules = dialog.MatchingEditor;
        Assert.Null(rules.AssignToSelectedLayout(ProfileMatchKind.FileExtension, ".cs, .csx"));
        var before = dialog.Draft;
        Assert.NotNull(rules.AssignToSelectedLayout(ProfileMatchKind.FileExtension, ".vb; CSX"));
        Assert.Same(before, dialog.Draft);
        rules.CreateRule();
        rules.SelectedPattern = ".csx, .vb";
        Assert.Contains(".csx", rules.AssignmentHint);
        Assert.DoesNotContain(".vb", rules.AssignmentHint);
        Assert.True(rules.CanSeparateSelectedRule);
        rules.SelectedPattern = ".CSX, cs";
        Assert.False(rules.CanSeparateSelectedRule);
    }

    [Fact]
    public void CompletionOnlyReplacesTheActiveEntryAndHonorsDottedAndUndottedInput()
    {
        var catalog = new FileTypeCatalog([".cs", "CS", "csx", ".cpp"], ["CSharp", "CSharp Script", "Custom Language"]);
        Assert.Equal(new[] { ".cs", ".csx" }, catalog.Suggest(ProfileMatchKind.FileExtension, "cs", 2));
        Assert.Equal(new[] { ".csx" }, catalog.Suggest(ProfileMatchKind.FileExtension, ".cs, .c, cpp", 7));
        Assert.Equal((".cs, .csx, cpp", 9), FileTypeCatalog.Complete(".cs, .c, cpp", 7, ".csx"));
        Assert.Equal(new[] { "Custom Language" }, catalog.Suggest(ProfileMatchKind.ContentType, "CSharp; cu", 10));
        Assert.Equal(("CSharp; Custom Language", 23), FileTypeCatalog.Complete("CSharp; cu", 10, "Custom Language"));
    }
}
