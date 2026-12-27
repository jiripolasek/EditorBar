// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class XmlOutlineTests
{
    [Fact]
    public void SearchMatchesQualifiedTagsAndNamesWithoutDuplicateRows()
    {
        var root = Parse("""<Grid><local:Button x:Name="Save"/><Button Name="Button2"/></Grid>""");
        var result = OutlineSearch.Run(root, "butt?n", default);
        Assert.Equal(new[] { "Save", "Button2" }, result.Matches.Select(path => path.Last().Name));
        Assert.Equal("Save", Assert.Single(OutlineSearch.Run(root, "local:button", default).Matches).Last().Name);
        Assert.Equal("Save", Assert.Single(OutlineSearch.Run(root, "save", default).Matches).Last().Name);
    }

    [Fact]
    public void XamlNamesAndQualifiedTagsKeepTheirSourceOffsets()
    {
        const string text = """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Views.Main">
              <Grid>
                <local:Card ToolTip="3 > 2" x:Name = 'Save'/>
                <Style x:Key="ButtonStyle" TargetType="Button" />
              </Grid>
            </Window>
            """;
        var root = Parse(text);
        var window = Assert.Single(root.Children);
        var grid = Assert.Single(window.Children);
        var card = grid.Children[0];
        Assert.Equal(OutlineKind.Element, card.Kind);
        Assert.Equal("Views.Main", window.Name);
        Assert.Equal("Grid", grid.Name);
        Assert.Equal("Save", card.Name);
        Assert.Equal(" <local:Card>", card.Signature);
        Assert.Equal("ButtonStyle", grid.Children[1].Name);
        Assert.Equal("Save", text.Substring(card.NameSpan.Start, card.NameSpan.Length));
        Assert.Same(card, root.Find(card.NameSpan));
        Assert.Equal(new[] { window, grid, card }, root.PathAt(text.IndexOf('3')));
        Assert.Same(grid, root.PathAt(text.IndexOf("</Grid>", StringComparison.Ordinal) + 2).Last());
        Assert.Equal("""<local:Card ToolTip="3 > 2" x:Name = 'Save'/>""", Definition(text, card));
        Assert.Equal(text, Definition(text, window));
        Assert.DoesNotContain(card, root.PathAt(card.FullSpan.End));
    }

    [Fact]
    public void LocateUsesTheOpeningTagForRepeatedElementsWithDifferentDisplayNames()
    {
        const string text = "<Project><ItemGroup Label='Dependencies'><Compile Include='A.cs'/><Compile Include='B.cs'/></ItemGroup></Project>";
        var root = Parse(text);
        int group = text.IndexOf("<ItemGroup", StringComparison.Ordinal);
        int second = text.LastIndexOf("<Compile", StringComparison.Ordinal);
        Assert.Equal("Project", root.FindDeclaration(new(0, 1))?.Name);
        Assert.Equal("Dependencies", root.FindDeclaration(new(group, 1))?.Name);
        Assert.Equal("B.cs", root.FindDeclaration(new(second, 1))?.Name);
        Assert.Null(root.FindDeclaration(new(text.IndexOf("</ItemGroup", StringComparison.Ordinal), 1)));
    }

    [Fact]
    public void MSBuildPrefersTargetAndItemIdentityOverLabels()
    {
        const string text = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup Label="Dependencies">
                <PackageReference Include="Example.Tools" Version="1.0" />
                <Compile Update="Main.cs" />
              </ItemGroup>
              <Target Label="Build tools" Name="Pack">
                <Message Text="Build" />
              </Target>
              <Import Project="Extra.targets" />
            </Project>
            """;
        var project = Assert.Single(Parse(text).Children);
        Assert.Equal("Project", project.Name);
        Assert.Equal(new[] { "Dependencies", "Pack", "Extra.targets" }, project.Children.Select(node => node.Name));
        Assert.Equal(new[] { "Example.Tools", "Main.cs" }, project.Children[0].Children.Select(node => node.Name));
        Assert.Equal(" <Target>", project.Children[1].Signature);
        Assert.Equal("Message", Assert.Single(project.Children[1].Children).Name);
    }

    [Fact]
    public void XamlAnonymousResourcesUseTheirIdentifyingAttributes()
    {
        const string text = """
            <ResourceDictionary>
              <ResourceDictionary Source="Themes/Light.xaml" />
              <ui:Style TargetType="Button"><Setter Property="Width" Value="24" /></ui:Style>
              <Style TargetType="Button" x:Key="Submit" />
              <ControlTemplate TargetType="{x:Type local:Card}" />
              <DataTemplate DataType="model:Route" />
              <HierarchicalDataTemplate x:DataType="model:Folder" />
              <Other Source="ignored" Property="ignored" TargetType="ignored" />
            </ResourceDictionary>
            """;
        var root = Parse(text);
        var dictionary = Assert.Single(root.Children);
        Assert.Equal(
            new[] { "Themes/Light.xaml", "Button", "Submit", "{x:Type local:Card}", "model:Route", "model:Folder", "Other" },
            dictionary.Children.Select(n => n.Name));
        var setter = Assert.Single(dictionary.Children[1].Children);
        Assert.Equal("Width", setter.Name);
        Assert.Equal(" <Setter>", setter.Signature);
        Assert.Equal("Width", text.Substring(setter.NameSpan.Start, setter.NameSpan.Length));
        Assert.Equal("""<Setter Property="Width" Value="24" />""", Definition(text, setter));
        Assert.Equal(2, OutlineSearch.Run(root, "button", default).Matches.Count);
        Assert.Equal("Submit", OutlineSymbolText.Name(dictionary.Children[2], text.Substring));
        Assert.Empty(OutlineSearch.Run(root, "ignored", default).Matches);
    }

    [Fact]
    public void MSBuildGroupsAndItemsExposeConditionsAndOperationsWithoutChangingNames()
    {
        const string text = """
            <Project>
              <PropertyGroup Condition="'$(Configuration)' == 'Debug'" />
              <PropertyGroup Condition="'$(Configuration)' == 'Release'" Label="Production" />
              <ItemGroup Condition="'$(OS)' == 'Windows_NT'">
                <PackageReference Version="1.2.3" Include="Tools" />
                <Compile Update="Map.cs" />
                <Compile Remove="Map.cs" />
              </ItemGroup>
              <Choose><When Condition="'$(Platform)' == 'x64'" /></Choose>
              <UsingTask AssemblyFile="Tools.dll" TaskName="Pack" />
            </Project>
            """;
        var root = Parse(text);
        var items = root.Children[0].Children;
        Assert.Equal("PropertyGroup", items[0].Name);
        Assert.Equal("Production", items[1].Name);
        Assert.Same(items[0], Find("debug"));
        Assert.Same(items[1], Find("release"));
        Assert.Same(items[2], Find("Windows_NT"));
        Assert.Equal("When", Find("x64").Name);
        Assert.Equal("Tools", Find("PackageReference").Name);
        Assert.Equal("Tools", Find("1.2.3").Name);
        Assert.Same(items[2].Children[1], Find("Update"));
        Assert.Same(items[2].Children[2], Find("Remove"));
        Assert.Equal("Pack", Find("Tools.dll").Name);
        Assert.Equal("Pack", text.Substring(items[4].NameSpan.Start, items[4].NameSpan.Length));
        Assert.Equal("Project > PropertyGroup", OutlineSymbolText.FullName(OutlineFormat.Xml, root, items[0], text.Substring));

        OutlineNode Find(string query) => Assert.Single(OutlineSearch.Run(root, query, default).Matches).Last();
    }

    [Fact]
    public void SkipsDeclarationsEntitiesInstructionsCommentsAndCData()
    {
        const string text = """
            <?xml version="1.0"?>
            <!DOCTYPE doc SYSTEM "external.dtd" [
              <!-- ]> <ignored /> -->
              <!ENTITY injection "<fake/>">
              <!ENTITY unused SYSTEM "external.xml">
            ]>
            <doc>
              <?process <ignore/> ?>
              <!-- <item /> -->
              <![CDATA[<fake/> &injection;]]>
              &injection;
              <real id="&injection;" />
            </doc>
            """;
        var document = Assert.Single(Parse(text).Children);
        Assert.Equal("doc", document.Name);
        var child = Assert.Single(document.Children);
        Assert.Equal("&injection;", child.Name);
        Assert.Equal(" <real>", child.Signature);
    }

    [Fact]
    public void IncompleteEditsRetainCompletedSiblingsAndAvoidCopyingPartialDefinitions()
    {
        const string text = "<root><panel><open></panel><broken Name='pending<done/><next";
        var root = Parse(text);
        var document = Assert.Single(root.Children);
        Assert.Equal(new[] { "panel", "broken", "done", "next" }, document.Children.Select(node => node.Name));
        var open = Assert.Single(document.Children[0].Children);
        Assert.Equal(text.IndexOf("</panel>", StringComparison.Ordinal), open.FullSpan.End);
        Assert.Null(Definition(text, open));
        Assert.Null(Definition(text, document.Children[1]));
        Assert.Equal("<done/>", Definition(text, document.Children[2]));
        Assert.Null(Definition(text, document));
        Assert.Same(document.Children[3], root.PathAt(text.Length).Last());
    }

    [Fact]
    public void PreservesFullNamesWhenDisplayIsBounded()
    {
        string id = new string('a', 159) + "\U0001F332" + "end";
        string text = "<entry xml:id=' " + id + " '/>";
        var node = Assert.Single(Parse(text).Children);
        Assert.True(node.IsNameTruncated);
        Assert.Equal(new string('a', 159), node.Name);
        Assert.Equal(id, OutlineSymbolText.Name(node, text.Substring));
        Assert.Equal(text, Definition(text, node));
    }

    [Fact]
    public void BoundsNestingAndResumesAtLaterSiblings()
    {
        int depth = OutlineProtocol.MaxDepth + 1000;
        var text = "<doc>" + string.Concat(Enumerable.Repeat("<a>", depth)) +
                   string.Concat(Enumerable.Repeat("</a>", depth)) + "<last/></doc>";
        var root = Parse(text);
        var doc = Assert.Single(root.Children);
        Assert.True(root.IsTruncated);
        Assert.True(doc.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxDepth, root.PathAt(text.IndexOf("</a>", StringComparison.Ordinal)).Count());
        Assert.Equal("<last/>", Definition(text, doc.Children[1]));
        Assert.Null(Definition(text, doc));
    }

    [Fact]
    public void BoundsTotalNodesAndHonorsCancellation()
    {
        string text = "<doc>" + string.Concat(Enumerable.Repeat("<a/>", OutlineParser.MaxNodes)) + "</doc>";
        var root = Parse(text);
        var doc = Assert.Single(root.Children);
        Assert.Equal(OutlineParser.MaxNodes - 1, doc.Children.Count);
        Assert.True(root.IsTruncated);
        Assert.True(doc.IsTruncated);
        Assert.False(doc.Children[0].IsTruncated);
        Assert.Throws<OperationCanceledException>(() => XmlOutlineParser.Parse(text, root, new CancellationToken(true)));
    }

    [Theory]
    [InlineData("Trail", "Name", "LastSummit")]
    [InlineData("Compile", "Include", "Views\\SummitMap.cs")]
    public void LocatesPastTheNodeLimitByCaretOrOpeningTag(string tag, string attribute, string label)
    {
        string row = $"<{tag} {attribute}='{label}' />";
        string text = "<root><group>" + string.Concat(Enumerable.Repeat(row, OutlineParser.MaxNodes + 1))
            + "<next/></group></root>";
        int start = text.LastIndexOf(row, StringComparison.Ordinal);
        int caret = text.LastIndexOf(label, StringComparison.Ordinal);
        var original = Parse(text);
        var index = new XmlBreadcrumbIndex(text, default);
        Assert.True(original.IsTruncated);
        Assert.Empty(original.PathAt(caret));
        Assert.Null(original.FindDeclaration(new(start, row.Length)));

        foreach (var opening in new AnchorPointTextSpan?[] { null, new(start, row.Length) })
        {
            var page = XmlOutlineParser.Locate(index, opening.HasValue ? 0 : caret, opening, text.Substring, default);
            Assert.True(page.HasValue);
            var (root, target) = page.Value;
            Assert.True(root.IsTruncated);
            Assert.Equal(label, target.Name);
            Assert.Equal(caret, target.NameSpan.Start);
            Assert.Equal(start, target.FullSpan.Start);
            Assert.Equal(row, Definition(text, target));
            Assert.Equal("root > group > " + label, OutlineSymbolText.FullName(OutlineFormat.Xml, root, target, text.Substring));
            Assert.Same(target, root.PathAt(caret).Last());
            Assert.Same(target, root.FindDeclaration(new(start, row.Length)));
            var neighbors = root.PathAt(caret).ElementAt(1).Children;
            Assert.InRange(neighbors.Count, 3, 20);
            Assert.Equal("next", neighbors.Last().Name);
        }

        Assert.Empty(original.PathAt(caret));
        Assert.Null(XmlOutlineParser.Locate(index, caret, new(start, 1), text.Substring, default));
        Assert.Throws<OperationCanceledException>(() =>
            XmlOutlineParser.Locate(index, caret, null, text.Substring, new CancellationToken(true)));
    }

    [Fact]
    public void LocatesBeyondTheDepthLimitOnOnePageAndKeepsTheEntireName()
    {
        const string button = "<Button x:Name='SummitBeacon' />";
        int depth = OutlineProtocol.MaxDepth + 32;
        var text = "<Page xmlns:x='urn:x'>" + string.Concat(Enumerable.Repeat("<Grid>", depth)) + button
            + string.Concat(Enumerable.Repeat("</Grid>", depth)) + "</Page>";
        int caret = text.IndexOf("SummitBeacon", StringComparison.Ordinal);
        var original = Parse(text);
        Assert.True(original.PathAt(caret).Last().IsTruncated);
        var index = new XmlBreadcrumbIndex(text, default);
        var result = XmlOutlineParser.Locate(index, caret, null, text.Substring, default);
        Assert.True(result.HasValue);
        var (page, target) = result.Value;
        Assert.Equal(OutlineSearch.MaxTreeDepth, page.PathAt(caret).Count());
        Assert.Same(target, page.PathAt(caret).Last());
        Assert.Equal("SummitBeacon", target.Name);
        Assert.Equal(" <Button>", target.Signature);
        Assert.Equal(button, Definition(text, target));
        Assert.Equal("Page > " + string.Concat(Enumerable.Repeat("Grid > ", depth)) + "SummitBeacon",
            OutlineSymbolText.FullName(OutlineFormat.Xml, page, target, text.Substring));
    }

    private static OutlineNode Parse(string text) => OutlineParser.Parse(OutlineFormat.Xml, text);

    private static string? Definition(string text, OutlineNode node) =>
        OutlineSymbolText.Definition(node, i => text[i]) is { } span ? text.Substring(span.Start, span.Length) : null;
}
