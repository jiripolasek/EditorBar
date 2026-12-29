// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace JPSoftworks.EditorBar.Helpers;

internal static class CSharpDefinition
{
    internal const string TopLevelStatementMainMethodName = "<Main>$";

    internal static async Task<TextSpan?> GetSpanAsync(ISymbol symbol, Location location)
    {
        if (symbol.Language != LanguageNames.CSharp || location.SourceTree is not { } tree ||
            await tree.GetRootAsync().ConfigureAwait(false) is not CompilationUnitSyntax root)
        {
            return null;
        }

        if (symbol is IMethodSymbol { Name: TopLevelStatementMainMethodName })
        {
            var statements = root.Members.OfType<GlobalStatementSyntax>();
            return statements.FirstOrDefault() is { } first
                ? TextSpan.FromBounds(first.SpanStart, statements.Last().Span.End)
                : null;
        }

        // Breadcrumb locations span declarations, while member lists use identifier locations.
        var node = root.FindNode(location.SourceSpan, getInnermostNodeForTie: true);
        foreach (var ancestor in node.AncestorsAndSelf())
        {
            if (ancestor is MemberDeclarationSyntax or LocalFunctionStatementSyntax or AccessorDeclarationSyntax ||
                (ancestor is ParameterSyntax && symbol is IPropertySymbol))
            {
                return ancestor.Span;
            }
        }

        return null;
    }
}
