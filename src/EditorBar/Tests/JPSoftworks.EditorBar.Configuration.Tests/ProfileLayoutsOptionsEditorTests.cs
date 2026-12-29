// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Newtonsoft.Json.Linq;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class ProfileLayoutsOptionsEditorTests
{
    private static readonly LayoutRowKey TopRow = new(EditorBarSurface.Top, "top");
    private static readonly LayoutRowKey BottomRow = new(EditorBarSurface.Bottom, "bottom");
    private static readonly LayoutRowKey BottomControlRow = new(EditorBarSurface.BottomControl, "bottom-control");
    private static readonly LayoutRowKey RightRow = new(EditorBarSurface.BottomControlRight, "bottom-control-right");
    private static readonly LayoutRowKey StatusRow = new(EditorBarSurface.StatusBar, "status-bar");

    [Fact]
    public async Task DesignerListsRowsInEditorOrderAndPreservesEachStack()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        Assert.Equal([TopRow, BottomControlRow, RightRow, BottomRow, StatusRow], editor.Rows);

        var top = editor.AddRowBelow(TopRow);
        var bottom = editor.AddRowBelow(BottomRow);
        var controls = editor.AddRowBelow(BottomControlRow);
        editor.ReorderRow(controls, 0);
        Assert.Equal([TopRow, top, controls, BottomControlRow, RightRow, BottomRow, bottom, StatusRow], editor.Rows);
    }

    [Fact]
    public async Task StatusBarKeepsOneCompactRowAndPersistsLinkedBreadcrumbs()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        Assert.False(editor.RowHasElements(StatusRow));
        Assert.Equal("Status bar", editor.GetRowDisplayName(StatusRow));
        Assert.Throws<InvalidOperationException>(() => editor.AddRowBelow(StatusRow));
        Assert.Throws<InvalidOperationException>(() => editor.DuplicateRow(StatusRow));
        editor.SetRowDensity(StatusRow, DisplayStyle.Normal);
        Assert.Equal(DisplayStyle.Compact, editor.GetRowDensity(StatusRow));

        editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, StatusRow, 0);
        editor.AddElement(BuiltInElementIds.StructureBreadcrumbs, StatusRow, 1);
        editor.SelectedBreadcrumbStyle = BreadcrumbStyle.Underline;
        editor.AddElement(BuiltInElementIds.FileLabel, StatusRow, 2);
        editor.ClearRow(StatusRow);
        Assert.False(editor.IsRowDisplayed(StatusRow));
        editor.Undo();
        Assert.True(editor.IsRowDisplayed(StatusRow));
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        var layouts = service.Current.Configuration.Portable.Profiles.Single().Layouts;
        var saved = layouts.GetRow(StatusRow);
        Assert.Equal(DisplayStyle.Compact, saved.Density);
        Assert.Equal(3, saved.Elements.Length);
        Assert.Equal(BreadcrumbStyle.Underline, RowItem.At(saved.Elements, 0).TrailStyle);
        Assert.IsType<FileLabelElementSettings>(saved.Elements[2].Settings);
        Assert.Equal(BreadcrumbStyle.Inherit, RowItem.At(layouts.Top[0].Elements, 0).TrailStyle);
    }

    [Fact]
    public async Task StatusBarPlacementIsIndependentPerLayoutAndSurvivesEditsAndReload()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = dialog.ProfilesEditor;
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        Assert.Equal(StatusBarPlacement.Right, editor.GetStatusBarPlacement(StatusRow));
        Assert.Null(editor.GetStatusBarPlacement(TopRow));
        editor.SetStatusBarPlacement(TopRow, StatusBarPlacement.Left);
        Assert.Null(editor.GetStatusBarPlacement(TopRow));
        Assert.Throws<ArgumentOutOfRangeException>(() => editor.SetStatusBarPlacement(StatusRow, (StatusBarPlacement)99));

        editor.SetStatusBarPlacement(StatusRow, StatusBarPlacement.Center);
        Assert.True(editor.CanResetRow(StatusRow));
        editor.ResetRow(StatusRow);
        Assert.Equal(StatusBarPlacement.Right, editor.GetStatusBarPlacement(StatusRow));
        editor.Undo();
        Assert.Equal(StatusBarPlacement.Center, editor.GetStatusBarPlacement(StatusRow));
        editor.AddElement(BuiltInElementIds.StructureBreadcrumbs, StatusRow, 0);

        var second = profiles.CreateProfile();
        Assert.Equal(StatusBarPlacement.Right, editor.GetStatusBarPlacement(StatusRow));
        editor.SetStatusBarPlacement(StatusRow, StatusBarPlacement.Left);
        editor.AddElement(BuiltInElementIds.FileLabel, StatusRow, 0);
        editor.ClearRow(StatusRow);
        Assert.Equal(StatusBarPlacement.Left, editor.GetStatusBarPlacement(StatusRow));
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        var saved = service.Current.Configuration.Portable;
        var firstRow = saved.Profiles.Single(p => p.Id == saved.DefaultProfileId).Layouts.StatusBar[0];
        var secondRow = saved.Profiles.Single(p => p.Id == second).Layouts.StatusBar[0];
        Assert.Equal(StatusBarPlacement.Center, firstRow.Placement);
        Assert.Equal(BuiltInElementIds.StructureBreadcrumbs, Assert.Single(firstRow.Elements).ElementId);
        Assert.Equal(StatusBarPlacement.Left, secondRow.Placement);
        Assert.Empty(secondRow.Elements);
    }

    [Fact]
    public async Task HistoryRestoresRowsAndIndependentSettingsWithoutRevertingProfileChanges()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = dialog.ProfilesEditor;
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var original = profiles.SelectedProfile!.Layouts;
        var row = editor.AddRowBelow(TopRow);
        var id = editor.AddElement(BuiltInElementIds.FileLabel, row, 0);
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.KeepVisible;
        editor.SetRowDensity(row, DisplayStyle.Compact);
        var changed = profiles.SelectedProfile!.Layouts;
        profiles.UpdateSelectedProfile(profile => profile with { Name = "Renamed" });

        editor.Undo();
        Assert.Equal(DisplayStyle.Normal, editor.GetRowDensity(row));
        editor.Undo();
        Assert.Equal(LayoutOverflowBehavior.OverflowFirst, editor.SelectedElementOverflowBehavior);
        editor.Undo();
        Assert.False(editor.RowHasElements(row));
        editor.Undo();
        Assert.Equal(original, profiles.SelectedProfile!.Layouts);
        Assert.False(editor.CanUndo);
        for (var i = 0; i < 4; i++)
        {
            editor.Redo();
        }

        Assert.False(editor.CanRedo);
        Assert.Equal(changed, profiles.SelectedProfile!.Layouts);
        Assert.Equal("Renamed", profiles.SelectedProfile.Name);
        Assert.Contains(editor.GetElements(row), element => element.InstanceId == id);
        Assert.Empty(dialog.ValidationErrors);
    }

    [Fact]
    public async Task HistoryRejectsStaleSnapshotsAndKeepsRedoUntilAnActualEdit()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = dialog.ProfilesEditor;
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        editor.AddRowBelow(TopRow);
        var middle = editor.AddRowBelow(TopRow);
        Assert.Equal(1, editor.IndexOf(middle));
        editor.Undo();
        editor.ReorderRow(TopRow, 0);
        Assert.True(editor.CanRedo);
        editor.AddRow(BottomRow.Surface);
        Assert.False(editor.CanRedo);
        Assert.True(editor.CanUndo);

        var external = new ProfileLayoutsOptionsEditor(profiles);
        external.AddRow(BottomControlRow.Surface);
        Assert.False(editor.CanUndo);
        profiles.CreateProfile();
        Assert.False(external.CanUndo);
        external.Undo();
        Assert.Equal(1, external.RowCount(BottomControlRow.Surface));
    }

    [Fact]
    public void ElementCatalogCoversEveryBuiltInWithAnExplicitResponsiveDefault()
    {
        Assert.Equal(
            [
                BuiltInElementIds.FlexibleSpace,
                BuiltInElementIds.Separator,
                BuiltInElementIds.CustomLabel,
                BuiltInElementIds.LocationBreadcrumbs,
                BuiltInElementIds.StructureBreadcrumbs,
                BuiltInElementIds.OutlineDialect,
                BuiltInElementIds.ShowDocumentOutline,
                BuiltInElementIds.LocateInOutline,
                BuiltInElementIds.FileLabel,
                BuiltInElementIds.GitBranchLabel,
                BuiltInElementIds.GitRepositoryLabel,
                BuiltInElementIds.SolutionLabel,
                BuiltInElementIds.LocateInSolutionExplorer,
                BuiltInElementIds.DebugInformation,
                BuiltInElementIds.OpenDefaultEditor,
                BuiltInElementIds.OpenExternalEditor,
                BuiltInElementIds.OpenContainingFolder,
                BuiltInElementIds.OpenTerminal,
                BuiltInElementIds.CopyGitBranchName,
                BuiltInElementIds.CopyGitRepositoryPath,
                BuiltInElementIds.CopyGitRelativePath,
                BuiltInElementIds.OpenGitRepositoryFolder,
                BuiltInElementIds.OpenGitRepositoryTerminal,
                BuiltInElementIds.ShowGitWorktrees,
                BuiltInElementIds.Options,
            ],
            LayoutElementCatalog.All.Select(definition => definition.ElementId));
        Assert.Equal(
            [
                BuiltInElementIds.ShowDocumentOutline,
                BuiltInElementIds.LocateInOutline,
                BuiltInElementIds.LocateInSolutionExplorer,
                BuiltInElementIds.DebugInformation,
                BuiltInElementIds.OpenDefaultEditor,
                BuiltInElementIds.OpenExternalEditor,
                BuiltInElementIds.OpenContainingFolder,
                BuiltInElementIds.OpenTerminal,
                BuiltInElementIds.CopyGitBranchName,
                BuiltInElementIds.CopyGitRepositoryPath,
                BuiltInElementIds.CopyGitRelativePath,
                BuiltInElementIds.OpenGitRepositoryFolder,
                BuiltInElementIds.OpenGitRepositoryTerminal,
                BuiltInElementIds.ShowGitWorktrees,
                BuiltInElementIds.Options,
            ],
            LayoutElementCatalog.All.Where(definition => definition.IsIconButton).Select(definition => definition.ElementId));
        Assert.Equal(
            LayoutOverflowBehavior.KeepVisible,
            LayoutElementCatalog.GetDefaultOverflowBehavior(BuiltInElementIds.FlexibleSpace));
        Assert.Equal(
            LayoutOverflowBehavior.KeepVisible,
            LayoutElementCatalog.GetDefaultOverflowBehavior(BuiltInElementIds.LocationBreadcrumbs));
        Assert.Equal(
            LayoutOverflowBehavior.OverflowFirst,
            LayoutElementCatalog.GetDefaultOverflowBehavior(BuiltInElementIds.FileLabel));
        Assert.Equal(
            LayoutOverflowBehavior.Automatic,
            LayoutElementCatalog.GetDefaultOverflowBehavior("future-element"));
    }

    [Theory]
    [InlineData(BuiltInElementIds.GitRepositoryLabel)]
    [InlineData(BuiltInElementIds.SolutionLabel)]
    public async Task LabelRulesAreOptionalOrderedAndPortable(string id)
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        Assert.DoesNotContain(editor.Elements, element => element.ElementId == id);
        editor.AddElement(id, BottomRow, 0);
        Assert.False(Assert.Single(editor.Elements).IsIconButton);
        Assert.Null(Assert.IsType<ContextLabelSettings>(editor.SelectedElementSettings).Match("main"));

        var exact = new LabelStyleRule("main", System.Drawing.Color.Orange, "\U0001F512");
        var wildcard = new LabelStyleRule("feature/?*", System.Drawing.Color.FromArgb(22, 160, 90), "\u25C6");
        var fallback = LabelStyleRule.Default with { Icon = string.Empty };
        editor.UpdateSelectedElementSettings<ContextLabelSettings>(_ => new ContextLabelSettings([exact, wildcard, fallback]));

        Assert.Empty(dialog.ValidationErrors);
        var json = ConfigurationJsonSerializer.SerializePortable(dialog.Draft.Portable);
        var restored = ConfigurationJsonSerializer.DeserializePortable(json);
        var element = Assert.Single(restored.Profiles[0].Layouts.Bottom[0].Elements);
        var settings = Assert.IsType<ContextLabelSettings>(element.Settings);
        Assert.Equal(exact, settings.Match("MAIN"));
        Assert.Equal(wildcard, settings.Match("feature/editor/bar"));
        Assert.Equal(fallback, settings.Match("feature/"));
        Assert.Equal(fallback, settings.Match("domain"));
        Assert.Equal(fallback, settings.Match("Detached HEAD (abc12345)"));
    }

    [Fact]
    public void GlobalBranchRulesFillMissingSolutionFieldsInOrder()
    {
        var color = LabelStyleRule.Default with { Pattern = "feature/*", Accent = System.Drawing.Color.Green };
        var icon = LabelStyleRule.Default with { Pattern = "feature/special", Icon = "\u2605" };
        var fallback = new LabelStyleRule("*", System.Drawing.Color.Red, "!");
        var settings = new ContextLabelSettings([color, icon, fallback]);
        var mark = LabelStyleRule.Default with { Pattern = icon.Pattern, Icon = "+" };

        Assert.Equal(color with { Icon = icon.Icon }, settings.MatchBranch("FEATURE/special"));
        Assert.Equal(mark with { Accent = color.Accent }, settings.MatchBranch(icon.Pattern, mark));
        Assert.Equal(color, settings.Match(icon.Pattern));
    }

    [Fact]
    public void GlobalPreviewOnlyAttributesFieldsThatRulesSet()
    {
        var blank = new LabelStyleRule("feature/*", System.Drawing.Color.Transparent, null);
        var hidden = LabelStyleRule.Default with { Icon = string.Empty };
        var settings = new ContextLabelSettings([blank, hidden, hidden with { Icon = "\u2605" }]);
        var match = settings.ResolveBranch("FEATURE/search");

        Assert.Null(match.Accent);
        Assert.Equal(new BranchStyleSource(hidden, true), match.Icon);
        Assert.Equal(string.Empty, match.Style!.Icon);
        Assert.Equal(settings.MatchBranch("FEATURE/search"), match.Style);
    }

    [Fact]
    public void ShapeInheritsAccentWhileNoneBlocksTheGlobalIcon()
    {
        var fallback = new LabelStyleRule("feature/*", System.Drawing.Color.Blue, "\U0001F680");
        var settings = new ContextLabelSettings([fallback]);
        var shape = new LabelStyleRule("feature/topic", System.Drawing.Color.Empty, "\u25C6");
        Assert.Equal(shape with { Accent = fallback.Accent }, settings.MatchBranch(shape.Pattern, shape));
        var none = shape with { Icon = string.Empty };
        Assert.Equal(none with { Accent = fallback.Accent }, settings.MatchBranch(none.Pattern, none));
        var inherit = shape with { Icon = null };
        Assert.Equal(fallback with { Pattern = shape.Pattern }, settings.MatchBranch(inherit.Pattern, inherit));
    }

    [Fact]
    public async Task GlobalBranchRulesAreSharedAcrossLabelsAndProfiles()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var designer = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        designer.AddElement(BuiltInElementIds.GitBranchLabel, BottomRow, 0);
        var blue = LabelStyleRule.Default with { Pattern = "feature/*", Accent = System.Drawing.Color.Blue };
        Assert.Empty(dialog.GlobalBranchRules.Rules);
        Assert.IsType<NoLayoutElementSettings>(designer.SelectedElementSettings);
        dialog.GlobalBranchRules = new ContextLabelSettings([blue]);
        designer.AddElement(BuiltInElementIds.GitBranchLabel, BottomRow, 1);
        await dialog.ApplyAsync();

        var profile = context.Service.Current.Configuration.Portable.Profiles[0];
        var original = context.Service.Current.Configuration.Portable.GitBranch;
        Assert.Equal(blue, original.MatchBranch("feature/search"));
        var other = context.CreateService();
        await other.InitializeAsync();
        await other.UpdatePortableAsync(current => current with
        {
            Profiles = current.Profiles.Add(profile with { Id = "copy", Name = "Copy" }),
        });

        var green = blue with { Accent = System.Drawing.Color.Green };
        var styles = new ContextLabelSettings([green]);
        await context.Service.UpdatePortableAsync(current => current.WithBranchRules(original, styles));
        Assert.True(context.Changes.Last().RequiresRowRefresh());
        var saved = (await other.RefreshAsync()).Configuration.Portable;
        Assert.Equal(green, saved.GitBranch.MatchBranch("feature/search"));
        Assert.Equal(2, saved.GetProfile("copy").Layouts.Bottom[0].Elements.Length);
        Assert.All(saved.Profiles.SelectMany(item => item.Layouts.Bottom[0].Elements),
            element => Assert.IsType<NoLayoutElementSettings>(element.Settings));
        Assert.Same(saved, saved.WithBranchRules(original, styles));
        Assert.Throws<ConfigurationConflictException>(() => saved.WithBranchRules(original, ContextLabelSettings.Empty));
        Assert.Throws<ConfigurationConflictException>(() => ConfigurationDefaults.CreatePortable().WithBranchRules(original, styles));
    }

    [Fact]
    public async Task RemovingTheLastLabelKeepsGlobalRulesAndCancelDiscardsEdits()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var designer = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        designer.AddElement(BuiltInElementIds.GitBranchLabel, BottomRow, 0);
        var rule = LabelStyleRule.Default with { Pattern = "release/*", Icon = "\u2605" };
        dialog.GlobalBranchRules = new ContextLabelSettings([rule]);
        designer.RemoveSelectedElement();
        await dialog.ApplyAsync();
        Assert.Empty(context.Service.Current.Configuration.Portable.Profiles[0].Layouts.Bottom[0].Elements);
        dialog.GlobalBranchRules = ContextLabelSettings.Empty;
        dialog.Cancel();
        Assert.Equal(rule, Assert.Single(context.Service.Current.Configuration.Portable.GitBranch.Rules));
    }

    [Fact]
    public async Task InvalidGlobalBranchRulesPreventSavingEvenWithoutLabels()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var invalid = LabelStyleRule.Default with { Pattern = " ", Icon = "a\nb" };
        dialog.GlobalBranchRules = new ContextLabelSettings([invalid]);
        Assert.Equal(2, dialog.ValidationErrors.Length);
        Assert.True(dialog.NavigateToFirstError());
        Assert.Equal(OptionsSection.Designer, dialog.SelectedSection);
    }

    [Theory]
    [InlineData("navigation sql powershell", BuiltInElementIds.OutlineDialect, "Dropdown")]
    [InlineData("navigation document outline", BuiltInElementIds.ShowDocumentOutline, "Button")]
    [InlineData("navigation locate outline", BuiltInElementIds.LocateInOutline, "Button")]
    public async Task OutlineElementIsOptionalAndPersistsBeforeSettings(string search, string elementId, string kind)
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var tool = Assert.Single(Assert.Single(LayoutElementCatalog.GetToolboxGroups(search)));
        Assert.Equal(elementId, tool.ElementId);
        Assert.Equal(kind, tool.ToolboxKind);
        var outline = Assert.Single(editor.Elements, item => item.ElementId == BuiltInElementIds.ShowDocumentOutline);
        editor.RemoveElement(outline.InstanceId);
        Assert.DoesNotContain(editor.Elements, item => item.ElementId == tool.ElementId);
        Assert.Equal(BuiltInElementIds.Options, editor.Elements.Last().ElementId);
        editor.AddElement(tool, TopRow, editor.Elements.Length - 1);
        Assert.Equal(LayoutOverflowBehavior.Automatic, editor.SelectedElementOverflowBehavior);
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.OverflowFirst;
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        var row = service.Current.Configuration.Portable.Profiles.Single().Layouts.GetRow(TopRow);
        Assert.Equal(tool.ElementId, row.Elements[^2].ElementId);
        Assert.Equal(LayoutOverflowBehavior.OverflowFirst, row.Elements[^2].OverflowBehavior);
        Assert.Equal(BuiltInElementIds.Options, row.Elements[^1].ElementId);
    }

    [Fact]
    public async Task CustomLabelsPreviewAndSaveIndependentMessagesOnTheSameRow()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var tool = Assert.Single(Assert.Single(LayoutElementCatalog.GetToolboxGroups("layout text message")));
        Assert.Equal(BuiltInElementIds.CustomLabel, tool.ElementId);
        Assert.DoesNotContain(editor.Elements, item => item.ElementId == tool.ElementId);
        var first = editor.AddElement(tool, BottomRow, 0);
        Assert.Equal(tool.PreviewName, Assert.Single(editor.Elements).PreviewName);

        const string message = "Build_1 <test> & \"review\" \u2713";
        editor.UpdateSelectedElementSettings<CustomLabelElementSettings>(label => label with { Text = message });
        var copy = editor.DuplicateElement(first);
        Assert.NotEqual(first, copy);
        Assert.Equal(message, Assert.IsType<CustomLabelElementSettings>(editor.SelectedElementSettings).Text);
        editor.UpdateSelectedElementSettings<CustomLabelElementSettings>(label => label with { Text = "Read only" });
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.KeepVisible;
        Assert.Equal([message, "Read only"], editor.Elements.Select(item => item.PreviewName));
        Assert.True(editor.CanPlaceElement(tool.ElementId, BottomRow));
        await dialog.ApplyAsync();

        var service = context.CreateService();
        await service.InitializeAsync();
        var row = service.Current.Configuration.Portable.Profiles[0].Layouts.Bottom[0];
        Assert.Equal([first, copy], row.Elements.Select(item => item.InstanceId));
        Assert.Equal([message, "Read only"], row.Elements.Select(item => Assert.IsType<CustomLabelElementSettings>(item.Settings).Text));
        var layout = new RowLayout(row, service.Current.Configuration.Machine);
        var overflow = new bool[2];
        layout.Measure(80, [50, 50], 20, overflow);
        Assert.Equal([true, false], overflow);
    }

    [Theory]
    [InlineData("$(GitBranch)", true, false)]
    [InlineData("$(gitrepository): $(solutionname)", true, true)]
    [InlineData("$(SolutionName)", false, true)]
    [InlineData("$(FileName) %NAME% $(GitUnknown)", false, false)]
    public void CustomLabelOnlyObservesVariablesItUses(string text, bool git, bool solution)
    {
        var literal = new CustomLabelElementSettings(text);
        Assert.False(literal.UsesGit);
        Assert.False(literal.UsesSolution);
        Assert.Equal(text, literal.Preview());
        var template = literal with { ExpandVariables = true };
        Assert.Equal(git, template.UsesGit);
        Assert.Equal(solution, template.UsesSolution);
    }

    [Fact]
    public void CustomLabelRendersCurrentValuesInOnePassAndKeepsUnknownTokens()
    {
        var label = new CustomLabelElementSettings("$(gitrepository)@$(GitBranch): $(SolutionName)/$(FileName) $(unknown)", true);
        Assert.Equal("Repo@main: App/$(GitBranch).cs $(unknown)", label.Render("$(GitBranch).cs", "App", "Repo", "main"));
        Assert.Equal("Repo@dev: Tools/Code.cs $(unknown)", label.Render("Code.cs", "Tools", "Repo", "dev"));
        Assert.Empty(new CustomLabelElementSettings("$(GitBranch)$(SolutionName)", true).Render("Code.cs", null, null, null));
    }

    [Fact]
    public void CustomLabelExpandsOnlyNamedEnvironmentVariablesAndKeepsOneLine()
    {
        var name = "EDITORBAR_TEST_" + Guid.NewGuid().ToString("N");
        var token = "%" + name + "%";
        var label = new CustomLabelElementSettings("50% " + token + "$(FileName)", true);
        Assert.Equal("50% " + token + "SampleDocument.cs", label.Preview());
        try
        {
            Environment.SetEnvironmentVariable(name, "A\r\nB\tC\u2028D\u2029$(FileName)");
            Assert.Equal("50% A B C D $(FileName)SampleDocument.cs", label.Preview());
            Assert.Equal("50% A B C D $(FileName)" + token, label.Render(token, null, null, null));
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public async Task CustomLabelExpansionIsPerInstanceAndPersistsOnlyTheTemplate()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var id = editor.AddElement(BuiltInElementIds.CustomLabel, BottomRow, 0);
        const string text = "$(SolutionName) / $(FileName) @ $(GitBranch)";
        editor.UpdateSelectedElementSettings<CustomLabelElementSettings>(label => label with { Text = text });
        editor.DuplicateElement(id);
        editor.UpdateSelectedElementSettings<CustomLabelElementSettings>(label => label with { ExpandVariables = true });
        Assert.Equal([text, "SampleSolution / SampleDocument.cs @ feature/search"], editor.Elements.Select(item => item.PreviewName));
        editor.Undo();
        Assert.All(editor.Elements, item => Assert.Equal(text, item.PreviewName));
        editor.Redo();

        var json = ConfigurationJsonSerializer.SerializePortable(dialog.Draft.Portable);
        var restored = ConfigurationJsonSerializer.DeserializePortable(json);
        var elements = restored.Profiles[0].Layouts.Bottom[0].Elements;
        Assert.Equal(new CustomLabelElementSettings(text), elements[0].Settings);
        Assert.Equal(new CustomLabelElementSettings(text, true), elements[1].Settings);
        var document = StrictJson.Parse(json);
        var settings = (JObject)document["profiles"]![0]!["layouts"]!["bottom"]![0]!["elements"]![1]!["settings"]!;
        Assert.Equal(["expandVariables", "text"], settings.Properties().Select(property => property.Name).Order());
        Assert.Equal(text, (string?)settings["text"]);
        settings["expandVariables"] = "true";
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));

        settings.Remove("expandVariables");
        Assert.Throws<InvalidDataException>(() => ConfigurationJsonSerializer.DeserializePortable(document.ToString()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("first\nsecond")]
    [InlineData("first\u2028second")]
    public async Task CustomLabelRequiresOneLineOfText(string text)
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        editor.AddElement(BuiltInElementIds.CustomLabel, BottomRow, 0);
        editor.UpdateSelectedElementSettings<CustomLabelElementSettings>(label => label with { Text = text });
        Assert.EndsWith(".Settings.Text", Assert.Single(dialog.ValidationErrors).Path);
        Assert.False(dialog.CanApply);
        editor.Undo();
        Assert.Empty(dialog.ValidationErrors);
    }

    [Fact]
    public async Task DisabledAgentLabelsStayUnavailableAndRoundTripWithoutHidingGit()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        Assert.Empty(LayoutElementCatalog.GetToolboxGroups("agent"));
        Assert.Null(LayoutElementCatalog.Find(BuiltInElementIds.AgentStatus));
        Assert.False(editor.CanPlaceElement(BuiltInElementIds.AgentStatus, BottomRow));
        Assert.Throws<ArgumentException>(() => editor.AddElement(BuiltInElementIds.AgentStatus, BottomRow, 0));
        editor.AddElement(BuiltInElementIds.ShowGitWorktrees, BottomRow, 0);

        var document = StrictJson.Parse(ConfigurationJsonSerializer.SerializePortable(dialog.Draft.Portable));
        var elements = (JArray)document["profiles"]![0]!["layouts"]!["bottom"]![0]!["elements"]!;
        foreach (var id in new[] { "first", "second" })
        {
            elements.Add(new JObject
            {
                ["instanceId"] = id,
                ["elementId"] = BuiltInElementIds.AgentStatus,
                ["overflowBehavior"] = "Automatic",
                ["settings"] = new JObject { ["showText"] = id == "first" },
            });
        }

        var restored = ConfigurationJsonSerializer.DeserializePortable(document.ToString());
        var row = restored.Profiles[0].Layouts.Bottom[0];
        Assert.True(Assert.IsType<AgentStatusElementSettings>(row.Elements[1].Settings).ShowText);
        Assert.False(Assert.IsType<AgentStatusElementSettings>(row.Elements[2].Settings).ShowText);
        var visible = new RowLayout(row, ConfigurationDefaults.CreateMachine());
        Assert.Equal(BuiltInElementIds.ShowGitWorktrees, Assert.Single(visible.Items).Element.ElementId);
        var saved = StrictJson.Parse(ConfigurationJsonSerializer.SerializePortable(restored));
        Assert.True(JToken.DeepEquals(elements, saved["profiles"]![0]!["layouts"]!["bottom"]![0]!["elements"]));
    }

    [Fact]
    public async Task GitButtonsAreOptionalAndRoundTripInACustomRow()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        string[] actions =
        [
            BuiltInElementIds.CopyGitBranchName,
            BuiltInElementIds.CopyGitRepositoryPath,
            BuiltInElementIds.CopyGitRelativePath,
            BuiltInElementIds.OpenGitRepositoryFolder,
            BuiltInElementIds.OpenGitRepositoryTerminal,
            BuiltInElementIds.ShowGitWorktrees,
        ];
        Assert.DoesNotContain(editor.Elements, element => actions.Contains(element.ElementId));
        for (var index = 0; index < actions.Length; index++)
        {
            editor.AddElement(actions[index], BottomRow, index);
        }

        Assert.Empty(dialog.ValidationErrors);
        var json = ConfigurationJsonSerializer.SerializePortable(dialog.Draft.Portable);
        var restored = ConfigurationJsonSerializer.DeserializePortable(json);
        var buttons = restored.Profiles[0].Layouts.Bottom[0].Elements;
        Assert.Equal(actions, buttons.Select(button => button.ElementId));
        Assert.All(buttons, button => Assert.IsType<NoLayoutElementSettings>(button.Settings));
    }

    [Fact]
    public async Task AllFourPopulatedSurfacesCanBeDisplayedSimultaneously()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var identities = new Queue<string>(["bottom-location", "bottom-control-options", "right-file"]);
        var editor = new ProfileLayoutsOptionsEditor(profiles, identities.Dequeue);
        var before = profiles.SelectedProfile!;

        editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, BottomRow, 0);
        editor.AddElement(BuiltInElementIds.Options, BottomControlRow, 0);
        editor.AddElement(BuiltInElementIds.FileLabel, RightRow, 0);

        var after = profiles.SelectedProfile!;
        Assert.True(after.Layouts.Top[0].HasElements);
        Assert.True(after.Layouts.Bottom[0].HasElements);
        Assert.True(after.Layouts.BottomControl[0].HasElements);
        Assert.True(after.Layouts.Top[0].IsDisplayed);
        Assert.True(after.Layouts.Bottom[0].IsDisplayed);
        Assert.True(after.Layouts.BottomControl[0].IsDisplayed);
        Assert.True(after.Layouts.BottomControlRight[0].IsDisplayed);
        Assert.Equal(before.Appearance, after.Appearance);
        Assert.Equal(before.Layouts.Top[0], after.Layouts.Top[0]);
        Assert.IsType<LocationBreadcrumbElementSettings>(after.Layouts.Bottom[0].Elements.Single().Settings);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task DensityBelongsToOnePhysicalRow()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var appearance = profiles.SelectedProfile!.Appearance;

        editor.SetRowDensity(BottomRow, DisplayStyle.Compact);

        var layouts = profiles.SelectedProfile!.Layouts;
        Assert.Equal(DisplayStyle.Normal, layouts.Top[0].Density);
        Assert.Equal(DisplayStyle.Compact, layouts.Bottom[0].Density);
        Assert.Equal(DisplayStyle.Normal, layouts.BottomControl[0].Density);
        Assert.Equal(appearance, profiles.SelectedProfile.Appearance);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task MoveSwapAndClearKeepDensityWithThePhysicalRow()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "top-extra");
        var originalTop = profiles.SelectedProfile!.Layouts.Top[0];
        var selectedId = editor.SelectedElementInstanceId;
        editor.SetRowDensity(BottomRow, DisplayStyle.Compact);

        editor.MoveRowContents(TopRow, BottomRow);

        var moved = profiles.SelectedProfile!.Layouts;
        Assert.False(moved.Top[0].HasElements);
        Assert.Equal(originalTop.Elements, moved.Bottom[0].Elements);
        Assert.Equal(DisplayStyle.Normal, moved.Top[0].Density);
        Assert.Equal(DisplayStyle.Compact, moved.Bottom[0].Density);
        Assert.Equal(BottomRow, editor.SelectedRow);
        Assert.Equal(selectedId, editor.SelectedElementInstanceId);

        var extraId = editor.AddElement(
            BuiltInElementIds.Options,
            TopRow,
            0);
        editor.SwapRowContents(TopRow, BottomRow);

        var swapped = profiles.SelectedProfile!.Layouts;
        Assert.Equal(originalTop.Elements, swapped.Top[0].Elements);
        Assert.Equal(extraId, swapped.Bottom[0].Elements.Single().InstanceId);
        Assert.Equal(DisplayStyle.Normal, swapped.Top[0].Density);
        Assert.Equal(DisplayStyle.Compact, swapped.Bottom[0].Density);
        Assert.Equal(BottomRow, editor.SelectedRow);
        Assert.Equal(extraId, editor.SelectedElementInstanceId);

        editor.ClearRow(BottomRow);

        Assert.False(profiles.SelectedProfile.Layouts.Bottom[0].HasElements);
        Assert.Equal(DisplayStyle.Compact, profiles.SelectedProfile.Layouts.Bottom[0].Density);
        Assert.Null(editor.SelectedElementInstanceId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RemovedElementCanBeAddedBackAtANewPositionWithANewIdentity()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "replacement-instance");
        var removedType = editor.Elements[0].ElementId;

        editor.RemoveSelectedElement();

        Assert.Contains(editor.AvailableElements, definition => definition.ElementId == removedType);
        Assert.True(editor.TrySelectAvailableElement(removedType));
        var instanceId = editor.AddSelectedElement();

        var surface = profiles.SelectedProfile!.Layouts.Top[0];
        Assert.Equal("replacement-instance", instanceId);
        var added = surface.Elements.Single(element => element.InstanceId == instanceId);
        Assert.Equal(instanceId, added.InstanceId);
        Assert.Equal(removedType, added.ElementId);
        Assert.Equal(LayoutElementCatalog.GetDefaultOverflowBehavior(removedType), added.OverflowBehavior);
        Assert.Equal(BuiltInElementIds.Options, surface.Elements[^1].ElementId);
        Assert.Equal(instanceId, editor.SelectedElementInstanceId);
        Assert.DoesNotContain(editor.AvailableElements, definition => definition.ElementId == removedType);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ReorderingAcrossFlexibleSpacePreservesTheSelectedInstance()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var selectedId = editor.SelectedElementInstanceId;
        var secondId = editor.Elements[1].InstanceId;

        editor.MoveSelectedElementLater();

        Assert.Equal([secondId, selectedId], editor.Elements.Take(2).Select(element => element.InstanceId));
        Assert.True(editor.CanMoveSelectedElementEarlier);

        editor.MoveElement(selectedId!, TopRow, editor.Elements.Length);

        Assert.Equal(selectedId, editor.Elements[^2].InstanceId);
        Assert.Equal(BuiltInElementIds.Options, editor.Elements[^1].ElementId);
        Assert.Equal(selectedId, editor.SelectedElementInstanceId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task DragStyleMovePreservesIdentityAcrossSurfacesAndDisplaysTheTarget()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var moved = editor.Elements[0];

        editor.MoveElement(moved.InstanceId, BottomRow, 0);

        var layouts = profiles.SelectedProfile!.Layouts;
        Assert.DoesNotContain(layouts.Top[0].Elements, element => element.InstanceId == moved.InstanceId);
        Assert.Equal(moved.InstanceId, layouts.Bottom[0].Elements.Single().InstanceId);
        Assert.True(layouts.Bottom[0].IsDisplayed);
        Assert.Equal(BottomRow, editor.SelectedRow);
        Assert.Equal(moved.InstanceId, editor.SelectedElementInstanceId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task MovingABreadcrumbIntoAndOutOfTheStatusBarPreservesItsSettings()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var original = dialog.ProfilesEditor.SelectedProfile!.Layouts.Top[0].Elements;
        var location = original[0];
        var index = editor.GetDropInsertionIndex(StatusRow, 0, location.ElementId, location.InstanceId);

        Assert.True(editor.CanMoveElement(location.InstanceId, StatusRow, index));
        editor.MoveElement(location.InstanceId, StatusRow, index);
        Assert.Equal(location, Assert.Single(dialog.ProfilesEditor.SelectedProfile!.Layouts.StatusBar[0].Elements));
        Assert.Equal(StatusRow, editor.SelectedRow);

        editor.MoveElement(location.InstanceId, TopRow, 0);
        Assert.False(editor.IsRowDisplayed(StatusRow));
        Assert.Equal(original.ToArray(), dialog.ProfilesEditor.SelectedProfile!.Layouts.Top[0].Elements.ToArray());
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RemovingTheLastVisibleElementRemovesTheSurfaceFromEffectiveDisplay()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "only-bottom-element");
        var instanceId = editor.AddElement(
            BuiltInElementIds.OpenTerminal,
            BottomRow,
            0);

        Assert.True(profiles.SelectedProfile!.Layouts.Bottom[0].IsDisplayed);

        editor.RemoveElement(instanceId);

        Assert.False(profiles.SelectedProfile!.Layouts.Bottom[0].HasElements);
        Assert.False(profiles.SelectedProfile.Layouts.Bottom[0].IsDisplayed);
        Assert.Equal("Empty · hidden in editor", editor.GetRowStatus(BottomRow));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task RepeatedOptionsCanMoveWhileOneRemainsAtTheEnd()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var original = editor.Elements[^1].InstanceId;
        var copy = editor.DuplicateElement(original);
        Assert.Equal(0, editor.GetDropInsertionIndex(TopRow, 0, BuiltInElementIds.Options, copy));
        Assert.True(editor.CanMoveElement(copy, TopRow, 0));
        editor.MoveElement(copy, TopRow, 0);
        Assert.Equal(copy, editor.Elements[0].InstanceId);
        Assert.Equal(original, editor.Elements[^1].InstanceId);
        Assert.False(editor.CanRemoveElement(original));
        Assert.True(editor.CanRemoveElement(copy));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public void ToolboxGroupsCoverTheCatalogAndFilterAcrossWords()
    {
        var groups = LayoutElementCatalog.GetToolboxGroups("  ").ToArray();
        Assert.Equal(["LAYOUT", "NAVIGATION", "FILE ACTIONS", "GIT", "TOOLS"], groups.Select(group => group.First().ToolboxTitle));
        Assert.Equal([ToolboxCategory.FileActions, ToolboxCategory.Git], LayoutElementCatalog.GetToolboxGroups("open").Select(group => group.Key));
        var tools = groups.SelectMany(group => group).ToArray();
        Assert.Equal(LayoutElementCatalog.All.Select(item => item.ElementId).Order(), tools.Select(item => item.ElementId).Distinct().Order());
        Assert.Equal(LayoutElementCatalog.All.Where(item => item.ElementId != BuiltInElementIds.FileLabel).OrderBy(item => item.ElementId),
            tools.Where(item => item.ElementId != BuiltInElementIds.FileLabel).OrderBy(item => item.ElementId));
        Assert.Equal(BuiltInElementIds.Separator, Assert.Single(Assert.Single(LayoutElementCatalog.GetToolboxGroups("Layout DIVIDER"))).ElementId);
        Assert.Equal(BuiltInElementIds.OpenGitRepositoryTerminal, Assert.Single(Assert.Single(LayoutElementCatalog.GetToolboxGroups("terminal  Git"))).ElementId);
        Assert.Empty(LayoutElementCatalog.GetToolboxGroups("missing-tool"));
    }

    [Fact]
    public void ToolboxSearchDistinguishesLabelsButtonsAndDropdowns()
    {
        var labels = LayoutElementCatalog.GetToolboxGroups("label").SelectMany(group => group);
        Assert.Equal(
            [BuiltInElementIds.CustomLabel, BuiltInElementIds.FileLabel, BuiltInElementIds.FileLabel, BuiltInElementIds.FileLabel,
                BuiltInElementIds.SolutionLabel, BuiltInElementIds.GitBranchLabel,
                BuiltInElementIds.GitRepositoryLabel],
            labels.Select(item => item.ElementId));
        var dropdowns = Assert.Single(LayoutElementCatalog.GetToolboxGroups("dropdown"));
        Assert.Equal(
            [BuiltInElementIds.LocationBreadcrumbs, BuiltInElementIds.StructureBreadcrumbs, BuiltInElementIds.OutlineDialect],
            dropdowns.Select(item => item.ElementId));
        var breadcrumbs = Assert.Single(LayoutElementCatalog.GetToolboxGroups("breadcrumbs"));
        Assert.Equal([BuiltInElementIds.LocationBreadcrumbs, BuiltInElementIds.StructureBreadcrumbs], breadcrumbs.Select(item => item.ElementId));
        var commands = LayoutElementCatalog.GetToolboxGroups("button").SelectMany(group => group);
        Assert.Equal(LayoutElementCatalog.All.Where(item => item.IsIconButton).OrderBy(item => item.ElementId),
            commands.OrderBy(item => item.ElementId));
        var branch = Assert.Single(Assert.Single(LayoutElementCatalog.GetToolboxGroups("branch label")));
        Assert.Equal(BuiltInElementIds.GitBranchLabel, branch.ElementId);
        Assert.Equal("Button", Assert.Single(Assert.Single(LayoutElementCatalog.GetToolboxGroups("copy branch button"))).ToolboxKind);
    }

    [Theory]
    [InlineData("filename", "File name")]
    [InlineData("project relative path", "Relative path")]
    [InlineData("solution path", "Relative path")]
    [InlineData("copy full path", "Full path")]
    [InlineData("absolute path", "Full path")]
    public void FileLabelSearchFindsTheMatchingPreset(string search, string preset)
    {
        var match = Assert.Single(Assert.Single(LayoutElementCatalog.GetToolboxGroups(search)));
        Assert.Equal(BuiltInElementIds.FileLabel, match.ElementId);
        Assert.Equal(preset, match.DisplayName);
    }

    [Fact]
    public async Task FileLabelPresetsAddIndependentInstancesInOneUndoStepEach()
    {
        var presets = Assert.Single(LayoutElementCatalog.GetToolboxGroups("file label")).ToArray();
        Assert.Equal(["File name", "Relative path", "Full path"], presets.Select(item => item.DisplayName));
        Assert.Equal(presets, Assert.Single(LayoutElementCatalog.GetToolboxGroups("double click")).ToArray());
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var defaults = Assert.IsType<FileLabelElementSettings>(LayoutElementCatalog.CreateDefaultSettings(BuiltInElementIds.FileLabel));
        FileLabelDisplay[] displays = [FileLabelDisplay.FileName, FileLabelDisplay.RelativePathInSolution, FileLabelDisplay.AbsolutePath];
        for (var index = 0; index < presets.Length; index++)
        {
            var id = editor.AddElement(presets[index], BottomRow, index);
            Assert.Equal(id, editor.SelectedElementInstanceId);
            Assert.Equal(defaults with { Display = displays[index] }, editor.SelectedElementSettings);
            editor.Undo();
            Assert.Equal(index, editor.GetElements(BottomRow).Length);
            editor.Redo();
            Assert.Equal(id, editor.GetElements(BottomRow)[index].InstanceId);
        }

        Assert.Equal(["SampleDocument.cs", @"SampleProject\Views\SampleDocument.cs", @"C:\src\SampleProject\Views\SampleDocument.cs"],
            editor.GetElements(BottomRow).Select(item => item.PreviewName));
        var saved = await dialog.ApplyAsync();
        var elements = saved.Configuration.Portable.Profiles[0].Layouts.Bottom[0].Elements;
        Assert.Equal(3, elements.Select(item => item.InstanceId).Distinct().Count());
        Assert.All(elements, item => Assert.Equal(BuiltInElementIds.FileLabel, item.ElementId));
        Assert.Equal(displays, elements.Select(item => Assert.IsType<FileLabelElementSettings>(item.Settings).Display));
    }

    [Fact]
    public void FileLabelHelpReflectsOnlyAssignedGestures()
    {
        var settings = new FileLabelElementSettings(FileLabelDisplay.FileName, FileAction.CopyAbsolutePath, FileAction.OpenInTerminal);
        var help = settings.GetGestureHelp().Split(Environment.NewLine);
        Assert.Contains("Double-click", help[0]);
        Assert.Contains("Copy full path", help[0]);
        Assert.Contains("Ctrl + double-click", help[1]);
        Assert.Contains("Open in terminal", help[1]);
        Assert.Contains("Right-click", help[2]);

        var secondaryOnly = settings with { DoubleClickAction = FileAction.None };
        Assert.Equal(help[1..], secondaryOnly.GetGestureHelp().Split(Environment.NewLine));
        var menuOnly = secondaryOnly with { ControlDoubleClickAction = FileAction.None };
        Assert.Equal(help[2], menuOnly.GetGestureHelp());
    }

    [Fact]
    public async Task RepeatedFileLabelsKeepIndependentSettingsAndOverflowAfterSaving()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var first = editor.AddElement(BuiltInElementIds.FileLabel, BottomRow, 0);
        var copy = editor.DuplicateElement(first);
        editor.UpdateSelectedElementSettings<FileLabelElementSettings>(settings => settings with { Display = FileLabelDisplay.AbsolutePath });
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.KeepVisible;
        Assert.True(editor.CanPlaceElement(BuiltInElementIds.FileLabel, BottomRow));
        Assert.True(editor.CanCopyElement(first, BottomRow));
        Assert.NotEqual(first, copy);
        var saved = await dialog.ApplyAsync();
        var row = saved.Configuration.Portable.Profiles[0].Layouts.Bottom[0].Elements;
        Assert.Equal([first, copy], row.Select(item => item.InstanceId));
        Assert.Equal(FileLabelDisplay.FileName, Assert.IsType<FileLabelElementSettings>(row[0].Settings).Display);
        Assert.Equal(FileLabelDisplay.AbsolutePath, Assert.IsType<FileLabelElementSettings>(row[1].Settings).Display);
        Assert.Equal(LayoutOverflowBehavior.OverflowFirst, row[0].OverflowBehavior);
        Assert.Equal(LayoutOverflowBehavior.KeepVisible, row[1].OverflowBehavior);
    }

    [Fact]
    public async Task LabelsAndCommandsCanRepeatButTheAlignmentSplitAndNavigationTargetsAreUnique()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        foreach (var item in LayoutElementCatalog.All)
        {
            var first = editor.AddElement(item.ElementId, BottomRow, 0);
            if (item.ElementId is BuiltInElementIds.FlexibleSpace or BuiltInElementIds.LocationBreadcrumbs or BuiltInElementIds.StructureBreadcrumbs)
            {
                Assert.False(editor.CanCopyElement(first, BottomRow));
                Assert.Throws<InvalidOperationException>(() => editor.DuplicateElement(first));
                continue;
            }

            var copy = editor.DuplicateElement(first);
            Assert.NotEqual(first, copy);
            Assert.Equal(2, editor.Elements.Count(element => element.ElementId == item.ElementId));
        }

        Assert.Empty(dialog.ValidationErrors);
        await dialog.ApplyAsync();
    }

    [Fact]
    public async Task SeparatorsCanRepeatAndRetainIndependentIdentities()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var dialog = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(dialog.ProfilesEditor);
        var first = editor.AddElement(BuiltInElementIds.Separator, BottomRow, 0);
        Assert.True(editor.CanPlaceElement(BuiltInElementIds.Separator, BottomRow));
        Assert.Contains(editor.AvailableElements, item => item.ElementId == BuiltInElementIds.Separator);
        var second = editor.AddElement(BuiltInElementIds.Separator, BottomRow, 1);
        Assert.True(editor.CanCopyElement(first, BottomRow));
        var copy = editor.DuplicateElement(first);
        Assert.Equal([first, copy, second], editor.Elements.Select(item => item.InstanceId));
        Assert.Equal(3, new[] { first, second, copy }.Distinct().Count());
        Assert.False(editor.IsRowDisplayed(BottomRow));
        Assert.True(editor.SelectedElementIsStructural);
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.OverflowFirst;
        Assert.Equal(LayoutOverflowBehavior.KeepVisible, editor.SelectedElementOverflowBehavior);
        editor.MoveElement(copy, BottomControlRow, 0);
        Assert.True(editor.CanMoveElement(copy, BottomRow, 1));
        editor.MoveElement(copy, BottomRow, 1);
        editor.MoveElement(second, BottomRow, 0);
        editor.RemoveElement(first);
        Assert.Empty(dialog.ValidationErrors);
        var restored = ConfigurationJsonSerializer.DeserializePortable(ConfigurationJsonSerializer.SerializePortable(dialog.Draft.Portable));
        Assert.Equal([second, copy], restored.Profiles[0].Layouts.Bottom[0].Elements.Select(element => element.InstanceId));
    }

    [Fact]
    public async Task FlexibleSpaceIsStructuralAndDoesNotDisplayARowByItself()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "bottom-flexible-space");

        Assert.True(editor.CanPlaceElement(BuiltInElementIds.FlexibleSpace, BottomRow));
        var instanceId = editor.AddElement(BuiltInElementIds.FlexibleSpace, BottomRow, 0);
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.Automatic;

        var layout = profiles.SelectedProfile!.Layouts.Bottom[0];
        var element = Assert.Single(layout.Elements);
        Assert.Equal(instanceId, element.InstanceId);
        Assert.Equal(LayoutOverflowBehavior.KeepVisible, element.OverflowBehavior);
        Assert.True(layout.HasElements);
        Assert.False(layout.IsDisplayed);
        Assert.Equal("Only flexible space · hidden in editor", editor.GetRowStatus(BottomRow));
        Assert.True(editor.Elements.Single().IsStructural);
        Assert.False(editor.CanPlaceElement(BuiltInElementIds.FlexibleSpace, BottomRow));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task OverflowPolicyEditsOnlyTheSelectedElement()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var selectedId = editor.SelectedElementInstanceId;
        var untouched = editor.Elements[1];

        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.OverflowFirst;

        var selected = profiles.SelectedProfile!.Layouts.Top[0].Elements.Single(element => element.InstanceId == selectedId);
        var actualUntouched = profiles.SelectedProfile.Layouts.Top[0].Elements.Single(element => element.InstanceId == untouched.InstanceId);
        Assert.Equal(LayoutOverflowBehavior.OverflowFirst, selected.OverflowBehavior);
        Assert.Equal(untouched.OverflowBehavior, actualUntouched.OverflowBehavior);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ElementSettingsBelongToTheSelectedInstanceAndMoveWithIt()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "bottom-location");
        var topLocationBefore = LayoutElementTestData.Settings<LocationBreadcrumbElementSettings>(
            profiles.SelectedProfile!,
            BuiltInElementIds.LocationBreadcrumbs,
            EditorBarSurface.Top);

        var instanceId = editor.AddElement(
            BuiltInElementIds.LocationBreadcrumbs,
            BottomRow,
            0);
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(
            settings => settings with { ShowProjectFolders = false, ShowFileName = false });

        var bottomLocation = profiles.SelectedProfile!.Layouts.Bottom[0].Elements.Single();
        Assert.Equal(instanceId, bottomLocation.InstanceId);
        var bottomSettings = Assert.IsType<LocationBreadcrumbElementSettings>(bottomLocation.Settings);
        Assert.False(bottomSettings.ShowProjectFolders);
        Assert.False(bottomSettings.ShowFileName);
        Assert.Equal(
            topLocationBefore,
            LayoutElementTestData.Settings<LocationBreadcrumbElementSettings>(
                profiles.SelectedProfile,
                BuiltInElementIds.LocationBreadcrumbs,
                EditorBarSurface.Top));
        Assert.Throws<InvalidOperationException>(
            () => editor.UpdateSelectedElementSettings<FileLabelElementSettings>(settings => settings));

        editor.MoveElement(instanceId, BottomControlRow, 0);

        var moved = profiles.SelectedProfile.Layouts.BottomControl[0].Elements.Single();
        Assert.Equal(bottomSettings, moved.Settings);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task FileLabelContentChangesTheCanvasPreviewWithoutChangingElementIdentity()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "top-file-label");
        var fileLabelId = editor.AddElement(BuiltInElementIds.FileLabel, TopRow, 2);
        var fileLabel = editor.Elements.Single(element => element.InstanceId == fileLabelId);
        Assert.Equal(fileLabel.InstanceId, editor.SelectedElementInstanceId);

        var cases = new[]
        {
            (FileLabelDisplay.FileName, "SampleDocument.cs"),
            (FileLabelDisplay.RelativePathInProject, @"Views\SampleDocument.cs"),
            (FileLabelDisplay.RelativePathInSolution, @"SampleProject\Views\SampleDocument.cs"),
            (FileLabelDisplay.AbsolutePath, @"C:\src\SampleProject\Views\SampleDocument.cs"),
        };
        foreach (var (content, preview) in cases)
        {
            editor.UpdateSelectedElementSettings<FileLabelElementSettings>(settings => settings with { Display = content });
            var summary = editor.Elements.Single(element => element.InstanceId == fileLabel.InstanceId);
            Assert.Equal(preview, summary.PreviewName);
            Assert.Equal(fileLabel.InstanceId, summary.InstanceId);
        }

        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task UnavailableElementsStayEditableAndPreservedByStableIdentity()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        profiles.UpdateSelectedProfile(profile => profile with
        {
            Layouts = profile.Layouts with
            {
                BottomControl = [profile.Layouts.BottomControl[0] with
                {
                    Elements = profile.Layouts.BottomControl[0].Elements.Add(
                        new LayoutElement("future-instance", "future-element", LayoutOverflowBehavior.KeepVisible)),
                }],
            },
        });
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        editor.TrySelectRow(BottomControlRow);

        Assert.True(editor.TrySelectElement("future-instance"));
        Assert.False(editor.Elements.Single(element => element.InstanceId == "future-instance").IsAvailable);
        Assert.Contains("Unavailable", editor.SelectedElementDisplayName);

        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.Automatic;

        var preserved = profiles.SelectedProfile!.Layouts.BottomControl[0].Elements.Single(element => element.InstanceId == "future-instance");
        Assert.Equal("future-element", preserved.ElementId);
        Assert.Equal(LayoutOverflowBehavior.Automatic, preserved.OverflowBehavior);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task LayoutEditsApplyOnlyToTheCurrentlySelectedProfile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator, () => "second");
        var original = profiles.SelectedProfile!;
        profiles.CreateProfile();
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "second-bottom-location");

        editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, BottomRow, 0);

        var allProfiles = coordinator.Draft.Portable.Profiles;
        Assert.Equal(original.Layouts, allProfiles.Single(profile => profile.Id == original.Id).Layouts);
        Assert.True(allProfiles.Single(profile => profile.Id == "second").Layouts.Bottom[0].HasElements);
        Assert.Single(allProfiles.Single(profile => profile.Id == "second").Layouts.Bottom[0].Elements);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task NoOpLayoutOperationsDoNotInvalidateTheDraft()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var notifications = 0;
        coordinator.Changed += (_, _) => notifications++;

        editor.SetRowDensity(TopRow, editor.GetRowDensity(TopRow));
        editor.SelectedElementOverflowBehavior = editor.SelectedElementOverflowBehavior;
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(settings => settings);
        editor.MoveSelectedElementEarlier();

        Assert.Equal(0, notifications);
        Assert.False(coordinator.IsDirty);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task CopyingBetweenRowsCreatesANewInstanceWithTheSameSettings()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "bottom-location-copy");
        var source = editor.Elements.Single(element => element.ElementId == BuiltInElementIds.LocationBreadcrumbs);
        editor.TrySelectElement(source.InstanceId);
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(
            settings => settings with { ShowProjectFolders = false, ShowFileName = false });

        Assert.True(editor.CanCopyElement(source.InstanceId, BottomRow));
        Assert.False(editor.CanCopyElement(source.InstanceId, TopRow));
        var copyId = editor.CopyElement(source.InstanceId, BottomRow, 0);

        var layouts = profiles.SelectedProfile!.Layouts;
        var original = layouts.Top[0].Elements.Single(element => element.InstanceId == source.InstanceId);
        var copy = layouts.Bottom[0].Elements.Single();
        Assert.Equal("bottom-location-copy", copyId);
        Assert.NotEqual(original.InstanceId, copy.InstanceId);
        Assert.Equal(original.ElementId, copy.ElementId);
        Assert.Equal(original.OverflowBehavior, copy.OverflowBehavior);
        Assert.Equal(original.Settings, copy.Settings);
        Assert.Equal(BottomRow, editor.SelectedRow);
        Assert.Equal(copyId, editor.SelectedElementInstanceId);
        Assert.False(editor.CanCopyElement(source.InstanceId, BottomRow));
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task FirstFunctionalElementOnAnEmptyCanvasAlsoCreatesTheSafetyOptionsEntryPoint()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var identities = new Queue<string>(["bottom-location", "bottom-options"]);
        var editor = new ProfileLayoutsOptionsEditor(profiles, identities.Dequeue);
        editor.ClearRow(TopRow);

        var locationId = editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, BottomRow, 0);

        var layouts = profiles.SelectedProfile!.Layouts;
        Assert.False(layouts.Top[0].HasElements);
        Assert.Equal(
            [BuiltInElementIds.LocationBreadcrumbs, BuiltInElementIds.Options],
            layouts.Bottom[0].Elements.Select(element => element.ElementId));
        Assert.Equal(locationId, layouts.Bottom[0].Elements[0].InstanceId);
        Assert.Equal("bottom-options", layouts.Bottom[0].Elements[1].InstanceId);
        Assert.True(layouts.HasRequiredOptionsAccess);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task DropAtTheEndPreviewsTheGapBeforeTheOnlyTrailingOptionsButton()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(coordinator.ProfilesEditor);
        var row = editor.GetElements(TopRow);
        var draft = coordinator.Draft;

        var index = editor.GetDropInsertionIndex(TopRow, row.Length, BuiltInElementIds.FileLabel, null);

        Assert.Equal(row.Length - 1, index);
        Assert.Same(draft, coordinator.Draft);
        Assert.False(editor.CanMoveElement(row[^2].InstanceId, TopRow, index));
        var added = editor.AddElement(BuiltInElementIds.FileLabel, TopRow, index);
        Assert.Equal(added, editor.GetElements(TopRow)[index].InstanceId);
        Assert.Equal(row[^1].InstanceId, editor.GetElements(TopRow)[^1].InstanceId);
    }

    [Fact]
    public async Task DraggingTheOnlyOptionsButtonPreviewsDifferentGapsForMoveAndCopy()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(coordinator.ProfilesEditor);
        var options = editor.GetElements(TopRow)[^1];
        editor.AddElement(BuiltInElementIds.FileLabel, BottomRow, 0);

        var move = editor.GetDropInsertionIndex(BottomRow, 0, options.ElementId, options.InstanceId);
        var copy = editor.GetDropInsertionIndex(BottomRow, 0, options.ElementId, null);

        Assert.Equal(1, move);
        Assert.Equal(0, copy);
        editor.MoveElement(options.InstanceId, BottomRow, move);
        Assert.Equal(options.InstanceId, editor.GetElements(BottomRow)[move].InstanceId);
    }

    [Fact]
    public async Task DraggingTheLastTileCanUncoverAnotherTrailingOptionsButton()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(coordinator.ProfilesEditor);
        editor.AddElement(BuiltInElementIds.Options, BottomRow, 0);
        var label = editor.AddElement(BuiltInElementIds.FileLabel, BottomRow, 1);
        var end = editor.GetElements(TopRow).Length;

        var move = editor.GetDropInsertionIndex(TopRow, end, BuiltInElementIds.FileLabel, label);
        var copy = editor.GetDropInsertionIndex(TopRow, end, BuiltInElementIds.FileLabel, null);

        Assert.Equal(end, move);
        Assert.Equal(end - 1, copy);
        editor.MoveElement(label, TopRow, move);
        Assert.Equal(label, editor.GetElements(TopRow)[move].InstanceId);
    }

    [Fact]
    public async Task ReorderCommandsRespectTheLastTrailingOptionsTile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var editor = new ProfileLayoutsOptionsEditor(coordinator.ProfilesEditor);
        var row = editor.Elements;
        var options = row[^1];
        var neighbor = row[^2];
        var draft = coordinator.Draft;
        Assert.Equal(BuiltInElementIds.Options, options.ElementId);

        editor.TrySelectElement(options.InstanceId);
        Assert.False(editor.CanMoveSelectedElementEarlier);
        Assert.False(editor.CanMoveElement(options.InstanceId, TopRow, 0));
        editor.MoveSelectedElementEarlier();
        editor.TrySelectElement(neighbor.InstanceId);
        Assert.False(editor.CanMoveSelectedElementLater);
        Assert.False(editor.CanMoveElement(neighbor.InstanceId, TopRow, row.Length));
        editor.MoveSelectedElementLater();
        Assert.Same(draft, coordinator.Draft);
        Assert.False(coordinator.IsDirty);

        editor.AddElement(BuiltInElementIds.Options, BottomRow, 0);
        editor.TrySelectElement(TopRow, options.InstanceId);
        Assert.True(editor.CanMoveSelectedElementEarlier);
        editor.MoveSelectedElementEarlier();
        Assert.Equal(options.InstanceId, editor.Elements[^2].InstanceId);
        Assert.Equal(neighbor.InstanceId, editor.Elements[^1].InstanceId);
    }

    [Fact]
    public async Task TheLastOptionsEntryPointCannotBeRemovedWhileOtherFunctionalityRemains()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var options = editor.Elements.Single(element => element.ElementId == BuiltInElementIds.Options);

        Assert.False(editor.CanRemoveElement(options.InstanceId));
        Assert.Throws<InvalidOperationException>(() => editor.RemoveElement(options.InstanceId));

        editor.ClearRow(TopRow);

        Assert.False(profiles.SelectedProfile!.Layouts.HasFunctionalElements);
        Assert.True(profiles.SelectedProfile.Layouts.HasRequiredOptionsAccess);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ClearingTheSafetyRowMovesItsOptionsEntryPointToAnotherPopulatedRow()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "bottom-location");
        var safetyOptionsId = profiles.SelectedProfile!.Layouts.Top[0].Elements
            .Single(element => element.ElementId == BuiltInElementIds.Options)
            .InstanceId;
        editor.AddElement(BuiltInElementIds.LocationBreadcrumbs, BottomRow, 0);

        editor.ClearRow(TopRow);

        var layouts = profiles.SelectedProfile!.Layouts;
        Assert.Empty(layouts.Top[0].Elements);
        Assert.Equal(
            [BuiltInElementIds.LocationBreadcrumbs, BuiltInElementIds.Options],
            layouts.Bottom[0].Elements.Select(element => element.ElementId));
        Assert.Equal(safetyOptionsId, layouts.Bottom[0].Elements[^1].InstanceId);
        Assert.True(layouts.HasRequiredOptionsAccess);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ResetRowPreservesStackOrderAndRestoresOnlyTheChosenRowsSettings()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var original = profiles.SelectedProfile!.Layouts.Top[0];
        var second = editor.DuplicateRow(TopRow);
        var copy = profiles.SelectedProfile!.Layouts.GetRow(second);
        Assert.False(editor.CanResetRow(second));

        editor.SetRowDensity(second, DisplayStyle.Compact);
        editor.TrySelectElement(second, copy.Elements[0].InstanceId);
        editor.UpdateSelectedElementSettings<LocationBreadcrumbElementSettings>(settings => settings with { ShowProject = false });
        editor.SelectedElementOverflowBehavior = LayoutOverflowBehavior.OverflowFirst;
        editor.AddElement(BuiltInElementIds.FileLabel, second, 0);
        editor.ReorderRow(second, 0);
        Assert.True(editor.CanResetRow(second));

        editor.ResetRow(second);

        var rows = profiles.SelectedProfile!.Layouts.Top;
        Assert.Equal(2, rows.Length);
        Assert.Equal(second.Id, rows[0].Id);
        Assert.Equal(copy.Density, rows[0].Density);
        Assert.Equal(copy.Elements.ToArray(), rows[0].Elements.ToArray());
        Assert.Same(original, rows[1]);
        Assert.Equal(second, editor.SelectedRow);
        Assert.Equal(copy.Elements[0].InstanceId, editor.SelectedElementInstanceId);
        Assert.False(editor.CanResetRow(second));
        Assert.Empty(coordinator.ValidationErrors);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ResetRowDoesNotReuseIdentitiesMovedToAnotherBar()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        editor.MoveRowContents(TopRow, BottomRow);
        var moved = profiles.SelectedProfile!.Layouts.Bottom[0];
        var selection = editor.SelectedElementInstanceId;

        editor.ResetRow(TopRow);

        var layouts = profiles.SelectedProfile!.Layouts;
        Assert.Same(moved, layouts.Bottom[0]);
        Assert.Equal(moved.Elements.Select(e => e.ElementId), layouts.Top[0].Elements.Select(e => e.ElementId));
        var ids = layouts.AllElements.Select(e => e.InstanceId).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.Equal(BottomRow, editor.SelectedRow);
        Assert.Equal(selection, editor.SelectedElementInstanceId);
        Assert.False(editor.CanResetRow(TopRow));
        Assert.True(coordinator.CanApply);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ResetBottomRowRestoresEmptyNormalDefaultsWithoutChangingOtherBars()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        var original = profiles.SelectedProfile!.Layouts;
        foreach (var key in new[] { BottomRow, BottomControlRow })
        {
            Assert.False(editor.CanResetRow(key));
            editor.SetRowDensity(key, DisplayStyle.Compact);
            Assert.True(editor.CanResetRow(key));
            editor.AddElement(BuiltInElementIds.FileLabel, key, 0);

            editor.ResetRow(key);

            var result = profiles.SelectedProfile!.Layouts;
            Assert.Same(original.Top[0], result.Top[0]);
            Assert.Empty(result.GetRow(key).Elements);
            Assert.Equal(DisplayStyle.Normal, result.GetRow(key).Density);
            Assert.False(editor.CanResetRow(key));
            Assert.False(coordinator.IsDirty);
        }

        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ResetRowRetainsTheLastOptionsButtonWithoutEditingAnotherRow()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var editor = new ProfileLayoutsOptionsEditor(profiles);
        editor.MoveRowContents(TopRow, BottomRow);
        editor.AddElement(BuiltInElementIds.FileLabel, TopRow, 0);
        var before = profiles.SelectedProfile!.Layouts;

        editor.ResetRow(BottomRow);

        var after = profiles.SelectedProfile!.Layouts;
        Assert.Same(before.Top[0], after.Top[0]);
        Assert.Equal(before.Bottom[0].Elements[^1], Assert.Single(after.Bottom[0].Elements));
        Assert.True(after.HasRequiredOptionsAccess);
        Assert.False(editor.CanResetRow(BottomRow));
        Assert.Empty(coordinator.ValidationErrors);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task ResetRestoresOnlyTheSelectedProfilesRows()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator, () => "second");
        var firstBefore = profiles.SelectedProfile!;
        profiles.CreateProfile();
        var secondAppearance = profiles.SelectedProfile!.Appearance;
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => "second-file-label");
        editor.SetRowDensity(BottomRow, DisplayStyle.Compact);
        editor.AddElement(BuiltInElementIds.FileLabel, BottomRow, 0);

        editor.ResetToDefaults();

        var allProfiles = coordinator.Draft.Portable.Profiles;
        Assert.Equal(firstBefore, allProfiles.Single(profile => profile.Id == firstBefore.Id));
        var second = allProfiles.Single(profile => profile.Id == "second");
        var defaults = ConfigurationDefaults.CreatePortable().Profiles[0].Layouts;
        Assert.Equal(defaults.Top[0].Density, second.Layouts.Top[0].Density);
        Assert.Equal(defaults.Bottom[0].Density, second.Layouts.Bottom[0].Density);
        Assert.Equal(defaults.BottomControl[0].Density, second.Layouts.BottomControl[0].Density);
        Assert.Equal(defaults.Top[0].Elements.ToArray(), second.Layouts.Top[0].Elements.ToArray());
        Assert.Equal(defaults.Bottom[0].Elements.ToArray(), second.Layouts.Bottom[0].Elements.ToArray());
        Assert.Equal(defaults.BottomControl[0].Elements.ToArray(), second.Layouts.BottomControl[0].Elements.ToArray());
        Assert.Equal(secondAppearance, second.Appearance);
        Assert.Equal(TopRow, editor.SelectedRow);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task IdentityFailureLeavesTheLayoutAndSelectionsUntouched()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var existingId = profiles.SelectedProfile!.Layouts.Top[0].Elements[1].InstanceId;
        var editor = new ProfileLayoutsOptionsEditor(profiles, () => existingId);
        editor.RemoveSelectedElement();
        var before = profiles.SelectedProfile!.Layouts;
        var selectedBefore = editor.SelectedElementInstanceId;
        var availableBefore = editor.SelectedAvailableElementId;

        Assert.Throws<InvalidOperationException>(() => editor.AddSelectedElement());

        Assert.Equal(before, profiles.SelectedProfile!.Layouts);
        Assert.Equal(selectedBefore, editor.SelectedElementInstanceId);
        Assert.Equal(availableBefore, editor.SelectedAvailableElementId);
        Assert.Empty(context.Store.Writes);
    }

    [Fact]
    public async Task AddTransformsTheLatestSelectedProfile()
    {
        var context = await ServiceTestContext.CreateAsync();
        using var coordinator = new OptionsDialogCoordinator(context.Service, context.Reports.Enqueue);
        var profiles = new ProfilesOptionsSectionEditor(coordinator);
        var injected = false;
        var editor = new ProfileLayoutsOptionsEditor(
            profiles,
            () =>
            {
                if (!injected)
                {
                    injected = true;
                    profiles.UpdateSelectedProfile(profile => profile with { Name = "Edited concurrently" });
                }

                return "new-instance";
            });
        editor.RemoveSelectedElement();

        editor.AddSelectedElement();

        Assert.Equal("Edited concurrently", profiles.SelectedProfile!.Name);
        Assert.Contains(profiles.SelectedProfile.Layouts.Top[0].Elements, element => element.InstanceId == "new-instance");
        Assert.Empty(context.Store.Writes);
    }
}
