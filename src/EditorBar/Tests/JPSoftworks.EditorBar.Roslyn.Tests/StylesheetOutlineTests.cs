// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class StylesheetOutlineTests
{
    [Theory]
    [InlineData("style.scss", "Scss")]
    [InlineData("mixins.LESS", "Less")]
    public void MapsNestedRulesAndSkipsIncompleteDefinitions(string path, string expected)
    {
        const string text = ".a { .b { } .c {";
        var format = OutlineParser.GetFormat(path)!.Value;
        Assert.Equal(expected, format.ToString());
        var root = OutlineParser.Parse(format, text);
        var outer = Assert.Single(root.Children);
        Assert.Equal(".a > .b", OutlineSymbolText.FullName(format, root, outer.Children[0], text.Substring));
        Assert.Null(OutlineSymbolText.Definition(outer.Children[1], i => text[i]));
        Assert.NotNull(OutlineSymbolText.Definition(outer.Children[0], i => text[i]));
    }

    [Fact]
    public void ScssPreservesSelectorNestingAndDeclarationSpans()
    {
        const string text = """
            $space: 4px;
            @function scale($n) { @return $n * $space; }
            @mixin badge($name) {
                @media screen and (min-width: 20em) {
                    .badge-#{$name}, .icon {
                        &:hover { padding: scale(2); }
                    }
                }
            }
            """;
        var root = OutlineParser.Parse(OutlineFormat.Scss, text);
        Assert.Equal(new[] { "$space", "scale", "badge" }, root.Children.Select(node => node.Name));
        Assert.Equal(new[] { OutlineKind.Field, OutlineKind.Function, OutlineKind.Function }, root.Children.Select(node => node.Kind));
        var path = root.PathAt(text.IndexOf("padding", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "badge", "@media screen and (min-width: 20em)", ".badge-#{$name}, .icon", "&:hover" },
            path.Select(node => node.Name));
        Assert.Equal(OutlineKind.CssRule, path.Last().Kind);
        Assert.Same(path.Last(), root.Find(path.Last().NameSpan));
        Assert.Empty(path.Last().Children);
        var function = root.Children[1];
        Assert.Equal("scale", text.Substring(function.NameSpan.Start, function.NameSpan.Length));
        var definition = OutlineSymbolText.Definition(function, i => text[i])!.Value;
        Assert.Equal("@function scale($n) { @return $n * $space; }", text.Substring(definition.Start, definition.Length));
    }

    [Fact]
    public void LessDistinguishesGuardedMixinDeclarationsFromCallsAndInterpolatedSelectors()
    {
        const string text = """
            @prefix: trail;
            .rounded(@r: 2px; @tone: red) when (@r > 0) { border-radius: @r; }
            .@{prefix}-item {
                .rounded(3px; blue);
                &:focus { outline: none; }
                @label: "text"
            }
            """;
        var root = OutlineParser.Parse(OutlineFormat.Less, text);
        Assert.Equal(new[] { "@prefix", ".rounded", ".@{prefix}-item" }, root.Children.Select(node => node.Name));
        Assert.Equal(OutlineKind.Function, root.Children[1].Kind);
        var children = root.Children[2].Children;
        Assert.Equal(new[] { "&:focus", "@label" }, children.Select(node => node.Name));
        Assert.Equal(OutlineKind.Field, children[1].Kind);
        Assert.Equal("@label: \"text\"", text.Substring(children[1].FullSpan.Start, children[1].FullSpan.Length));
    }

    [Fact]
    public void IgnoresCommentsStringsEscapesAndUnquotedUrls()
    {
        const string text = """
            // .skip { }
            /* @mixin fake() { .nested {} } */
            .card {
                content: "x \" } .fake {";
                background: url(https://example.test/a); .real { color: red; }
                mask: url(data:image/svg+xml;utf8,<svg>{x}</svg>);
                .brace\{name[data-label="}"] { content: ';'; }
            }
            .next {}
            """;
        foreach (var format in new[] { OutlineFormat.Scss, OutlineFormat.Less })
        {
            var root = OutlineParser.Parse(format, text);
            Assert.Equal(new[] { ".card", ".next" }, root.Children.Select(node => node.Name));
            Assert.Equal(new[] { ".real", ".brace\\{name[data-label=\"}\"]" }, root.Children[0].Children.Select(node => node.Name));
        }
    }

    [Fact]
    public void KeepsOpenBlocksWhileEditingWithoutReadingPastEndOfFile()
    {
        foreach (var tail in new[] { "/* .fake {}", "content: 'x\\", "color: #{$value", "background: url(//cdn" })
        {
            var text = ".first {} .outer { .active { " + tail;
            var root = OutlineParser.Parse(OutlineFormat.Scss, text);
            Assert.Equal(new[] { ".outer", ".active" }, root.PathAt(text.Length).Select(node => node.Name));
            Assert.False(root.IsTruncated);
        }
    }

    [Fact]
    public void BoundsLabelsDepthAndWidthAndHonorsCancellation()
    {
        var selector = "." + new string('s', 500);
        var node = Assert.Single(OutlineParser.Parse(OutlineFormat.Scss, selector + " {}").Children);
        Assert.True(node.IsNameTruncated);
        Assert.Equal(selector, OutlineSymbolText.Name(node, selector.Substring));

        var deep = string.Concat(Enumerable.Repeat(".a {", OutlineProtocol.MaxDepth + 1));
        var nested = OutlineParser.Parse(OutlineFormat.Less, deep);
        Assert.True(nested.IsTruncated);
        Assert.Equal(OutlineProtocol.MaxDepth, nested.PathAt(deep.Length).Count());

        var wide = string.Concat(Enumerable.Repeat("$a: 1;", OutlineParser.MaxNodes + 1));
        var root = OutlineParser.Parse(OutlineFormat.Scss, wide);
        Assert.True(root.IsTruncated);
        Assert.Equal(OutlineParser.MaxNodes, root.Children.Count);
        Assert.Throws<OperationCanceledException>(() =>
            StylesheetOutlineParser.Parse(wide, root, OutlineFormat.Scss, new CancellationToken(true)));
    }
}
