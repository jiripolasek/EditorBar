// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class CMakeOutlineTests
{
    [Fact]
    public void FollowsNestedFunctionsAndMacrosAndKeepsDeclarationSpans()
    {
        const string text = """
            project(Guide LANGUAGES CXX)
            FUNCTION (create_route name)
              macro(attach)
                add_library(
                  "road-map" STATIC map.cpp)
              endmacro(attach)
              add_test(NAME handles_curve COMMAND check)
            EndFunction()
            add_executable(cli main.cpp)
            add_custom_target(package)
            """;
        var root = OutlineParser.Parse(OutlineFormat.CMake, text);
        Assert.Equal(new[] { "Guide", "create_route", "cli", "package" }, root.Children.Select(node => node.Name));
        var function = root.Children[1];
        Assert.Equal(OutlineKind.Function, function.Kind);
        Assert.Equal(new[] { "attach", "handles_curve" }, function.Children.Select(node => node.Name));
        var path = root.PathAt(text.IndexOf("map.cpp", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "create_route", "attach", "road-map" }, path.Select(node => node.Name));
        var target = path.Last();
        Assert.Same(target, root.Find(target.NameSpan));
        Assert.Equal("road-map", text.Substring(target.NameSpan.Start, target.NameSpan.Length));
        var span = OutlineSymbolText.Definition(function, i => text[i])!.Value;
        Assert.StartsWith("FUNCTION (create_route", text.Substring(span.Start, span.Length));
        Assert.EndsWith("EndFunction()", text.Substring(span.Start, span.Length));
    }

    [Fact]
    public void IgnoresCommandsInsideOtherCallsCommentsAndQuotedArguments()
    {
        const string text = """
            # add_library(comment)
            #[==[ message(]) ]=] function(skipped) ]==]
            message("a \" ) add_library(hidden)" (add_library(nested)))
            message([=[ ) macro(false) ]=])
            message(prefix=") function(hidden)")
            set(x escaped\) add_executable(fake))
            option(ENABLE_ROUTE "use routes" ON)
            add_subdirectory([=[path with spaces]=])
            """;
        var root = OutlineParser.Parse(OutlineFormat.CMake, text);
        Assert.Equal(new[] { "ENABLE_ROUTE", "path with spaces" }, root.Children.Select(node => node.Name));
    }

    [Fact]
    public void UnfinishedDefinitionsRemainNavigableWithoutSelectingToEndOfFile()
    {
        foreach (var text in new[] { "add_library(core", "macro(build)", "function(f)\nendfunction(", "macro(m)\nendmacro(" })
        {
            var root = OutlineParser.Parse(OutlineFormat.CMake, text);
            var node = Assert.Single(root.Children);
            Assert.Same(node, root.Find(node.NameSpan));
            Assert.True(node.IsTruncated);
            Assert.Null(OutlineSymbolText.Definition(node, i => text[i]));
            Assert.False(root.IsTruncated);
        }
    }

    [Fact]
    public void HandlesUnfinishedBlocksAndBoundsDeepNesting()
    {
        const string text = "macro(build)\nadd_library(core\n  [=[unfinished ) endmacro()";
        var root = OutlineParser.Parse(OutlineFormat.CMake, text);
        Assert.Equal(new[] { "build", "core" }, root.PathAt(text.Length).Select(node => node.Name));
        Assert.False(root.IsTruncated);
        Assert.All(root.PathAt(text.Length), node => Assert.Null(OutlineSymbolText.Definition(node, i => text[i])));

        var deep = string.Concat(Enumerable.Repeat("function(f)\n", OutlineProtocol.MaxDepth + 1));
        var partial = OutlineParser.Parse(OutlineFormat.CMake, deep);
        Assert.True(partial.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxDepth, partial.PathAt(deep.Length).Count());
        Assert.All(partial.PathAt(deep.Length), node => Assert.True(node.IsTruncated));
        Assert.Throws<OperationCanceledException>(() => CMakeOutlineParser.Parse(text, root, new CancellationToken(true)));
    }
}
