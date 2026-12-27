// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Threading;
using System.Xml;
using System.Xml.Linq;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class XmlBreadcrumbTests
{
    [Fact]
    public void ClosingChildrenReturnsToParentAndEndOfRootClearsPath()
    {
        const string text = "  <Grid><Button Text='a /> b'/> <Panel><Text/></Panel>tail</Grid>  ";
        var index = new XmlBreadcrumbIndex(text, default);
        var root = index.Document.Root!;
        Assert.Null(index.ElementAt(1));
        Assert.Same(root, index.ElementAt(2));
        Assert.Same(root.Element("Button"), At("<Button"));
        Assert.Same(root.Element("Button"), At("b'/>"));
        Assert.Same(root, At(" <Panel"));
        Assert.Same(root.Element("Panel"), At("</Panel>"));
        Assert.Same(root.Element("Panel"), At(">tail"));
        Assert.Same(root, At("tail"));
        Assert.Same(root, At("</Grid>"));
        Assert.Same(root, At(">  "));
        Assert.Null(index.ElementAt(text.Length - 2));
        Assert.Null(index.ElementAt(text.Length));
        Assert.Null(new XmlBreadcrumbIndex("<a/>", default).ElementAt(4));

        XElement? At(string marker) => index.ElementAt(text.IndexOf(marker, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("\n")]
    public void KeepsSourceAliasesWhenNamespaceNamesCoincideAndPreservesAttributeLocations(string newline)
    {
        var text = string.Join(newline, new[]
        {
            "<View xmlns='urn:app' xmlns:a='urn:app' xmlns:b='urn:app'>",
            "  <a:Card/> <b:Card",
            "    b:Name='Save' />",
            "  <Card></Card>",
            "</View>"
        });
        var index = new XmlBreadcrumbIndex(text, default);
        var root = index.Document.Root!;
        Assert.Null(XmlBreadcrumbIndex.GetPrefix(root));
        var elements = root.Elements().ToArray();
        Assert.Equal(new[] { "a:Card", "b:Card", "Card" }, elements.Select(XmlBreadcrumbIndex.QualifiedName));
        var card = index.ElementAt(text.IndexOf("Save", StringComparison.Ordinal))!;
        Assert.Same(elements[1], card);
        Assert.Same(elements[0], Assert.Single(card.ElementsBeforeSelf(card.Name)));
        var attribute = Assert.Single(card.Attributes());
        Assert.Equal("b:Name", XmlBreadcrumbIndex.QualifiedName(attribute));
        Assert.Equal((3, 5), (((IXmlLineInfo)attribute).LineNumber, ((IXmlLineInfo)attribute).LinePosition));
        Assert.Same(elements[2], index.ElementAt(text.IndexOf("</Card>", StringComparison.Ordinal)));
        Assert.Same(root, index.ElementAt(text.IndexOf("</View>", StringComparison.Ordinal)));
    }

    [Fact]
    public void SiblingIndicesUseExpandedNamesAndResetForEachParent()
    {
        const string text = "<root xmlns:a='urn:x' xmlns:b='urn:x' xmlns:c='urn:y'>"
            + "<group><a:item/><c:item/><other/><b:item>value</b:item><a:item/></group>"
            + "<group><b:item/><c:item/><a:item><a:item/></a:item><other/></group></root>";
        var index = new XmlBreadcrumbIndex(text, default);
        var replacement = new XmlBreadcrumbIndex(text, default);

        foreach (var element in index.Document.Descendants())
        {
            var source = element.Annotation<XmlBreadcrumbIndex.ElementSource>()!;
            Assert.Equal(element.ElementsBeforeSelf(element.Name).Count(), source.SiblingIndex);
            Assert.Same(element, index.Resolve(source));
            Assert.Null(replacement.Resolve(source));
        }
    }

    [Fact]
    public void AdjacentEmptyElementsAndOpaqueMarkupKeepSourceBoundaries()
    {
        const string text = "<doc><child/><next/><!--<ignore/>--><![CDATA[<fake/>]]><?test ok?></doc>";
        var index = new XmlBreadcrumbIndex(text, default);
        var root = index.Document.Root!;
        Assert.Same(root.Element("next"), index.ElementAt(text.IndexOf("<next", StringComparison.Ordinal)));
        Assert.Same(root, index.ElementAt(text.IndexOf("ignore", StringComparison.Ordinal)));
        Assert.Same(root, index.ElementAt(text.IndexOf("fake", StringComparison.Ordinal)));
        Assert.Same(root, index.ElementAt(text.IndexOf("test", StringComparison.Ordinal)));
        Assert.Null(index.ElementAt(text.Length));
    }

    [Theory]
    [InlineData("<Style TargetType='Button' xmlns:x='urn:x' x:Key='Primary'/>", "Primary", "Button")]
    [InlineData("<Style xmlns:x='urn:x' x:Key='Primary' TargetType='Button'/>", "Primary", "Button")]
    [InlineData("<Setter Value='100' Property='Width'/>", "Width", null)]
    [InlineData("<PropertyGroup Condition='Debug' Label='Build'/>", "Build", "Debug")]
    [InlineData("<PropertyGroup Condition='Release'/>", "Release", null)]
    [InlineData("<UsingTask AssemblyFile='tools.dll' TaskName='Pack'/>", "Pack", "tools.dll")]
    [InlineData("<PackageReference Version='1.0' Include='Tools'/>", "Tools", "1.0")]
    public void ChoosesMeaningfulAttributeDetails(string text, string identity, string? detail)
    {
        var index = new XmlBreadcrumbIndex(text, default);
        var labels = XmlBreadcrumbIndex.Describe(index.Document.Root!);
        Assert.Equal(identity, labels.Identity?.Value);
        Assert.Equal(detail, labels.Detail?.Value);
    }

    [Fact]
    public void KeepsNavigationBeyondOutlineDisplayLimits()
    {
        var width = string.Concat(Enumerable.Repeat("<a/>", OutlineParser.MaxNodes + 1));
        int depth = OutlineProtocol.MaxDepth + 1;
        string text = "<root>" + width + string.Concat(Enumerable.Repeat("<box>", depth))
            + "<last/>" + string.Concat(Enumerable.Repeat("</box>", depth)) + "</root>";
        var index = new XmlBreadcrumbIndex(text, default);
        Assert.Equal("last", index.ElementAt(text.IndexOf("<last", StringComparison.Ordinal))?.Name.LocalName);
        Assert.Equal("root", index.ElementAt(text.IndexOf("</root>", StringComparison.Ordinal))?.Name.LocalName);
    }

    [Theory]
    [InlineData("<Project><ItemGroup Label='Dependencies'><PackageReference Include='Alpine.Maps' Version='1.2.3' /></ItemGroup></Project>", "PackageReference", "Project > Dependencies > Alpine.Maps")]
    [InlineData("<Project><PropertyGroup Condition='Debug'><Name>Trail</Name></PropertyGroup></Project>", "PropertyGroup", "Project > PropertyGroup")]
    [InlineData("<Window xmlns:x='urn:x' xmlns:a='urn:app' x:Class='Views.Main'><a:Card x:Name='  Save &amp; Close  '/></Window>", "a:Card", "Views.Main > Save &amp; Close")]
    [InlineData("<r xmlns:a='urn:x' xmlns:b='urn:x'><a:Item/><b:Item/></r>", "b:Item", "r > b:Item")]
    public void FullNamesMatchTheOutlineAndKeepRawValues(string text, string tag, string expected)
    {
        int position = text.IndexOf("<" + tag, StringComparison.Ordinal);
        var index = new XmlBreadcrumbIndex(text, default);
        var source = index.ElementAt(position)!.Annotation<XmlBreadcrumbIndex.ElementSource>()!;
        var root = OutlineParser.Parse(OutlineFormat.Xml, text);
        var node = root.FindDeclaration(source.OpeningTag)!;

        Assert.Equal(expected, source.FullName(text.Substring));
        Assert.Equal(OutlineSymbolText.FullName(OutlineFormat.Xml, root, node, text.Substring), source.FullName(text.Substring));
        Assert.Equal(node.DefinitionSpan, source.Definition);
    }

    [Fact]
    public void DefinitionsPreserveNestedSourceAndSeparateAdjacentSiblings()
    {
        const string first = "<item Name='first' Text='a > b' />";
        const string second = "<item Name=\"second\">\r\n  <!-- </item> -->\r\n  <![CDATA[<fake/>]]>\r\n  <item/>\r\n</item >";
        const string root = "<root>" + first + second + "</root>";
        const string text = "<?xml version='1.0'?>\r\n" + root + "\r\n";
        var index = new XmlBreadcrumbIndex(text, default);
        Assert.Equal(first, Definition("first"));
        Assert.Equal(second, Definition("second"));
        Assert.Equal(second, Definition("fake"));
        Assert.Equal("<item/>", Definition("<item/>"));
        Assert.Equal(root, Definition("</root>"));

        string Definition(string token)
        {
            var element = index.ElementAt(text.IndexOf(token, StringComparison.Ordinal))!;
            var span = element.Annotation<XmlBreadcrumbIndex.ElementSource>()!.Definition;
            return text.Substring(span.Start, span.Length);
        }
    }

    [Fact]
    public void SourceCommandsDoNotDependOnOutlineRowOrLabelLimits()
    {
        string key = new string('a', 240);
        string item = "<item id='" + key + "'/>";
        string text = "<root>" + string.Concat(Enumerable.Repeat("<item/>", OutlineParser.MaxNodes)) + item + "</root>";
        var index = new XmlBreadcrumbIndex(text, default);
        var source = index.ElementAt(text.IndexOf(key, StringComparison.Ordinal))!.Annotation<XmlBreadcrumbIndex.ElementSource>()!;
        Assert.Equal(OutlineParser.MaxNodes, source.SiblingIndex);
        Assert.Equal("root > " + key, source.FullName(text.Substring));
        Assert.Equal(item, text.Substring(source.Definition.Start, source.Definition.Length));
    }

    [Fact]
    public void HandlesIncompleteXmlAndCancellation()
    {
        Assert.Null(new XmlBreadcrumbIndex("<root><pending", default).ElementAt(8));
        Assert.Throws<OperationCanceledException>(() => new XmlBreadcrumbIndex("<root/>", new CancellationToken(true)));
    }
}
