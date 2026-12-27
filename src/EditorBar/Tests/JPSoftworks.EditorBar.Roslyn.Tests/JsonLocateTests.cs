// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class JsonLocateTests
{
    [Fact]
    public void LocatesJsoncArrayItemAfterTruncationWithOriginalOrdinalsAndSpans()
    {
        const string item = """{"Trail\u0020name": "Summit", "other": [1, 2]}""";
        string before = string.Concat(Enumerable.Repeat("[0,1],", OutlineParser.MaxNodes));
        string after = string.Concat(Enumerable.Repeat(",0", 40));
        string text = "{\"routes\":[" + before + "// skip ]\r\n" + item + after + "],\"end\":true}";
        int position = text.IndexOf("Summit", StringComparison.Ordinal);
        var original = OutlineParser.Parse(OutlineFormat.Json, text);
        Assert.True(original.IsTruncated);
        Assert.Empty(original.PathAt(position));

        var root = OutlineParser.Parse(OutlineFormat.Json, text, default, position);
        var path = root.PathAt(position).ToArray();
        Assert.Equal(new[] { "routes", "[10000]", "Trail name" }, path.Select(node => node.Name));
        Assert.InRange(path[0].Children.Count, 3, 17);
        Assert.Equal("[10001]", path[0].Children.SkipWhile(node => node != path[1]).Skip(1).First().Name);
        Assert.Equal(item, text.Substring(path[1].FullSpan.Start, path[1].FullSpan.Length));
        Assert.Equal(text.IndexOf(",\"end\"", StringComparison.Ordinal), path[0].FullSpan.End);
        Assert.Equal("""$.routes[10000]["Trail\u0020name"]""",
            OutlineSymbolText.FullName(OutlineFormat.Json, root, path[2], text.Substring));
        Assert.Equal("""Trail\u0020name""", text.Substring(path[2].NameSpan.Start, path[2].NameSpan.Length));
    }

    [Fact]
    public void DuplicatePropertiesAreResolvedByPosition()
    {
        string prefix = string.Concat(Enumerable.Repeat("\"key\":0,", OutlineParser.MaxNodes));
        const string definition = "\"key\": /* duplicate */ {\"inner\":2}";
        string text = "{" + prefix + definition + ",\"key\":3}";
        int position = text.IndexOf(definition, StringComparison.Ordinal) + 1;
        var root = OutlineParser.Parse(OutlineFormat.Json, text, default, position);
        var target = Assert.Single(root.PathAt(position));
        Assert.Equal(position, target.NameSpan.Start);
        Assert.Same(target, root.FindDeclaration(target.NameSpan));
        Assert.Equal(definition, text.Substring(target.FullSpan.Start, target.FullSpan.Length));
        Assert.InRange(root.Children.Count, 3, 17);
    }

    [Fact]
    public void DescendsPastNormalDepthAndSkipsExcessiveDepthSafely()
    {
        string nested = new string('[', 160) + "{\"beacon\":true}" + new string(']', 160);
        int caret = nested.IndexOf("beacon", StringComparison.Ordinal);
        var original = OutlineParser.Parse(OutlineFormat.Json, nested);
        Assert.True(original.PathAt(caret).Last().IsTruncated);
        var focused = OutlineParser.Parse(OutlineFormat.Json, nested, default, caret);
        var beacon = focused.PathAt(caret).Last();
        Assert.Equal("beacon", beacon.Name);
        var page = focused.PageFor(beacon, OutlineSearch.MaxTreeDepth);
        Assert.Equal(OutlineSearch.MaxTreeDepth, page.PathAt(caret).Count());
        Assert.Same(beacon, page.PathAt(caret).Last());
        Assert.Same(beacon, Assert.Single(OutlineSearch.Run(page, "beacon", default).Matches).Last());
        Assert.Equal(161, focused.PathAt(caret).Count());
        Assert.Equal("$" + string.Concat(Enumerable.Repeat("[0]", 160)) + ".beacon",
            OutlineSymbolText.FullName(OutlineFormat.Json, focused, beacon, nested.Substring));

        int depth = OutlineProtocol.MaxLocateDepth + 2000;
        string text = "[" + new string('[', depth) + "0" + new string(']', depth) + ",\"later\"]";
        var partial = OutlineParser.Parse(OutlineFormat.Json, text, default, text.IndexOf('0'));
        var path = partial.PathAt(text.IndexOf('0')).ToArray();
        Assert.Equal(OutlineProtocol.MaxLocateDepth, path.Length);
        Assert.True(path.Last().IsTruncated);
        var tail = OutlineParser.Parse(OutlineFormat.Json, text, default, text.IndexOf("later", StringComparison.Ordinal));
        Assert.Equal("[1]", tail.PathAt(text.IndexOf("later", StringComparison.Ordinal)).Last().Name);
    }

    [Fact]
    public void HonorsCancellationAndFileSizeLimits()
    {
        Assert.Throws<OperationCanceledException>(() =>
            OutlineParser.Parse(OutlineFormat.Json, "[0]", new CancellationToken(true), 1));
        string text = "[1]" + new string(' ', OutlineParser.MaxLength);
        Assert.Empty(OutlineParser.Parse(OutlineFormat.Json, text, default, 1).Children);
    }
}
