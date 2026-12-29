// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.CodeAnalysis.VisualBasic;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class VisualBasicOutlineTests
{
    [Fact]
    public void SeparatesNestedTypesFromMembersAndTracksTheWholeMethod()
    {
        const string text = """
            Namespace Guide.Trails
                Module Planner
                    Public Structure Leg
                        Public Distance As Double
                    End Structure
                    Public Function Estimate(leg As Leg) As Integer
                        Dim minutes = CInt(leg.Distance)
                        Return minutes
                    End Function
                End Module
            End Namespace
            """;
        var root = Parse(text);
        var split = Assert.IsType<OutlineSplit>(OutlineSplit.TryCreate(root, OutlineFormat.VisualBasic));
        var ns = Assert.Single(split.Containers(root));
        var planner = Assert.Single(split.Containers(ns));
        var leg = Assert.Single(split.Containers(planner));
        var method = Assert.Single(split.Members(planner));
        Assert.Equal(OutlineKind.Namespace, ns.Kind);
        Assert.Equal(OutlineKind.Class, planner.Kind);
        Assert.Equal(OutlineKind.Struct, leg.Kind);
        Assert.Equal("Distance", Assert.Single(split.Members(leg)).Name);
        Assert.Equal(OutlineKind.Method, method.Kind);
        Assert.Equal("(leg As Leg) As Integer", method.Signature);
        Assert.Empty(method.Children);
        var target = split.At(text.IndexOf("Return minutes", StringComparison.Ordinal));
        Assert.Same(planner, target.Container);
        Assert.Same(method, target.Member);
        Assert.Equal("Guide.Trails.Planner.Estimate", OutlineSymbolText.FullName(OutlineFormat.VisualBasic, root, method, text.Substring));
        var span = OutlineSymbolText.Definition(method, index => text[index])!.Value;
        Assert.StartsWith("Public Function Estimate", text.Substring(span.Start, span.Length));
        Assert.EndsWith("End Function", text.Substring(span.Start, span.Length));
    }

    [Fact]
    public void PreservesSharedFieldDefinitionsAndDistinctCaretRanges()
    {
        const string text = """
            Class Bounds
                Private minimum, maximum As Double, [Step] As Integer
                Public Const Scale As Integer = 2
                Public Enum Direction
                    North
                    South
                End Enum
            End Class
            """;
        var root = Parse(text);
        var members = Assert.Single(root.Children).Children;
        Assert.Equal(new[] { "minimum", "maximum", "Step", "Scale", "Direction" }, members.Select(node => node.Name));
        Assert.Equal(OutlineKind.Field, members[0].Kind);
        Assert.Equal(" As Double", members[1].Signature);
        Assert.Same(members[1], root.PathAt(text.IndexOf("Double", StringComparison.Ordinal)).Last());
        Assert.Equal(" As Integer", members[2].Signature);
        Assert.Equal(members[0].DefinitionSpan, members[1].DefinitionSpan);
        Assert.Equal(members[0].DefinitionSpan, members[2].DefinitionSpan);
        Assert.Equal(OutlineKind.Constant, members[3].Kind);
        Assert.Equal(OutlineKind.Enum, members[4].Kind);
        Assert.Equal(new[] { "North", "South" }, members[4].Children.Select(node => node.Name));
        Assert.All(members[4].Children, item => Assert.Equal(OutlineKind.Constant, item.Kind));
        Assert.All(members, item => Assert.Same(item, root.Find(item.NameSpan)));
    }

    [Fact]
    public void IncludesInterfaceDeclarationsAndPropertyBlocksWithoutListingAccessors()
    {
        const string text = """
            Interface IRoute
                Event Changed(sender As Object)
                ReadOnly Property Name As String
                Function Convert(Of T)(value As T) As String
            End Interface
            Public Delegate Sub Notify(message As String)
            Class Route
                Public Sub New()
                End Sub
                Public ReadOnly Property Name As String
                    Get
                        Return "Main"
                    End Get
                End Property
            End Class
            """;
        var root = Parse(text);
        Assert.Equal(new[] { OutlineKind.Interface, OutlineKind.Delegate, OutlineKind.Class }, root.Children.Select(node => node.Kind));
        var declarations = root.Children[0].Children;
        Assert.Equal(new[] { OutlineKind.Event, OutlineKind.Property, OutlineKind.Method }, declarations.Select(node => node.Kind));
        Assert.Equal("(Of T)(value As T) As String", declarations[2].Signature);
        Assert.Equal("(message As String)", root.Children[1].Signature);
        var members = root.Children[2].Children;
        Assert.Equal(new[] { "New", "Name" }, members.Select(node => node.Name));
        Assert.Equal(" As String", members[1].Signature);
        Assert.Same(members[1], root.PathAt(text.IndexOf("Return", StringComparison.Ordinal)).Last());
        Assert.Empty(members[1].Children);
    }

    [Fact]
    public void SkipsMissingNamesAndBoundsDeepOrWideFiles()
    {
        var root = Parse("Class Incomplete\n    Sub Ready()\n    End Sub\n    Public Sub (\n");
        Assert.Equal("Ready", Assert.Single(Assert.Single(root.Children).Children).Name);

        var deep = Parse(string.Concat(Enumerable.Repeat("Class Nested\n", OutlineProtocol.MaxDepth + 1)));
        Assert.True(deep.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxDepth, deep.PathAt(deep.FullSpan.End - 2).Count());

        var text = "Class Wide\nPrivate " + string.Join(", ", Enumerable.Repeat("x", OutlineParser.MaxNodes)) + " As Integer\nEnd Class";
        var syntax = VisualBasicSyntaxTree.ParseText(text).GetRoot();
        Assert.Throws<OperationCanceledException>(() => VisualBasicOutline.Create(syntax, new CancellationToken(true)));
        var wide = VisualBasicOutline.Create(syntax, CancellationToken.None);
        Assert.True(wide.IsTruncated);
        Assert.Equal(OutlineParser.MaxNodes - 1, Assert.Single(wide.Children).Children.Count);
    }

    [Fact]
    public void LocateRecoversALateFieldAndTheWholeMethodBlock()
    {
        string text = "Namespace Atlas\nClass Guide\nPrivate " + string.Concat(Enumerable.Repeat("x, ", OutlineParser.MaxNodes))
            + "first, last As Double\nFunction Find(i As Integer) As Integer\nReturn i\nEnd Function\nEnd Class\nEnd Namespace";
        int fieldPosition = text.IndexOf("Double", StringComparison.Ordinal);
        int methodPosition = text.IndexOf("Find", StringComparison.Ordinal);
        var syntax = VisualBasicSyntaxTree.ParseText(text).GetRoot();
        var original = VisualBasicOutline.Create(syntax, default);
        Assert.True(original.IsTruncated);
        Assert.Null(original.FindDeclaration(new(methodPosition, 4)));

        var field = VisualBasicOutline.Locate(syntax, fieldPosition, default).PathAt(fieldPosition).Last();
        Assert.Equal("last", field.Name);
        Assert.Equal(" As Double", field.Signature);
        Assert.Equal(text.IndexOf("Private", StringComparison.Ordinal), field.DefinitionSpan.Start);
        int first = text.IndexOf("first", StringComparison.Ordinal);
        Assert.Equal("first", VisualBasicOutline.Locate(syntax, first, default).PathAt(first).Last().Name);

        var page = VisualBasicOutline.Locate(syntax, methodPosition, default);
        var path = page.PathAt(text.IndexOf("Return", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "Atlas", "Guide", "Find" }, path.Select(node => node.Name));
        Assert.Same(path[2], page.FindDeclaration(new(methodPosition, 4)));
        Assert.Equal("(i As Integer) As Integer", path[2].Signature);
        Assert.EndsWith("End Function", text.Substring(path[2].DefinitionSpan.Start, path[2].DefinitionSpan.Length));
        Assert.Throws<OperationCanceledException>(() => VisualBasicOutline.Locate(syntax, first, new CancellationToken(true)));
    }

    [Fact]
    public void LocateKeepsNestedTypeAncestryPastTheDepthLimit()
    {
        int depth = OutlineProtocol.MaxDepth + 2;
        string text = string.Concat(Enumerable.Repeat("Class Layer\n", depth)) + "Private Summit As Integer\n"
            + string.Concat(Enumerable.Repeat("End Class\n", depth));
        int position = text.IndexOf("Summit", StringComparison.Ordinal);
        var syntax = VisualBasicSyntaxTree.ParseText(text).GetRoot();
        Assert.True(VisualBasicOutline.Create(syntax, default).IsTruncated);
        var path = VisualBasicOutline.Locate(syntax, position, default).PathAt(position).ToArray();
        Assert.Equal(depth + 1, path.Length);
        Assert.Equal("Summit", path.Last().Name);
    }

    private static OutlineNode Parse(string source) =>
        VisualBasicOutline.Create(VisualBasicSyntaxTree.ParseText(source).GetRoot(), CancellationToken.None);
}
