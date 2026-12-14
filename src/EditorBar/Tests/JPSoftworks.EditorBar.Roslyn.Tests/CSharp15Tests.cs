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

public sealed class CSharp15Tests
{
    private static readonly CSharpParseOptions Options = new(LanguageVersion.CSharp15);

    [Fact]
    public void UnionCasesAreSearchable()
    {
        const string source = "namespace Pets; class Cat {} class Dog {} union Pet(Cat, Dog);";
        var pet = GetUnion(source);

        var secondary = pet.GetTypeSecondaryName();

        Assert.Equal("(Cat, Dog) Pets", secondary);
        Assert.True(new SearchPatternMatcher("dog").IsMatch(secondary));
        Assert.True(new SearchPatternMatcher("Cat*Pets").IsMatch(secondary));
        Assert.Equal("Pet", pet.DeclaringSyntaxReferences.Single().GetSyntax().GetNavigationToken().Text);
    }

    [Fact]
    public void UnionCasesPreserveSourceTypes()
    {
        const string source = """
            using Error = System.Exception;
            using System.Collections.Generic;
            public union Result<T>(
                Dictionary<string, /* note */ T>,
                Error, // failure
                string?)
            {
                public bool IsEmpty => Value is null;
            }
            """;

        var secondary = GetUnion(source).GetTypeSecondaryName();

        Assert.Equal("(Dictionary<string, T>, Error, string?)", secondary);
        Assert.False(new SearchPatternMatcher("failure").IsMatch(secondary));
    }

    [Fact]
    public void PartialUnionFindsCasesInAnotherFile()
    {
        var body = CSharpSyntaxTree.ParseText("partial union Item { public bool IsEmpty => Value is null; }", Options);
        var cases = CSharpSyntaxTree.ParseText("partial union Item((int Id, string Name), string);", Options);
        var compilation = CSharpCompilation.Create("Items", [body, cases]);
        var declaration = body.GetRoot().DescendantNodes().OfType<UnionDeclarationSyntax>().Single();
        var item = compilation.GetSemanticModel(body).GetDeclaredSymbol(declaration)!;

        Assert.Equal("((int Id, string Name), string)", item.GetTypeSecondaryName());
    }

    [Fact]
    public void IncompleteUnionKeepsOnlyAvailableCases()
    {
        Assert.Equal("(int) Data", GetUnion("namespace Data; union Result(int, ").GetTypeSecondaryName());
        Assert.Equal("Data", GetUnion("namespace Data; union Result(").GetTypeSecondaryName());
    }

    [Fact]
    public void ClosedRecordKeepsNamespaceAndIdentifier()
    {
        const string source = "namespace Shapes; public closed record Shape;";
        var tree = CSharpSyntaxTree.ParseText(source, Options);
        var declaration = tree.GetRoot().DescendantNodes().OfType<RecordDeclarationSyntax>().Single();
        var symbol = CSharpCompilation.Create("Shapes", [tree]).GetSemanticModel(tree).GetDeclaredSymbol(declaration)!;

        Assert.Equal("Shapes", symbol.GetTypeSecondaryName());
        Assert.Equal("Shape", declaration.GetNavigationToken().Text);
    }

    [Fact]
    public void ExtensionIndexerTargetsThis()
    {
        const string source = """
            public static class Extensions
            {
                extension<T>(T[] items)
                {
                    [System.Obsolete]
                    public T this[string key] => items[key.Length];
                }
            }
            """;
        var root = CSharpSyntaxTree.ParseText(source, Options).GetRoot();
        var indexer = root.DescendantNodes().OfType<IndexerDeclarationSyntax>().Single();
        var block = Assert.IsType<ExtensionBlockDeclarationSyntax>(indexer.Parent);

        Assert.Equal(source.IndexOf("extension<", StringComparison.Ordinal), block.GetNavigationToken().SpanStart);
        Assert.Equal(source.IndexOf("this[", StringComparison.Ordinal), indexer.GetNavigationToken().SpanStart);
    }

    private static INamedTypeSymbol GetUnion(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source, Options);
        var declaration = tree.GetRoot().DescendantNodes().OfType<UnionDeclarationSyntax>().Single();
        var compilation = CSharpCompilation.Create("Unions", [tree]);
        return compilation.GetSemanticModel(tree).GetDeclaredSymbol(declaration)!;
    }
}
