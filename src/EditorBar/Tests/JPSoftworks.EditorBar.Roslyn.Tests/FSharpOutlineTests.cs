// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class FSharpOutlineTests
{
    [Theory]
    [InlineData("Routes.fs")]
    [InlineData("Signatures.FSI")]
    [InlineData("Script.fsx")]
    [InlineData("Script.fsscript")]
    public void SelectsFSharp(string path)
    {
        Assert.Equal(OutlineFormat.FSharp, OutlineParser.GetFormat(path));
        Assert.Equal(OutlineFormat.FSharp, OutlineParser.GetWindowFormat(path));
    }

    [Fact]
    public void GroupsByIndentationAndSplitsTypesFromMembers()
    {
        const string text = """
            namespace Guide.Trails
            module Paths =
                type Mode =
                    | Easy
                    | Steep of int

                type Route(distance: float) =
                    member _.Distance = distance
                    static member Create(value: float) = Route(value)
                    member this.``Travel time`` pace =
                        distance / pace

                let inline estimate pace = pace * 2
            namespace Other
            type EndPoint = class end
            """;
        var root = Parse(text);
        Assert.Equal(new[] { "Guide.Trails", "Other" }, root.Children.Select(n => n.Name));
        var paths = Assert.Single(root.Children[0].Children);
        Assert.Equal(new[] { "Mode", "Route", "estimate" }, paths.Children.Select(n => n.Name));
        Assert.Equal(new[] { "Easy", "Steep" }, paths.Children[0].Children.Select(n => n.Name));
        var route = paths.Children[1];
        Assert.Equal(new[] { "Distance", "Create", "``Travel time``" }, route.Children.Select(n => n.Name));
        Assert.Equal(OutlineKind.Property, route.Children[0].Kind);
        Assert.Equal(OutlineKind.Method, route.Children[1].Kind);
        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, OutlineFormat.FSharp));
        var (scope, method) = split.At(text.IndexOf("distance /", StringComparison.Ordinal));
        Assert.Same(route, scope);
        Assert.Same(route.Children[2], method);
        Assert.Same(method, root.Find(method!.NameSpan));
        Assert.Equal("Guide.Trails.Paths.Route.``Travel time``",
            OutlineSymbolText.FullName(OutlineFormat.FSharp, root, method, text.Substring));
        var definition = OutlineSymbolText.Definition(method, i => text[i])!.Value;
        Assert.EndsWith("distance / pace", text.Substring(definition.Start, definition.Length));
        Assert.Equal(OutlineKind.Function, paths.Children[2].Kind);
    }

    [Fact]
    public void IgnoresCommentsAndQuotedDeclarationsAndKeepsSourceOffsets()
    {
        const string text = """"
            module Guide
            (* outer
               (* child *)
            type Fake = int
            *)
            // let notHere = 3
            let sample = """
            type Invalid = int
            """
            let quote = '"'
            let path = @"a ""b""
            let ghost = 1"
            let rec walk d = walk (d - 1)
            and run d = walk d
            """";
        var root = Parse(text);
        var items = Assert.Single(root.Children).Children;
        Assert.Equal(new[] { "sample", "quote", "path", "walk", "run" }, items.Select(n => n.Name));
        Assert.All(items, item => Assert.Equal(item.Name, text.Substring(item.NameSpan.Start, item.NameSpan.Length)));
    }

    [Fact]
    public void RecordFieldsHaveIndividualNamesAndRanges()
    {
        const string text = """
            type Trail = { Name: string; mutable Length: float }
            type Point =
                { X: int
                  Y: int }
                member p.Total = p.X + p.Y
            """;
        var root = Parse(text);
        Assert.Equal(new[] { "Name", "Length" }, root.Children[0].Children.Select(n => n.Name));
        Assert.Equal(new[] { "X", "Y", "Total" }, root.Children[1].Children.Select(n => n.Name));
        var length = root.PathAt(text.IndexOf("float", StringComparison.Ordinal)).Last();
        Assert.Equal("Length", length.Name);
        Assert.Same(length, root.Find(length.NameSpan));
        Assert.Equal("mutable Length: float", text.Substring(length.DefinitionSpan.Start, length.DefinitionSpan.Length).Trim());
    }

    [Fact]
    public void RecoversAfterIncompleteMembersAndHandlesSignatures()
    {
        var root = Parse("module M\r\ntype Trail =\r\n    member this.\r\n    abstract member Name : string\r\nval get : int -> Trail");
        var items = Assert.Single(root.Children).Children;
        Assert.Equal("Name", Assert.Single(items[0].Children).Name);
        Assert.Equal("get", items[1].Name);
    }

    [Fact]
    public void BoundsDeepAndWideScriptsAndHonorsCancellation()
    {
        var script = string.Concat(Enumerable.Range(0, OutlineProtocol.MaxDepth + 1).Select(i => new string(' ', i) + "module M =\n"));
        Assert.True(Parse(script).IsTruncated);
        var wide = Parse(string.Concat(Enumerable.Repeat("let one = 1\n", OutlineParser.MaxNodes + 1)));
        Assert.True(wide.IsTruncated);
        Assert.Equal(OutlineParser.MaxNodes, wide.Children.Count);
        Assert.Throws<OperationCanceledException>(() => OutlineParser.Parse(OutlineFormat.FSharp, script, new CancellationToken(true)));
    }

    private static OutlineNode Parse(string source) => OutlineParser.Parse(OutlineFormat.FSharp, source);
}
