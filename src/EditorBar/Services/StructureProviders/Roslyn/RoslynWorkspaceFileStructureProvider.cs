// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Threading;
using JPSoftworks.EditorBar.Helpers;
using Microsoft;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text.Editor;
using CompilationUnitSyntax = Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Roslyn;

/// <summary>
/// Provides file structure information for Roslyn workspace documents. It retrieves the structure based on the current
/// text view and caret position.
/// </summary>
internal class RoslynWorkspaceFileStructureProvider
{
    private readonly ITextView _textView;

    /// <summary>
    /// Initializes a new instance of the <see cref="RoslynWorkspaceFileStructureProvider" />
    /// class.
    /// </summary>
    /// <param name="textView">The text view associated with the workspace.</param>
    public RoslynWorkspaceFileStructureProvider(ITextView textView)
    {
        Requires.NotNull(textView);

        this._textView = textView;
    }

    public async Task<StructureNavModel> GetFileStructureAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var sourceTextContainer = this._textView.TextBuffer!.AsTextContainer();
        if (this._textView.TextBuffer == null || !Workspace.TryGetWorkspace(sourceTextContainer, out var workspace))
        {
            return new StructureNavModel(false, []);
        }

        // DocumentId can be tied to Document (which is of type Document) or to AdditionalDocument or AnalyzerConfigDocument (both are of type TextDocument)
        // Only Document can be parsed and analyzed by Roslyn, so we need to find the right type of document to work with
        var documentId = workspace.GetDocumentIdInCurrentContext(sourceTextContainer);
        var textDocument = workspace.CurrentSolution.GetDocument(documentId)
                           ?? workspace.CurrentSolution.GetAdditionalDocument(documentId)
                           ?? workspace.CurrentSolution.GetAnalyzerConfigDocument(documentId);

        if (textDocument == null || string.IsNullOrWhiteSpace(textDocument.FilePath!))
        {
            // now, let's panic
            return new StructureNavModel(false, []);
        }

        var document = textDocument as Document;
        var supportsCodeAnalysis = document is { SupportsSyntaxTree: true, SupportsSemanticModel: true };
        var canHaveItems = supportsCodeAnalysis && this._textView.Caret != null;

        // 2) get symbol under the caret
        IEnumerable<BaseStructureModel> breadcrumbs = canHaveItems
            ? await FileStructureHelper.GetStructureBreadcrumbsAsync(
                this._textView.Caret!.Position,
                document!,
                cancellationToken)
            : [];

        cancellationToken.ThrowIfCancellationRequested();

        return new StructureNavModel(canHaveItems, breadcrumbs);
    }

    public async Task<ImmutableList<FileStructureElementModel>> GetChildItemsAsync(
        BaseStructureModel parentModel,
        CancellationToken cancellationToken)
    {
        var sourceTextContainer = this._textView.TextBuffer!.AsTextContainer();
        if (this._textView.TextBuffer == null || !Workspace.TryGetWorkspace(sourceTextContainer, out var workspace))
        {
            return ImmutableList<FileStructureElementModel>.Empty;
        }

        var documentId = workspace.GetDocumentIdInCurrentContext(sourceTextContainer);
        if (documentId == null)
        {
            return ImmutableList<FileStructureElementModel>.Empty;
        }

        return parentModel switch
        {
            FileModel fileModel => await GetFileContentAsync(fileModel, workspace, documentId, cancellationToken),
            TypeModel typeModel => await GetChildrenInTypeAsync(typeModel, workspace, documentId, cancellationToken),
            _ => ImmutableList<FileStructureElementModel>.Empty
        };
    }

    private static async Task<ImmutableList<FileStructureElementModel>> GetFileContentAsync(
        FileModel fileModel,
        Workspace workspace,
        DocumentId documentId,
        CancellationToken cancellationToken)
    {
        // filter out locations in the another file; we still can get multiple instances of the same symbol in the same file
        // this is different from how members are filtered, but until I have better UI for partial types it's the best solution
        var types = (await GetAllTypesInDocumentAsync(workspace, documentId, cancellationToken))
            .Distinct(SymbolEqualityComparer.Default)
            .Where(FilterSourceMembers)
            .Where(FilterOutIdeGenerated);

        var result = types
            .SelectMany(
                symbol => symbol.Locations.Where(LocationIsInThisDocument),
                static (symbol, location) => new SymbolFileStructureElementModel(symbol, location)
                {
                    NavigationAction = textView =>
                        textView.GetCodeNavigationService()
                            .NavigateToSymbolDeclarationInCurrentViewAsync(symbol, location)
                            .FireAndForget()
                })
            .Cast<FileStructureElementModel>()
            .ToImmutableList();

        return result;

        bool LocationIsInThisDocument(Location location)
        {
            return location.IsInSource &&
                   PathUtils.Equals(location.SourceTree?.FilePath, fileModel.AnchorPoint.FilePath);
        }
    }

    private static bool FilterOutIdeGenerated(ISymbol symbol)
    {
        // For Razor views we have to reaaaaly specific. I've no idea how to do this better.
        // Razor view files are generated by the Razor compiler and are not part of the solution. The file path doesn't actually exists in the file system.
        // Unfortunatelly the real code from *.razor file is mixed with generated code (like __o, __RazorDirectiveTokenHelpers__, BuildRenderTree, etc.).

        // 1) Filter out entirely if is in razor generated file (ide.g.) && has specific name:
        //     - __RazorDirectiveTokenHelpers__
        //     - __o
        //     - BuildRenderTree
        if (symbol is IMethodSymbol or IFieldSymbol && symbol.Locations.Length == 1 &&
            symbol.Locations[0].SourceTree?.FilePath.Contains("ide.g.") == true)
        {
            if (symbol.Name is "__RazorDirectiveTokenHelpers__" or "__o" or "BuildRenderTree")
            {
                return false;
            }
        }

        return true;
    }

    private static async Task<ImmutableList<FileStructureElementModel>> GetChildrenInTypeAsync(
        TypeModel typeModel,
        Workspace workspace,
        DocumentId documentId,
        CancellationToken cancellationToken)
    {
        // Prefer resolving by the anchor (works for extension blocks + normal types).
        // Fallback to old metadata-name lookup for safety.
        var typeSymbol =
            await TryResolveTypeSymbolByAnchorAsync(typeModel, workspace, documentId, cancellationToken)
            ?? await FileStructureHelper.GetSymbolByNameAsync(workspace, documentId, typeModel.FullName, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        if (typeSymbol is null)
        {
            return ImmutableList<FileStructureElementModel>.Empty;
        }

        var members = typeSymbol.GetMembers()
            .Where(FilterSourceMembers)
            .Where(FilterOutIdeGenerated);

        return members
            .SelectMany(static member =>
            {
                if (member is IMethodSymbol { IsPartialDefinition: true } methodSymbol)
                {
                    // add both parts of the partial method (if present)
                    var parts = new List<ISymbol> { methodSymbol };
                    if (methodSymbol.PartialDefinitionPart != null &&
                        !SymbolEqualityComparer.Default.Equals(methodSymbol, methodSymbol.PartialDefinitionPart))
                    {
                        parts.Add(methodSymbol.PartialDefinitionPart);
                    }

                    if (methodSymbol.PartialImplementationPart != null &&
                        !SymbolEqualityComparer.Default.Equals(methodSymbol, methodSymbol.PartialImplementationPart))
                    {
                        parts.Add(methodSymbol.PartialImplementationPart);
                    }

                    return parts;
                }

                return [member];
            })
            .SelectMany(
                static member => member.Locations,
                static (symbol, location) => new SymbolFileStructureElementModel(symbol, location)
                {
                    NavigationAction = view => view.GetCodeNavigationService()
                        .NavigateToSymbolDeclarationInCurrentViewAsync(symbol)
                        .FireAndForget()
                })
            .Cast<FileStructureElementModel>()
            .ToImmutableList();
    }

    private static async Task<INamedTypeSymbol?> TryResolveTypeSymbolByAnchorAsync(
        TypeModel typeModel,
        Workspace workspace,
        DocumentId documentId,
        CancellationToken cancellationToken)
    {
        var document = workspace.CurrentSolution.GetDocument(documentId);
        if (document is null)
        {
            return null;
        }

        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return null;
        }

        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (semanticModel is null)
        {
            return null;
        }

        // map syntax nodes
        if (!TryGetAnchorTextSpan(typeModel.AnchorPoint, out var anchorSpan))
        {
            return null;
        }

        var node = root.FindNode(anchorSpan, getInnermostNodeForTie: true);

        // Resolve the nearest declared type from the anchor so newer Roslyn nodes
        // (for example extension blocks) keep working even when we compile against an older API surface.
        foreach (var candidate in node.AncestorsAndSelf())
        {
            if (semanticModel.GetDeclaredSymbol(candidate, cancellationToken) is INamedTypeSymbol declaredTypeSymbol)
            {
                return declaredTypeSymbol;
            }
        }

        return null;
    }

    private static bool TryGetAnchorTextSpan(AnchorPoint anchorPoint, out TextSpan span)
    {
        span = new TextSpan(anchorPoint.TextSpan.Start, anchorPoint.TextSpan.Length);
        return true;
    }

    private static bool FilterSourceMembers(ISymbol member)
    {
        // (1) Exclude compiler-synthesized members (like auto-property backing fields)
        if (member.IsImplicitlyDeclared)
        {
            return false;
        }

        // (2) Only keep members declared in source
        if (!member.Locations.Any(static loc => loc.IsInSource))
        {
            return false;
        }

        // (3) Exclude getters/setters and add/remove event methods
        if (member is IMethodSymbol methodSymbol)
        {
            switch (methodSymbol.MethodKind)
            {
                case MethodKind.PropertyGet:
                case MethodKind.PropertySet:
                case MethodKind.EventAdd:
                case MethodKind.EventRemove:
                    return false;
            }
        }

        // Passed all checks
        return true;
    }

    private static async Task<IList<ISymbol>> GetAllTypesInDocumentAsync(
        Workspace workspace,
        DocumentId documentId,
        CancellationToken cancellationToken)
    {
        var document = workspace.CurrentSolution.GetDocument(documentId);
        if (document == null)
        {
            return [];
        }

        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (semanticModel == null)
        {
            return [];
        }

        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        switch (document.Project.Language)
        {
            case LanguageNames.CSharp:
                {
                    // detect top level statements file first
                    if (root is CompilationUnitSyntax compilationUnit &&
                        compilationUnit.Members.FirstOrDefault() is GlobalStatementSyntax firstGlobalStatementSyntax)
                    {
                        // this is top level statements file, we don't want to show types here, only method
                        return semanticModel.GetEnclosingSymbol(firstGlobalStatementSyntax.SpanStart, cancellationToken) is not
                            IMethodSymbol
                            topLevelMainMethodSymbol
                            ? []
                            : [topLevelMainMethodSymbol];
                    }

                    // get document types
                    var types = GetNonTypeTypeContainers(root).Where(static syntaxNode =>
                        syntaxNode is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax);
                    var symbols = types.Select(syntaxNode => semanticModel.GetDeclaredSymbol(syntaxNode, cancellationToken))
                        .OfType<ISymbol>()
                        .ToList();

                    return symbols;
                }

            case LanguageNames.VisualBasic:
                {
                    // Ensure the document is a VB.NET file by trying to cast the root.
                    if (root is not Microsoft.CodeAnalysis.VisualBasic.Syntax.CompilationUnitSyntax)
                    {
                        return [];
                    }

                    // Retrieve all descendant nodes that represent VB.NET type declarations.
                    // In VB.NET, these include classes, structures, interfaces, modules, enums, and delegates.
                    var typeNodes = root.DescendantNodes().Where(static node =>
                        node is TypeBlockSyntax or EnumBlockSyntax or DelegateStatementSyntax);

                    // Use the semantic model to retrieve the declared symbol for each type node.
                    var symbols = typeNodes.Select(node => semanticModel.GetDeclaredSymbol(node, cancellationToken))
                        .OfType<ISymbol>()
                        .ToList();

                    return symbols;
                }

            default:
                return [];
        }
    }

    private static IEnumerable<SyntaxNode> GetNonTypeTypeContainers(SyntaxNode? rootNode)
    {
        if (rootNode == null)
        {
            return [];
        }

        // return descendants that are not types, but can contain types - root + namespaces
        SyntaxNode[] roots =
            [rootNode, .. rootNode.DescendantNodes().Where(static t => t is BaseNamespaceDeclarationSyntax)];
        return roots.SelectMany(static t =>
            t.ChildNodes().Where(static node => node is not BaseNamespaceDeclarationSyntax));
    }
}
