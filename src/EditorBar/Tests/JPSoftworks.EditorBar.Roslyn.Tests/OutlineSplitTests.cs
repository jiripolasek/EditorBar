// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class OutlineSplitTests
{
    [Fact]
    public void SeparatesNestedTypesFromMembersWithoutLosingIdentityOrSourceOrder()
    {
        const string text = """
            namespace Guide;
            class Planner
            {
                void Plan() {}
                struct Leg { public int Distance; }
                void Plan(int count) {}
            }
            """;
        var root = CSharpOutline.Create(CSharpSyntaxTree.ParseText(text).GetRoot(), CancellationToken.None);
        var ns = Assert.Single(root.Children);
        var planner = Assert.Single(ns.Children);
        var first = planner.Children[0];
        var leg = planner.Children[1];
        var second = planner.Children[2];
        var distance = Assert.Single(leg.Children);

        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, OutlineFormat.CSharp));
        Assert.False(split.HasFileMembers);
        Assert.Same(ns, Assert.Single(split.Containers(root)));
        Assert.Same(planner, Assert.Single(split.Containers(ns)));
        Assert.Same(leg, Assert.Single(split.Containers(planner)));
        Assert.Collection(split.Members(planner), item => Assert.Same(first, item), item => Assert.Same(second, item));
        Assert.Same(distance, Assert.Single(split.Members(leg)));

        var type = split.At(leg.NameSpan.Start);
        Assert.Same(leg, type.Container);
        Assert.Null(type.Member);
        var field = split.At(distance.NameSpan.Start);
        Assert.Same(leg, field.Container);
        Assert.Same(distance, field.Member);
        var overload = split.At(second.NameSpan.Start);
        Assert.Same(planner, overload.Container);
        Assert.Same(second, overload.Member);
        Assert.Equal("Guide.Planner.Leg.Distance", OutlineSymbolText.FullName(OutlineFormat.CSharp, root, distance, text.Substring));
    }

    [Fact]
    public void KeepsNestedFunctionsUnderTheirFileLevelMemberAlongsideAnEmptyClass()
    {
        var root = Node("", OutlineKind.Section, 0, 100);
        var outer = Node("Outer", OutlineKind.Function, 0, 60);
        var inner = Node("Inner", OutlineKind.Function, 20, 40);
        var type = Node("Route", OutlineKind.Class, 70, 100);
        outer.Add(inner);
        root.Add(outer);
        Assert.Null(OutlineSplit.TryCreate(root, OutlineFormat.PowerShell));

        root.Add(type);
        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, OutlineFormat.PowerShell));
        Assert.True(split.HasFileMembers);
        Assert.False(split.IsContainer(outer));
        Assert.Same(type, Assert.Single(split.Containers(root)));
        Assert.Same(outer, Assert.Single(split.Members(root)));
        Assert.Same(inner, Assert.Single(outer.Children));
        var selection = split.At(inner.NameSpan.Start);
        Assert.Same(root, selection.Container);
        Assert.Same(inner, selection.Member);
    }

    [Fact]
    public void NestedDataAndHeadingsKeepTheUnifiedOutline()
    {
        var json = OutlineParser.Parse(OutlineFormat.Json, """{"routes":[{"distance":12}]}""");
        var markdown = OutlineParser.Parse(OutlineFormat.Markdown, "# Routes\n## North\n");
        Assert.Null(OutlineSplit.TryCreate(json, OutlineFormat.Json));
        Assert.Null(OutlineSplit.TryCreate(markdown, OutlineFormat.Markdown));
    }

    [Fact]
    public void SqlTablesAndFunctionsOwnTheirColumnsAndParameters()
    {
        var root = Node("", OutlineKind.Section, 0, 100);
        var table = Node("Route", OutlineKind.Table, 0, 40);
        var column = Node("Distance", OutlineKind.Column, 10, 30);
        var function = Node("Estimate", OutlineKind.Function, 50, 100);
        var parameter = Node("Pace", OutlineKind.Parameter, 65, 75);
        table.Add(column);
        function.Add(parameter);
        root.Add(table);
        root.Add(function);

        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, OutlineFormat.PostgreSql));
        Assert.False(split.HasFileMembers);
        Assert.Collection(split.Containers(root), item => Assert.Same(table, item), item => Assert.Same(function, item));
        Assert.Same(column, Assert.Single(split.Members(table)));
        Assert.Same(parameter, Assert.Single(split.Members(function)));
        var selection = split.At(parameter.NameSpan.Start);
        Assert.Same(function, selection.Container);
        Assert.Same(parameter, selection.Member);
    }

    private static OutlineNode Node(string name, OutlineKind kind, int start, int end) =>
        new(name, kind, new(start, name.Length), start, end);
}
