// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class ManagedLocateTests
{
    [Theory]
    [InlineData("guide.md", "# Atlas", "## Summit", "", "Atlas", "Summit")]
    [InlineData("routes.ini", "[Atlas]", "Summit=1", "", "Atlas", "Summit")]
    [InlineData(".editorconfig", "[*.cs]", "Summit = true", "", "*.cs", "Summit")]
    [InlineData("routes.toml", "[Atlas]", "Summit = 1", "", "Atlas", "Summit")]
    [InlineData("routes.fs", "module Atlas", "let Summit = 1", "", "Atlas", "Summit")]
    [InlineData("Dockerfile", "FROM scratch AS Atlas", "ARG Summit", "", "Atlas", "ARG Summit")]
    [InlineData("routes.bicep", "var Atlas = {", "Summit: 1", "}", "Atlas", "Summit")]
    [InlineData("routes.blood", "namespace Atlas", "fn Summit() {}", "", "Atlas", "Summit")]
    [InlineData("CMakeLists.txt", "function(Atlas)", "add_custom_target(Summit)", "endfunction()", "Atlas", "Summit")]
    [InlineData("routes.proto", "package Atlas;", "message Summit {}", "", "Atlas", "Summit")]
    [InlineData("routes.scss", ".Atlas {", ".Summit {}", "}", ".Atlas", ".Summit")]
    [InlineData("routes.less", ".Atlas {", ".Summit {}", "}", ".Atlas", ".Summit")]
    public void LocatesOmittedSiblingWithExactPathAndDefinition(
        string file,
        string header,
        string entry,
        string footer,
        string container,
        string name)
    {
        var format = OutlineParser.GetWindowFormat(file)!.Value;
        var entries = Enumerable.Range(1, OutlineParser.MaxNodes).Select(i => entry.Replace("Summit", "Trail" + i));
        string text = header + "\n" + string.Join("\n", entries) + "\n" + entry + "\n" + entry.Replace("Summit", "Next") + "\n" + footer;
        int position = text.IndexOf("Summit", StringComparison.Ordinal) + 2;
        var original = OutlineParser.Parse(format, text);
        Assert.True(original.IsTruncated);
        Assert.DoesNotContain(original.PathAt(position), node => node.Name == name);
        Assert.True(OutlineParser.NeedsLocate(format, original, original.PathAt(position).LastOrDefault(), fromCaret: true));

        var root = OutlineParser.Parse(format, text, default, position);
        var path = root.PathAt(position).ToArray();
        Assert.Equal(new[] { container, name }, path.Select(node => node.Name));
        Assert.Same(path[0], Assert.Single(root.Children));
        Assert.InRange(path[0].Children.Count, 3, 17);
        var target = path[1];
        Assert.Equal(text.IndexOf(name, StringComparison.Ordinal), target.NameSpan.Start);
        Assert.Equal(name.Length, target.NameSpan.Length);
        Assert.Same(target, root.FindDeclaration(target.NameSpan));
        Assert.Null(original.FindDeclaration(target.NameSpan));
        var definition = OutlineSymbolText.Definition(target, i => text[i])!.Value;
        Assert.Equal(text.IndexOf(entry, StringComparison.Ordinal), definition.Start);
        Assert.Equal(entry, text.Substring(definition.Start, definition.Length));
    }

    [Fact]
    public void LocatesNestedRuleBeyondTheNormalDepthLimit()
    {
        int depth = OutlineProtocol.MaxDepth + 32;
        string text = string.Concat(Enumerable.Repeat(".group {\n", depth)) + ".Summit {}\n" + new string('}', depth);
        int position = text.IndexOf("Summit", StringComparison.Ordinal);
        var original = OutlineParser.Parse(OutlineFormat.Scss, text);
        Assert.True(original.IsTruncated);
        Assert.True(original.PathAt(position).Last().IsTruncated);

        var root = OutlineParser.Parse(OutlineFormat.Scss, text, default, position);
        var path = root.PathAt(position).ToArray();
        Assert.Equal(depth + 1, path.Length);
        var target = path.Last();
        Assert.Equal(".Summit", target.Name);
        Assert.Equal(".Summit {}", text.Substring(target.FullSpan.Start, target.FullSpan.Length));
    }
}
