// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration.Persistence;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class FileTypeRuleTests
{
    private static readonly EditorFileContext CSharp = new("Example.cs", "CSharp", type => type is "CSharp" or "code");

    [Fact]
    public async Task LegacyExtensionsAndExactDotFilesOpenWithoutRewritingTheDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var setup = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var layout = setup.ProfilesEditor.CreateProfile();
        var old = new ProfileRule("source", ProfileMatchKind.FileExtension, "cs;  .CSX, VB", layout);
        var names = new ProfileRule("names", ProfileMatchKind.FileNamePattern, ".env, Dockerfile", layout);
        var content = new ProfileRule("other", ProfileMatchKind.ContentType, "Custom Language", layout);
        setup.UpdateDraft(draft => draft with { Portable = draft.Portable with { Rules = [old, names, content] } });
        await setup.ApplyAsync();

        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var editor = dialog.MatchingEditor;
        var before = dialog.Draft;
        Assert.Equal(new[] { "File name", "File name", "Content type" }, editor.RuleSummaries.Select(rule => rule.KindLabel));
        Assert.Equal(ProfileMatchKind.FileNamePattern, editor.SelectedMatchKind);
        Assert.Equal(".cs, .CSX, .VB", editor.SelectedPattern);
        Assert.NotNull(editor.AssignToSelectedLayout(ProfileMatchKind.FileNamePattern, "*.cs, Dockerfile"));
        editor.SelectedMatchKind = editor.SelectedMatchKind;
        editor.SelectedPattern = editor.SelectedPattern;
        editor.TrySelectRule(names.Id);
        Assert.Equal("\".env\", Dockerfile", editor.SelectedPattern);
        editor.SelectedMatchKind = editor.SelectedMatchKind;
        editor.SelectedPattern = editor.SelectedPattern;
        Assert.Same(before, dialog.Draft);
        Assert.False(dialog.IsDirty);

        editor.SelectedPattern += ", .json";
        editor.TrySelectRule(old.Id);
        editor.SelectedPattern += ", *.Designer.fs, Makefile";
        Assert.Equal(".cs, .CSX, .VB, *.Designer.fs, Makefile", editor.SelectedPattern);
        await dialog.ApplyAsync();
        var saved = context.Service.Current.Configuration.Portable;
        Assert.Equal(new[] { old.Id, names.Id, content.Id }, saved.Rules.Select(rule => rule.Id));
        Assert.Equal(content, saved.Rules[2]);
        foreach (var name in new[] { "test.CS", "test.csx", "test.vb", "Page.Designer.fs", "Makefile", ".env", "Dockerfile", "a.json" })
        {
            Assert.Equal(layout, ProfileResolver.Resolve(saved, name, _ => false).Id);
        }

        Assert.Equal(saved.DefaultProfileId, ProfileResolver.Resolve(saved, "other.env", _ => false).Id);
        Assert.Equal(saved.DefaultProfileId, ProfileResolver.Resolve(saved, "other.fs", _ => false).Id);
        Assert.Equal(layout, ProfileResolver.Resolve(saved, "file", name => name == "Custom Language").Id);
    }

    [Fact]
    public async Task MixedAssignmentUsesExistingStorageAndCanSplitAnExtension()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var rules = dialog.MatchingEditor;
        var layout = dialog.ProfilesEditor.CreateProfile();
        Assert.Null(rules.AssignToSelectedLayout(ProfileMatchKind.FileNamePattern, "*.Designer.cs, .cs, Dockerfile; file?.json"));
        Assert.NotNull(rules.AssignToSelectedLayout(ProfileMatchKind.FileNamePattern, ".CS"));
        Assert.NotNull(rules.AssignToSelectedLayout(ProfileMatchKind.FileNamePattern, "*.cs"));
        Assert.True(rules.CanCustomizeExtension);
        rules.CustomizeExtension();
        var copy = dialog.ProfilesEditor.SelectedProfileId;
        Assert.NotEqual(layout, copy);
        Assert.Equal(copy, rules.ActiveRule!.ProfileId);
        Assert.False(rules.CanCustomizeExtension);
        await dialog.ApplyAsync();

        var json = ConfigurationJsonSerializer.SerializePortable(context.Service.Current.Configuration.Portable);
        var stored = ConfigurationJsonSerializer.DeserializePortable(json);
        Assert.Equal(copy, ProfileResolver.Resolve(stored, "Example.cs", _ => false).Id);
        Assert.Equal(layout, ProfileResolver.Resolve(stored, "Example.Designer.cs", _ => false).Id);
        Assert.Equal(layout, ProfileResolver.Resolve(stored, "Dockerfile", _ => false).Id);
        Assert.Equal(layout, ProfileResolver.Resolve(stored, "file2.json", _ => false).Id);
        Assert.Equal(stored.DefaultProfileId, ProfileResolver.Resolve(stored, "file10.json", _ => false).Id);
    }

    [Fact]
    public async Task SplittingAnExtensionCannotOverrideSpecificOrOverlappingPatterns()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var rules = dialog.MatchingEditor;
        rules.CreateRule();
        foreach (var pattern in new[] { "Exam*.cs, .cs", ".cs, *", "Example.cs, .cs" })
        {
            rules.SelectedPattern = pattern;
            Assert.False(rules.CanCustomizeExtension);
            var before = dialog.Draft;
            rules.CustomizeExtension();
            Assert.Same(before, dialog.Draft);
        }
    }

    [Fact]
    public async Task ANewBareNameIsLiteralAndDottedExtensionsKeepTheirFormat()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var rules = dialog.MatchingEditor;
        var layout = dialog.ProfilesEditor.CreateProfile();
        rules.CreateRule(layout);
        rules.SelectedPattern = "cs";
        Assert.Equal(layout, ProfileResolver.Resolve(dialog.Draft.Portable, "cs", _ => false).Id);
        Assert.Equal(rules.DefaultProfileId, ProfileResolver.Resolve(dialog.Draft.Portable, "file.cs", _ => false).Id);
        rules.SelectedPattern = ".cs, .csx";
        Assert.Equal(ProfileMatchKind.FileExtension, rules.SelectedRule!.Kind);
        Assert.Equal(layout, ProfileResolver.Resolve(dialog.Draft.Portable, "file.cs", _ => false).Id);
        Assert.NotNull(rules.AssignToSelectedLayout(ProfileMatchKind.FileNamePattern, "*.cs, Makefile"));
        rules.SelectedPattern = ".cs, *.CS";
        Assert.Contains(dialog.ValidationErrors, error => error.Path == "Rules[0].Pattern");
    }

    [Fact]
    public async Task FileNameAssignmentHidesGeneratedFilesAndPreservesOrdinaryFilesAcrossReload()
    {
        var context = await ServiceTestContext.CreateAsync();
        var generated = CSharp with { FileName = "Form.Designer.CS" };
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: generated);
        var rules = dialog.MatchingEditor;
        var source = dialog.ProfilesEditor.CreateProfile();
        Assert.Null(rules.AssignToSelectedLayout(ProfileMatchKind.FileExtension, ".cs"));
        var hidden = dialog.ProfilesEditor.CreateProfile();
        var rows = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        rows.ClearRow(rows.SelectedRow);
        Assert.Null(rules.AssignToSelectedLayout(ProfileMatchKind.FileNamePattern, "*.g.cs; *.Designer.cs, Dockerfile"));
        Assert.Equal("File name", rules.RuleSummaries[0].KindLabel);
        Assert.Equal(hidden, rules.ActiveRule!.ProfileId);
        Assert.Equal("Current file matches *.Designer.cs", rules.CurrentFileHint);
        Assert.Equal("Also used for *.g.cs, Dockerfile", rules.LayoutUsage);
        Assert.False(rules.CanCustomizeExtension);
        Assert.Empty(dialog.ValidationErrors);
        Assert.Empty(context.Store.Writes);

        await dialog.ApplyAsync();
        using var reopened = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: generated);
        Assert.Equal(hidden, reopened.ProfilesEditor.SelectedProfileId);
        var json = ConfigurationJsonSerializer.SerializePortable(reopened.Draft.Portable);
        Assert.DoesNotContain("Form.Designer.CS", json);
        var portable = ConfigurationJsonSerializer.DeserializePortable(json);
        Assert.Equal("*.g.cs, *.Designer.cs, Dockerfile", portable.Rules[0].Pattern);
        Assert.False(ProfileResolver.Resolve(portable, @"C:\repo\Form.Designer.CS", CSharp.IsOfType).Layouts.HasFunctionalElements);
        Assert.Equal(hidden, ProfileResolver.Resolve(portable, "Dockerfile", _ => false).Id);
        Assert.Equal(source, ProfileResolver.Resolve(portable, "Form.cs", CSharp.IsOfType).Id);
        Assert.Equal(portable.DefaultProfileId, ProfileResolver.Resolve(portable, "Form.csx", CSharp.IsOfType).Id);
    }

    [Fact]
    public async Task EarlierPatternsOnlyBlockCoveredAlternativesWithoutAnActiveFile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var rules = dialog.MatchingEditor;
        Assert.Null(rules.AssignToSelectedLayout(ProfileMatchKind.FileNamePattern, "*.cs, appsettings*.json"));
        Assert.NotNull(rules.AssignToSelectedLayout(ProfileMatchKind.FileNamePattern, "*.CS, Dockerfile"));
        rules.CreateRule();
        rules.SelectedPattern = ".cs, .vb";
        Assert.Contains(".cs", rules.AssignmentHint);
        Assert.DoesNotContain(".vb", rules.AssignmentHint);
        Assert.True(rules.CanSeparateSelectedRule);

        rules.SelectedMatchKind = ProfileMatchKind.FileNamePattern;
        rules.SelectedPattern = "*.Designer.cs, appsettings.local.json, Dockerfile";
        Assert.Contains("*.Designer.cs", rules.AssignmentHint);
        Assert.Contains("appsettings.local.json", rules.AssignmentHint);
        Assert.DoesNotContain("Dockerfile", rules.AssignmentHint);
        Assert.True(rules.CanSeparateSelectedRule);
        rules.SelectedPattern = "*.Designer.cs, appsettings.local.json";
        Assert.False(rules.CanSeparateSelectedRule);
    }

    [Fact]
    public async Task SpecificPatternTakesPriorityWithoutDisablingTheBroaderExtensionRule()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue, file: CSharp);
        var rules = dialog.MatchingEditor;
        Assert.Null(rules.AssignToSelectedLayout(ProfileMatchKind.FileNamePattern, "Exam*.cs"));
        Assert.False(rules.CanCustomizeExtension);
        var before = dialog.Draft;
        rules.CustomizeExtension();
        Assert.Same(before, dialog.Draft);
        Assert.Null(rules.AssignToSelectedLayout(ProfileMatchKind.FileExtension, ".cs"));
        Assert.Equal("Exam*.cs", rules.ActiveRule!.Pattern);
        Assert.True(rules.CanSeparateSelectedRule);

        rules.MoveSelectedRuleUp();
        Assert.Equal(".cs", rules.ActiveRule!.Pattern);
        rules.TrySelectRule(rules.Rules[1].Id);
        Assert.Contains("priority", rules.AssignmentHint);
        Assert.False(rules.CanSeparateSelectedRule);
        rules.MoveSelectedRuleUp();
        Assert.True(rules.CanSeparateSelectedRule);
        rules.SeparateSelectedRule();
        Assert.Equal("Exam*.cs files", dialog.ProfilesEditor.SelectedProfile!.Name);
        Assert.Equal(rules.ActiveRule!.ProfileId, dialog.ProfilesEditor.SelectedProfileId);
        Assert.NotEqual(rules.DefaultProfileId, rules.ActiveRule.ProfileId);
    }

    [Theory]
    [InlineData("src/*.cs")]
    [InlineData(@"*.cs, obj\*.g.cs")]
    [InlineData("Dockerfile, dockerfile")]
    [InlineData("*.cs;")]
    public async Task InvalidFileNamePatternsAreRejectedByBothEditors(string pattern)
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var rules = dialog.MatchingEditor;
        Assert.NotNull(rules.AssignToSelectedLayout(ProfileMatchKind.FileNamePattern, pattern));
        Assert.False(dialog.IsDirty);
        rules.CreateRule();
        rules.SelectedMatchKind = ProfileMatchKind.FileNamePattern;
        rules.SelectedPattern = pattern;
        Assert.Contains(dialog.ValidationErrors, error => error.Path == "Rules[0].Pattern");
    }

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
        rules.SelectedPattern = ".csx, .CS; .vb";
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
    [InlineData(".cs, .CS")]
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
        rules.SelectedPattern = ".CSX, .cs";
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
        var fileName = ProfileMatchKind.FileNamePattern;
        Assert.Equal(new[] { ".cs", ".csx" }, catalog.Suggest(fileName, "cs", 2));
        Assert.Equal(new[] { ".csx" }, catalog.Suggest(fileName, "Dockerfile, *.cs, .cs", 21));
        Assert.Equal(new[] { "*.csx" }, catalog.Suggest(fileName, ".cs, *.cs", 9));
        Assert.Equal(("Dockerfile, .cs, *.vb", 15), FileTypeCatalog.Complete("Dockerfile, c, *.vb", 13, ".cs"));
        Assert.Empty(catalog.Suggest(fileName, "Orders.cs", 9));
        Assert.Equal(("CSharp; Custom Language", 23), FileTypeCatalog.Complete("CSharp; cu", 10, "Custom Language"));
    }
}
