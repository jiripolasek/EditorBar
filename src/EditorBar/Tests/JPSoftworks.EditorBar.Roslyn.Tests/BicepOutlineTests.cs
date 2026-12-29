// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class BicepOutlineTests
{
    [Fact]
    public void GroupsDecoratedResourcesAndChildrenAndPreservesDefinitionSpans()
    {
        const string text = """
            @description('Storage account')
            @metadata({ description: 'Owner' })
            param account string

            resource store 'Microsoft.Storage/storageAccounts@2023-05-01' = {
              name: account
              properties: {
                'access-tier': 'Hot'
              }
              resource service 'blobServices' = {
                name: 'default'
              }
            }
            output endpoint string = store.properties.primaryEndpoints.blob
            """;
        var root = Parse(text);
        Assert.Equal(new[] { "account", "store", "endpoint" }, root.Children.Select(n => n.Name));
        var param = root.Children[0];
        Assert.Equal(0, param.DefinitionSpan.Start);
        var store = root.Children[1];
        Assert.Equal(new[] { "name", "properties", "service" }, store.Children.Select(n => n.Name));
        var key = Assert.Single(store.Children[1].Children);
        Assert.Equal("access-tier", text.Substring(key.NameSpan.Start, key.NameSpan.Length));
        var service = store.Children[2];
        Assert.Same(service, root.Find(service.NameSpan));
        Assert.Equal(new[] { "store", "service", "name" },
            root.PathAt(text.IndexOf("default", StringComparison.Ordinal)).Select(n => n.Name));
        Assert.False(root.IsTruncated);
    }

    [Fact]
    public void SkipsStringsAndCommentsAndRecognizesModulesParametersAndTypes()
    {
        const string text = """
            // type Skip = {}
            /* output skip string = 'test' */
            var multi = '''
            resource fake 'z' = {}
            '''
            type Options = { level: int }
            func add(x int, y int) int => x + y
            module item 'shared.bicep' = {
              name: '${format('name-{0}', 1)}'
              params: { count: 3 }
            }
            """;
        var root = Parse(text);
        Assert.Equal(new[] { "multi", "Options", "add", "item" }, root.Children.Select(n => n.Name));
        Assert.Equal("level", Assert.Single(root.Children[1].Children).Name);
        Assert.Equal(OutlineKind.Function, root.Children[2].Kind);
        Assert.Equal("count", root.PathAt(text.IndexOf("3 }", StringComparison.Ordinal)).Last().Name);
        Assert.Equal(OutlineFormat.Bicep, OutlineParser.GetFormat("main.BICEP"));
        Assert.Equal(OutlineFormat.Bicep, OutlineParser.GetFormat("local.bicepparam"));
        Assert.Equal("location", Assert.Single(Parse("using './main.bicep'\nparam location = 'eastus'").Children).Name);
    }

    [Fact]
    public void BoundsNestingAndNodeCountAndKeepsIncompleteBlocksNavigable()
    {
        var open = Parse("var config = {\n  name: 'demo'");
        Assert.Equal("name", open.PathAt(open.FullSpan.End).Last().Name);
        Assert.Null(OutlineSymbolText.Definition(open.Children[0], _ => ' '));
        Assert.True(Parse("var obj = " + new string('{', OutlineProtocol.MaxDepth + 1)).IsTruncated);
        var wide = Parse(string.Concat(Enumerable.Repeat("param label string\n", OutlineParser.MaxNodes + 1)));
        Assert.True(wide.IsTruncated);
        Assert.Equal(OutlineParser.MaxNodes, wide.Children.Count);
        Assert.Throws<OperationCanceledException>(() => OutlineParser.Parse(OutlineFormat.Bicep, "param a int", new CancellationToken(true)));
    }

    private static OutlineNode Parse(string source) => OutlineParser.Parse(OutlineFormat.Bicep, source);
}
