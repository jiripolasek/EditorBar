// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class RazorOutlineTests
{
    [Theory]
    [InlineData("Counter.RAZOR")]
    [InlineData("Pages/Index.cshtml")]
    public void UsesRazorGrammarForComponentsAndViews(string path)
    {
        var format = OutlineParser.GetFormat(path, "HTML");
        Assert.Equal(OutlineFormat.Razor, format);
        Assert.True(format!.Value.UsesTreeSitter());
    }

    [Fact]
    public async Task RespectsCancellationAndDocumentSizeLimit()
    {
        using var host = new OutlineWorker.Host();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            host.ParseAsync(new object(), OutlineFormat.Razor, "<p />", new CancellationToken(true)));
        string oversized = "<main />" + new string(' ', OutlineProtocol.MaxCharacters);
        var root = await host.ParseAsync(new object(), OutlineFormat.Razor, oversized, CancellationToken.None);
        Assert.Empty(root.Children);
    }

#if NET48
    [Fact]
    public async Task ComponentIncludesDirectivesMarkupAndNestedMembers()
    {
        const string source = """
            @page "/trails/{Id:int}"
            @using TrailAtlas
            @inject NavigationManager Nav
            @* <div>ignored</div> *@
            <section title="look > here" class="view" id="map">
                <TrailCard Name="Cloud" @onclick="Go" />
                @if (Visible) { <div class="here">It works!</div> }
            </section>
            @code {
                [Parameter] public int Id { get; set; }
                private int Count = 5;
                private void Go() { var x = 1; }
                class Nested { public string Description; }
            }
            """;
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Razor, source, CancellationToken.None);

        Assert.Equal(new[] { "@page \"/trails/{Id:int}\"", "@using TrailAtlas", "@inject NavigationManager Nav", "map", "@code" },
            root.Children.Select(node => node.Name));
        AssertPath(root, source, "Cloud", "map/TrailCard");
        AssertPath(root, source, "It works!", "map/here");
        var property = AssertPath(root, source, "get;", "@code/Id");
        Assert.Equal(OutlineKind.Property, property.Kind);
        Assert.Equal("[Parameter] public int Id { get; set; }", Definition(source, property));
        Assert.Equal(OutlineKind.Field, AssertPath(root, source, "5;", "@code/Count").Kind);
        Assert.Equal(OutlineKind.Method, AssertPath(root, source, "var x", "@code/Go").Kind);
        AssertPath(root, source, "Description", "@code/Nested/Description");
    }

    [Fact]
    public async Task PageSectionsContainMarkupAndFunctionsExcludeViewLocals()
    {
        const string source = """
            @page
            @model Demo.IndexModel
            @* @addTagHelper *, Ignored *@
            @addTagHelper *, Microsoft.AspNetCore.Mvc.TagHelpers
            @{ int local = 1; }
            <h2 id="title">@Model.Title</h2>
            @section Scripts {
                <script src="first.js"></script>
            }
            @functions {
                public string Greeting(string name) => "Hi " + name;
                string GetName() { return "@addTagHelper *, Ignored"; }
            }
            """;
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Razor, source, CancellationToken.None);

        Assert.Equal(new[] { "@page", "@model Demo.IndexModel", "@addTagHelper *, Microsoft.AspNetCore.Mvc.TagHelpers", "title", "Scripts", "@functions" },
            root.Children.Select(node => node.Name));
        AssertPath(root, source, "first.js", "Scripts/script");
        AssertPath(root, source, "Hi ", "@functions/Greeting");
        AssertPath(root, source, "return", "@functions/GetName");
        Assert.StartsWith("@section Scripts {", Definition(source, root.Children[4]));
    }

    [Fact]
    public async Task VoidElementsPreserveUtf16SpansAndFollowingCodeAcrossEdits()
    {
        using var host = new OutlineWorker.Host();
        var document = new object();
        const string initial = "@* \uD83C\uDF3F *@\r\n<main><input id=\"route\" placeholder=\"a > b\"><br><span>End</span></main>\r\n" +
            "@code { public int Value { get; set; } public void Find() { } }";
        string renamed = initial.Replace("route", "trail").Replace("Find", "Locate");
        string closed = renamed.Replace("<br>", "<br />").Replace("b\">", "b\" />");
        foreach (var source in new[] { initial, renamed, closed, initial })
        {
            var root = await host.ParseAsync(document, OutlineFormat.Razor, source, CancellationToken.None);
            var input = AssertPath(root, source, "a > b", source == initial ? "main/route" : "main/trail");
            Assert.EndsWith(source == closed ? "b\" />" : "b\">", Definition(source, input));
            AssertPath(root, source, "End", "main/span");
            AssertPath(root, source, "void", source == initial ? "@code/Find" : "@code/Locate");
        }
    }

    [Fact]
    public async Task ManyElementsStopAtSharedNodeLimit()
    {
        string source = string.Concat(Enumerable.Repeat("<p />", OutlineProtocol.MaxNodes + 1));
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Razor, source, CancellationToken.None);

        Assert.True(root.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxNodes, root.Children.Count);
    }

    [Fact]
    public async Task DistinguishesFieldListsEventsConstantsAndMethodLocals()
    {
        const string source = "@code { int left, right; const int Max = 5; public event Action Changed; void Run() { int hidden = 3; } }";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Razor, source, CancellationToken.None);
        var members = Assert.Single(root.Children).Children;
        Assert.Equal(new[] { "left", "right", "Max", "Changed", "Run" }, members.Select(node => node.Name));
        Assert.Equal(OutlineKind.Constant, members[2].Kind);
        Assert.Equal(OutlineKind.Event, members[3].Kind);
        AssertPath(root, source, "hidden", "@code/Run");
    }

    private static OutlineNode AssertPath(OutlineNode root, string source, string anchor, string expected)
    {
        Assert.False(root.IsTruncated);
        var path = root.PathAt(source.IndexOf(anchor, StringComparison.Ordinal)).ToArray();
        Assert.Equal(expected, string.Join("/", path.Select(node => node.Name)));
        Assert.All(path, node => Assert.Equal(node.Name, source.Substring(node.NameSpan.Start, node.NameSpan.Length)));
        return path.Last();
    }

    private static string Definition(string source, OutlineNode node) =>
        source.Substring(node.DefinitionSpan.Start, node.DefinitionSpan.Length);
#endif
}
