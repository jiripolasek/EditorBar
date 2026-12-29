// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Management.Automation.Language;
using System.Text.RegularExpressions;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Worker;

internal static class PowerShellOutline
{
    public static void Write(string source, bool dataFile, BinaryWriter output, int? locatePosition = null)
    {
        // Blank leading directives so a following param block stays at the start of the script.
        // Mask other using and DSC keywords to avoid resolution without shifting offsets.
        const string directives = @"^([ \t]*using[ \t]+(?:namespace|module|assembly)\b[^;\r\n]*;?)|\b(?:using|configuration)\b";
        string input = Regex.Replace(source, directives, m => new string(m.Groups[1].Success ? ' ' : '_', m.Length),
            RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var script = Parser.ParseInput(input, out var tokens, out var errors);
        var visitor = new Visitor(input, tokens, dataFile, locatePosition);
        script.Visit(visitor);
        visitor.Write(output, errors);
    }

    private sealed class Visitor(string input, Token[] tokens, bool dataFile, int? locatePosition) : AstVisitor2
    {
        private readonly List<OutlineRow> _rows = [];
        private int _truncatedAt = -1;

        public void Write(BinaryWriter output, ParseError[] errors)
        {
            // Hashtable keys are visited together, before their nested values.
            this._rows.Sort((a, b) => a.Start.CompareTo(b.Start));
            if (errors.Length > 0)
            {
                this.RepairOverlaps();
                if (this._truncatedAt < 0)
                {
                    this._truncatedAt = Math.Min(input.Length, errors[0].Extent.StartOffset);
                }
            }

            OutlineRow.Write(output, this._rows, this._truncatedAt);
        }

        // Error recovery can extend a declaration into the next one.
        private void RepairOverlaps()
        {
            var path = new Stack<int>();
            for (int i = 0; i < this._rows.Count; i++)
            {
                var current = this._rows[i];
                while (path.Count > 0)
                {
                    int index = path.Peek();
                    var previous = this._rows[index];
                    if (current.End <= previous.End)
                    {
                        break;
                    }

                    if (current.Start < previous.End)
                    {
                        if (current.NameEnd <= previous.End)
                        {
                            this._rows[i] = current.WithEnd(previous.End);
                            break;
                        }

                        this._rows[index] = previous.WithEnd(Math.Max(previous.NameEnd, current.Start));
                    }

                    path.Pop();
                }

                path.Push(i);
            }
        }

        public override AstVisitAction VisitFunctionDefinition(FunctionDefinitionAst node) =>
            node.Parent is FunctionMemberAst ? AstVisitAction.Continue : this.Declaration(node, node.Name, OutlineKind.Function);

        public override AstVisitAction VisitTypeDefinition(TypeDefinitionAst node) =>
            this.Declaration(node, node.Name, node.IsEnum ? OutlineKind.Enum : OutlineKind.Class);

        public override AstVisitAction VisitFunctionMember(FunctionMemberAst node) =>
            this.Declaration(node, node.Name, OutlineKind.Method);

        public override AstVisitAction VisitPropertyMember(PropertyMemberAst node) =>
            this.Declaration(node, node.Name, node.Parent is TypeDefinitionAst { IsEnum: true } ? OutlineKind.Constant : OutlineKind.Property);

        public override AstVisitAction VisitHashtable(HashtableAst node)
        {
            if (!dataFile)
            {
                return AstVisitAction.Continue;
            }

            foreach (var pair in node.KeyValuePairs)
            {
                if (pair.Item1 is not StringConstantExpressionAst key)
                {
                    continue;
                }

                int start = key.Extent.StartOffset;
                int end = key.Extent.EndOffset;
                int quote = key.StringConstantType == StringConstantType.BareWord ? 0 : 1;
                if (this.Add(start, pair.Item2.Extent.EndOffset, start + quote, end - quote, OutlineKind.Property) == AstVisitAction.StopVisit)
                {
                    return AstVisitAction.StopVisit;
                }
            }

            return AstVisitAction.Continue;
        }

        private AstVisitAction Declaration(Ast node, string name, OutlineKind kind)
        {
            if (dataFile || string.IsNullOrEmpty(name))
            {
                return AstVisitAction.Continue;
            }

            int start = node.Extent.StartOffset;
            int end = node.Extent.EndOffset;
            // AST extents cover the declaration. Use tokens to find just its name.
            int low = 0;
            int high = tokens.Length;
            while (low < high)
            {
                int mid = (low + high) / 2;
                if (tokens[mid].Extent.StartOffset < start)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid;
                }
            }

            bool afterKeyword = node is not (TypeDefinitionAst or FunctionDefinitionAst);
            for (int i = low; i < tokens.Length; i++)
            {
                var token = tokens[i];
                int position = token.Extent.StartOffset;
                if (position >= end || token.Kind == TokenKind.LCurly)
                {
                    break;
                }

                if (!afterKeyword)
                {
                    afterKeyword = token.Kind is TokenKind.Class or TokenKind.Enum or TokenKind.Function or TokenKind.Filter or TokenKind.Workflow;
                    continue;
                }

                if (kind == OutlineKind.Property)
                {
                    if (token.Kind != TokenKind.Variable)
                    {
                        continue;
                    }

                    position++;
                }

                if (token.Extent.EndOffset - position == name.Length && string.CompareOrdinal(input, position, name, 0, name.Length) == 0 &&
                    (kind != OutlineKind.Method || (token.TokenFlags & TokenFlags.TypeName) == 0))
                {
                    return this.Add(start, end, position, token.Extent.EndOffset, kind);
                }
            }

            return AstVisitAction.Continue;
        }

        private AstVisitAction Add(int start, int end, int nameStart, int nameEnd, OutlineKind kind)
        {
            end = Math.Min(end, input.Length);
            if (nameStart >= nameEnd || nameEnd > end)
            {
                return AstVisitAction.Continue;
            }

            var row = new OutlineRow(start, end, nameStart, nameEnd, kind);
            if (!row.IsNear(locatePosition))
            {
                return AstVisitAction.Continue;
            }

            if (this._rows.Count >= OutlineProtocol.MaxNodes)
            {
                this._truncatedAt = start;
                return AstVisitAction.StopVisit;
            }

            this._rows.Add(row);
            return AstVisitAction.Continue;
        }
    }
}
