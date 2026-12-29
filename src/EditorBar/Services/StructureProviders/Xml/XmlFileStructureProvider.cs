// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Immutable;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using JPSoftworks.EditorBar.Services.StructureProviders.Xml.Models;
using Microsoft;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Xml;

internal sealed class XmlFileStructureProvider : StructuredDocumentStructureProvider<XmlBreadcrumbIndex>
{
    public XmlFileStructureProvider(ITextView textTextView)
        : base(textTextView)
    {
    }

    protected override Task<XmlBreadcrumbIndex> ParseDocumentAsync(ITextSnapshot snapshot, CancellationToken cancellationToken) =>
        Task.Run(() => new XmlBreadcrumbIndex(snapshot.GetText() ?? string.Empty, cancellationToken), cancellationToken);

    protected override Task<(IEnumerable<BaseStructureModel> Structure, bool RootHasChildren)> GetFileStructureCoreAsync(
            int caretPosition,
            XmlBreadcrumbIndex document,
            ITextSnapshot textSnapshot,
            string filePath,
            CancellationToken cancellationToken)
    {
        Requires.NotNull(textSnapshot);
        Requires.NotNull(document);

        var element = document.ElementAt(caretPosition);
        var xPathSegments = GetXPath(element);
        var result = new BaseStructureModel[xPathSegments.Length];
        for (int index = result.Length - 1; index >= 0; index--)
        {
            var segment = xPathSegments[index];
            var segments = new ArraySegment<XPathSegment>(xPathSegments, 0, index + 1);
            AnchorPoint anchor = element!.Annotation<XmlBreadcrumbIndex.ElementSource>() is { } source
                ? new XmlNodeStructureModel.ElementAnchor(filePath, source, textSnapshot.Version.VersionNumber)
                : new AnchorPoint(filePath);
            element = element!.Parent;
            var xmlStructureModel = new XmlNodeStructureModel(anchor, segment.ToDisplayString(), segments)
            {
                ImageMoniker = KnownMonikers.MarkupXML,
                CanHaveChildren = segment.CanHaveChildren
            };
            result[index] = xmlStructureModel;
        }

        return Task.FromResult<(IEnumerable<BaseStructureModel> Structure, bool RootHasChildren)>((result, true));
    }

    protected override async Task<ImmutableList<FileStructureElementModel>> GetChildItemsCoreAsync(
        BaseStructureModel parentModel,
        XmlBreadcrumbIndex document,
        ITextSnapshot textSnapshot,
        CancellationToken cancellationToken)
    {
        try
        {
            XContainer? parentContainer = parentModel switch
            {
                FileModel => document.Document,
                XmlNodeStructureModel { AnchorPoint: XmlNodeStructureModel.ElementAnchor anchor } =>
                    document.Resolve(anchor.Source),
                XmlNodeStructureModel { Path: { } path } => XPathSelectElement(document.Document, path),
                _ => null
            };

            if (parentContainer != null)
            {
                int version = textSnapshot.Version.VersionNumber;
                List<FileStructureElementModel> items = [];
                if (parentContainer is XElement parentElement)
                {
                    foreach (var attribute in parentElement.Attributes())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var name = XmlBreadcrumbIndex.QualifiedName(attribute);
                        items.Add(new FileStructureElementModel
                        {
                            ImageMoniker = KnownMonikers.XMLAttribute,
                            PrimaryName = name,
                            SearchText = name + " " + attribute.Value,
                            SecondaryName = attribute.Value.CropSafe(25),
                            NavigationAction = CreateNavigation(attribute, version)
                        });
                    }
                }

                foreach (var element in parentContainer.Elements())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = XmlBreadcrumbIndex.QualifiedName(element);
                    var (identity, detail) = XmlBreadcrumbIndex.Describe(element, cancellationToken);
                    string? secondary = identity == null ? null : DescribeAttribute(identity);
                    if (detail != null)
                    {
                        secondary += " " + DescribeAttribute(detail);
                    }

                    items.Add(new FileStructureElementModel
                    {
                        ImageMoniker = KnownMonikers.MarkupXML,
                        PrimaryName = name,
                        SearchText = identity == null ? name : $"{name} {identity.Value} {detail?.Value}",
                        SecondaryName = secondary,
                        NavigationAction = CreateNavigation(element, version)
                    });
                }

                return items.ToImmutableList();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await ex.LogAsync();
        }

        return ImmutableList<FileStructureElementModel>.Empty;
    }

    private static XContainer? XPathSelectElement(XDocument doc, XPathSegment[] path)
    {
        XContainer? currentElement = doc;

        foreach (var segment in path)
        {
            if (currentElement is not XContainer element)
            {
                return null;
            }

            var name = segment.Name;
            var index = segment.Index;

            currentElement = index > 0
                ? element.Elements(name).ElementAtOrDefault(index)
                : element.Element(name);
        }

        return currentElement;
    }

    private static string DescribeAttribute(XAttribute attribute) =>
        $"{XmlBreadcrumbIndex.QualifiedName(attribute)}=\"{attribute.Value.CropSafe(48)}\"";

    private static Action<IWpfTextView> CreateNavigation(IXmlLineInfo location, int version)
    {
        if (!location.HasLineInfo())
        {
            return static _ => { };
        }

        // Keep only the coordinates, so a menu item cannot retain the entire XML tree.
        int line = location.LineNumber - 1;
        int column = location.LinePosition - 1;
        return view =>
        {
            if (!view.IsClosed && view.TextSnapshot.Version.VersionNumber == version)
            {
                view.GetTextNavigationService().NavigateToPositionAsync(line, column).FireAndForget();
            }
        };
    }

    private static XPathSegment[] GetXPath(XElement? element)
    {
        if (element == null)
        {
            return [];
        }

        var segments = new List<XPathSegment>();
        while (element != null)
        {
            var prefix = XmlBreadcrumbIndex.GetPrefix(element);
            var name = element.Name;
            var index = element.Annotation<XmlBreadcrumbIndex.ElementSource>()?.SiblingIndex ?? 0;
            segments.Add(new XPathSegment(name, index, prefix) { CanHaveChildren = element.HasElements || element.HasAttributes });
            element = element.Parent;
        }

        segments.Reverse();
        return [.. segments];
    }
}
