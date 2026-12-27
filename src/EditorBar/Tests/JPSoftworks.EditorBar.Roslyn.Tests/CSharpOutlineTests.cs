// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class CSharpOutlineTests
{
    [Fact]
    public void UsesTheActiveFileAndDistinguishesOverloads()
    {
        const string text = """
            namespace Guide.Trails;
            partial class Planner
            {
                public int Estimate() => 5;
                public int Estimate(double distance) => (int)distance;
                public record struct Leg(string Name);
            }
            """;
        var root = Parse(text);
        var path = root.PathAt(text.IndexOf("(int)", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "Guide.Trails", "Planner", "Estimate" }, path.Select(node => node.Name));
        Assert.Equal(new[] { "Estimate", "Estimate", "Leg" }, path[1].Children.Select(node => node.Name));
        Assert.Equal("() int", path[1].Children[0].Signature);
        Assert.Equal("(double distance) int", path[2].Signature);
        Assert.Equal("Guide.Trails.Planner.Estimate", OutlineSymbolText.FullName(OutlineFormat.CSharp, root, path[2], text.Substring));
        Assert.Equal(OutlineKind.Struct, path[1].Children[2].Kind);
        Assert.Equal(text.LastIndexOf("Estimate", StringComparison.Ordinal), path[2].NameSpan.Start);
        Assert.Same(path[2], root.Find(path[2].NameSpan));
        Assert.Same(path[2], Assert.Single(OutlineSearch.Run(root, "doub*stance", default).Matches).Last());
        Assert.Equal(2, OutlineSearch.Run(root, "estimate", default).Matches.Count);
        Assert.Null(OutlineParser.GetFormat("Planner.cs", "CSharp"));
    }

    [Fact]
    public void LocateTargetsTheClickedDeclarationEvenWhenTheCaretIsInAnOverload()
    {
        const string text = "class Guide { void Run() {} void Run(int x) { void Inner() {} } }";
        var root = Parse(text);
        var type = Assert.Single(root.Children);
        var method = type.Children[1];
        var local = Assert.Single(method.Children);
        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, OutlineFormat.CSharp));
        Assert.Same(type, root.FindDeclaration(type.FullSpan));
        Assert.Same(method, root.FindDeclaration(method.NameSpan));
        Assert.Same(method, root.FindDeclaration(method.FullSpan));
        Assert.Null(root.FindDeclaration(new(text.IndexOf("int", StringComparison.Ordinal), 3)));
        var container = split.At(type.NameSpan.Start, type);
        Assert.Same(type, container.Container);
        Assert.Null(container.Member);
        Assert.Same(method, split.At(method.NameSpan.Start, method).Member);
        Assert.Same(local, split.At(local.NameSpan.Start).Member);
    }

    [Fact]
    public void LocateTopLevelGroupStopsBeforeItsFirstLocalFunction()
    {
        const string text = "using System; void Show() {} Show(); class Guide {}";
        var root = Parse(text);
        var group = root.Children[0];
        var local = Assert.Single(group.Children);
        Assert.Equal(group.FullSpan.Start, local.FullSpan.Start);
        Assert.Same(group, root.FindDeclaration(group.FullSpan));
        Assert.Same(local, root.FindDeclaration(local.FullSpan));
        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, OutlineFormat.CSharp));
        Assert.Same(group, split.At(group.NameSpan.Start, group).Member);
        Assert.Same(local, split.At(local.NameSpan.Start).Member);
    }

    [Fact]
    public void OrdersMultipleFieldsAndNestedDeclarationsBySourcePosition()
    {
        const string text = "class A { int x, y; event Action Click; enum E { One, Two } public int @class { get; set; } }";
        var root = Parse(text);
        var members = Assert.Single(root.Children).Children;
        Assert.Equal(new[] { "x", "y", "Click", "E", "class" }, members.Select(node => node.Name));
        Assert.Equal(OutlineKind.Event, members[2].Kind);
        Assert.Equal(" int", members[1].Signature);
        Assert.Equal(members[0].DefinitionSpan, members[1].DefinitionSpan);
        var span = OutlineSymbolText.Definition(members[1], index => text[index])!.Value;
        Assert.Equal("int x, y;", text.Substring(span.Start, span.Length));
        Assert.Equal(new[] { "A", "E", "Two" }, root.PathAt(text.IndexOf("Two", StringComparison.Ordinal)).Select(node => node.Name));
        Assert.All(members, item => Assert.Same(item, root.Find(item.NameSpan)));
        Assert.False(root.IsTruncated);
    }

    [Fact]
    public void ScriptModeFindsTopLevelDeclarationsWithoutResolvingDirectives()
    {
        const string text = """
            #r "Missing.Library.dll"
            #load "missing.csx"
            int distance = 6;
            int Scale(int value) => value * distance;
            System.Console.WriteLine(Scale(3));
            class Route { public string Name { get; set; } }
            """;
        var script = OutlineFormat.CSharpScript;
        var tree = CSharpOutline.Parse(SourceText.From(text), script, CancellationToken.None);
        Assert.Equal(SourceCodeKind.Script, tree.Options.Kind);
        var root = CSharpOutline.Create(tree.GetRoot(), CancellationToken.None);
        Assert.Equal(new[] { "distance", "Scale", "Route" }, root.Children.Select(node => node.Name));
        var method = root.Children[1];
        Assert.Equal(OutlineKind.Method, method.Kind);
        Assert.Equal("int Scale(int value) => value * distance;",
            text.Substring(method.DefinitionSpan.Start, method.DefinitionSpan.Length));
        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, script));
        Assert.Same(method, split.At(text.IndexOf("value *", StringComparison.Ordinal)).Member);
        Assert.Equal("Name", split.At(text.IndexOf("get;", StringComparison.Ordinal)).Member?.Name);
    }

    [Fact]
    public void GroupsTopLevelStatementsAndFindsNestedLocalsWithoutOverlappingTypes()
    {
        const string text = """
            using System;
            Run();
            void Run()
            {
                if (true)
                {
                    int Count<T>(T[] data) => data.Length;
                }
            }
            class Next {}
            """;
        var root = Parse(text);
        Assert.Equal(new[] { "Top-level statements", "Next" }, root.Children.Select(n => n.Name));
        var entry = root.Children[0];
        Assert.Equal("Run();", text.Substring(entry.DefinitionSpan.Start, 6));
        Assert.EndsWith("}", Definition(entry));
        Assert.DoesNotContain("class Next", Definition(entry));
        var local = Assert.Single(Assert.Single(entry.Children).Children);
        Assert.Equal("<T>(T[] data) int", local.Signature);
        Assert.Equal("int Count<T>(T[] data) => data.Length;", Definition(local));
        Assert.Equal(new[] { "Top-level statements", "Run", "Count" },
            root.PathAt(text.IndexOf("data.Length", StringComparison.Ordinal)).Select(n => n.Name));
        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, OutlineFormat.CSharp));
        var selection = split.At(local.NameSpan.Start);
        Assert.Same(root, selection.Container);
        Assert.Same(local, selection.Member);
        Assert.Same(local, root.Find(local.NameSpan));
        Assert.Single(Parse("System.Console.WriteLine(1);").Children);

        static string Definition(OutlineNode node) => text.Substring(node.DefinitionSpan.Start, node.DefinitionSpan.Length);
    }

    [Fact]
    public void FindsLocalFunctionsInsideMethodsAndAccessors()
    {
        const string text = "class A { int F() { int Add() => 2; return Add(); } int X { get { int Read() => 3; return Read(); } } }";
        var root = Parse(text);
        var type = Assert.Single(root.Children);
        Assert.Equal("Add", Assert.Single(type.Children[0].Children).Name);
        var getter = Assert.Single(OutlineSearch.Run(root, "Read", default).Matches);
        Assert.Equal(new[] { "A", "X", "Read" }, getter.Select(node => node.Name));
        Assert.Equal(OutlineKind.Function, getter.Last().Kind);
        Assert.Equal("A.X.Read", OutlineSymbolText.FullName(OutlineFormat.CSharp, root, getter.Last(), text.Substring));
        var position = text.IndexOf("return Read", StringComparison.Ordinal);
        Assert.Same(type.Children[1], root.PathAt(position).Last());
    }

    [Fact]
    public void FindsLocalsInLambdasReturnedByExpressionBodiedLocalFunctions()
    {
        const string text = "class C { void M() { System.Action Build() => () => { void Inner() {} Inner(); }; } }";
        var path = Parse(text).PathAt(text.IndexOf("Inner", StringComparison.Ordinal));
        Assert.Equal(new[] { "C", "M", "Build", "Inner" }, path.Select(node => node.Name));
    }

    [Fact]
    public void PositionalRecordPropertiesPrecedeExplicitMembersAndUseParameterSpans()
    {
        const string text = "record Point(int X, int Y = 4) { public int Sum => X + Y; } record struct Tag(string Name);";
        var root = Parse(text);
        var point = root.Children[0];
        Assert.Equal(new[] { "X", "Y", "Sum" }, point.Children.Select(n => n.Name));
        var y = point.Children[1];
        Assert.Equal(OutlineKind.Property, y.Kind);
        Assert.Equal(" int", y.Signature);
        Assert.Equal("int Y = 4", text.Substring(y.DefinitionSpan.Start, y.DefinitionSpan.Length));
        var selection = OutlineSplit.TryCreate(root, OutlineFormat.CSharp)!.At(text.IndexOf("4", StringComparison.Ordinal));
        Assert.Same(point, selection.Container);
        Assert.Same(y, selection.Member);
        Assert.Equal("Name", Assert.Single(root.Children[1].Children).Name);
        var explicitProperty = Parse("record R(int X) { public int X { get; init; } = X; }");
        Assert.Equal("X", Assert.Single(Assert.Single(explicitProperty.Children).Children).Name);
        var explicitField = Parse("record R(int X) { public int X = X; }");
        var field = Assert.Single(Assert.Single(explicitField.Children).Children);
        Assert.Equal("X", field.Name);
        Assert.Equal(OutlineKind.Field, field.Kind);
    }

    [Fact]
    public void DistinguishesGenericOverloadsExplicitImplementationsDelegatesAndConversions()
    {
        const string text = """
            class A<T>
            {
                void Run() {}
                void Run<U>() {}
                void IA.Run() {}
                void IB.Run() {}
                string IA.Label => "";
                public delegate T Convert<U>(U value);
                public static implicit operator int(A<T> a) => 0;
                public static implicit operator long(A<T> a) => 0;
            }
            """;
        var type = Assert.Single(Parse(text).Children);
        Assert.Equal("<T>", type.Signature);
        Assert.Equal(
            new[]
            {
                "Run() void", "Run<U>() void", "IA.Run() void", "IB.Run() void", "IA.Label string",
                "Convert<U>(U value) T", "implicit operator int(A<T> a)", "implicit operator long(A<T> a)"
            },
            type.Children.Select(n => n.Name + n.Signature));
        var method = type.Children[2];
        Assert.Equal("Run", text.Substring(method.NameSpan.Start, method.NameSpan.Length));
        Assert.Equal(2, OutlineSearch.Run(type, "operator", default).Matches.Count);
    }

    [Fact]
    public void LocalFunctionsRespectTheSharedDepthAndNodeBudget()
    {
        var deep = Parse("void Run() {" + string.Concat(Enumerable.Repeat("void More() {", OutlineProtocol.MaxDepth)));
        Assert.True(deep.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxDepth, deep.PathAt(deep.FullSpan.End - 1).Count());
        var wide = Parse("class A { void Run() {" + string.Concat(Enumerable.Repeat("void F() {}", OutlineParser.MaxNodes)) + "} }");
        Assert.True(wide.IsTruncated);
        Assert.Equal(OutlineParser.MaxNodes - 2, wide.Children[0].Children[0].Children.Count);
    }

    [Fact]
    public void CannotCopyAnIncompleteTopLevelGroupAtTheNodeLimit()
    {
        var text = string.Concat(Enumerable.Repeat("void F() {}", OutlineParser.MaxNodes));
        var root = Parse(text);
        var group = Assert.Single(root.Children);
        Assert.True(root.IsTruncated);
        Assert.True(group.IsTruncated);
        Assert.Null(OutlineSymbolText.Definition(group, index => text[index]));
    }

    [Fact]
    public void HandlesUnfinishedDeclarationsAndLimitsDeepTrees()
    {
        var root = Parse("class A { void Complete() {} public void ");
        Assert.Equal("Complete", Assert.Single(Assert.Single(root.Children).Children).Name);
        var deep = Parse(string.Concat(Enumerable.Repeat("class Nested { ", OutlineProtocol.MaxDepth + 1)));
        Assert.True(deep.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxDepth, deep.PathAt(deep.FullSpan.End - 2).Count());
    }

    [Fact]
    public void BoundsWideDocumentsAndHonorsCancellation()
    {
        var tree = CSharpSyntaxTree.ParseText(string.Concat(Enumerable.Repeat("class A {} ", OutlineParser.MaxNodes + 1)));
        var syntax = tree.GetRoot();
        Assert.Throws<OperationCanceledException>(() => CSharpOutline.Create(syntax, new CancellationToken(true)));
        var root = CSharpOutline.Create(syntax, CancellationToken.None);
        Assert.Equal(OutlineParser.MaxNodes, root.Children.Count);
        Assert.True(root.IsTruncated);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LocateRecoversLateFieldsAndOverloadsWithoutExpandingTheNormalOutline(bool script)
    {
        string prefix = script ? "" : "namespace Guide { class Map { ";
        string suffix = script ? "" : " } }";
        string text = prefix + string.Concat(Enumerable.Repeat("int skip; ", OutlineParser.MaxNodes))
            + "int first, last; int Run() => 1; int Run(int x) => x + 1;" + suffix;
        var format = script ? OutlineFormat.CSharpScript : OutlineFormat.CSharp;
        var syntax = CSharpOutline.Parse(SourceText.From(text), format, default).GetRoot();
        var original = CSharpOutline.Create(syntax, default);
        int caret = text.IndexOf("x + 1", StringComparison.Ordinal);
        int name = text.LastIndexOf("Run", StringComparison.Ordinal);
        Assert.True(original.IsTruncated);
        Assert.Null(original.FindDeclaration(new(name, 3)));

        var page = CSharpOutline.Locate(syntax, caret, default);
        var target = page.PathAt(caret).Last();
        Assert.Equal("Run", target.Name);
        Assert.Equal("(int x) int", target.Signature);
        Assert.Equal(name, target.NameSpan.Start);
        Assert.Same(target, page.FindDeclaration(new(name, 3)));
        Assert.Equal(script ? "Run" : "Guide.Map.Run", OutlineSymbolText.FullName(format, page, target, text.Substring));
        var container = script ? page : page.PathAt(caret).ElementAt(1);
        Assert.InRange(container.Children.Count, 2, 17);
        Assert.Equal(2, container.Children.Count(child => child.Name == "Run"));

        int fieldPosition = text.IndexOf("last", StringComparison.Ordinal);
        var field = CSharpOutline.Locate(syntax, fieldPosition, default).PathAt(fieldPosition).Last();
        Assert.Equal("last", field.Name);
        Assert.Equal(" int", field.Signature);
        Assert.Equal("int first, last;", text.Substring(field.DefinitionSpan.Start, field.DefinitionSpan.Length));
        Assert.Throws<OperationCanceledException>(() => CSharpOutline.Locate(syntax, caret, new CancellationToken(true)));
    }

    [Fact]
    public void LocateKeepsTheTopLevelGroupAndNestedLocalsPastTheDepthLimit()
    {
        int depth = OutlineProtocol.MaxDepth + 2;
        string text = "Start(); " + string.Concat(Enumerable.Repeat("void More() { ", depth))
            + "int Summit() => 42;" + new string('}', depth) + " class Next {}";
        int caret = text.IndexOf("42", StringComparison.Ordinal);
        var syntax = CSharpSyntaxTree.ParseText(text).GetRoot();
        Assert.True(CSharpOutline.Create(syntax, default).IsTruncated);
        var page = CSharpOutline.Locate(syntax, caret, default, "Entry");
        var path = page.PathAt(caret).ToArray();
        Assert.Equal(depth + 2, path.Length);
        Assert.Equal("Entry", path[0].Name);
        Assert.Equal(text.IndexOf(" class", StringComparison.Ordinal), path[0].FullSpan.End);
        Assert.Equal("Summit", path.Last().Name);
        Assert.Equal("() int", path.Last().Signature);
    }

    [Fact]
    public void LocatePreservesPositionalRecordPropertyRules()
    {
        const string text = "record R(int X, int Y) { public int X { get; init; } }";
        var syntax = CSharpSyntaxTree.ParseText(text).GetRoot();
        int x = text.IndexOf('X');
        int y = text.IndexOf('Y');
        Assert.Equal("R", CSharpOutline.Locate(syntax, x, default).PathAt(x).Last().Name);
        var property = CSharpOutline.Locate(syntax, y, default).PathAt(y).Last();
        Assert.Equal("Y", property.Name);
        Assert.Equal(OutlineKind.Property, property.Kind);
    }

    private static OutlineNode Parse(string source) =>
        CSharpOutline.Create(CSharpSyntaxTree.ParseText(source).GetRoot(), CancellationToken.None);
}
