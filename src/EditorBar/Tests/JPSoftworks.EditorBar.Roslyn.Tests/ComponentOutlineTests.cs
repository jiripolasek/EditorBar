// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class ComponentOutlineTests
{
    [Theory]
    [InlineData("Page.Vue", "Vue")]
    [InlineData("Page.svelte", "Svelte")]
    [InlineData("Page.razor", "Razor")]
    [InlineData("Page.cshtml", "Razor")]
    public void UsesTheComponentWorkerEvenWhenVisualStudioOpensMarkupAsXml(string file, string expected)
    {
        foreach (string editor in new[] { "html", "XML", "text" })
        {
            var format = OutlineParser.GetWindowFormat(file, editor);
            Assert.Equal(expected, format?.ToString());
            Assert.Equal(format, OutlineParser.GetFormat(file, editor));
            Assert.True(format!.Value.UsesTreeSitter());
        }
    }

    [Fact]
    public void PreservesTheXmlProviderForOtherXmlDocuments()
    {
        Assert.Null(OutlineParser.GetFormat("settings.config", "XML"));
        Assert.Equal(OutlineFormat.Xml, OutlineParser.GetWindowFormat("settings.config", "XML"));
    }

#if NET48
    [Fact]
    public async Task VueKeepsMarkupScriptAndNestedStylesInSourceOrder()
    {
        const string text = """
            <template><article id="map"><TrailCard v-if="visible" /></article></template>
            <script setup lang="ts">
            interface Route { name: string; }
            const props = defineProps<Route>();
            const summit = () => props.name;
            function plan(route: Route) { const local = 42; return local; }
            </script>
            <style scoped lang="scss">.route { &:focus { color: red; } }</style>
            """;
        var root = await Parse(OutlineFormat.Vue, text);
        Assert.False(root.IsTruncated);
        Assert.Equal(new[] { "template", "script", "style" }, root.Children.Select(n => n.Name));
        Assert.Equal(new[] { "Route", "props", "summit", "plan" }, root.Children[1].Children.Select(n => n.Name));
        AssertPath(root, text, "TrailCard", "template", "map", "TrailCard");
        AssertPath(root, text, "42", "script", "plan");
        AssertPath(root, text, "red", "style", ".route", "&:focus");
    }

    [Fact]
    public async Task SvelteHandlesMultipleScriptsStateAndStyleDeclarations()
    {
        const string text = """
            <script context="module">export function load() { return 1; }</script>
            <script>
              export let title = "hello";
              let count = $state(0);
              function show() { count++; }
            </script>
            <main><button on:click={show}>{title}</button></main>
            <style>.panel { color: blue; }</style>
            """;
        var root = await Parse(OutlineFormat.Svelte, text);
        Assert.Equal(new[] { "script", "script", "main", "style" }, root.Children.Select(n => n.Name));
        Assert.Equal(new[] { "title", "count", "show" }, root.Children[1].Children.Select(n => n.Name));
        AssertPath(root, text, "return 1", "script", "load");
        AssertPath(root, text, "{title}", "main", "button");
        AssertPath(root, text, "blue", "style", ".panel");
    }

    [Fact]
    public async Task SvelteGroupsMatchedBlocksInMarkupOnly()
    {
        const string text = """
            <script>const example = "{#if fake}{/if}";</script>
            <!-- {#if ignored}{/if} -->
            <main>
              {#each trails as trail}
                {#if trail.height > 0}<a>{trail.title}</a>{:else}Closed{/if}
              {/each}
              {#snippet details(item)}<p>{item}</p>{/snippet}
              {#await data}{:then result}{#key result}<b>{result}</b>{/key}{/await}
              {#if unfinished}<hr>
            </main>
            """;
        var root = await Parse(OutlineFormat.Svelte, text);
        Assert.Equal(new[] { "script", "main" }, root.Children.Select(n => n.Name));
        Assert.Equal(new[] { "#each trails as trail", "#snippet details(item)", "#await data", "hr" },
            root.Children[1].Children.Select(n => n.Name));
        AssertPath(root, text, "trail.title", "main", "#each trails as trail", "#if trail.height > 0", "a");
        AssertPath(root, text, "{result}", "main", "#await data", "#key result", "b");
        var node = root.Children[1].Children[0].Children[0];
        Assert.Equal("{#if trail.height > 0}<a>{trail.title}</a>{:else}Closed{/if}", text.Substring(node.FullSpan.Start, node.FullSpan.Length));
        var nested = await Parse(OutlineFormat.Svelte, string.Concat(Enumerable.Repeat("{#if ok}", OutlineProtocol.MaxDepth + 1)));
        Assert.True(nested.IsTruncated);
    }

    [Fact]
    public async Task ShiftsCachedOffsetsAndReplacesTheEmbeddedGrammar()
    {
        using var host = new OutlineWorker.Host();
        var key = new object();
        const string script = "<script>function step() { return 3; }</script>";
        foreach (var version in new[] { script, "<p>\uD83C\uDF3F</p>\r\n" + script,
            "<script lang='ts'>type S = string; function step(): number { return 3; }</script>" })
        {
            var root = await host.ParseAsync(key, OutlineFormat.Vue, version, CancellationToken.None);
            var step = root.PathAt(version.IndexOf("return", StringComparison.Ordinal)).Last();
            Assert.Equal(version.IndexOf("step", StringComparison.Ordinal), step.NameSpan.Start);
            Assert.Equal("script > step", OutlineSymbolText.FullName(OutlineFormat.Vue, root, step, version.Substring));
            Assert.Same(step, root.Find(step.NameSpan));
        }
    }

    [Fact]
    public async Task LeavesExternalOrUnsupportedContentOpaqueAndBoundsRegionCount()
    {
        const string text = """
            <script src="elsewhere.js">function skip() { }</script>
            <script type="application/json">{ "name": 1 }</script>
            <style lang="stylus">.a { }</style>
            """;
        var root = await Parse(OutlineFormat.Vue, text);
        Assert.Equal(3, root.Children.Count);
        Assert.All(root.Children, block => Assert.Empty(block.Children));
        var many = await Parse(OutlineFormat.Svelte, string.Concat(Enumerable.Repeat("<script>let x = 1;</script>", 100)));
        Assert.True(many.IsTruncated);
        Assert.True(many.Children.Count < 100);
    }

    private static Task<OutlineNode> Parse(OutlineFormat format, string text) =>
        OutlineWorker.ParseAsync(new object(), format, text, CancellationToken.None);

    private static void AssertPath(OutlineNode root, string source, string marker, params string[] expected) =>
        Assert.Equal(expected, root.PathAt(source.IndexOf(marker, StringComparison.Ordinal)).Select(n => n.Name));
#endif
}
