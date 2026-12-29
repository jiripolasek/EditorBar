// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal sealed class XmlBreadcrumbIndex
{
    private readonly List<(int Position, XElement? Current)> _changes = [];

    internal XDocument Document { get; }

    internal sealed class ElementSource(int start, int openingEnd, ElementSource? parent, int siblingIndex)
    {
        private int _length;

        internal AnchorPointTextSpan OpeningTag { get; } = new(start, openingEnd - start);

        internal ElementSource? Parent { get; } = parent;

        internal int SiblingIndex { get; } = siblingIndex;

        internal AnchorPointTextSpan Definition => new(this.OpeningTag.Start, this._length);

        internal void Close(int end) => this._length = end - this.OpeningTag.Start;

        internal string FullName(Func<int, int, string> read)
        {
            var names = new Stack<string>();
            for (ElementSource? source = this; source != null; source = source.Parent)
            {
                var tag = source.OpeningTag;
                names.Push(XmlOutlineParser.ElementName(read(tag.Start, tag.Length)));
            }

            return string.Join(" > ", names);
        }
    }

    internal XmlBreadcrumbIndex(string text, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            this.Document = XDocument.Parse(text, LoadOptions.PreserveWhitespace | LoadOptions.SetBaseUri | LoadOptions.SetLineInfo);
        }
        catch (XmlException)
        {
            this.Document = new XDocument();
            return;
        }

        // Reading the existing tree exposes end-tag line info without reparsing the source.
        using var reader = this.Document.CreateReader();
        using var elements = this.Document.Descendants().GetEnumerator();
        int line = 1;
        int lineStart = 0;
        var siblings = new List<SiblingCounts>();
        int depth = 0;
        XElement? open = null;
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.NodeType == XmlNodeType.Element && elements.MoveNext())
            {
                var element = elements.Current;
                int name = Offset((IXmlLineInfo)reader);
                if (depth == siblings.Count)
                {
                    siblings.Add(new SiblingCounts());
                }

                int siblingIndex = siblings[depth].Next(element.Name);
                if (!element.IsEmpty)
                {
                    depth++;
                    open = element;
                }

                // An element expanded from a DTD may not have a source tag.
                if (name <= 0 || text[name - 1] != '<')
                {
                    continue;
                }

                int openingEnd = AfterTag(text, name);
                var source = new ElementSource(name - 1, openingEnd, element.Parent?.Annotation<ElementSource>(), siblingIndex);
                element.AddAnnotation(source);
                this._changes.Add((name - 1, element));
                RememberPrefix(element, name);
                foreach (var attribute in element.Attributes())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (attribute.Name.Namespace != XNamespace.None)
                    {
                        RememberPrefix(attribute, Offset(attribute));
                    }
                }

                if (element.IsEmpty)
                {
                    source.Close(openingEnd);
                    this._changes.Add((openingEnd, element.Parent));
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement && open != null)
            {
                int name = Offset((IXmlLineInfo)reader);
                if (name >= 2 && text[name - 2] == '<' && text[name - 1] == '/')
                {
                    int end = AfterTag(text, name);
                    open.Annotation<ElementSource>()?.Close(end);
                    this._changes.Add((end, open.Parent));
                }

                if (depth < siblings.Count)
                {
                    siblings[depth].Reset();
                }

                depth--;
                open = open.Parent;
            }
        }

        int Offset(IXmlLineInfo location)
        {
            if (location.LineNumber < line)
            {
                return -1;
            }

            while (line < location.LineNumber)
            {
                int end = text.AsSpan(lineStart).IndexOfAny('\r', '\n');
                if (end < 0)
                {
                    return -1;
                }

                lineStart += end + 1;
                if (text[lineStart - 1] == '\r' && lineStart < text.Length && text[lineStart] == '\n')
                {
                    lineStart++;
                }

                line++;
            }

            int position = lineStart + location.LinePosition - 1;
            return position < text.Length && (this._changes.Count == 0 || this._changes[this._changes.Count - 1].Position <= position)
                ? position
                : -1;
        }

        void RememberPrefix(XObject item, int position)
        {
            // Different prefixes can resolve to the same XNamespace.
            for (int i = position; i >= 0 && i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('/' or '>' or '='); i++)
            {
                if (text[i] == ':')
                {
                    item.AddAnnotation(new Prefix(text.Substring(position, i - position)));
                    return;
                }
            }
        }
    }

    internal XElement? ElementAt(int position)
    {
        int index = this.ChangeAt(position);
        return index < 0 ? null : this._changes[index].Current;
    }

    internal IEnumerable<ElementSource> NearbySiblings(ElementSource target)
    {
        // Bound the scan by source events, even when a sibling contains a large subtree.
        const int radius = 16;
        int center = this.ChangeAt(target.OpeningTag.Start);
        for (int i = Math.Max(0, center - radius); i <= center + radius && i < this._changes.Count; i++)
        {
            var (position, element) = this._changes[i];
            if (element?.Annotation<ElementSource>() is { } source && source.Parent == target.Parent &&
                source.OpeningTag.Start == position)
            {
                yield return source;
            }
        }
    }

    private int ChangeAt(int position)
    {
        int low = 0;
        int high = this._changes.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (this._changes[middle].Position <= position)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low - 1;
    }

    internal XElement? Resolve(ElementSource source)
    {
        var element = this.ElementAt(source.OpeningTag.Start);
        return element?.Annotation<ElementSource>() == source ? element : null;
    }

    internal static string? GetPrefix(XObject item) => item.Annotation<Prefix>()?.Value;

    internal static string QualifiedName(XElement element) =>
        GetPrefix(element) is { } prefix ? prefix + ":" + element.Name.LocalName : element.Name.LocalName;

    internal static string QualifiedName(XAttribute attribute) =>
        GetPrefix(attribute) is { } prefix ? prefix + ":" + attribute.Name.LocalName : attribute.Name.LocalName;

    internal static (XAttribute? Identity, XAttribute? Detail) Describe(
        XElement element,
        CancellationToken cancellationToken = default)
    {
        var tag = element.Name.LocalName.AsSpan();
        XAttribute? identity = null;
        XAttribute? detail = null;
        XAttribute? fallback = null;
        int best = 0;
        foreach (var attribute in element.Attributes())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (attribute.IsNamespaceDeclaration || string.IsNullOrWhiteSpace(attribute.Value))
            {
                continue;
            }

            fallback ??= attribute;
            var name = QualifiedName(attribute).AsSpan();
            int priority = XmlOutlineParser.Priority(tag, name);
            if (priority > best)
            {
                best = priority;
                identity = attribute;
            }

            if (XmlOutlineParser.IsDetail(tag, name))
            {
                detail ??= attribute;
            }
        }

        identity ??= detail ?? fallback;
        return (identity, identity == detail ? null : detail);
    }

    private static int AfterTag(string text, int start)
    {
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '>')
            {
                return i + 1;
            }

            if (c is '\'' or '"')
            {
                i = text.IndexOf(c, i + 1);
                if (i < 0)
                {
                    break;
                }
            }
        }

        return text.Length;
    }

    // Reuse one counter per depth. Repeated MSBuild items often need no dictionary.
    private sealed class SiblingCounts
    {
        private XName? _first;
        private int _count;
        private Dictionary<XName, int>? _others;

        internal void Reset()
        {
            this._first = null;
            this._count = 0;

            // Dictionary.Clear touches every bucket, even for subsequent small groups.
            if (this._others is { Count: > 64 })
            {
                this._others = null;
            }
            else
            {
                this._others?.Clear();
            }
        }

        internal int Next(XName name)
        {
            this._first ??= name;
            if (name == this._first)
            {
                return this._count++;
            }

            this._others ??= [];
            this._others.TryGetValue(name, out int index);
            this._others[name] = index + 1;
            return index;
        }
    }

    private sealed record Prefix(string Value);
}
