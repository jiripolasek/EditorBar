// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class DocumentOutlineTests
{
    [Theory]
    [InlineData("readme.MD", "text", "Markdown")]
    [InlineData("guide.markdown", null, "Markdown")]
    [InlineData("appsettings.Development.json", null, "Json")]
    [InlineData("settings.JSONC", "text", "Json")]
    [InlineData("Cargo.toml", null, "Toml")]
    [InlineData("desktop.ini", null, "Ini")]
    [InlineData(".editorconfig", "text", "EditorConfig")]
    [InlineData(@"C:\repo\.editorconfig", "text", "EditorConfig")]
    [InlineData("build.globalconfig", null, "EditorConfig")]
    [InlineData("guide.txt", "vs-markdown", "Markdown")]
    [InlineData(".eslintrc", "JSON", "Json")]
    [InlineData("settings", "code++.TOML", "Toml")]
    [InlineData("CMakeLists.txt", "text", "CMake")]
    [InlineData("sub/Library.cmake.in", null, "CMake")]
    [InlineData("sub/Build.CMAKE", null, "CMake")]
    [InlineData("Dockerfile", null, "Dockerfile")]
    [InlineData("build/Containerfile.dev", "text", "Dockerfile")]
    [InlineData("api.dockerfile", null, "Dockerfile")]
    [InlineData("service.proto", null, "Protobuf")]
    [InlineData("main.cs", "CSharp", null)]
    [InlineData("page.vb", "Basic", null)]
    [InlineData("script.CSX", "CSharp", "CSharpScript")]
    [InlineData("project.csproj", "xml", null)]
    [InlineData("plain.txt", "text", null)]
    [InlineData(null, "JSON", null)]
    public void SelectsSupportedFiles(string? fileName, string? contentType, string? expected) =>
        Assert.Equal(expected, OutlineParser.GetFormat(fileName, contentType)?.ToString());

    [Theory]
    [InlineData("Planner.cs", null, "CSharp")]
    [InlineData("Route.VB", null, "VisualBasic")]
    [InlineData("Demo.csx", "CSharp", "CSharpScript")]
    [InlineData("Layout.xaml", "XAML", "Xml")]
    [InlineData("lakes.XML", "text", "Xml")]
    [InlineData("Directory.Build.props", null, "Xml")]
    [InlineData("publish.targets", null, "Xml")]
    [InlineData("Library.csproj", null, "Xml")]
    [InlineData("Library.vbproj", null, "Xml")]
    [InlineData("Library.fsproj", null, "Xml")]
    [InlineData("Library.vcxproj", null, "Xml")]
    [InlineData("Packages.config", "XML", "Xml")]
    [InlineData("settings", "MSBuild", "Xml")]
    [InlineData("index.htm", "HTML", "Html")]
    [InlineData("file.H", null, "Cpp")]
    [InlineData("file.ixx", null, "Cpp")]
    [InlineData("data.json", null, "Json")]
    [InlineData("plain.txt", null, null)]
    public void SelectsDocumentOutlineSeparatelyFromBreadcrumbs(string path, string? contentType, string? expected) =>
        Assert.Equal(expected, OutlineParser.GetWindowFormat(path, contentType)?.ToString());

    [Fact]
    public void JsonPreservesOrderDuplicateKeysAndExactSourceOffsets()
    {
        const string text = "{\"\\u0061\":1,\"\\u0061\":{\"b\\\"c\":2},\"\":3,\"  \":4}";
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        Assert.Equal(new[] { "a", "a", "\"\"", "\"  \"" }, root.Children.Select(child => child.Name));
        var second = root.Children[1];
        Assert.Same(second, root.Find(second.NameSpan));
        Assert.Equal(text.LastIndexOf("\\u0061", StringComparison.Ordinal), second.NameSpan.Start);
        Assert.Equal(6, second.NameSpan.Length);
        AssertPath(root, text.IndexOf('2'), "a", "b\"c");
        AssertPath(root, text.IndexOf(','));
        AssertPath(root, text.Length);
    }

    [Fact]
    public void JsonCommentsEscapedStringsAndTrailingCommasDoNotChangeArrayIndices()
    {
        const string text = """
            {
              // "ignored": false,
              "items": [ "},[\"/*", /* ] */ {"title": "a // b"}, null, [1, 2,], ],
              "next": true,
            }
            """;
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        Assert.Equal(new[] { "items", "next" }, root.Children.Select(child => child.Name));
        AssertPath(root, text.IndexOf("a //", StringComparison.Ordinal), "items", "[1]", "title");
        AssertPath(root, text.IndexOf("null", StringComparison.Ordinal), "items", "[2]");
        AssertPath(root, text.IndexOf('2'), "items", "[3]", "[1]");
        AssertPath(root, text.IndexOf("/* ]", StringComparison.Ordinal), "items");
    }

    [Theory]
    [InlineData("[{\"name\":")]
    [InlineData("[{\"name\": \"typing")]
    [InlineData("[{\"name\": /* incomplete")]
    public void JsonRetainsEnclosingPropertiesWhileTyping(string text)
    {
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        AssertPath(root, text.Length, "[0]", "name");
        Assert.Equal(text.IndexOf("name", StringComparison.Ordinal), root.Children[0].Children[0].NameSpan.Start);
    }

    [Fact]
    public void DeepJsonIsBoundedAndSubsequentPropertiesRemainNavigable()
    {
        string text = "{\"deep\":" + new string('[', 20000) + "0" + new string(']', 20000) + ",\"last\":true}";
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        Assert.InRange(root.PathAt(text.IndexOf('0')).Count(), 1, 65);
        AssertPath(root, text.IndexOf("true", StringComparison.Ordinal), "last");
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    [InlineData("\r")]
    [InlineData("\u0085")]
    [InlineData("\u2028")]
    [InlineData("\u2029")]
    public void MarkdownKeepsSectionHierarchyAndAccurateUtf16Offsets(string newline)
    {
        string text = string.Join(newline, "Title", "====", "Body \U0001F600", "  ### Setup ###", "Steps", "Next", "----", "# End");
        var root = OutlineParser.Parse(OutlineFormat.Markdown, text);
        AssertPath(root, text.IndexOf("Steps", StringComparison.Ordinal), "Title", "Setup");
        AssertPath(root, text.IndexOf("Next", StringComparison.Ordinal), "Title", "Next");
        AssertPath(root, text.IndexOf("# End", StringComparison.Ordinal), "End");
        AssertPath(root, text.Length, "End");
        var setup = root.Children[0].Children[0];
        Assert.Equal(text.IndexOf("Setup", StringComparison.Ordinal), setup.NameSpan.Start);
        Assert.Same(setup, root.Find(setup.NameSpan));
    }

    [Fact]
    public void MarkdownPreservesHeadingLevelsForBreadcrumbsAndSearch()
    {
        const string text = "# A\n## B\n### C\n#### D\n##### E\n###### F";
        var root = OutlineParser.Parse(OutlineFormat.Markdown, text);
        Assert.Equal(Enumerable.Range(1, 6), root.PathAt(text.Length).Select(node => node.HeadingLevel));
        var match = Assert.Single(OutlineSearch.Run(root, "F", default).Matches);
        Assert.Equal(Enumerable.Range(1, 6), match.Select(node => node.HeadingLevel));
    }

    [Fact]
    public void SkippedLevelsUseTheHeadingMarkerAndNotTreeDepth()
    {
        const string text = "# Intro\n#### Notes\n###### Details";
        var root = OutlineParser.Parse(OutlineFormat.Markdown, text);
        Assert.Equal(new[] { 1, 4, 6 }, root.PathAt(text.Length).Select(node => node.HeadingLevel));
    }

    [Fact]
    public void SetextUnderlineDeterminesLevelWithTheSameTitleSpan()
    {
        var first = Assert.Single(OutlineParser.Parse(OutlineFormat.Markdown, "Title\n=====").Children);
        var second = Assert.Single(OutlineParser.Parse(OutlineFormat.Markdown, "Title\n-----").Children);
        Assert.Equal(first.NameSpan, second.NameSpan);
        Assert.Equal(1, first.HeadingLevel);
        Assert.Equal(2, second.HeadingLevel);
    }

    [Fact]
    public void MarkdownOpeningRuleWithoutFrontMatterDoesNotHideTheDocument()
    {
        const string text = "---\n\n# Title\nBody";
        AssertPath(OutlineParser.Parse(OutlineFormat.Markdown, text), text.Length, "Title");
    }

    [Fact]
    public void MarkdownIgnoresFrontMatterCodeAndNonHeadings()
    {
        const string text = """
            ---
            # metadata
            ---
            # A
            ````csharp
            ## fake
            ```
            # still fake
            ````
            ~~~
            Fake
            ====
            ~~~
                # indented
            ##not-a-heading
            ####### too many
            ## C#
            # B
            """;
        var root = OutlineParser.Parse(OutlineFormat.Markdown, text);
        Assert.Equal(new[] { "A", "B" }, root.Children.Select(child => child.Name));
        Assert.Equal("C#", Assert.Single(root.Children[0].Children).Name);
        AssertPath(root, text.IndexOf("still", StringComparison.Ordinal), "A");
    }

    [Fact]
    public void EditorConfigPreservesNestedGlobBracketsAndPreamble()
    {
        const string text = "root = true\r\n# [ignore]\r\n[[a-z]*.{cs,vb}]\r\n  indent_size = 4\r\n\r\n[*.md]\r\n";
        var root = OutlineParser.Parse(OutlineFormat.EditorConfig, text);
        AssertPath(root, 0, "root");
        AssertPath(root, text.IndexOf('#'));
        AssertPath(root, text.IndexOf('4'), "[a-z]*.{cs,vb}", "indent_size");
        AssertPath(root, text.Length, "*.md");
        Assert.Equal(text.IndexOf("indent", StringComparison.Ordinal), root.Children[1].Children[0].NameSpan.Start);
    }

    [Fact]
    public void IniPreservesRepeatedSectionsAndSupportsColonAssignments()
    {
        const string text = "[server]\nport: 80\n; hidden=1\n[server]\nport=443";
        var root = OutlineParser.Parse(OutlineFormat.Ini, text);
        Assert.Equal(2, root.Children.Count);
        Assert.Single(root.Children[0].Children);
        AssertPath(root, text.IndexOf('8'), "server", "port");
        AssertPath(root, text.IndexOf(';'), "server");
        AssertPath(root, text.Length, "server", "port");
        Assert.Same(root.Children[1], root.Find(root.Children[1].NameSpan));
    }

    [Fact]
    public void TomlKeepsTableOrderAndSkipsHeaderLikeLinesInsideValues()
    {
        const string text = """"
            [server."a]#b"] # note
            "a=b".port = 80
            data = [
              [1, 2], # ]
              [3, 4]
            ]
            description = """
            [fake]
            fake = true
            """
            [[products]]
            name = 'first'
            [[products]]
            name = 'second'
            """";
        var root = OutlineParser.Parse(OutlineFormat.Toml, text);
        const string server = "server.\"a]#b\"";
        Assert.Equal(new[] { server, "products", "products" }, root.Children.Select(child => child.Name));
        AssertPath(root, text.IndexOf("80", StringComparison.Ordinal), server, "\"a=b\".port");
        AssertPath(root, text.IndexOf('4'), server, "data");
        AssertPath(root, text.IndexOf("fake", StringComparison.Ordinal), server, "description");
        AssertPath(root, text.Length, "products", "name");
        Assert.Equal(text.LastIndexOf("products", StringComparison.Ordinal), root.Children[2].NameSpan.Start);
    }

    [Fact]
    public void PartialDocumentsHaveOrderedSpansAndResolvableJumpTargets()
    {
        var samples = new Dictionary<OutlineFormat, string>
        {
            [OutlineFormat.Json] = "{\"\\u0061\": [1/* ] */, {\"b\\\"c\": 2},\"incomplete],\n\"d\": 4,// note\n\"e\": /}",
            [OutlineFormat.Markdown] = "# Heading\nSubtitle\n---\n~~~\n## Ignore\n~~~\n### C# ###\n# Last",
            [OutlineFormat.Ini] = "key:val\n[Section]\n\titem=x\n;hidden=1\n[next]",
            [OutlineFormat.EditorConfig] = "root=true\n[[a-z]*.cs]\nkey = value\n[other]",
            [OutlineFormat.Toml] = "[[package]]\n'key=' = ['a',\n'b']\ninfo = '''\n[fake]\n'''\n[other]"
        };
        foreach (var sample in samples)
        {
            for (int length = 0; length <= sample.Value.Length; length++)
            {
                var root = OutlineParser.Parse(sample.Key, sample.Value.Substring(0, length));
                CheckChildren(root, root);
            }
        }
    }

    [Fact]
    public void LimitsWorkAndRespectsCancellation()
    {
        string large = new string('#', OutlineParser.MaxLength + 1);
        Assert.Empty(OutlineParser.Parse(OutlineFormat.Markdown, large).Children);
        string many = "[" + string.Concat(Enumerable.Repeat("0,", OutlineParser.MaxNodes + 1)) + "]";
        var partial = OutlineParser.Parse(OutlineFormat.Json, many);
        Assert.Equal(OutlineParser.MaxNodes, partial.Children.Count);
        Assert.True(partial.IsTruncated);
        var markdown = OutlineParser.Parse(OutlineFormat.Markdown, string.Concat(Enumerable.Repeat("# Title\n", 10001)));
        Assert.True(markdown.IsTruncated);
        Assert.Empty(markdown.PathAt(markdown.FullSpan.End));
        var token = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => OutlineParser.Parse(OutlineFormat.Ini, "[test]", token));
    }

    [Fact]
    public void JsonNodeLimitMarksIncompleteBranchesButNotCompletedSiblings()
    {
        string items = string.Concat(Enumerable.Repeat("0,", OutlineParser.MaxNodes - 4));
        string text = "{\"done\":{\"ok\":true},\"partial\":{\"items\":[" + items + "{\"late\":true}]}}";
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        Assert.True(root.IsTruncated);
        Assert.False(root.Children[0].IsTruncated);
        var branch = root.Children[1];
        Assert.True(branch.IsTruncated);
        var array = Assert.Single(branch.Children);
        Assert.True(array.IsTruncated);
        Assert.Equal(OutlineParser.MaxNodes - 4, array.Children.Count);
        Assert.Empty(OutlineSearch.Run(array, "late", default).Matches);
    }

    [Fact]
    public void JsonDepthLimitPropagatesToAncestorsAndParsingResumesAtSiblings()
    {
        string nested = new string('[', 80) + "0" + new string(']', 80);
        string text = "{\"deep\":" + nested + ",\"done\":{\"ok\":true}}";
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        Assert.True(root.IsTruncated);
        var path = root.PathAt(text.IndexOf('0')).ToArray();
        Assert.NotEmpty(path);
        Assert.All(path, node => Assert.True(node.IsTruncated));
        Assert.False(root.Children[1].IsTruncated);
        Assert.Equal("ok", Assert.Single(root.Children[1].Children).Name);
    }

    [Fact]
    public void MarkdownNodeLimitMarksOnlySectionsThatLostHeadings()
    {
        string prefix = string.Concat(Enumerable.Repeat("# Complete\n", OutlineParser.MaxNodes - 3));
        const string tail = "# Guide\n## Setup\n### First\n### Omitted";
        var root = OutlineParser.Parse(OutlineFormat.Markdown, prefix + tail);
        var guide = root.Children.Last();
        var setup = Assert.Single(guide.Children);
        Assert.True(root.IsTruncated);
        Assert.False(root.Children.First().IsTruncated);
        Assert.True(guide.IsTruncated);
        Assert.True(setup.IsTruncated);
        Assert.False(Assert.Single(setup.Children).IsTruncated);
        Assert.Empty(root.PathAt(prefix.Length + tail.Length));
    }

    [Fact]
    public void HeadingSearchKeepsOnlyMatchingPathsAndRespectsTheSelectedSection()
    {
        const string text = "# Trips\n## Day hikes\n### West overlook\n### Pine lake\n## Other\n### East overlook";
        var root = OutlineParser.Parse(OutlineFormat.Markdown, text);
        var results = OutlineSearch.Run(root, "*over?ook", default);
        Assert.Equal(2, results.Matches.Count);
        Assert.Equal(5, results.Visible.Count);
        Assert.False(results.PreferList);
        Assert.DoesNotContain(results.Visible, item => item.Name == "Pine lake");
        var hikes = root.Children[0].Children[0];
        var branch = OutlineSearch.Run(hikes, "OVERLOOK", default);
        var match = Assert.Single(Assert.Single(branch.Matches));
        Assert.Equal("West overlook", match.Name);
        Assert.Equal(text.IndexOf("West", StringComparison.Ordinal), match.NameSpan.Start);
    }

    [Fact]
    public void JsonSearchPreservesDuplicateNamesAndArrayPositions()
    {
        const string text = "{\"items\":[{\"id\":1},{\"id\":2}],\"other\":{\"id\":3}}";
        var root = OutlineParser.Parse(OutlineFormat.Json, text);
        var results = OutlineSearch.Run(root.Children[0], "id", default);
        Assert.Equal(2, results.Matches.Count);
        Assert.Equal(new[] { "[0]", "id" }, results.Matches[0].Select(node => node.Name));
        Assert.Equal(new[] { "[1]", "id" }, results.Matches[1].Select(node => node.Name));
        Assert.Same(root.Find(results.Matches[1][1].NameSpan), results.Matches[1][1]);
        Assert.Equal(4, results.Visible.Count);
    }

    [Fact]
    public void DeepAndBroadSearchResultsAreBounded()
    {
        string deep = new string('[', 2000) + "0" + new string(']', 2000);
        var root = OutlineParser.Parse(OutlineFormat.Json, deep);
        Assert.True(OutlineSearch.Run(root, "[0]", default).PreferList);
        string wide = string.Concat(Enumerable.Range(0, 10000).Select(index => $"# Heading {index}\n"));
        root = OutlineParser.Parse(OutlineFormat.Markdown, wide);
        Assert.False(root.IsTruncated);
        var common = OutlineSearch.Run(root, "Head", default);
        Assert.Equal(OutlineSearch.MaxMatches, common.Matches.Count);
        Assert.True(common.PreferList);
        Assert.NotNull(common.Notice);
        var last = OutlineSearch.Run(root, "Heading 9999", default);
        Assert.Same(root.Children[9999], Assert.Single(Assert.Single(last.Matches)));
        Assert.Null(last.Notice);
        Assert.NotNull(OutlineSearch.Run(root, new string('?', 257), default).Notice);
        Assert.Throws<OperationCanceledException>(() => OutlineSearch.Run(root, "*", new CancellationToken(true)));
    }

    private static void CheckChildren(OutlineNode root, OutlineNode parent)
    {
        int end = parent.FullSpan.Start;
        foreach (var child in parent.Children)
        {
            Assert.False(string.IsNullOrWhiteSpace(child.Name));
            Assert.InRange(child.FullSpan.Start, end, parent.FullSpan.End - 1);
            Assert.InRange(child.FullSpan.End, child.FullSpan.Start + 1, parent.FullSpan.End);
            Assert.True(child.FullSpan.Contains(child.NameSpan.Start));
            Assert.InRange(child.NameSpan.End, child.NameSpan.Start, child.FullSpan.End);
            Assert.Same(child, root.Find(child.NameSpan));
            CheckChildren(root, child);
            end = child.FullSpan.End;
        }
    }

    private static void AssertPath(OutlineNode root, int position, params string[] expected) =>
        Assert.Equal(expected, root.PathAt(position).Select(node => node.Name));
}
