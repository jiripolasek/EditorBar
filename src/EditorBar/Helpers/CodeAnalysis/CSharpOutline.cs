// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace JPSoftworks.EditorBar.Helpers;

internal static class CSharpOutline
{
    internal static SyntaxTree Parse(SourceText source, OutlineFormat format, CancellationToken cancellationToken) =>
        CSharpSyntaxTree.ParseText(
            source,
            format == OutlineFormat.CSharpScript ? CSharpParseOptions.Default.WithKind(SourceCodeKind.Script) : null,
            cancellationToken: cancellationToken);

    internal static OutlineNode Locate(
        SyntaxNode syntax,
        int position,
        CancellationToken cancellationToken,
        string topLevelName = "Top-level statements")
    {
        HashSet<string>? explicitMembers = null;
        return RoslynOutlineNode.Locate(syntax, position, cancellationToken, DescribeAt);

        OutlineNode? DescribeAt(SyntaxNode node)
        {
            switch (node)
            {
                case GlobalStatementSyntax statement when statement.Parent is CompilationUnitSyntax unit &&
                    syntax.SyntaxTree.Options.Kind != SourceCodeKind.Script && statement.FullSpan.Contains(position):
                    var members = unit.Members;
                    int first = members.IndexOf(statement);
                    int last = first;
                    while (first > 0 && members[first - 1] is GlobalStatementSyntax)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        first--;
                    }

                    while (last + 1 < members.Count && members[last + 1] is GlobalStatementSyntax)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        last++;
                    }

                    var range = TextSpan.FromBounds(members[first].SpanStart, members[last].Span.End);
                    return CreateNode(topLevelName, OutlineKind.Method, members[first].GetFirstToken().Span, range);
                case LocalFunctionStatementSyntax local when !local.Identifier.IsMissing:
                    return DescribeLocal(local);
                case VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax field } variable
                    when field.Declaration.Variables.Count > 1:
                    return DescribeField(field, variable, TypeLabel(field.Declaration.Type));
                case BaseFieldDeclarationSyntax single when single.Declaration.Variables.Count == 1:
                    return DescribeField(single, single.Declaration.Variables[0], TypeLabel(single.Declaration.Type));
                case ParameterSyntax { Parent.Parent: TypeDeclarationSyntax type } parameter when type.Keyword.ValueText == "union":
                    return DescribeParameter(parameter, true, null);
                case ParameterSyntax { Parent.Parent: RecordDeclarationSyntax record } parameter:
                    explicitMembers ??= ExplicitMembers(record, cancellationToken);
                    return DescribeParameter(parameter, false, explicitMembers);
                case MemberDeclarationSyntax member:
                    return Describe(member);
                default:
                    return null;
            }
        }
    }

    internal static OutlineNode Create(SyntaxNode syntax, CancellationToken cancellationToken, string topLevelName = "Top-level statements")
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = new OutlineNode(string.Empty, OutlineKind.Section, default, 0, syntax.FullSpan.End);
        int remaining = OutlineParser.MaxNodes;
        if (syntax is CompilationUnitSyntax unit)
        {
            Visit(root, unit.Members, 1);
        }

        return root;

        bool CanAdd(OutlineNode parent, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (remaining > 0 && depth <= OutlineProtocol.MaxDepth)
            {
                return true;
            }

            parent.IsTruncated = true;
            return false;
        }

        void Visit(OutlineNode parent, IEnumerable<MemberDeclarationSyntax> members, int depth)
        {
            OutlineNode? globals = null;
            foreach (var member in members)
            {
                if (!CanAdd(parent, depth))
                {
                    if (globals != null && member is GlobalStatementSyntax)
                    {
                        globals.IsTruncated = true;
                    }

                    break;
                }

                if (member is GlobalStatementSyntax statement)
                {
                    // Scripts have their own file-level declarations.
                    if (syntax.SyntaxTree.Options.Kind != SourceCodeKind.Script && !statement.Span.IsEmpty)
                    {
                        if (globals == null)
                        {
                            globals = CreateNode(topLevelName, OutlineKind.Method, statement.GetFirstToken().Span, statement.Span);
                            parent.Add(globals);
                            remaining--;
                        }

                        globals.EndAt(statement.Span.End);
                        VisitLocals(globals, statement, depth + 1);
                        parent.IsTruncated |= globals.IsTruncated;
                    }

                    continue;
                }

                globals = null;
                if (member is BaseFieldDeclarationSyntax field)
                {
                    var typeName = TypeLabel(field.Declaration.Type);
                    foreach (var variable in field.Declaration.Variables)
                    {
                        if (!CanAdd(parent, depth))
                        {
                            break;
                        }

                        if (DescribeField(field, variable, typeName) is { } item)
                        {
                            parent.Add(item);
                            remaining--;
                        }
                    }

                    continue;
                }

                if (Describe(member) is not { } node)
                {
                    continue;
                }

                parent.Add(node);
                remaining--;
                switch (member)
                {
                    case BaseNamespaceDeclarationSyntax ns:
                        Visit(node, ns.Members, depth + 1);
                        break;
                    case TypeDeclarationSyntax type:
                        VisitParameters(node, type, depth + 1);
                        Visit(node, type.Members, depth + 1);
                        break;
                    case EnumDeclarationSyntax enumeration:
                        Visit(node, enumeration.Members, depth + 1);
                        break;
                    case BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax:
                        VisitLocals(node, member, depth + 1);
                        break;
                }

                parent.IsTruncated |= node.IsTruncated;
            }
        }

        void VisitLocals(OutlineNode parent, SyntaxNode scope, int depth)
        {
            foreach (var child in scope.DescendantNodes(static n => n is not LocalFunctionStatementSyntax))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (child is not LocalFunctionStatementSyntax local || local.Identifier.IsMissing)
                {
                    continue;
                }

                if (!CanAdd(parent, depth))
                {
                    break;
                }

                var node = DescribeLocal(local);
                parent.Add(node);
                remaining--;
                if (((SyntaxNode?)local.Body ?? local.ExpressionBody) is { } body)
                {
                    VisitLocals(node, body, depth + 1);
                    parent.IsTruncated |= node.IsTruncated;
                }
            }
        }

        void VisitParameters(OutlineNode parent, TypeDeclarationSyntax type, int depth)
        {
            bool union = type.Keyword.ValueText == "union";
            var list = union ? Parameters(type) : (type as RecordDeclarationSyntax)?.ParameterList;
            if (list == null)
            {
                return;
            }

            var explicitMembers = union ? null : ExplicitMembers(type, cancellationToken);
            foreach (var parameter in list.Parameters)
            {
                if (!CanAdd(parent, depth))
                {
                    break;
                }

                if (DescribeParameter(parameter, union, explicitMembers) is { } item)
                {
                    parent.Add(item);
                    remaining--;
                }
            }
        }
    }

    private static OutlineNode DescribeLocal(LocalFunctionStatementSyntax local)
    {
        var signature = Label(local.TypeParameterList) + Label(local.ParameterList) + TypeLabel(local.ReturnType);
        return new RoslynOutlineNode(local.Identifier.ValueText, OutlineKind.Function, local.Identifier.Span, local.Span, local.Span, signature);
    }

    private static OutlineNode? DescribeField(BaseFieldDeclarationSyntax field, VariableDeclaratorSyntax variable, string? typeName)
    {
        if (variable.Identifier.IsMissing)
        {
            return null;
        }

        var kind = field is EventFieldDeclarationSyntax ? OutlineKind.Event :
            field.Modifiers.Any(SyntaxKind.ConstKeyword) ? OutlineKind.Constant : OutlineKind.Field;
        var span = field.Declaration.Variables.Count == 1 ? field.Span : variable.Span;
        return new RoslynOutlineNode(variable.Identifier.ValueText, kind, variable.Identifier.Span, span, field.Span, typeName);
    }

    private static HashSet<string>? ExplicitMembers(TypeDeclarationSyntax type, CancellationToken cancellationToken)
    {
        HashSet<string>? names = null;
        foreach (var member in type.Members)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (member is PropertyDeclarationSyntax { ExplicitInterfaceSpecifier: null } property)
            {
                (names ??= new(StringComparer.Ordinal)).Add(property.Identifier.ValueText);
            }
            else if (member is FieldDeclarationSyntax field)
            {
                foreach (var variable in field.Declaration.Variables)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    (names ??= new(StringComparer.Ordinal)).Add(variable.Identifier.ValueText);
                }
            }
        }

        return names;
    }

    private static OutlineNode? DescribeParameter(ParameterSyntax parameter, bool union, HashSet<string>? explicitMembers)
    {
        if (union)
        {
            if (parameter.Type is not { IsMissing: false, Span.Length: > 0 } caseType)
            {
                return null;
            }

            var name = caseType.Span.Length <= 256 ? caseType.GetUnionCaseName() : caseType.GetFirstToken().ValueText;
            var item = CreateNode(name, OutlineKind.Field, caseType.Span, parameter.Span);
            item.IsNameTruncated = caseType.Span.Length > 256;
            return item;
        }

        var id = parameter.Identifier;
        if (id.IsMissing || id.Span.IsEmpty || explicitMembers?.Contains(id.ValueText) == true)
        {
            return null;
        }

        return new RoslynOutlineNode(id.ValueText, OutlineKind.Property, id.Span, parameter.Span, parameter.Span, TypeLabel(parameter.Type));
    }

    private static OutlineNode? Describe(MemberDeclarationSyntax member)
    {
        return member switch
        {
            BaseNamespaceDeclarationSyntax ns when !ns.Name.IsMissing =>
                CreateNode(ns.Name.ToString(), OutlineKind.Namespace, ns.Name.Span, member.Span),
            InterfaceDeclarationSyntax type => Named(type.Identifier, OutlineKind.Interface),
            StructDeclarationSyntax type => Named(type.Identifier, OutlineKind.Struct),
            RecordDeclarationSyntax record when record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) =>
                Named(record.Identifier, OutlineKind.Struct),
            TypeDeclarationSyntax { Keyword.ValueText: "extension" } block => Named(block.Keyword, OutlineKind.Class, Parameters(block)),
            TypeDeclarationSyntax { Keyword.ValueText: "union" } union => Named(union.Identifier, OutlineKind.Struct),
            TypeDeclarationSyntax type => Named(type.Identifier, OutlineKind.Class),
            EnumDeclarationSyntax type => Named(type.Identifier, OutlineKind.Enum),
            EnumMemberDeclarationSyntax item => Named(item.Identifier, OutlineKind.Constant),
            DelegateDeclarationSyntax item => Named(item.Identifier, OutlineKind.Delegate, item.ParameterList),
            MethodDeclarationSyntax method => Named(method.Identifier, OutlineKind.Method, method.ParameterList),
            ConstructorDeclarationSyntax ctor => Named(ctor.Identifier, OutlineKind.Method, ctor.ParameterList),
            DestructorDeclarationSyntax dtor => Named(dtor.Identifier, OutlineKind.Method, dtor.ParameterList, "~"),
            OperatorDeclarationSyntax op => Named(op.OperatorToken, OutlineKind.Method, op.ParameterList, "operator "),
            ConversionOperatorDeclarationSyntax op => Named(op.ImplicitOrExplicitKeyword, OutlineKind.Method, op.ParameterList),
            PropertyDeclarationSyntax property => Named(property.Identifier, OutlineKind.Property),
            IndexerDeclarationSyntax indexer => Named(indexer.ThisKeyword, OutlineKind.Property, indexer.ParameterList),
            EventDeclarationSyntax item => Named(item.Identifier, OutlineKind.Event),
            _ => null
        };

        OutlineNode? Named(SyntaxToken token, OutlineKind kind, BaseParameterListSyntax? parameters = null, string prefix = "")
        {
            if (token.IsMissing || token.Span.IsEmpty)
            {
                return null;
            }

            var explicitInterface = member switch
            {
                MethodDeclarationSyntax method => method.ExplicitInterfaceSpecifier,
                BasePropertyDeclarationSyntax property => property.ExplicitInterfaceSpecifier,
                _ => null
            };
            var generics = member switch
            {
                MethodDeclarationSyntax method => method.TypeParameterList,
                DelegateDeclarationSyntax delegateType => delegateType.TypeParameterList,
                TypeDeclarationSyntax type => type.TypeParameterList,
                _ => null
            };
            var result = member switch
            {
                MethodDeclarationSyntax method => method.ReturnType,
                DelegateDeclarationSyntax delegateType => delegateType.ReturnType,
                BasePropertyDeclarationSyntax property => property.Type,
                _ => null
            };
            string name = Label(explicitInterface) + prefix + token.ValueText;
            string signature = member is ConversionOperatorDeclarationSyntax conversion
                ? " operator" + TypeLabel(conversion.Type) + Label(parameters)
                : Label(generics) + Label(parameters) + TypeLabel(result);
            return new RoslynOutlineNode(name, kind, token.Span, member.Span, member.Span, signature);
        }
    }

    // Extension blocks and unions are newer than the VSIX's Roslyn 4.4 baseline.
    private static ParameterListSyntax? Parameters(TypeDeclarationSyntax type) =>
        type.ChildNodes().OfType<ParameterListSyntax>().FirstOrDefault();

    private static string? Label(SyntaxNode? node, int limit = 120) =>
        node != null && node.Span.Length <= limit ? node.ToString().Replace('\r', ' ').Replace('\n', ' ') : null;

    private static string? TypeLabel(TypeSyntax? type) => Label(type, 80) is { } label ? " " + label : null;

    private static OutlineNode CreateNode(string name, OutlineKind kind, TextSpan identifier, TextSpan declaration) =>
        new(name, kind, new(identifier.Start, identifier.Length), declaration.Start, declaration.End);
}
