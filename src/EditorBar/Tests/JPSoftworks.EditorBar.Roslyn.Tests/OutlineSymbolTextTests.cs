// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class OutlineSymbolTextTests
{
    [Fact]
    public void FullNameStopsAtTheClickedArrayOrProperty()
    {
        const string text = """{"routes":[{"distance":1},{"distance":2}]}""";
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        var path = root.PathAt(text.IndexOf('2')).ToArray();

        Assert.Equal("$.routes", FullName(path[0]));
        Assert.Equal("$.routes[1]", FullName(path[1]));
        Assert.Equal("$.routes[1].distance", FullName(path[2]));
        Assert.Equal("""{"distance":2}""", Definition(text, path[1]));
        Assert.Equal("\"distance\":2", Definition(text, path[2]));
        var stale = OutlineParser.Parse(OutlineFormat.Json, text).Children[0];
        Assert.Null(FullName(stale));

        string? FullName(OutlineNode node) => OutlineSymbolText.FullName(OutlineFormat.Json, root, node, text.Substring);
    }

    [Fact]
    public void JsonQuotesAmbiguousKeysAndPreservesEscapes()
    {
        const string text = """[{"a.b":{"":{"[0]":{"x\"y":{"\u0061":42}}}}}]""";
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        var target = root.PathAt(text.IndexOf('4')).Last();

        Assert.Equal("""$[0]["a.b"][""]["[0]"]["x\"y"].a""",
            OutlineSymbolText.FullName(OutlineFormat.Json, root, target, text.Substring));
        Assert.Equal("\"\\u0061\":42", Definition(text, target));
    }

    [Fact]
    public void MarkdownCopiesNestedHeadingsAndBodyWithoutTheNextSection()
    {
        const string text = "Guide\r\n=====\r\n\r\n## Setup\r\n\r\nTry this.\r\n### More\r\nExtra.\r\n\r\n## Done\r\n";
        var root = OutlineParser.Parse(OutlineFormat.Markdown, text);
        var setup = root.PathAt(text.IndexOf("Extra", StringComparison.Ordinal)).Skip(1).First();

        Assert.Equal("Guide > Setup", OutlineSymbolText.FullName(OutlineFormat.Markdown, root, setup, text.Substring));
        Assert.Equal("## Setup\r\n\r\nTry this.\r\n### More\r\nExtra.", Definition(text, setup));
    }

    [Fact]
    public void TomlIncludesMultilineValuesAndExcludesTheNextProperty()
    {
        const string text = "[server.database]\nhost = [\n  'one',\n  'two'\n]\nport = 70\n";
        var root = OutlineParser.Parse(OutlineFormat.Toml, text);
        var target = root.PathAt(text.IndexOf("two", StringComparison.Ordinal)).Last();

        Assert.Equal("server.database.host", OutlineSymbolText.FullName(OutlineFormat.Toml, root, target, text.Substring));
        Assert.Equal("host = [\n  'one',\n  'two'\n]", Definition(text, target));
    }

    [Theory]
    [InlineData("[next]\ny = 3", false)]
    [InlineData("hidden = 1\n[next]\ny = 3", true)]
    public void SectionAtLimitNeverIncludesTheNextSection(string suffix, bool truncated)
    {
        const string section = "[last]\nx = [\n1,\n2\n]";
        string prefix = string.Concat(Enumerable.Repeat("x = 0\n", OutlineParser.MaxNodes - 2));
        string text = prefix + section + "\n" + suffix;
        var root = OutlineParser.Parse(OutlineFormat.Toml, text);
        var last = root.Children.Last();

        Assert.True(root.IsTruncated);
        Assert.Equal(truncated, last.IsTruncated);
        Assert.Empty(root.PathAt(text.IndexOf("[next]", StringComparison.Ordinal)));
        Assert.Equal("x = [\n1,\n2\n]", Definition(text, Assert.Single(last.Children)));
        if (!truncated)
        {
            Assert.Equal(section, Definition(text, last));
        }
    }

    [Fact]
    public void PartialBranchesDoNotExposePartialDefinitions()
    {
        string text = """{"data":[""" + string.Join(",", Enumerable.Repeat(1, OutlineParser.MaxNodes + 1)) + "]}";
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        var branch = Assert.Single(root.Children);
        Assert.True(branch.IsTruncated);
        Assert.Null(OutlineSymbolText.Definition(branch, i => text[i]));
        Assert.Equal("$.data", OutlineSymbolText.FullName(OutlineFormat.Json, root, branch, text.Substring));
        Assert.Equal("1", Definition(text, branch.Children[0]));
    }

#if NET48
    [Theory]
    [InlineData("TransactSql", "CREATE TABLE [guide].[Route] ([Id] int, [Title] nvarchar(10));", "nvarchar", "[guide].[Route].[Title]", "[Title] nvarchar(10)")]
    [InlineData("Yaml", "services:\n  - image: atlas\n  - image: river\n", "river", "services[1].image", "image: river")]
    [InlineData("Python", "class Atlas:\n    @staticmethod\n    def load():\n        pass\n", "pass", "Atlas.load", "@staticmethod\n    def load():\n        pass")]
    [InlineData("TypeScript", "class Atlas { load() { return 1; } }", "return", "Atlas.load", "load() { return 1; }")]
    [InlineData("PowerShell", "function Get-Route { function Get-Km { 12 } }", "12", "Get-Route.Get-Km", "function Get-Km { 12 }")]
    public async Task WorkerSymbolsUseTheirSourceSpans(string language, string source, string token, string fullName, string definition)
    {
        var format = (OutlineFormat)Enum.Parse(typeof(OutlineFormat), language);
        var root = await OutlineWorker.ParseAsync(new object(), format, source, CancellationToken.None);
        var target = root.PathAt(source.IndexOf(token, StringComparison.Ordinal)).Last();

        Assert.Equal(fullName, OutlineSymbolText.FullName(format, root, target, source.Substring));
        Assert.Equal(definition, Definition(source, target));
    }
#endif

    private static string Definition(string source, OutlineNode node)
    {
        var span = OutlineSymbolText.Definition(node, i => source[i]);
        Assert.True(span.HasValue);
        return source.Substring(span.Value.Start, span.Value.Length);
    }
}
