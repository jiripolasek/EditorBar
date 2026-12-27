// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

#if NET48
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class TreeSitterLocateTests
{
    [Theory]
    [InlineData("py", "# \U0001f332\r\nclass Station:\r\n  def locate(self): return 42", "Station/locate")]
    [InlineData("jsx", "export const Card = () => { const draw = () => <b>{42}</b>; };", "Card/draw")]
    [InlineData("ts", "namespace App { export class Page { read() { return 42; } } }", "App/Page/read")]
    [InlineData("tsx", "export function Map() { const draw = () => <b>{42}</b>; }", "Map/draw")]
    [InlineData("sh", "function build { locate() { echo 42; }; }\n", "build/locate")]
    [InlineData("c", "struct Tile { int values[42]; };", "Tile/values")]
    [InlineData("cpp", "namespace Map { struct Tile { int read() { return 42; } }; }", "Map/Tile/read")]
    [InlineData("css", "@media screen { .tile { & .text { width: 42px; } } }", "@media screen/.tile/& .text")]
    [InlineData("go", "package app\ntype Index interface { lookup() [42]int }\n", "Index/lookup")]
    [InlineData("html", "<body><main class='routes'><span id='lookup'>42</span></main></body>", "body/routes/lookup")]
    [InlineData("java", "class App { record Entry(int id) { int lookup() { return 42; } } }", "App/Entry/lookup")]
    [InlineData("php", "<?php namespace App\\Maps { trait Cache { function lookup() { return 42; } } }", "App\\Maps/Cache/lookup")]
    [InlineData("rb", "module App\n  class Map\n    def self.lookup!; 42; end\n  end\nend\n", "App/Map/lookup!")]
    [InlineData("rs", "mod app { impl<T> Table<T> { fn lookup(&self) -> u32 { 42 } } }", "app/Table<T>/lookup")]
    [InlineData("razor", "@* \U0001f332 *@\n<main><br><span>End</span></main>\n@code { int Read() { return 42; } }", "@code/Read")]
    [InlineData("vue", "<script setup lang='ts'>const load = () => 42;</script>", "script/load")]
    [InlineData("svelte", "<script>let count = 42;</script>", "script/count")]
    public async Task FocusedQueriesPreserveNamesSpansAndHierarchy(string extension, string source, string expected)
    {
        var format = OutlineParser.GetFormat("file." + extension)!.Value;
        int position = source.IndexOf("42", StringComparison.Ordinal);
        var document = new object();
        var fresh = await Locate(document, format, source, position);
        var original = await OutlineWorker.ParseAsync(document, format, source, default);
        var cached = await Locate(document, format, source, position);

        var path = original.PathAt(position).ToArray();
        Assert.Equal(expected, string.Join("/", path.Select(node => node.Name)));
        foreach (var page in new[] { fresh, cached })
        {
            var located = page.PathAt(position).ToArray();
            Assert.Equal(path.Select(node => node.FullSpan), located.Select(node => node.FullSpan));
            Assert.Equal(path.Select(node => node.NameSpan), located.Select(node => node.NameSpan));
            Assert.Equal(path.Select(node => node.Kind), located.Select(node => node.Kind));
        }
    }

    [Fact]
    public async Task LocatesBeyondTheLastIndexedMethodWithoutReplacingTheCachedRows()
    {
        var document = new object();
        const OutlineFormat format = OutlineFormat.JavaScript;
        const string header = "// \U0001f332\r\nclass Trail {\n";
        string prefix = string.Concat(Enumerable.Repeat("next() {}\n", OutlineProtocol.MaxNodes));
        string source = header + prefix + "summit() { return 42; }\n}";
        int position = source.IndexOf("42", StringComparison.Ordinal);
        var original = await OutlineWorker.ParseAsync(document, format, source, default);
        Assert.True(original.IsTruncated);
        Assert.Null(original.FindDeclaration(new(source.IndexOf("summit", StringComparison.Ordinal), 6)));
        Assert.True(OutlineParser.NeedsLocate(format, original, original.PathAt(position).LastOrDefault(), fromCaret: true));

        var page = await Locate(document, format, source, position);
        var path = page.PathAt(position).ToArray();
        Assert.Equal(new[] { "Trail", "summit" }, path.Select(node => node.Name));
        Assert.InRange(path[0].Children.Count, 1, 17);
        Assert.Equal("summit() { return 42; }", source.Substring(path[1].FullSpan.Start, path[1].FullSpan.Length));
        var end = await Locate(document, format, source, source.Length);
        Assert.Equal("Trail", Assert.Single(end.PathAt(source.Length)).Name);

        string edited = source.Replace(prefix, "baseCamp() {}\n");
        var restored = await OutlineWorker.ParseAsync(document, format, edited, default);
        Assert.False(restored.IsTruncated);
        Assert.Equal(new[] { "baseCamp", "summit" }, Assert.Single(restored.Children).Children.Select(n => n.Name));
    }

    [Theory]
    [InlineData("<script setup lang='ts'>", "function step() {}\n", "function summit() { return 42; }", "</script>", "script/summit")]
    [InlineData("<style>", ".step {}\n", ".summit { width: 42px; }", "</style>", "style/.summit")]
    [InlineData("<style lang='scss'>", ".step {}\n", ".summit { width: 42px; }", "</style>", "style/.summit")]
    [InlineData("<style lang='less'>", ".step {}\n", ".summit { width: 42px; }", "</style>", "style/.summit")]
    public async Task ReachesLateDeclarationsInsideAnEmbeddedBlock(string open, string repeated, string last, string close, string expected)
    {
        string source = "<!-- \U0001f332 -->" + open + string.Concat(Enumerable.Repeat(repeated, OutlineProtocol.MaxNodes)) + last + close;
        int position = source.IndexOf("42", StringComparison.Ordinal);
        var page = await Locate(new object(), OutlineFormat.Vue, source, position);
        Assert.Equal(expected, string.Join("/", page.PathAt(position).Select(node => node.Name)));
    }

    [Fact]
    public async Task SvelteKeepsBlockDelimitersOutsideTheQueryAndIgnoresScriptAndAttributeBraces()
    {
        string gap = string.Concat(Enumerable.Repeat("<p>other</p>", 90));
        string source = "<script>const text = '{#if fake}';</script><main title='{#if no}'>" +
                        "{#if visible}" + gap + "<button id='summit'>42</button>" + gap + "{/if}</main>";
        int position = source.IndexOf("42", StringComparison.Ordinal);
        var page = await Locate(new object(), OutlineFormat.Svelte, source, position);
        Assert.Equal(new[] { "main", "#if visible", "summit" }, page.PathAt(position).Select(node => node.Name));
    }

    [Theory]
    [InlineData("c")]
    [InlineData("cpp")]
    public async Task FindsTheLastDeclaratorInAWideDeclaration(string extension)
    {
        string source = "int " + string.Concat(Enumerable.Repeat("x,", OutlineProtocol.MaxNodes)) + "summit;";
        int position = source.IndexOf("summit", StringComparison.Ordinal);
        var page = await Locate(new object(), OutlineParser.GetFormat("file." + extension)!.Value, source, position);
        Assert.Equal("summit", Assert.Single(page.PathAt(position)).Name);
    }

    [Fact]
    public async Task ReadOnlyLookupsLeaveBothEditedDocumentsReadyForIncrementalChanges()
    {
        using var host = new OutlineWorker.Host();
        int starts = 0;
        host.HostStarted += (_, _) => starts++;
        var first = new object();
        var second = new object();
        const string initial = "class Trail {\nstart() {}\nwalk() {}\nstop() {}\n}";
        const string other = "def first(): pass\ndef second(): pass\n";
        const OutlineFormat js = OutlineFormat.JavaScript;
        const OutlineFormat py = OutlineFormat.Python;
        int caret = initial.IndexOf("walk", StringComparison.Ordinal);
        await host.ParseAsync(first, js, initial, default);
        await host.ParseAsync(second, py, other, default);
        await host.ParseAsync(first, js, initial, default, locatePosition: caret);
        const string temporary = "function elsewhere() {}";
        var lookup = await host.ParseAsync(first, js, temporary, default, locatePosition: 12);
        Assert.Equal("elsewhere", Assert.Single(lookup.Children).Name);
        await host.ParseAsync(new object(), py, "def preview(): pass", default, locatePosition: 5);

        var next = await host.ParseAsync(first, js, initial.Replace("walk", "climb"), default);
        var another = await host.ParseAsync(second, py, other.Replace("first", "start"), default);
        Assert.Equal(new[] { "start", "climb", "stop" }, Assert.Single(next.Children).Children.Select(n => n.Name));
        Assert.Equal(new[] { "start", "second" }, another.Children.Select(n => n.Name));
        Assert.Equal(1, starts);
    }

    private static Task<OutlineNode> Locate(object document, OutlineFormat format, string source, int position) =>
        OutlineWorker.ParseAsync(document, format, source, default, locatePosition: position);
}
#endif
