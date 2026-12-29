// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using TreeSitter;

namespace JPSoftworks.EditorBar.Worker;

internal static class RazorSymbols
{
    internal const string Query = """
        [
            (element)
            (razor_section)
            (razor_block)
            (razor_page_directive)
            (razor_model_directive)
            (razor_using_directive)
            (razor_inject_directive)
            (razor_inherits_directive)
            (razor_implements_directive)
            (razor_layout_directive)
            (razor_typeparam_directive)
            (razor_namespace_directive)
            (razor_attribute_directive)
            (razor_rendermode_directive)
            (razor_comment)
            (ERROR)
            (class_declaration)
            (record_declaration)
            (struct_declaration)
            (interface_declaration)
            (enum_declaration)
            (enum_member_declaration)
            (delegate_declaration)
            (constructor_declaration)
            (method_declaration)
            (local_function_statement)
            (property_declaration)
            (event_declaration)
            (variable_declarator)
        ] @symbol
        """;

    public static OutlineRow? Create(Node node, string source)
    {
        int start = node.StartIndex;
        int end = node.EndIndex;
        if (start >= end)
        {
            return null;
        }

        switch (node.Type)
        {
            case "element":
                return Element(source, start, end);
            case "razor_block":
                int length = BlockNameLength(source, start);
                return length > 0 && start + length <= end
                    ? new OutlineRow(start, end, start, start + length, OutlineKind.Class)
                    : null;
            case "razor_section":
                return Named(node, node.FirstNamedChild, OutlineKind.Element);
            case "ERROR":
                // Razor Pages also permits @page without a route template.
                return end - start == 5 && StartsAt(source, start, "@page")
                    ? new OutlineRow(start, end, start, end, OutlineKind.Element)
                    : null;
            case "razor_comment":
                if (!IsTagHelperDirective(source, start))
                {
                    return null;
                }

                break;
            default:
                if (!node.Type.EndsWith("_directive", StringComparison.Ordinal))
                {
                    return Member(node, source);
                }

                break;
        }

        return new OutlineRow(start, end, start, end, OutlineKind.Element);
    }

    private static OutlineRow? Member(Node node, string source)
    {
        var scope = node.Parent;
        var definition = node;
        var kind = node.Type switch
        {
            "class_declaration" or "record_declaration" => OutlineKind.Class,
            "struct_declaration" => OutlineKind.Struct,
            "interface_declaration" => OutlineKind.Interface,
            "enum_declaration" => OutlineKind.Enum,
            "enum_member_declaration" => OutlineKind.Constant,
            "delegate_declaration" => OutlineKind.Delegate,
            "property_declaration" => OutlineKind.Property,
            "event_declaration" => OutlineKind.Event,
            _ => OutlineKind.Method
        };

        if (node.Type == "variable_declarator")
        {
            if (scope?.Parent is not { Type: "field_declaration" or "local_declaration_statement" or "event_field_declaration" } field)
            {
                return null;
            }

            // Keep individual spans for fields declared together.
            definition = scope.NamedChildren.Count == 2 ? field : node;
            scope = field.Parent;
            kind = field.Type == "event_field_declaration" ? OutlineKind.Event : OutlineKind.Field;
            for (var modifier = node.Parent?.PreviousNamedSibling; modifier?.Type == "modifier"; modifier = modifier.PreviousNamedSibling)
            {
                if (modifier.Text == "const")
                {
                    kind = OutlineKind.Constant;
                    break;
                }
            }
        }

        // Razor parses some component members as local declarations. Exclude real locals and @{ ... }.
        if (scope?.Type is not ("declaration_list" or "enum_member_declaration_list") &&
            (scope?.Type != "razor_block" || BlockNameLength(source, scope.StartIndex) == 0))
        {
            return null;
        }

        return Named(definition, node.GetChildForField("name"), kind);
    }

    private static OutlineRow? Named(Node definition, Node? name, OutlineKind kind) =>
        name == null || name.IsMissing || name.IsError || name.StartIndex >= name.EndIndex
            ? null
            : new OutlineRow(definition.StartIndex, definition.EndIndex, name.StartIndex, name.EndIndex, kind);

    // Razor's element node does not expose tag and attribute names.
    private static OutlineRow? Element(string source, int start, int end)
    {
        int tag = start + 1;
        int limit = Math.Min(end, tag + 4096);
        int position = TagEnd(source, tag, limit);
        if (source[start] != '<' || position == tag)
        {
            return null;
        }

        int nameStart = tag;
        int nameEnd = position;
        while (position < limit)
        {
            SkipSpaces(source, ref position, limit);
            if (position == limit || source[position] is '<' or '>' or '/')
            {
                break;
            }

            int key = position;
            while (position < limit && !char.IsWhiteSpace(source[position]) && source[position] is not ('=' or '<' or '>' or '/'))
            {
                position++;
            }

            int keyLength = position - key;
            SkipSpaces(source, ref position, limit);
            if (position == limit || source[position] != '=')
            {
                continue;
            }

            position++;
            SkipSpaces(source, ref position, limit);
            if (position == limit)
            {
                break;
            }

            char quote = source[position] is '"' or '\'' ? source[position++] : '\0';
            int value = position;
            while (position < limit && (quote != '\0'
                ? source[position] != quote
                : !char.IsWhiteSpace(source[position]) && source[position] is not ('<' or '>' or '/')))
            {
                position++;
            }

            int valueEnd = position;
            if (position == limit)
            {
                break;
            }

            if (quote != '\0')
            {
                position++;
            }

            SkipSpaces(source, ref value, valueEnd);
            if (value == valueEnd || source[value] == '@')
            {
                continue;
            }

            bool id = keyLength == 2 && string.Compare(source, key, "id", 0, 2, StringComparison.OrdinalIgnoreCase) == 0;
            if (id || (nameStart == tag && keyLength == 5 && string.Compare(source, key, "class", 0, 5, StringComparison.OrdinalIgnoreCase) == 0))
            {
                nameStart = value;
                nameEnd = valueEnd;
                if (id)
                {
                    break;
                }
            }
        }

        return new OutlineRow(start, end, nameStart, nameEnd, OutlineKind.Element);
    }

    // Only retry erroneous trees. Keep UTF-16 offsets so the original text supplies every label and span.
    public static Tree? Recover(Parser parser, string source)
    {
        char[]? repaired = null;
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] == '@' && StartsAt(source, i, "@*"))
            {
                int close = source.IndexOf("*@", i + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    break;
                }

                i = close + 1;
                continue;
            }

            if (source[i] == '@' && IsTagHelperDirective(source, i) && IsLineStart(source, i))
            {
                // Unsupported tag helper directives can consume the following markup as C# expressions.
                repaired ??= source.ToCharArray();
                repaired[i + 1] = '*';
                i += 2;
                while (i < source.Length && source[i] is not ('\r' or '\n'))
                {
                    repaired[i++] = ' ';
                }

                repaired[i - 2] = '*';
                repaired[i - 1] = '@';
                continue;
            }

            if (source[i] != '<')
            {
                continue;
            }

            int start = i;
            int tag = i + 1;
            int end = TagEnd(source, tag, source.Length);
            if (end == tag || end - tag > 6 || !SymbolOutline.VoidHtmlElements.Contains(source.Substring(tag, end - tag)))
            {
                continue;
            }

            // The grammar requires a self-closing slash even on HTML void elements.
            char quote = '\0';
            for (i = end; i < source.Length; i++)
            {
                char ch = source[i];
                if (quote != '\0')
                {
                    if (ch == quote)
                    {
                        quote = '\0';
                    }
                }
                else if (ch is '"' or '\'')
                {
                    quote = ch;
                }
                else if (ch == '<')
                {
                    i--;
                    break;
                }
                else if (ch == '>')
                {
                    if (source[i - 1] != '/')
                    {
                        repaired ??= source.ToCharArray();
                        for (int j = start + 2; j < i - 1; j++)
                        {
                            repaired[j] = ' ';
                        }

                        repaired[i - 1] = '/';
                    }

                    break;
                }
            }
        }

        return repaired == null ? null : parser.Parse(new string(repaired));
    }

    private static int TagEnd(string source, int position, int end)
    {
        while (position < end && !char.IsWhiteSpace(source[position]) && source[position] is not ('<' or '>' or '/'))
        {
            position++;
        }

        return position;
    }

    private static void SkipSpaces(string source, ref int position, int end)
    {
        while (position < end && char.IsWhiteSpace(source[position]))
        {
            position++;
        }
    }

    private static bool IsLineStart(string source, int position)
    {
        while (position > 0 && source[position - 1] is ' ' or '\t')
        {
            position--;
        }

        return position == 0 || source[position - 1] is '\r' or '\n';
    }

    private static bool IsTagHelperDirective(string source, int start) =>
        StartsAt(source, start, "@addTagHelper ") || StartsAt(source, start, "@removeTagHelper ") || StartsAt(source, start, "@tagHelperPrefix ");

    private static int BlockNameLength(string source, int start) =>
        StartsAt(source, start, "@code") ? 5 : StartsAt(source, start, "@functions") ? 10 : 0;

    private static bool StartsAt(string source, int start, string value) =>
        string.CompareOrdinal(source, start, value, 0, value.Length) == 0;
}
