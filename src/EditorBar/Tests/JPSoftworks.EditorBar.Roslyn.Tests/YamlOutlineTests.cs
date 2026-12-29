// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class YamlOutlineTests
{
    [Theory]
    [InlineData("pipeline.yml")]
    [InlineData("settings.YAML")]
    public void RoutesYamlToWorker(string path)
    {
        Assert.Equal(OutlineFormat.Yaml, OutlineParser.GetFormat(path));
        Assert.True(OutlineFormat.Yaml.UsesWorker());
        Assert.False(OutlineFormat.Yaml.UsesTreeSitter());
    }

#if NET48
    [Fact]
    public async Task NavigatesWorkflowStepsWithoutParsingScriptContents()
    {
        const string text = "name: \uD83C\uDF3F\r\njobs:\r\n  build:\r\n    steps:\r\n" +
            "    - name: Test\r\n      run: |\r\n        echo \"fake: key\"\r\n        more: text\r\n" +
            "    - # next step\r\n      uses: actions/checkout\r\n    env: { 'port:no': 443 }\r\n";
        var root = await ParseAsync(text);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "name", "jobs" }, root.Children.Select(n => n.Name));
        var run = AssertPath(root, text, "more: text", "jobs/build/steps/[0]/run");
        Assert.Empty(run.Children);
        var uses = AssertPath(root, text, "actions", "jobs/build/steps/[1]/uses");
        Assert.Equal(text.IndexOf("uses:", StringComparison.Ordinal), uses.NameSpan.Start);
        var step = AssertPath(root, text, "- #", "jobs/build/steps/[1]");
        Assert.Equal(OutlineKind.ArrayItem, step.Kind);
        Assert.Equal(text.IndexOf("- #", StringComparison.Ordinal), step.NameSpan.Start);
        var key = AssertPath(root, text, "443", "jobs/build/env/port:no");
        Assert.Equal("port:no", text.Substring(key.NameSpan.Start, key.NameSpan.Length));
    }

    [Fact]
    public async Task PreservesDuplicateKeysAndDocumentsWithoutExpandingAliases()
    {
        const string text = "---\ndefaults: &base { retries: 3 }\ncopy: *base\ncopy: !local value\n" +
            "---\nitems: [{id: first}, {id: second}, [red, blue]]\n";
        var root = await ParseAsync(text);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "defaults", "copy", "copy", "items" }, root.Children.Select(n => n.Name));
        AssertPath(root, text, "3", "defaults/retries");
        Assert.Empty(AssertPath(root, text, "*base", "copy").Children);
        Assert.Same(root.Children[2], AssertPath(root, text, "value", "copy"));
        AssertPath(root, text, "second", "items/[1]/id");
        AssertPath(root, text, "blue", "items/[2]/[1]");
    }

    [Fact]
    public async Task KeepsPrefixDuringIncompleteEditsAndRecovers()
    {
        const string text = "version: 1\nmatrix:\n  os: [linux, windows";
        var document = new object();
        var partial = await ParseAsync(text, document);
        Assert.True(partial.IsTruncated);
        AssertPath(partial, text, "1", "version");
        var repaired = await ParseAsync(text + "]\n", document);
        Assert.False(repaired.IsTruncated);
        AssertPath(repaired, text, "windows", "matrix/os/[1]");
    }

    [Fact]
    public async Task NestedFlowPairsHaveDistinctAnchorsAndIncompleteItemsAreSkipped()
    {
        const string text = "list: [[a: first, b: second], [c: last]]";
        var root = await ParseAsync(text);
        Assert.False(root.IsTruncated);
        AssertPath(root, text, "first", "list/[0]/[0]/a");
        AssertPath(root, text, "second", "list/[0]/[1]/b");
        AssertPath(root, text, "last", "list/[1]/[0]/c");

        var interrupted = await ParseAsync("list: ['word',: {key: value}]");
        Assert.True(interrupted.IsTruncated);
        Assert.Equal("[0]", Assert.Single(Assert.Single(interrupted.Children).Children).Name);
    }

    [Fact]
    public async Task MissingFlowBraceDoesNotLoseEarlierKeys()
    {
        const string text = "root:\r\n  z: &a { foo: 13, test: [y, {x: 2}, 4] \r\n  y: *a\r\n  t: !!seq\r\n    - first\r\n";
        var root = await ParseAsync(text);
        Assert.True(root.IsTruncated);
        AssertPath(root, text, "13", "root/z/foo");
    }

    [Fact]
    public async Task StopsAtDepthAndNodeLimits()
    {
        string nested = "data: " + new string('[', 200) + "0" + new string(']', 200);
        var deep = await ParseAsync(nested);
        Assert.True(deep.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxDepth, deep.PathAt(nested.IndexOf('0')).Count());

        string rows = string.Concat(Enumerable.Repeat("- item\n", OutlineProtocol.MaxNodes));
        var complete = await ParseAsync(rows);
        Assert.Equal(OutlineProtocol.MaxNodes, complete.Children.Count);
        Assert.False(complete.IsTruncated);
        var partial = await ParseAsync(rows + "- extra\n");
        Assert.True(partial.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxNodes, partial.Children.Count);
    }

    private static OutlineNode AssertPath(OutlineNode root, string source, string token, string expected)
    {
        var path = root.PathAt(source.IndexOf(token, StringComparison.Ordinal)).ToArray();
        Assert.Equal(expected, string.Join("/", path.Select(n => n.Name)));
        Assert.All(path, node => Assert.Same(node, root.Find(node.NameSpan)));
        return path.Last();
    }

    private static Task<OutlineNode> ParseAsync(string source, object? document = null) =>
        OutlineWorker.ParseAsync(document ?? new object(), OutlineFormat.Yaml, source, CancellationToken.None);
#endif
}
