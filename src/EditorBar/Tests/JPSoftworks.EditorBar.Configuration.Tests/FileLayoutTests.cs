// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class FileLayoutTests
{
    private static readonly EditorFileContext CSharp = new("Example.cs", "CSharp", type => type is "CSharp" or "code");

    [Fact]
    public async Task CustomizeExtensionCopiesStackedRowsAndColorsAndLeavesTheFallbackIntact()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var rows = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        rows.DuplicateRow(rows.SelectedRow);
        var original = dialog.ProfilesEditor.SelectedProfile!;
        var matches = dialog.MatchingEditor;
        Assert.Null(matches.ActiveRule);
        Assert.Contains("default layout", matches.CurrentFileHint);
        Assert.Empty(matches.LayoutUsage);
        Assert.True(matches.CanCustomizeExtension);

        matches.CustomizeExtension();

        var copy = dialog.ProfilesEditor.SelectedProfile!;
        Assert.NotEqual(original.Id, copy.Id);
        Assert.Equal(".cs files", copy.Name);
        Assert.Equal(original.Layouts, copy.Layouts);
        Assert.NotSame(original.Appearance.DarkColors, copy.Appearance.DarkColors);
        Assert.NotSame(original.Appearance.LightColors, copy.Appearance.LightColors);
        Assert.Equal(original.Id, matches.DefaultProfileId);
        Assert.Equal(copy.Id, matches.ActiveRule!.ProfileId);
        Assert.Contains(".cs", matches.CurrentFileHint);
        Assert.Empty(matches.LayoutUsage);
        Assert.False(matches.CanCustomizeExtension);
        Assert.Empty(context.Store.Writes);
        matches.CustomizeExtension();
        Assert.Single(matches.Rules);
        Assert.Equal(2, matches.Profiles.Length);

        await dialog.ApplyAsync();
        using var reopened = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        Assert.Equal(copy.Id, reopened.ProfilesEditor.SelectedProfileId);
        Assert.False(reopened.IsDirty);
        Assert.Equal(original.Id, ProfileResolver.Resolve(reopened.Draft.Portable, "Example.csx", CSharp.IsOfType).Id);
        Assert.Equal(copy.Id, ProfileResolver.Resolve(reopened.Draft.Portable, "Example.CS", CSharp.IsOfType).Id);
    }

    [Fact]
    public async Task SharedExtensionRetargetsOnlyTheWinningRuleAndCancelRevertsBothChanges()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var shared = dialog.ProfilesEditor.CreateProfile();
        var matches = dialog.MatchingEditor;
        var id = matches.CreateRule(shared);
        dialog.UpdateDraft(draft => draft with
        {
            Portable = draft.Portable with { Rules = [draft.Portable.Rules[0] with { Pattern = " CS " }] },
        });
        Assert.Equal(".CS", matches.SelectedPattern);
        matches.CreateRule(shared);
        matches.SelectedPattern = ".csx";
        var sibling = matches.SelectedRule;
        Assert.Equal("Also used for .csx", matches.LayoutUsage);
        Assert.Equal("Also used for .CS", matches.AssignmentHint);
        dialog.NavigateTo(OptionsSection.Matching);
        Assert.Equal(id, matches.SelectedRuleId);

        matches.CustomizeExtension();

        Assert.Equal(OptionsSection.Designer, dialog.SelectedSection);
        Assert.Equal(id, matches.Rules[0].Id);
        Assert.Equal(" CS ", matches.Rules[0].Pattern);
        Assert.Equal(dialog.ProfilesEditor.SelectedProfileId, matches.Rules[0].ProfileId);
        Assert.NotEqual(shared, matches.Rules[0].ProfileId);
        Assert.Equal(sibling, matches.Rules[1]);
        dialog.Cancel();
        Assert.Single(dialog.Draft.Portable.Profiles);
        Assert.Empty(dialog.Draft.Portable.Rules);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ExtensionTakesPrecedenceOverItsEditorTypeAndCopiesTheWinningLayout()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var matches = dialog.MatchingEditor;
        var code = dialog.ProfilesEditor.CreateProfile();
        var rows = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        rows.DuplicateRow(rows.SelectedRow);
        var source = dialog.ProfilesEditor.SelectedProfile!;
        matches.CreateRule(code);
        matches.SelectedMatchKind = ProfileMatchKind.ContentType;
        matches.SelectedPattern = "code";
        var generic = matches.ActiveRule;

        matches.CustomizeExtension();

        Assert.Equal(".cs", matches.ActiveRule!.Pattern);
        Assert.Equal(generic, matches.Rules[1]);
        Assert.Equal(source.Layouts, dialog.ProfilesEditor.SelectedProfile!.Layouts);
        Assert.Equal(code, ProfileResolver.Resolve(dialog.Draft.Portable, "Example.vb", CSharp.IsOfType).Id);
    }

    [Fact]
    public async Task EarlierEditorRuleDoesNotSilentlyReplaceAnExistingExtensionAssignment()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var matches = dialog.MatchingEditor;
        matches.CreateRule();
        matches.SelectedMatchKind = ProfileMatchKind.ContentType;
        matches.SelectedPattern = "code";
        matches.CreateRule();
        matches.SelectedPattern = ".CS";
        var before = dialog.Draft;
        Assert.False(matches.CanSeparateSelectedRule);
        Assert.Contains("priority", matches.AssignmentHint);
        Assert.False(matches.CanCustomizeExtension);
        matches.CustomizeExtension();
        Assert.Same(before, dialog.Draft);
        matches.MoveSelectedRuleUp();
        Assert.True(matches.CanCustomizeExtension);
    }

    [Fact]
    public async Task IncompleteRuleStaysSelectedForCorrectionEvenWithAnActiveFileMatch()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var matches = dialog.MatchingEditor;
        matches.CustomizeExtension();
        var id = matches.CreateRule(dialog.ProfilesEditor.SelectedProfileId);
        Assert.True(dialog.NavigateToFirstError());
        Assert.Equal(OptionsSection.Matching, dialog.SelectedSection);
        Assert.Equal(id, matches.SelectedRuleId);
        Assert.Equal(dialog.ProfilesEditor.SelectedProfileId, matches.SelectedProfileId);
    }

    [Fact]
    public async Task FileTypesCanAssignOrSplitWithoutAnActiveDocument()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var matches = dialog.MatchingEditor;
        Assert.False(matches.CanCustomizeExtension);
        var other = dialog.ProfilesEditor.CreateProfile();
        var originalDefault = matches.DefaultProfileId;
        dialog.NavigateTo(OptionsSection.Matching);
        var id = matches.CreateRule();
        Assert.False(matches.CanSeparateSelectedRule);
        matches.SelectedPattern = ".xaml";
        Assert.True(matches.CanSeparateSelectedRule);
        matches.CreateRule();
        matches.SelectedPattern = ".XAML";
        Assert.False(matches.CanSeparateSelectedRule);
        matches.DeleteSelectedRule();

        matches.SeparateSelectedRule();

        Assert.Equal(OptionsSection.Designer, dialog.SelectedSection);
        Assert.Equal(id, matches.SelectedRuleId);
        Assert.NotEqual(other, matches.SelectedProfileId);
        Assert.NotEqual(originalDefault, matches.SelectedProfileId);
        Assert.Equal(matches.SelectedProfileId, dialog.ProfilesEditor.SelectedProfileId);
        Assert.False(matches.CanSeparateSelectedRule);
        matches.DefaultProfileId = other;
        Assert.Equal(other, dialog.Draft.Portable.DefaultProfileId);
        Assert.NotEqual(other, matches.SelectedProfileId);
    }
}
