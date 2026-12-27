// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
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

    [Fact]
    public void OutlineUsesTheExtensionKeywordAndDistinguishesReceiverSignatures()
    {
        const string source = """
            public static class Extensions
            {
                extension<T>(T[] items)
                {
                    public T this[int index] => items[index];
                }

                extension(System.String)
                {
                    public static string Blank => "";
                }
            }
            """;
        var root = ParseOutline(source);
        var type = Assert.Single(root.Children);
        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, OutlineFormat.CSharp));
        var blocks = split.Containers(type);
        Assert.Equal(new[] { "<T>(T[] items)", "(System.String)" }, blocks.Select(node => node.Signature));
        Assert.All(blocks, block =>
        {
            Assert.Equal(OutlineKind.Class, block.Kind);
            Assert.Equal("extension", block.Name);
            Assert.Equal("extension", source.Substring(block.NameSpan.Start, block.NameSpan.Length));
            Assert.Same(block, root.Find(block.NameSpan));
        });
        var position = source.IndexOf("items[index]", StringComparison.Ordinal);
        var selection = split.At(position);
        Assert.Same(blocks[0], selection.Container);
        Assert.Same(Assert.Single(blocks[0].Children), selection.Member);
        Assert.Equal("this", selection.Member!.Name);
        Assert.Same(blocks[1], Assert.Single(OutlineSearch.Run(root, "System.String", default).Matches).Last());
    }

    [Fact]
    public void OutlineListsUnionCasesBeforeMembersAndPreservesOriginalTypeSpans()
    {
        const string source = """
            public union Result<T>(Dictionary<string, /* note */ T>, Error, string?)
            {
                public bool IsEmpty => Value is null;
            }
            """;
        var root = ParseOutline(source);
        var union = Assert.Single(root.Children);
        Assert.Equal(OutlineKind.Struct, union.Kind);
        Assert.Equal("Result", union.Name);
        Assert.Equal("<T>", union.Signature);
        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, OutlineFormat.CSharp));
        var members = split.Members(union);
        Assert.Equal(new[] { "Dictionary<string, T>", "Error", "string?", "IsEmpty" }, members.Select(node => node.Name));
        Assert.All(members.Take(3), item =>
        {
            Assert.Equal(OutlineKind.Field, item.Kind);
            Assert.Same(item, root.Find(item.NameSpan));
        });
        var first = members[0];
        Assert.Equal("Dictionary<string, /* note */ T>", source.Substring(first.NameSpan.Start, first.NameSpan.Length));
        var selection = split.At(source.IndexOf("note", StringComparison.Ordinal));
        Assert.Same(union, selection.Container);
        Assert.Same(first, selection.Member);
        Assert.Empty(OutlineSearch.Run(root, "note", default).Matches);
    }

    [Fact]
    public void OutlineSkipsMissingUnionCasesAndHandlesPartialDeclarationsWithoutCases()
    {
        var incomplete = Assert.Single(ParseOutline("union Result(int, ").Children);
        Assert.Equal("int", Assert.Single(incomplete.Children).Name);
        Assert.Empty(Assert.Single(ParseOutline("union Result(").Children).Children);
        var partial = Assert.Single(ParseOutline("partial union Result { public bool IsEmpty => Value is null; }").Children);
        Assert.Equal("IsEmpty", Assert.Single(partial.Children).Name);
    }

    private static OutlineNode ParseOutline(string source) =>
        CSharpOutline.Create(CSharpSyntaxTree.ParseText(source, Options).GetRoot(), CancellationToken.None);

    private static INamedTypeSymbol GetUnion(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source, Options);
        var declaration = tree.GetRoot().DescendantNodes().OfType<UnionDeclarationSyntax>().Single();
        var compilation = CSharpCompilation.Create("Unions", [tree]);
        return compilation.GetSemanticModel(tree).GetDeclaredSymbol(declaration)!;
    }
}
