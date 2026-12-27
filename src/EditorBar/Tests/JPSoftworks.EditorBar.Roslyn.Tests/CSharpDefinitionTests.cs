// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class CSharpDefinitionTests
{
    [Theory]
    [InlineData("First", "public int First = 1, Last = 2;")]
    [InlineData("Last", "public int First = 1, Last = 2;")]
    [InlineData("Changed", "public event System.Action Changed;")]
    [InlineData("Name", "public string Name { get; set; }")]
    [InlineData("Run", "[System.Obsolete] public void Run() { Helper(); }")]
    [InlineData("Helper", "private void Helper() => Run();")]
    [InlineData("Child", "class Child { int Value; }")]
    public async Task BreadcrumbAndListLocationsReturnTheSameDeclaration(string name, string expected)
    {
        const string text = "class Demo { public int First = 1, Last = 2; public event System.Action Changed; " +
            "public string Name { get; set; }\r\n    // previous comment\r\n    " +
            "[System.Obsolete] public void Run() { Helper(); } private void Helper() => Run(); class Child { int Value; } }";
        var tree = CSharpSyntaxTree.ParseText(text);
        var type = CSharpCompilation.Create("Example", [tree]).GetTypeByMetadataName("Demo")!;
        var symbol = Assert.Single(type.GetMembers(name));
        var declaration = Assert.Single(symbol.DeclaringSyntaxReferences).GetSyntax();

        Assert.Equal(expected, await SourceAsync(symbol, declaration.GetLocation()));
        Assert.Equal(expected, await SourceAsync(symbol, Assert.Single(symbol.Locations)));
    }

    [Fact]
    public async Task PartialDeclarationsUseTheClickedLocationEvenOnTheSameLine()
    {
        const string first = "partial class A { void One() {} }";
        const string second = "partial class A { void Two() {} }";
        const string third = "partial class A { void Three() {} }";
        var a = CSharpSyntaxTree.ParseText(first + " " + second, path: "A.cs");
        var b = CSharpSyntaxTree.ParseText(third, path: "B.cs");
        var symbol = CSharpCompilation.Create("Example", [a, b]).GetTypeByMetadataName("A")!;
        var locations = symbol.Locations.OrderBy(x => x.SourceTree!.FilePath).ThenBy(x => x.SourceSpan.Start);

        Assert.Equal(new[] { first, second, third }, await Task.WhenAll(locations.Select(location => SourceAsync(symbol, location))));
    }

    [Fact]
    public async Task PositionalPropertyUsesOnlyItsRecordParameter()
    {
        var tree = CSharpSyntaxTree.ParseText("public record Point(int X, int Y = 4);");
        var compilation = CSharpCompilation.Create("Example", [tree]);
        var symbol = compilation.GetTypeByMetadataName("Point")!.GetMembers("Y").OfType<IPropertySymbol>().Single();
        var parameter = tree.GetRoot().DescendantNodes().OfType<ParameterSyntax>().Last();

        Assert.Equal("int Y = 4", await SourceAsync(symbol, parameter.Identifier.GetLocation()));
    }

    [Fact]
    public async Task LocalFunctionStopsBeforeTheNextStatement()
    {
        var tree = CSharpSyntaxTree.ParseText("class A { void M() { int Add(int x) => x + 1; Add(1); } }");
        var syntax = tree.GetRoot().DescendantNodes().OfType<LocalFunctionStatementSyntax>().Single();
        var symbol = CSharpCompilation.Create("Example", [tree]).GetSemanticModel(tree).GetDeclaredSymbol(syntax)!;

        Assert.Equal("int Add(int x) => x + 1;", await SourceAsync(symbol, syntax.Identifier.GetLocation()));
    }

    [Fact]
    public async Task TopLevelStatementsExcludeUsingDirectivesAndTypes()
    {
        var tree = CSharpSyntaxTree.ParseText("using System;\nint x = 1;\nx++;\nclass C {}");
        var first = tree.GetRoot().DescendantNodes().OfType<GlobalStatementSyntax>().First();
        var symbol = CSharpCompilation.Create("Example", [tree]).GetSemanticModel(tree).GetEnclosingSymbol(first.SpanStart)!;

        Assert.Equal("int x = 1;\nx++;", await SourceAsync(symbol, first.GetLocation()));
        Assert.Null(await CSharpDefinition.GetSpanAsync(symbol, Location.None));
    }

    private static async Task<string> SourceAsync(ISymbol symbol, Location location)
    {
        var span = await CSharpDefinition.GetSpanAsync(symbol, location);
        Assert.True(span.HasValue);
        return (await location.SourceTree!.GetTextAsync()).ToString(span.Value);
    }
}
