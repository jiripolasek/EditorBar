// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using TreeSitter;

namespace JPSoftworks.EditorBar.Worker;

internal static class CFamilySymbols
{
    public static OutlineRow? Create(Node declaration, Node name, OutlineKind kind)
    {
        var scope = declaration.Parent;
        if (IsLocal(scope))
        {
            return null;
        }

        bool tag = kind is OutlineKind.Struct or OutlineKind.Class or OutlineKind.Enum;
        if (tag)
        {
            // Exclude type references and tags repeated by the typedef name.
            if ((declaration.GetChildForField("body") == null && declaration.NextSibling?.Type != ";") ||
                (scope?.Type == "type_definition" && scope.GetChildForField("declarator")?.Text == name.Text))
            {
                return null;
            }
        }

        var definition = declaration;
        while (scope?.Type is "template_declaration" or "friend_declaration")
        {
            definition = scope;
            scope = scope.Parent;
        }

        int start = definition.StartIndex;
        int end = definition.EndIndex;
        if (declaration.Type is "declaration" or "field_declaration" or "function_definition" or "type_definition")
        {
            while (scope?.Type is "preproc_if" or "preproc_ifdef" or "preproc_else" or "preproc_elif")
            {
                scope = scope.Parent;
            }

            if (scope?.Type is not ("translation_unit" or "declaration_list" or "field_declaration_list" or "linkage_specification"))
            {
                return null;
            }

            bool first = declaration.GetChildForField("declarator") == name;
            if (first && declaration.Type == "type_definition")
            {
                kind = GetTypedefKind(declaration, name);
            }

            // Keep the inline type body with its first alias in "typedef struct { ... } Point, *PPoint;".
            if (!first || (declaration.Type != "function_definition" && declaration.GetChildrenForField("declarator").Count > 1))
            {
                if (!first || declaration.Type != "type_definition")
                {
                    start = name.StartIndex;
                }

                end = name.EndIndex;
            }

            bool function = false;
            while (name.Type is "function_declarator" or "pointer_declarator" or "reference_declarator" or
                "array_declarator" or "init_declarator" or "parenthesized_declarator")
            {
                // The innermost declarator distinguishes a function from a function pointer.
                function = name.Type == "function_declarator";
                var inner = name.GetChildForField("declarator") ?? name.LastNamedChild;
                if (inner == null)
                {
                    return null;
                }

                name = inner;
            }

            if (function && declaration.Type != "type_definition")
            {
                kind = scope.Type == "field_declaration_list" || name.Type == "qualified_identifier"
                    ? OutlineKind.Method
                    : OutlineKind.Function;
            }
        }
        else if (tag && definition.NextSibling is { Type: ";" } semicolon)
        {
            end = semicolon.EndIndex;
        }
        else if (declaration.Type is "preproc_def" or "preproc_function_def")
        {
            while (end > name.EndIndex && declaration.Tree.Source[end - 1] is '\r' or '\n')
            {
                end--;
            }
        }

        if (name.IsMissing || name.IsError || name.StartIndex >= name.EndIndex)
        {
            return null;
        }

        return new OutlineRow(start, end, name.StartIndex, name.EndIndex, kind);
    }

    private static OutlineKind GetTypedefKind(Node declaration, Node name)
    {
        var type = declaration.GetChildForField("type");
        if (type?.GetChildForField("body") == null || (type.GetChildForField("name") is { } tag && tag.Text != name.Text))
        {
            return OutlineKind.TypeAlias;
        }

        return type.Type switch
        {
            "struct_specifier" or "union_specifier" => OutlineKind.Struct,
            "enum_specifier" => OutlineKind.Enum,
            "class_specifier" => OutlineKind.Class,
            _ => OutlineKind.TypeAlias
        };
    }

    private static bool IsLocal(Node? scope)
    {
        for (int i = 0; scope != null && i < OutlineProtocol.MaxDepth; i++, scope = scope.Parent)
        {
            switch (scope.Type)
            {
                case "compound_statement":
                case "function_definition":
                    return true;
                case "translation_unit":
                case "declaration_list":
                    return false;
            }
        }

        return false;
    }
}
