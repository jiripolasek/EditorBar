// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class ProtobufOutlineTests
{
    [Fact]
    public void PackageOwnsNestedMessagesEnumsAndOneofs()
    {
        const string text = """
            syntax = "proto3";
            package trails.v1;
            message Route {
              message Stop { string label = 1; }
              enum Kind { UNKNOWN = 0; LOOP = -1; }
              repeated Stop stops = 1;
              map<string, .trails.v1.Route.Stop> by_name = 2;
              oneof location { double altitude = 3; string city = 4; }
            }
            """;
        var root = OutlineParser.Parse(OutlineFormat.Protobuf, text);
        var package = Assert.Single(root.Children);
        Assert.Equal(OutlineKind.Namespace, package.Kind);
        Assert.Equal("trails.v1", package.Name);
        var packageSpan = OutlineSymbolText.Definition(package, i => text[i])!.Value;
        Assert.Equal("package trails.v1;", text.Substring(packageSpan.Start, packageSpan.Length));

        var route = Assert.Single(package.Children);
        Assert.Equal(new[] { "Stop", "Kind", "stops", "by_name", "location" }, route.Children.Select(n => n.Name));
        Assert.Equal(new[] { OutlineKind.Class, OutlineKind.Enum, OutlineKind.Field, OutlineKind.Field, OutlineKind.Struct },
            route.Children.Select(n => n.Kind));
        Assert.Equal("label", Assert.Single(route.Children[0].Children).Name);
        var values = route.Children[1].Children;
        Assert.Equal(new[] { "UNKNOWN", "LOOP" }, values.Select(n => n.Name));
        Assert.All(values, n => Assert.Equal(OutlineKind.Constant, n.Kind));
        var path = root.PathAt(text.IndexOf("city", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "trails.v1", "Route", "location", "city" }, path.Select(n => n.Name));
        Assert.All(path, n =>
        {
            Assert.Same(n, root.Find(n.NameSpan));
            Assert.Equal(n.Name, text.Substring(n.NameSpan.Start, n.NameSpan.Length));
        });
        Assert.Equal("trails.v1.Route.location.city", OutlineSymbolText.FullName(OutlineFormat.Protobuf, root, path.Last(), text.Substring));
    }

    [Fact]
    public void Proto2GroupEndsBeforeTheNextField()
    {
        const string group = "optional group Foo = 1 { optional int32 id = 2; }";
        const string next = "optional string next = 3;";
        const string text = "message M { " + group + " " + next + " }";
        var message = Assert.Single(OutlineParser.Parse(OutlineFormat.Protobuf, text).Children);
        Assert.Equal(new[] { "Foo", "next" }, message.Children.Select(n => n.Name));
        Assert.Equal(new[] { group, next }, message.Children.Select(n => text.Substring(n.FullSpan.Start, n.FullSpan.Length)));
        Assert.Equal("id", Assert.Single(message.Children[0].Children).Name);
        Assert.Equal(OutlineKind.Field, message.Children[1].Kind);
    }

    [Fact]
    public void NestedGroupsKeepOptionsOpaqueAndPreserveSiblingFields()
    {
        const string text = """
            syntax = "proto2";
            message Trail {
              repeated group Stop = 1 [(custom) = { value: "}" }] {
                required /* type */ group Coordinates = 2 { optional double latitude = 3; }
                optional string group = 4 [(custom) = { name: "{" }];
              }
              optional int32 count = 5;
            }
            """;
        var root = OutlineParser.Parse(OutlineFormat.Protobuf, text);
        var path = root.PathAt(text.IndexOf("latitude", StringComparison.Ordinal));
        Assert.Equal(new[] { "Trail", "Stop", "Coordinates", "latitude" }, path.Select(n => n.Name));
        var trail = Assert.Single(root.Children);
        Assert.Equal(new[] { "Stop", "count" }, trail.Children.Select(n => n.Name));
        Assert.Equal(new[] { "Coordinates", "group" }, trail.Children[0].Children.Select(n => n.Name));
        Assert.False(trail.IsTruncated);
    }

    [Fact]
    public void ServicesKeepBothFormsOfRpcWithExactDefinitions()
    {
        const string get = "rpc Get (.trails.Route) returns (Route);";
        const string watch = "rpc Watch (stream Route) returns (stream Route) { option (api) = { path: '/{id}' }; }";
        const string text = "service Planner { " + get + " " + watch + " } message Route {}";
        var root = OutlineParser.Parse(OutlineFormat.Protobuf, text);
        Assert.Equal(new[] { "Planner", "Route" }, root.Children.Select(n => n.Name));
        var service = root.Children[0];
        Assert.Equal(OutlineKind.Interface, service.Kind);
        Assert.Equal(new[] { "Get", "Watch" }, service.Children.Select(n => n.Name));
        Assert.All(service.Children, n =>
        {
            Assert.Equal(OutlineKind.Method, n.Kind);
            Assert.Empty(n.Children);
        });
        Assert.Equal(new[] { get, watch }, service.Children.Select(n => text.Substring(n.FullSpan.Start, n.FullSpan.Length)));
    }

    [Fact]
    public void SkipsStringsCommentsOptionsAndReservedRanges()
    {
        const string text = """
            // message Hidden {}
            import "message Fake {}";
            /* service Hidden { rpc Wrong(); } */
            message Entry {
              reserved 10 to 30, 40;
              reserved "skip", "also_skip";
              option (custom) = { nested: { name: "}"; }; };
              optional string /* ignored = 7; */ title = 1 [default = "x\"; } message Hidden {"];
              .trails.Item item = 2 [(validate) = { key: 'a\'}' }];
              enum State { option allow_alias = true; OK = 0; }
            }
            """;
        var root = OutlineParser.Parse(OutlineFormat.Protobuf, text);
        var entry = Assert.Single(root.Children);
        Assert.Equal(new[] { "title", "item", "State" }, entry.Children.Select(n => n.Name));
        Assert.Equal("OK", Assert.Single(entry.Children[2].Children).Name);
        Assert.False(entry.IsTruncated);
    }

    [Theory]
    [InlineData("/*")]
    [InlineData("string name = 2 [default = 'tail\\")]
    [InlineData("option (api) = { nested: {")]
    public void IncompleteBlocksRemainNavigableWithoutAnUnsafeDefinition(string tail)
    {
        string text = "} message First {} message Route { string id = 1; " + tail;
        var root = OutlineParser.Parse(OutlineFormat.Protobuf, text);
        Assert.Equal(new[] { "First", "Route" }, root.Children.Select(n => n.Name));
        Assert.False(root.Children[0].IsTruncated);
        var route = Assert.Single(root.PathAt(text.Length));
        Assert.Equal("id", Assert.Single(route.Children).Name);
        Assert.True(route.IsTruncated);
        Assert.Null(OutlineSymbolText.Definition(route, i => text[i]));
    }

    [Fact]
    public void LimitsDepthWidthAndLabelsAndHonorsCancellation()
    {
        string name = new string('a', 500);
        string text = "message " + name + " {}";
        var message = Assert.Single(OutlineParser.Parse(OutlineFormat.Protobuf, text).Children);
        Assert.True(message.IsNameTruncated);
        Assert.Equal(name, OutlineSymbolText.Name(message, text.Substring));

        var deep = string.Concat(Enumerable.Repeat("message A {", OutlineProtocol.MaxDepth + 1));
        var nested = OutlineParser.Parse(OutlineFormat.Protobuf, deep);
        Assert.True(nested.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxDepth, nested.PathAt(deep.Length).Count());

        var wide = "message M {" + string.Concat(Enumerable.Repeat("int32 a = 1;", OutlineParser.MaxNodes)) + "}";
        var root = OutlineParser.Parse(OutlineFormat.Protobuf, wide);
        Assert.True(root.IsTruncated);
        var container = Assert.Single(root.Children);
        Assert.True(container.IsTruncated);
        Assert.Equal(OutlineParser.MaxNodes - 1, container.Children.Count);
        Assert.Throws<OperationCanceledException>(() => ProtobufOutlineParser.Parse(wide, root, new CancellationToken(true)));
    }
}
