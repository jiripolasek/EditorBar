// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Text;
using Newtonsoft.Json;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class OutlineSymbolText
{
    internal static string Name(OutlineNode node, Func<int, int, string> read) =>
        node.IsNameTruncated ? read(node.NameSpan.Start, node.NameSpan.Length) : node.Name;

    internal static string? FullName(OutlineFormat format, OutlineNode root, OutlineNode target, Func<int, int, string> read)
    {
        if (target is XmlOutlineParser.LocatedElement element)
        {
            return element.Source.FullName(read);
        }

        var path = new StringBuilder();
        if (format == OutlineFormat.Json)
        {
            path.Append('$');
        }

        string separator = format switch
        {
            OutlineFormat.Markdown or OutlineFormat.Html or OutlineFormat.Xml or OutlineFormat.Razor or
                OutlineFormat.Css or OutlineFormat.Scss or OutlineFormat.Less or
                OutlineFormat.Vue or OutlineFormat.Svelte or OutlineFormat.Dockerfile or OutlineFormat.CMake => " > ",
            OutlineFormat.Rust or OutlineFormat.Cpp => "::",
            _ => "."
        };

        foreach (var node in root.PathAt(target.NameSpan.Start))
        {
            string name = Name(node, read);
            if (node.Kind == OutlineKind.ArrayItem)
            {
                path.Append(name);
            }
            else if ((format is OutlineFormat.Json or OutlineFormat.Yaml) && !IsIdentifier(name))
            {
                // Preserve the original JSON string, including escapes and empty keys.
                string key = format == OutlineFormat.Json
                    ? read(node.NameSpan.Start - 1, node.NameSpan.Length + 2)
                    : JsonConvert.ToString(name);
                path.Append('[').Append(key).Append(']');
            }
            else
            {
                if (path.Length > 0)
                {
                    path.Append(separator);
                }

                path.Append(name);
            }

            if (node == target)
            {
                return path.ToString();
            }
        }

        return null;
    }

    internal static AnchorPointTextSpan? Definition(OutlineNode node, Func<int, char> characterAt)
    {
        var span = node.DefinitionSpan;
        if (node.IsTruncated || span.IsEmpty)
        {
            return null;
        }

        // Navigation spans can extend to the next heading or statement.
        int end = span.End;
        while (end > node.NameSpan.End && char.IsWhiteSpace(characterAt(end - 1)))
        {
            end--;
        }

        return new AnchorPointTextSpan(span.Start, end - span.Start);
    }

    private static bool IsIdentifier(string name) =>
        name.Length > 0 && !char.IsDigit(name[0]) && name.All(c => c == '_' || char.IsLetterOrDigit(c));
}
