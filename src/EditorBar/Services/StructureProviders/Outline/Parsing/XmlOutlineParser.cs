// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class XmlOutlineParser
{
    public static void Parse(string text, OutlineNode root, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var open = new List<(AnchorPointTextSpan Tag, OutlineNode Node)>();
        int skipped = 0;
        int count = 0;
        int position = 0;
        while (position < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = text.IndexOf('<', position);
            if (start < 0 || start + 1 == text.Length)
            {
                position = text.Length;
                break;
            }

            position = start + 1;
            if (text[position] is '!' or '?')
            {
                position = SkipMarkup(text, start, cancellationToken);
                continue;
            }

            bool closing = text[position] == '/';
            if (closing)
            {
                position++;
            }

            if (position == text.Length || (text[position] is not ('_' or ':' or >= '\u0080') && !char.IsLetter(text[position])))
            {
                continue;
            }

            var tag = ReadName(text, ref position);
            var (name, detail) = ReadAttributes(text, tag, ref position, cancellationToken);
            bool complete = position < text.Length && text[position] == '>';
            bool empty = complete && text[position - 1] == '/';
            if (complete)
            {
                position++;
            }

            if (skipped > 0)
            {
                if (closing)
                {
                    skipped--;
                }
                else if (complete && !empty)
                {
                    skipped++;
                }

                continue;
            }

            if (closing)
            {
                // Recover a matching parent even if a child has no closing tag yet.
                for (int i = open.Count - 1; i >= 0; i--)
                {
                    var candidate = open[i].Tag;
                    if (!text.AsSpan(candidate.Start, candidate.Length).SequenceEqual(text.AsSpan(tag.Start, tag.Length)))
                    {
                        continue;
                    }

                    while (open.Count > i + 1)
                    {
                        Close(start, incomplete: true);
                    }

                    Close(position, incomplete: !complete);
                    break;
                }

                continue;
            }

            if (count == OutlineParser.MaxNodes || open.Count == OutlineProtocol.MaxDepth)
            {
                root.IsTruncated = true;
                for (int i = open.Count - 1; i >= 0 && !open[i].Node.IsTruncated; i--)
                {
                    open[i].Node.IsTruncated = true;
                }

                if (count == OutlineParser.MaxNodes)
                {
                    position = start;
                    break;
                }

                skipped = complete && !empty ? 1 : 0;
                continue;
            }

            var span = name ?? tag;
            var (label, signature) = Describe(text, tag, name, detail);
            var node = new Element(label, span, start, position, signature)
            {
                IsNameTruncated = label.Length < span.Length,
                IsTruncated = !complete
            };
            (open.Count == 0 ? root : open[open.Count - 1].Node).Add(node);
            count++;
            if (complete && !empty)
            {
                open.Add((tag, node));
            }
        }

        while (open.Count > 0)
        {
            Close(position, incomplete: true);
        }

        void Close(int end, bool incomplete)
        {
            var node = open[open.Count - 1].Node;
            open.RemoveAt(open.Count - 1);
            node.EndAt(end);
            node.IsTruncated |= incomplete;
        }
    }

    internal static (OutlineNode Root, OutlineNode Target)? Locate(
        XmlBreadcrumbIndex index,
        int caret,
        AnchorPointTextSpan? openingTag,
        Func<int, int, string> read,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var element = index.ElementAt(openingTag?.Start ?? caret);
        if (element?.Annotation<XmlBreadcrumbIndex.ElementSource>() is not { } target ||
            target.Definition.IsEmpty || (openingTag.HasValue && openingTag != target.OpeningTag))
        {
            return null;
        }

        // Keep the entire reveal on one visual page. Full names use the detached source chain.
        var parents = new Stack<XmlBreadcrumbIndex.ElementSource>();
        for (var parent = target.Parent; parent != null && parents.Count < OutlineSearch.MaxTreeDepth - 1; parent = parent.Parent)
        {
            parents.Push(parent);
        }

        var scope = parents.Count > 0 ? parents.Peek() : target;
        var root = new OutlineNode(string.Empty, OutlineKind.Section, default, 0, scope.Definition.End) { IsTruncated = true };
        var current = root;
        foreach (var parent in parents)
        {
            var node = CreateNode(parent);
            current.Add(node);
            current = node;
        }

        OutlineNode? selected = null;
        foreach (var source in index.NearbySiblings(target))
        {
            if (source.Definition.IsEmpty)
            {
                continue;
            }

            var node = CreateNode(source);
            current.Add(node);
            if (source == target)
            {
                selected = node;
            }
        }

        return selected == null ? null : (root, selected);

        OutlineNode CreateNode(XmlBreadcrumbIndex.ElementSource source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var opening = source.OpeningTag;
            var text = read(opening.Start, opening.Length);
            int position = 1;
            var tag = ReadName(text, ref position);
            var (name, detail) = ReadAttributes(text, tag, ref position, cancellationToken);
            var span = name ?? tag;
            var (label, signature) = Describe(text, tag, name, detail);
            return new LocatedElement(source, label, new(opening.Start + span.Start, span.Length), signature)
            {
                IsNameTruncated = label.Length < span.Length
            };
        }
    }

    internal static string ElementName(string openingTag)
    {
        int position = 1;
        var tag = ReadName(openingTag, ref position);
        var name = ReadAttributes(openingTag, tag, ref position, default, nameOnly: true).Name ?? tag;
        return openingTag.Substring(name.Start, name.Length);
    }

    private static AnchorPointTextSpan ReadName(string text, ref int position)
    {
        int start = position;
        while (position < text.Length && (text[position] is '.' or '-' or '_' or ':' or >= '\u0080' || char.IsLetterOrDigit(text[position])))
        {
            position++;
        }

        return new AnchorPointTextSpan(start, position - start);
    }

    private static (AnchorPointTextSpan? Name, string? Detail) ReadAttributes(
        string text,
        AnchorPointTextSpan tagSpan,
        ref int position,
        CancellationToken cancellationToken,
        bool nameOnly = false)
    {
        var qualifiedTag = text.AsSpan(tagSpan.Start, tagSpan.Length);
        var tag = qualifiedTag.Slice(qualifiedTag.IndexOf(':') + 1);
        AnchorPointTextSpan? name = null;
        AnchorPointTextSpan? detail = null;
        AnchorPointTextSpan detailKey = default;
        string? operation = null;
        int priority = 0;
        while (position < text.Length && text[position] is not ('<' or '>'))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attribute = ReadName(text, ref position);
            if (attribute.IsEmpty)
            {
                position++;
                continue;
            }

            SkipSpace(text, ref position);
            if (position == text.Length || text[position] != '=')
            {
                continue;
            }

            position++;
            SkipSpace(text, ref position);
            if (position == text.Length || text[position] is not ('"' or '\''))
            {
                continue;
            }

            char quote = text[position++];
            int start = position;
            while (position < text.Length && text[position] != quote && text[position] != '<')
            {
                position++;
            }

            if (position == text.Length || text[position] != quote)
            {
                break;
            }

            int end = position++;
            var key = text.AsSpan(attribute.Start, attribute.Length);
            int rank = Priority(tag, key);
            bool showDetail = !nameOnly && IsDetail(tag, key);
            if (rank <= priority && !showDetail)
            {
                continue;
            }

            var raw = text.AsSpan(start, end - start).TrimStart();
            var value = raw.TrimEnd();
            if (value.IsEmpty)
            {
                continue;
            }

            var span = new AnchorPointTextSpan(end - raw.Length, value.Length);
            if (rank > priority && value.IndexOfAny('\r', '\n', '\t') < 0)
            {
                name = span;
                priority = rank;
                operation = !nameOnly && key is ("Include" or "Update" or "Remove") ? key.ToString() : null;
            }

            if (showDetail)
            {
                detail = span;
                detailKey = attribute;
            }
        }

        string? suffix = operation == null ? null : " " + operation;
        if (detail.HasValue && detail != name)
        {
            string value = Label(text, detail.Value).Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
            suffix += $" {Label(text, detailKey)}=\"{value}\"";
        }

        return (name, suffix);
    }

    internal static int Priority(ReadOnlySpan<char> tag, ReadOnlySpan<char> attribute)
    {
        int colon = attribute.IndexOf(':');
        if (colon >= 0 && attribute.Slice(0, colon).SequenceEqual("xmlns".AsSpan()))
        {
            return 0;
        }

        return attribute.Slice(colon + 1) switch
        {
            "Name" or "name" => 6,
            "Key" or "key" or "Id" or "id" => 5,
            "Class" when colon >= 0 => 4,
            "TaskName" when tag is "UsingTask" => 4,
            "Include" or "Update" or "Remove" or "Project" => 3,
            "Label" => 2,
            _ when IsXamlIdentity(tag, attribute.Slice(colon + 1)) => 1,
            _ => 0
        };
    }

    internal static bool IsDetail(ReadOnlySpan<char> tag, ReadOnlySpan<char> attribute) =>
        attribute switch
        {
            "Condition" => tag is "PropertyGroup" or "ItemGroup" or "ItemDefinitionGroup" or "ImportGroup" or "When" or "Target" or "Import",
            "Version" or "VersionOverride" => tag is "PackageReference" or "PackageVersion" or "PackageDownload",
            "AssemblyFile" or "AssemblyName" => tag is "UsingTask",
            _ => !attribute.StartsWith("xmlns:".AsSpan()) && IsXamlIdentity(tag, attribute.Slice(attribute.IndexOf(':') + 1))
        };

    private static bool IsXamlIdentity(ReadOnlySpan<char> tag, ReadOnlySpan<char> attribute) =>
        attribute switch
        {
            "TargetType" => tag is "Style" or "ControlTemplate",
            "DataType" => tag is "DataTemplate" or "HierarchicalDataTemplate",
            "Property" => tag is "Setter",
            "Source" => tag is "ResourceDictionary",
            _ => false
        };

    private static void SkipSpace(string text, ref int position)
    {
        while (position < text.Length && char.IsWhiteSpace(text[position]))
        {
            position++;
        }
    }

    // Treat declarations and their internal subsets as opaque. Never resolve entities.
    private static int SkipMarkup(string text, int start, CancellationToken cancellationToken)
    {
        var markup = text.AsSpan(start);
        if (markup.StartsWith("<?".AsSpan()))
        {
            return After(text, start + 2, "?>");
        }

        if (markup.StartsWith("<!--".AsSpan()))
        {
            return After(text, start + 4, "-->");
        }

        if (markup.StartsWith("<![CDATA[".AsSpan()))
        {
            return After(text, start + 9, "]]>");
        }

        int position = start + 2;
        int depth = 0;
        while (position < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            char c = text[position++];
            if (c is '"' or '\'')
            {
                int end = text.IndexOf(c, position);
                position = end < 0 ? text.Length : end + 1;
            }
            else if (c == '<' && text.AsSpan(position).StartsWith("!--".AsSpan()))
            {
                position = After(text, position + 3, "-->");
            }
            else if (c == '<' && position < text.Length && text[position] == '?')
            {
                position = After(text, position + 1, "?>");
            }
            else if (c == '[')
            {
                depth++;
            }
            else if (c == ']' && depth > 0)
            {
                depth--;
            }
            else if (c == '>' && depth == 0)
            {
                break;
            }
        }

        return position;
    }

    private static int After(string text, int start, string delimiter)
    {
        int end = text.IndexOf(delimiter, start, StringComparison.Ordinal);
        return end < 0 ? text.Length : end + delimiter.Length;
    }

    private static (string Label, string? Signature) Describe(
        string text,
        AnchorPointTextSpan tag,
        AnchorPointTextSpan? name,
        string? detail) =>
        (Label(text, name ?? tag), name == null ? detail : " <" + Label(text, tag) + ">" + detail);

    private static string Label(string text, AnchorPointTextSpan span)
    {
        int length = Math.Min(160, span.Length);
        if (length < span.Length && char.IsHighSurrogate(text[span.Start + length - 1]))
        {
            length--;
        }

        return text.Substring(span.Start, length);
    }

    internal sealed class LocatedElement(XmlBreadcrumbIndex.ElementSource source, string name, AnchorPointTextSpan span, string? signature)
        : OutlineNode(name, OutlineKind.Element, span, source.Definition.Start, source.Definition.End)
    {
        internal XmlBreadcrumbIndex.ElementSource Source { get; } = source;

        internal override string? Signature => signature;
    }

    private sealed class Element(string name, AnchorPointTextSpan span, int start, int end, string? signature)
        : OutlineNode(name, OutlineKind.Element, span, start, end)
    {
        internal override string? Signature => signature;
    }
}
