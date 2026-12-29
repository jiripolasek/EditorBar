// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace JPSoftworks.EditorBar.Helpers;

internal static class RoslynCompatibilityHelper
{
    private const string ExtensionTypeKindName = "Extension";

    internal static bool IsExtensionType(this INamedTypeSymbol typeSymbol)
    {
        return typeSymbol.TypeKind.ToString() == ExtensionTypeKindName;
    }

    internal static SyntaxToken GetNavigationToken(this SyntaxNode declaration)
    {
        return declaration switch
        {
            MethodDeclarationSyntax method => method.Identifier,
            ConstructorDeclarationSyntax constructor => constructor.Identifier,
            PropertyDeclarationSyntax property => property.Identifier,
            IndexerDeclarationSyntax indexer => indexer.ThisKeyword,
            EventDeclarationSyntax eventDeclaration => eventDeclaration.Identifier,
            BaseFieldDeclarationSyntax field => field.Declaration.Variables.First().Identifier,
            TypeDeclarationSyntax { Keyword.ValueText: "extension" } extensionBlock => extensionBlock.Keyword,
            BaseTypeDeclarationSyntax type => type.Identifier,
            DelegateDeclarationSyntax delegateDeclaration => delegateDeclaration.Identifier,
            _ => declaration.GetFirstToken()
        };
    }

    internal static string GetUnionCaseName(this TypeSyntax syntax) =>
        syntax.ReplaceTrivia(syntax.DescendantTrivia(), static (_, _) => default).NormalizeWhitespace().ToString();

    internal static string? GetTypeSecondaryName(this INamedTypeSymbol type)
    {
        var namespaceName = type.ContainingNamespace?.ToDisplayString();
        if (type.Language != LanguageNames.CSharp || type.TypeKind != TypeKind.Struct)
        {
            return namespaceName;
        }

        // Read the source spelling through syntax APIs available in Roslyn 4.4.
        foreach (var reference in type.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax() is not TypeDeclarationSyntax { Keyword.ValueText: "union" } declaration ||
                declaration.ChildNodes().OfType<ParameterListSyntax>().FirstOrDefault() is not { } cases)
            {
                continue;
            }

            var names = cases.Parameters.Select(static parameter => parameter.Type)
                .OfType<TypeSyntax>()
                .Where(static syntax => !syntax.IsMissing)
                .Select(static syntax => syntax.GetUnionCaseName());
            var caseList = string.Join(", ", names);
            if (caseList.Length > 0)
            {
                return type.ContainingNamespace is { IsGlobalNamespace: false }
                    ? $"({caseList}) {namespaceName}"
                    : $"({caseList})";
            }
        }

        return namespaceName;
    }
}
