// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using TreeSitter;

namespace JPSoftworks.EditorBar.Worker;

internal sealed class ComponentSymbols : IDisposable
{
    private DocumentParser? _script;
    private DocumentParser? _style;

    public void Dispose()
    {
        this._script?.Dispose();
        this._style?.Dispose();
    }

    internal static bool IsTopLevelBinding(Node declarator)
    {
        // Arrow functions and classes already have dedicated captures.
        if (declarator.GetChildForField("value")?.Type is "arrow_function" or "function_expression" or
            "generator_function" or "class")
        {
            return false;
        }

        var scope = declarator.Parent?.Parent;
        return scope?.Type == "program" || (scope?.Type == "export_statement" && scope.Parent?.Type == "program");
    }

    internal int Add(Node element, Node tag, List<OutlineRow> rows, int? locatePosition = null)
    {
        if (tag.Parent?.NextNamedSibling is not { Type: "raw_text" } body ||
            body.EndIndex > element.EndIndex || body.StartIndex >= body.EndIndex)
        {
            return -1;
        }

        if (locatePosition is { } position && (position < body.StartIndex || position >= body.EndIndex))
        {
            return -1;
        }

        int? relative = locatePosition - body.StartIndex;
        bool script = element.Type == "script_element";
        var language = LanguageOf(tag, script);
        if (language == null)
        {
            return -1;
        }

        if (language is OutlineFormat.Less or OutlineFormat.Scss)
        {
            var root = new OutlineNode(string.Empty, OutlineKind.Section, default, 0, body.EndIndex - body.StartIndex);
            StylesheetOutlineParser.Parse(body.Text, root, language.Value, default, relative);
            return AppendRules(root, body.StartIndex, rows);
        }

        // Retain at most one script and one stylesheet per cached component.
        ref var parser = ref (script ? ref this._script : ref this._style);
        if (relative.HasValue)
        {
            // Another block can own the cached parser and syntax tree.
            using var temporary = parser?.Format == language ? null : new DocumentParser(language.Value, componentScript: script);
            return (temporary ?? parser!).AddEmbedded(body.Text, body.StartIndex, rows, relative);
        }

        if (parser == null || parser.Format != language)
        {
            var replacement = new DocumentParser(language.Value, componentScript: script);
            parser?.Dispose();
            parser = replacement;
        }

        return parser.AddEmbedded(body.Text, body.StartIndex, rows);
    }

    private static OutlineFormat? LanguageOf(Node tag, bool script)
    {
        string? lang = null;
        string? type = null;
        for (var attribute = tag.NextNamedSibling; attribute != null; attribute = attribute.NextNamedSibling)
        {
            if (attribute.Type != "attribute" || attribute.FirstNamedChild is not { } key)
            {
                continue;
            }

            var name = key.Text.ToLowerInvariant();
            if (name == "src")
            {
                return null;
            }

            if (name is not ("type" or "lang"))
            {
                continue;
            }

            var value = attribute.LastNamedChild;
            if (value?.Type == "quoted_attribute_value")
            {
                value = value.FirstNamedChild;
            }

            if (value?.Type == "attribute_value")
            {
                if (name == "lang")
                {
                    lang = value.Text.ToLowerInvariant();
                }
                else
                {
                    type = value.Text.ToLowerInvariant();
                }
            }
        }

        return (script, lang ?? type) switch
        {
            (true, null or "js" or "javascript" or "jsx" or "module" or "text/javascript" or "application/javascript") => OutlineFormat.JavaScript,
            (true, "ts" or "typescript" or "text/typescript") => OutlineFormat.TypeScript,
            (true, "tsx") => OutlineFormat.Tsx,
            (false, null or "css" or "text/css") => OutlineFormat.Css,
            (false, "scss") => OutlineFormat.Scss,
            (false, "less") => OutlineFormat.Less,
            _ => null
        };
    }

    private static int AppendRules(OutlineNode parent, int offset, List<OutlineRow> rows)
    {
        foreach (var node in parent.Children)
        {
            var span = node.FullSpan;
            var name = node.NameSpan;
            if (rows.Count == OutlineProtocol.MaxNodes)
            {
                return offset + span.Start;
            }

            rows.Add(new OutlineRow(offset + span.Start, offset + span.End, offset + name.Start, offset + name.End, node.Kind));
            int truncatedAt = AppendRules(node, offset, rows);
            if (truncatedAt >= 0)
            {
                return truncatedAt;
            }
        }

        return parent.IsTruncated ? offset + parent.FullSpan.Start : -1;
    }
}
