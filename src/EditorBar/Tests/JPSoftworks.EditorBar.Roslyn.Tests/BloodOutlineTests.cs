// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class BloodOutlineTests
{
    [Fact]
    public void RoutesBothSurfacesAndGroupsDeclarationsByNamespace()
    {
        Assert.Equal(OutlineFormat.Blood, OutlineParser.GetFormat("map.BLOOD"));
        Assert.Equal(OutlineFormat.Blood, OutlineParser.GetWindowFormat("map.blood", "text"));
        Assert.False(OutlineFormat.Blood.UsesWorker());
        const string text = """
            namespace alpine.route
            @derive(Show)
            pub struct Trail { priv grade: u64, labels: Map<str, str> }
            pub fn Trail.climb(t: Trail) -> u64 { t.grade }
            namespace alpine.report
            type Rating = u64 where self <= 5
            const base = 1
            enum State { Idle, Ready { distance: u64 }, Missing }
            """;
        var root = Parse(text);
        Assert.False(root.IsTruncated);
        Assert.Equal(text.Length, root.FullSpan.End);
        Assert.Equal(new[] { "alpine.route", "alpine.report" }, Names(root));
        var route = root.Children[0];
        Assert.Equal(new[] { "Trail", "Trail.climb" }, Names(route));
        var trail = route.Children[0];
        Assert.Equal(new[] { "grade", "labels" }, Names(trail));
        Assert.Equal("@derive(Show)\npub struct Trail { priv grade: u64, labels: Map<str, str> }",
            Definition(trail, text).Replace("\r", ""));
        Assert.Equal(OutlineKind.Method, route.Children[1].Kind);
        Assert.Equal("alpine.route.Trail.climb", OutlineSymbolText.FullName(OutlineFormat.Blood, root, route.Children[1], text.Substring));
        Assert.Equal(text.IndexOf("namespace alpine.report", StringComparison.Ordinal), route.FullSpan.End);
        Assert.Equal(new[] { "Rating", "base", "State" }, Names(root.Children[1]));
        Assert.Equal(new[] { "alpine.report", "State", "Ready", "distance" }, Path(root, text, "distance"));
        var at = OutlineSplit.TryCreate(root, OutlineFormat.Blood)!.At(text.IndexOf("labels", StringComparison.Ordinal));
        Assert.Same(trail, at.Container);
        Assert.Same(trail.Children[1], at.Member);
    }

    [Fact]
    public void TreatsEffectRowsAndContractsAsPartOfTheSignature()
    {
        const string text = """
            service Guide {
                @net.get(path: "/trails/{id}")
                fn get(id: u64) -> str fails { Missing }
                fn all() -> Vec<str>
            }
            layer Guide.Local: Guide needs { Cache } {
                fn get(id: u64) -> str { "ok" }
            }
            pub fn visit(id: u64) -> str
                needs { Guide, Clock }
                fails { Missing }
                ensures { value => value.len() > 0 }
            {
                Guide.get(id)?
            }
            test "guide finds a trail" {
                assert visit(1)? == "ok"
            }
            """;
        var root = Parse(text);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "Guide", "Guide.Local", "visit", "guide finds a trail" }, Names(root));
        Assert.Equal(new[] { "get", "all" }, Names(root.Children[0]));
        Assert.EndsWith("fails { Missing }", Definition(root.Children[0].Children[0], text));
        Assert.Equal(new[] { "Guide.Local", "get" }, Path(root, text, "\"ok\""));
        Assert.Equal(new[] { "visit" }, Path(root, text, "Guide.get"));
        Assert.EndsWith("Guide.get(id)?\n}", Definition(root.Children[2], text).Replace("\r", ""));
        var test = root.Children[3];
        Assert.Equal("guide finds a trail", text.Substring(test.NameSpan.Start, test.NameSpan.Length));
        Assert.StartsWith("test \"", Definition(test, text));
    }

    [Fact]
    public void SkipsCommentsRawStringsInterpolationsAndLocalBlocks()
    {
        const string text = """
            // fn fake() { }
            trait Size { fn size(t: Trail) -> u64 }
            impl Size for Trail {
                fn size(t: Trail) -> u64 {
                    let raw = r#" } " fn hidden() { "#
                    let label = "value: ${format("}", t)}"
                    if true { 1 } else { 0 }
                }
            }
            fn end() {}
            """;
        var root = Parse(text);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "Size", "Size for Trail", "end" }, Names(root));
        Assert.Equal(new[] { "size" }, Names(root.Children[1]));
        Assert.Equal(new[] { "Size for Trail", "size" }, Path(root, text, "hidden"));
        Assert.Empty(OutlineSearch.Run(root, "hidden", default).Matches);
    }

    [Theory]
    [InlineData("Package { name: \"app\"\nentry: \"app.main\"\ndeps: [Dep { name: \"db\" }] }", "Package", "name,entry,deps")]
    [InlineData("Workspace { members: [\"app\", \"util\"] }", "Workspace", "members")]
    public void IncludesManifestKeys(string text, string manifest, string names)
    {
        var node = Assert.Single(Parse(text).Children);
        Assert.Equal(manifest, node.Name);
        Assert.Equal(names.Split(','), Names(node));
        Assert.Equal(text, Definition(node, text));
    }

    [Fact]
    public void RecognizesStoredClosureTypesAndKeepsFollowingModifiersWithTheirDeclaration()
    {
        const string text = "type Handler = fn(u64) -> bool\nlinear struct Key { id: u64 }\nfn make() -> fn(u64) -> bool { check }";
        var root = Parse(text);
        Assert.Equal(new[] { "Handler", "Key", "make" }, Names(root));
        Assert.Equal("type Handler = fn(u64) -> bool", Definition(root.Children[0], text));
        Assert.StartsWith("linear struct", Definition(root.Children[1], text));
        Assert.Equal(new[] { "make" }, Path(root, text, "check"));
    }

    [Fact]
    public void MalformedLookaheadKeepsTheLastValidNameAndRecoversFollowingDeclarations()
    {
        Assert.Equal("good", Assert.Single(Parse("fn\nfn good() {}").Children).Name);
        var ns = Assert.Single(Parse("namespace ui\n\"unfinished").Children);
        Assert.Equal("ui", ns.Name);
        Assert.True(ns.IsTruncated);
        Assert.Equal("route", Assert.Single(Parse("fn route r#\"unterminated").Children).Name);
    }

    [Fact]
    public void CountsTheFileNamespaceTowardsTheDepthLimit()
    {
        int count = OutlineProtocol.MaxDepth - 1;
        string text = "namespace guide\n" + string.Concat(Enumerable.Repeat("trait A { ", count)) + "fn x()" + new string('}', count);
        var root = Parse(text);
        Assert.True(root.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxDepth, root.PathAt(text.IndexOf("fn x", StringComparison.Ordinal)).Count());
        Assert.True(Assert.Single(Assert.Single(Parse("namespace guide\nfn load()").Children).Children).IsTruncated);
    }

    [Fact]
    public void BoundsWorkAndLeavesUnfinishedBodiesNavigable()
    {
        const string text = "namespace guide\nfn load() needs { Cache } { let a = 0";
        var root = Parse(text);
        Assert.True(root.IsTruncated);
        var open = root.PathAt(text.Length).Last();
        Assert.Equal("load", open.Name);
        Assert.Null(OutlineSymbolText.Definition(open, i => text[i]));
        Assert.True(Parse("fn main() {" + new string('{', OutlineProtocol.MaxDepth) + new string('}', OutlineProtocol.MaxDepth + 1)).IsTruncated);
        var many = Parse(string.Concat(Enumerable.Repeat("fn x() {}\n", OutlineParser.MaxNodes + 1)));
        Assert.True(many.IsTruncated);
        Assert.Equal(OutlineParser.MaxNodes, many.Children.Count);
        Assert.Throws<OperationCanceledException>(() => OutlineParser.Parse(OutlineFormat.Blood, text, new CancellationToken(true)));
    }

    private static OutlineNode Parse(string text) => OutlineParser.Parse(OutlineFormat.Blood, text);

    private static IEnumerable<string> Names(OutlineNode node) => node.Children.Select(n => n.Name);

    private static IEnumerable<string> Path(OutlineNode root, string source, string marker) =>
        root.PathAt(source.IndexOf(marker, StringComparison.Ordinal)).Select(n => n.Name);

    private static string Definition(OutlineNode node, string source)
    {
        var span = OutlineSymbolText.Definition(node, i => source[i])!.Value;
        return source.Substring(span.Start, span.Length);
    }
}
