// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.VisualBasic;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace JPSoftworks.EditorBar.Helpers;

internal static class VisualBasicOutline
{
    internal static OutlineNode Locate(SyntaxNode syntax, int position, CancellationToken cancellationToken) =>
        RoslynOutlineNode.Locate(syntax, position, cancellationToken, DescribeAt);

    private static OutlineNode? DescribeAt(SyntaxNode syntax)
    {
        if (syntax is VariableDeclaratorSyntax { Parent: FieldDeclarationSyntax field } declarator &&
            (field.Declarators.Count > 1 || declarator.Names.Count > 1))
        {
            // The final name owns the As clause. Earlier names have their own identifier ranges.
            return declarator.Names.Count == 0 ? null : DescribeField(field, declarator, declarator.Names[declarator.Names.Count - 1]);
        }

        if (syntax is ModifiedIdentifierSyntax { Parent: VariableDeclaratorSyntax { Parent: FieldDeclarationSyntax owner } variables } name &&
            variables.Names.Count > 1 && name != variables.Names[variables.Names.Count - 1])
        {
            return DescribeField(owner, variables, name);
        }

        // A method or property header also appears inside its block.
        if (syntax is not StatementSyntax member ||
            syntax.Parent is not (CompilationUnitSyntax or NamespaceBlockSyntax or TypeBlockSyntax or EnumBlockSyntax))
        {
            return null;
        }

        if (member is FieldDeclarationSyntax single)
        {
            return single.Declarators.Count == 1 && single.Declarators[0].Names.Count == 1
                ? DescribeField(single, single.Declarators[0], single.Declarators[0].Names[0])
                : null;
        }

        return Describe(member);
    }

    internal static OutlineNode Create(SyntaxNode syntax, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = new OutlineNode(string.Empty, OutlineKind.Section, default, 0, syntax.FullSpan.End);
        int remaining = OutlineParser.MaxNodes;
        if (syntax is CompilationUnitSyntax unit)
        {
            Visit(root, unit.Members, 1);
        }

        return root;

        void Visit(OutlineNode parent, SyntaxList<StatementSyntax> members, int depth)
        {
            foreach (var member in members)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (remaining == 0 || depth > OutlineProtocol.MaxDepth)
                {
                    parent.IsTruncated = true;
                    break;
                }

                if (member is FieldDeclarationSyntax field)
                {
                    foreach (var declarator in field.Declarators)
                    {
                        var type = TypeLabel(declarator.AsClause);
                        for (int i = 0; i < declarator.Names.Count; i++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (remaining == 0)
                            {
                                parent.IsTruncated = true;
                                return;
                            }

                            if (DescribeField(field, declarator, declarator.Names[i], type) is { } variable)
                            {
                                parent.Add(variable);
                                remaining--;
                            }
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
                    case NamespaceBlockSyntax ns:
                        Visit(node, ns.Members, depth + 1);
                        break;
                    case TypeBlockSyntax type:
                        Visit(node, type.Members, depth + 1);
                        break;
                    case EnumBlockSyntax enumeration:
                        Visit(node, enumeration.Members, depth + 1);
                        break;
                }

                parent.IsTruncated |= node.IsTruncated;
            }
        }
    }

    private static OutlineNode? DescribeField(
        FieldDeclarationSyntax field,
        VariableDeclaratorSyntax declarator,
        ModifiedIdentifierSyntax variable,
        string? type = null)
    {
        var identifier = variable.Identifier;
        if (identifier.IsMissing)
        {
            return null;
        }

        var kind = field.Modifiers.Any(SyntaxKind.ConstKeyword) ? OutlineKind.Constant : OutlineKind.Field;
        int end = variable == declarator.Names[declarator.Names.Count - 1] ? declarator.Span.End : variable.Span.End;
        var range = field.Declarators.Count == 1 && declarator.Names.Count == 1
            ? field.Span
            : TextSpan.FromBounds(variable.SpanStart, end);
        return new RoslynOutlineNode(identifier.ValueText, kind, identifier.Span, range, field.Span, type ?? TypeLabel(declarator.AsClause));
    }

    private static OutlineNode? Describe(StatementSyntax member)
    {
        // Block and single-line declarations share a header, but definitions include the whole block.
        var header = member switch
        {
            MethodBlockBaseSyntax block => block.BlockStatement,
            PropertyBlockSyntax block => block.PropertyStatement,
            EventBlockSyntax block => block.EventStatement,
            _ => member
        };

        return header switch
        {
            NamespaceBlockSyntax ns when !ns.NamespaceStatement.Name.IsMissing =>
                new RoslynOutlineNode(
                    ns.NamespaceStatement.Name.ToString(),
                    OutlineKind.Namespace,
                    ns.NamespaceStatement.Name.Span,
                    member.Span,
                    member.Span,
                    null),
            InterfaceBlockSyntax type => Named(type.InterfaceStatement.Identifier, OutlineKind.Interface),
            StructureBlockSyntax type => Named(type.StructureStatement.Identifier, OutlineKind.Struct),
            TypeBlockSyntax type => Named(type.BlockStatement.Identifier, OutlineKind.Class),
            EnumBlockSyntax type => Named(type.EnumStatement.Identifier, OutlineKind.Enum),
            EnumMemberDeclarationSyntax item => Named(item.Identifier, OutlineKind.Constant),
            DelegateStatementSyntax item => Named(item.Identifier, OutlineKind.Delegate, item.AsClause, item.TypeParameterList),
            MethodStatementSyntax method => Named(method.Identifier, OutlineKind.Method, method.AsClause, method.TypeParameterList),
            DeclareStatementSyntax method => Named(method.Identifier, OutlineKind.Method, method.AsClause),
            SubNewStatementSyntax ctor => Named(ctor.NewKeyword, OutlineKind.Method),
            OperatorStatementSyntax op => Named(op.OperatorToken, OutlineKind.Method, op.AsClause, prefix: "Operator "),
            PropertyStatementSyntax property => Named(property.Identifier, OutlineKind.Property, property.AsClause),
            EventStatementSyntax item => Named(item.Identifier, OutlineKind.Event, item.AsClause),
            _ => null
        };

        OutlineNode? Named(
            SyntaxToken token,
            OutlineKind kind,
            AsClauseSyntax? result = null,
            TypeParameterListSyntax? typeParameters = null,
            string prefix = "")
        {
            if (token.IsMissing)
            {
                return null;
            }

            var parameters = (header as MethodBaseSyntax)?.ParameterList;
            var signature = Label(typeParameters, 80) + Label(parameters, 120) + TypeLabel(result);
            return new RoslynOutlineNode(prefix + token.ValueText, kind, token.Span, member.Span, member.Span, signature);
        }
    }

    private static string? TypeLabel(AsClauseSyntax? clause)
    {
        if (clause is AsNewClauseSyntax { NewExpression: ObjectCreationExpressionSyntax creation })
        {
            return Label(creation.Type, 80) is { } name ? " As " + name : null;
        }

        return Label(clause, 80) is { } type ? " " + type : null;
    }

    private static string? Label(SyntaxNode? node, int limit) =>
        node != null && node.Span.Length <= limit ? node.ToString().Replace('\r', ' ').Replace('\n', ' ') : null;
}
