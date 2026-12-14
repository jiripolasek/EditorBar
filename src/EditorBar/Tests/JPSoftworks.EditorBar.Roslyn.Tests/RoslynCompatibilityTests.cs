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

public sealed class RoslynCompatibilityTests
{
    [Fact]
    public void OrdinaryIndexerTargetsThis()
    {
        const string source = "class Table { [System.Obsolete] public int this[int row] => row; }";
        var indexer = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<IndexerDeclarationSyntax>().Single();

        Assert.Equal(source.IndexOf("this[", StringComparison.Ordinal), indexer.GetNavigationToken().SpanStart);
    }

    [Fact]
    public void RecordStructKeepsNamespaceAndIdentifier()
    {
        const string source = "namespace Shapes; public record struct Point(int X, int Y);";
        var tree = CSharpSyntaxTree.ParseText(source);
        var declaration = tree.GetRoot().DescendantNodes().OfType<RecordDeclarationSyntax>().Single();
        var compilation = CSharpCompilation.Create("Shapes", [tree]);
        var symbol = compilation.GetSemanticModel(tree).GetDeclaredSymbol(declaration)!;

        Assert.Equal("Shapes", symbol.GetTypeSecondaryName());
        Assert.Equal("Point", declaration.GetNavigationToken().Text);
    }
}
