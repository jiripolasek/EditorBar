// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class TreeSitterOutlineTests
{
    [Theory]
    [InlineData("demo.PY", "Python")]
    [InlineData("model.js", "JavaScript")]
    [InlineData("panel.jsx", "JavaScript")]
    [InlineData("view.d.ts", "TypeScript")]
    [InlineData("panel.TSX", "Tsx")]
    [InlineData("main.pyw", "Python")]
    [InlineData("model.pyi", "Python")]
    [InlineData("module.mjs", "JavaScript")]
    [InlineData("module.cjs", "JavaScript")]
    [InlineData("module.mts", "TypeScript")]
    [InlineData("module.cts", "TypeScript")]
    [InlineData("build.sh", "Bash")]
    [InlineData("build.bash", "Bash")]
    [InlineData("main.cpp", "Cpp")]
    [InlineData("guide.HPP", "Cpp")]
    [InlineData("routes.h", "Cpp")]
    [InlineData("card.CSS", "Css")]
    [InlineData("main.go", "Go")]
    [InlineData("index.html", "Html")]
    [InlineData("trails.HTM", "Html")]
    [InlineData("App.java", "Java")]
    [InlineData("index.php", "Php")]
    [InlineData("model.rb", "Ruby")]
    [InlineData("lib.rs", "Rust")]
    public void SelectsGrammarByFileExtension(string path, string format)
    {
        var selected = OutlineParser.GetFormat(path, "TypeScript");
        Assert.Equal(format, selected?.ToString());
        Assert.True(selected!.Value.UsesWorker());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    public void RejectsInvalidFocusedArrayOrdinals(int ordinal)
    {
        const string source = "- item";
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(-1);
        writer.Write(1);
        writer.Write((byte)OutlineKind.ArrayItem);
        writer.Write(0);
        writer.Write(source.Length);
        writer.Write(0);
        writer.Write(1);
        writer.Write(ordinal);
        buffer.Position = 0;
        using var reader = new BinaryReader(buffer);
        Assert.Throws<InvalidDataException>(() => OutlineWorker.ReadOutline(reader, source, locatePosition: 2));
    }

    [Theory]
    [InlineData(false, 256, false)]
    [InlineData(false, 257, true)]
    [InlineData(true, 300, false)]
    public void DistinguishesClippedNamesFromSyntheticArrayLabels(bool array, int length, bool clipped)
    {
        string source = "  " + new string('x', length);
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(-1);
        writer.Write(1);
        writer.Write((byte)(array ? OutlineKind.ArrayItem : OutlineKind.Method));
        writer.Write(0);
        writer.Write(source.Length);
        writer.Write(2);
        writer.Write(source.Length);
        buffer.Position = 0;
        using var reader = new BinaryReader(buffer);
        var root = OutlineWorker.ReadOutline(reader, source);
        var node = Assert.Single(root.Children);
        Assert.Equal(clipped, node.IsNameTruncated);
        Assert.Equal(array ? "[0]" : source.Substring(2), OutlineSymbolText.FullName(OutlineFormat.Yaml, root, node, source.Substring));
        Assert.Equal(array ? "[0]" : source.Substring(2, 256), node.Name);
        Assert.Equal(new AnchorPointTextSpan(2, length), node.NameSpan);
    }

    [Fact]
    public void RejectsRangesOutsideSnapshot()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(-1);
        writer.Write(1);
        writer.Write((byte)OutlineKind.Method);
        writer.Write(0);
        writer.Write(50);
        writer.Write(0);
        writer.Write(2);
        buffer.Position = 0;
        using var reader = new BinaryReader(buffer);
        Assert.Throws<InvalidDataException>(() => OutlineWorker.ReadOutline(reader, "run()"));
    }

    [Fact]
    public async Task SkipsOversizedSource()
    {
        string source = "class Skip {}\n" + new string(' ', OutlineProtocol.MaxCharacters);
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.JavaScript, source, CancellationToken.None);
        Assert.Empty(root.Children);
    }

    [Fact]
    public void ProtectsEditedDocumentsAndEvictsLeastRecentlyEdited()
    {
        var cache = new OutlineDocumentCache();
        var first = new object();
        var second = new object();
        var third = new object();
        byte Save(object key, string source, bool initial = false)
        {
            var (slot, _) = cache.Lookup(key, OutlineFormat.Python, initial);
            cache.Commit(slot, key, OutlineFormat.Python, source, initial);
            return slot;
        }

        var a = Save(first, "one");
        var b = Save(second, "preview", initial: true);
        Assert.NotEqual(a, b);
        Assert.Equal(b, Save(third, "other preview", initial: true));
        Assert.Equal(b, Save(second, "two"));
        Assert.Equal(a, Save(first, "changed"));
        Assert.Equal(OutlineProtocol.Uncached, Save(third, "preview only", initial: true));
        Assert.Equal("two", cache.Lookup(second, OutlineFormat.Python, false).Source);
        Assert.Equal(b, Save(third, "three"));
        Assert.Null(cache.Lookup(second, OutlineFormat.Python, false).Source);
        Assert.Equal("changed", cache.Lookup(first, OutlineFormat.Python, false).Source);
        Assert.Null(cache.Lookup(first, OutlineFormat.Tsx, false).Source);
        Assert.Equal(a, cache.Remove(first));
        Assert.Null(cache.Remove(first));
        Assert.Equal(a, Save(second, "reopened", initial: true));
        Assert.Equal("three", cache.Lookup(third, OutlineFormat.Python, false).Source);
    }

#if NET48
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CachedEditsStayWithTheirDocumentAcrossEvictionAndClose(bool sameGrammar)
    {
        var first = new object();
        var second = new object();
        var third = new object();
        const string firstText = "class Station:\n    def lookup(self): return 1\n";
        var secondFormat = sameGrammar ? OutlineFormat.Python : OutlineFormat.Tsx;
        string secondText = sameGrammar
            ? "def helper():\n    def nested(): return 1\n    return nested()\n"
            : "export const Card = () => { const nested = () => <b/>; return nested(); };";

        await OutlineWorker.ParseAsync(first, OutlineFormat.Python, firstText, CancellationToken.None);
        await OutlineWorker.ParseAsync(second, secondFormat, secondText, CancellationToken.None);
        var preview = await OutlineWorker.ParseAsync(third, OutlineFormat.Python, "def preview(): pass", CancellationToken.None, isInitial: true);
        Assert.Equal("preview", Assert.Single(preview.Children).Name);

        var firstEdit = firstText.Replace("lookup", "find_trail");
        var secondEdit = secondText.Replace("nested", "render");
        var a = await OutlineWorker.ParseAsync(first, OutlineFormat.Python, firstEdit, CancellationToken.None);
        var b = await OutlineWorker.ParseAsync(second, secondFormat, secondEdit, CancellationToken.None);
        await OutlineWorker.ParseAsync(third, OutlineFormat.Python, "def saved(): pass", CancellationToken.None);
        var reopened = await OutlineWorker.ParseAsync(first, OutlineFormat.Python, firstEdit, CancellationToken.None);
        await OutlineWorker.ReleaseAsync(first);
        var afterClose = await OutlineWorker.ParseAsync(first, OutlineFormat.Python, firstText, CancellationToken.None);

        AssertSameOutline(a, reopened);
        Assert.Equal("lookup", Assert.Single(Assert.Single(afterClose.Children).Children).Name);
        AssertSameOutline(await OutlineWorker.ParseAsync(new object(), OutlineFormat.Python, firstEdit, CancellationToken.None), a);
        AssertSameOutline(await OutlineWorker.ParseAsync(new object(), secondFormat, secondEdit, CancellationToken.None), b);
    }

    [Theory]
    [InlineData("routes.py", "# \uD83C\uDF3F\r\nclass Station:\r\n  def read(self):\r\n    def inner(): return 42\r\n    return inner()\r\n", "Station/read/inner")]
    [InlineData("routes.js", "export class Route { run() { return 42; } stop() {} }", "Route/run")]
    [InlineData("card.jsx", "export const Card = () => { const render = () => <b>{42}</b>; return render(); };", "Card/render")]
    [InlineData("map.ts", "namespace Map { export interface Route { name: string; } export class Pin { getId(): number { return 42; } } }", "Map/Pin/getId")]
    [InlineData("map.tsx", "export function Map() { const draw = (i: number) => <b>{42}</b>; return draw(1); }", "Map/draw")]
    public async Task ReturnsHierarchyAndExactNameSpans(string fileName, string source, string expected)
    {
        var format = OutlineParser.GetFormat(fileName)!.Value;
        var root = await OutlineWorker.ParseAsync(new object(), format, source, CancellationToken.None);
        AssertPath(root, source, expected);
    }

    private static void AssertPath(OutlineNode root, string source, string expected)
    {
        Assert.False(root.IsTruncated);
        var path = root.PathAt(source.IndexOf("42", StringComparison.Ordinal)).ToArray();
        Assert.Equal(expected, string.Join("/", path.Select(node => node.Name)));
        Assert.All(path, node =>
        {
            Assert.Same(node, root.Find(node.NameSpan));
            Assert.Equal(node.Name, source.Substring(node.NameSpan.Start, node.NameSpan.Length));
        });
    }

    [Theory]
    [InlineData("sh")]
    [InlineData("cpp")]
    [InlineData("css")]
    [InlineData("go")]
    [InlineData("html")]
    [InlineData("java")]
    [InlineData("php")]
    [InlineData("rb")]
    [InlineData("rs")]
    public async Task NewGrammarsTrackRenamesAndExactNameSpans(string extension)
    {
        var (source, path) = extension switch
        {
            "sh" => ("function build { lookup() { echo 42; }; }\n", "build/lookup"),
            "cpp" => ("namespace Map { struct Trail { int lookup() { int id = 42; return id; } }; }", "Map/Trail/lookup"),
            "css" => ("@media screen, print { .card { & .lookup { width: 42px; } } }", "@media screen, print/.card/& .lookup"),
            "go" => ("package app\ntype Index interface { lookup() [42]int }\n", "Index/lookup"),
            "html" => ("<body><main class='routes'><span id=lookup>42</span></main></body>", "body/routes/lookup"),
            "java" => ("class App { record Entry(int id) { int lookup() { return 42; } } }", "App/Entry/lookup"),
            "php" => ("<?php namespace App\\Maps { trait Cache { function lookup() { return 42; } } }", "App\\Maps/Cache/lookup"),
            "rb" => ("module App\n  class Map\n    def self.lookup!; 42; end\n  end\nend\n", "App/Map/lookup!"),
            "rs" => ("mod app { impl<T> Table<T> { fn lookup(&self) -> u32 { 42 } } }", "app/Table<T>/lookup"),
            _ => throw new ArgumentOutOfRangeException(nameof(extension))
        };

        var format = OutlineParser.GetFormat("sample." + extension)!.Value;
        var document = new object();
        var original = await OutlineWorker.ParseAsync(document, format, source, CancellationToken.None);
        AssertPath(original, source, path);

        var renamed = source.Replace("lookup", "lookup_value");
        var changed = await OutlineWorker.ParseAsync(document, format, renamed, CancellationToken.None);
        AssertPath(changed, renamed, path.Replace("lookup", "lookup_value"));
        AssertSameOutline(await OutlineWorker.ParseAsync(new object(), format, renamed, CancellationToken.None), changed);
    }

    [Fact]
    public async Task CppDistinguishesMembersAndQualifiedDefinitions()
    {
        const string type = "template<typename T> class Trail { public: Trail(); ~Trail(); T& lookup(); int x, y; bool (*check)(T); };";
        const string method = "template<typename T> T& Trail<T>::lookup() { int local = 42; return x; }";
        const string source = "namespace Park::Map { " + type + " " + method + " void run(); }";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Cpp, source, CancellationToken.None);
        AssertPath(root, source, "Park::Map/Trail<T>::lookup");
        var symbols = Assert.Single(root.Children).Children;
        Assert.Equal(new[] { "Trail", "Trail<T>::lookup", "run" }, symbols.Select(n => n.Name));
        Assert.Equal(new[] { OutlineKind.Class, OutlineKind.Method, OutlineKind.Function }, symbols.Select(n => n.Kind));
        Assert.Equal(type, source.Substring(symbols[0].FullSpan.Start, symbols[0].FullSpan.Length));
        Assert.Equal(method, source.Substring(symbols[1].FullSpan.Start, symbols[1].FullSpan.Length));
        var members = symbols[0].Children;
        Assert.Equal(new[] { "Trail", "~Trail", "lookup", "x", "y", "check" }, members.Select(n => n.Name));
        Assert.All(members.Take(3), n => Assert.Equal(OutlineKind.Method, n.Kind));
        Assert.All(members.Skip(3), n => Assert.Equal(OutlineKind.Field, n.Kind));
    }

    [Fact]
    public async Task CppPreservesEnumMembersAliasesAndDefinitionSpans()
    {
        const string type = "struct Point { enum class Axis { X, Y = 42 }; using Value = int; };";
        const string source = type + " typedef Point Marker; void run() { struct Point *p; }";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Cpp, source, CancellationToken.None);
        AssertPath(root, source, "Point/Axis/Y");
        Assert.Equal(new[] { "Point", "Marker", "run" }, root.Children.Select(n => n.Name));
        Assert.Equal(type, source.Substring(root.Children[0].FullSpan.Start, root.Children[0].FullSpan.Length));
        var members = root.Children[0].Children;
        Assert.Equal(new[] { OutlineKind.Enum, OutlineKind.TypeAlias }, members.Select(n => n.Kind));
        Assert.All(members[0].Children, n => Assert.Equal(OutlineKind.Constant, n.Kind));
        Assert.Empty(root.Children[2].Children);
    }

    [Fact]
    public async Task HtmlPrefersIdsAndKeepsVoidTagsAndRawTextAsLeaves()
    {
        const string image = "<img class='icon' ID=\"map\">";
        const string source = "<main><br>Caption" + image + "more text<input/><section class='card large' id=''>42</section>" +
            "<script>const text = '<p>';</script><style>body{}</style></main>";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Html, source, CancellationToken.None);
        AssertPath(root, source, "main/card large");
        var elements = Assert.Single(root.Children).Children;
        Assert.Equal(new[] { "br", "map", "input", "card large", "script", "style" }, elements.Select(n => n.Name));
        Assert.Equal("<br>", source.Substring(elements[0].FullSpan.Start, elements[0].FullSpan.Length));
        Assert.Equal(image, source.Substring(elements[1].FullSpan.Start, elements[1].FullSpan.Length));
        Assert.All(elements, n =>
        {
            Assert.Equal(OutlineKind.Element, n.Kind);
            Assert.Equal(n.Name, source.Substring(n.NameSpan.Start, n.NameSpan.Length));
            Assert.Empty(n.Children);
        });
    }

    [Fact]
    public async Task GoDistinguishesGroupedTypesAndReceiverMethods()
    {
        const string source = "package app\ntype (\n Point struct{}\n Index interface { Read() int }\n Alias = Point\n)\n" +
            "func (p *Point) Read() int { return 42 }\nfunc Run() {}\n";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Go, source, CancellationToken.None);
        AssertPath(root, source, "Read");
        Assert.Equal(new[] { "Point", "Index", "Alias", "Read", "Run" }, root.Children.Select(n => n.Name));
        Assert.Equal(new[] { OutlineKind.Struct, OutlineKind.Interface, OutlineKind.TypeAlias, OutlineKind.Method, OutlineKind.Function },
            root.Children.Select(n => n.Kind));
        Assert.Equal("Read", Assert.Single(root.Children[1].Children).Name);
    }

    [Fact]
    public async Task RustDistinguishesMethodsFromFreeFunctions()
    {
        const string source = "mod m { trait Read { fn read(&self); } struct Map; impl Read for Map { fn read(&self) {} } fn run() {} }";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Rust, source, CancellationToken.None);
        var members = Assert.Single(root.Children).Children;
        Assert.Equal(new[] { "Read", "Map", "Map", "run" }, members.Select(n => n.Name));
        Assert.Equal(OutlineKind.Method, Assert.Single(members[0].Children).Kind);
        Assert.Equal(OutlineKind.Struct, members[1].Kind);
        Assert.Equal(OutlineKind.Method, Assert.Single(members[2].Children).Kind);
        Assert.Equal(OutlineKind.Function, members[3].Kind);
    }

    [Fact]
    public async Task CssKeepsHeadersAndIgnoresDeclarationsInsideRules()
    {
        const string source = "@supports (display: grid)  {\r\n  .a,\r\n  .b { color: blue; }\r\n}\r\n" +
            "@keyframes spin { from { opacity: 0; } to { opacity: 1; } }";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Css, source, CancellationToken.None);
        Assert.Equal(new[] { "@supports (display: grid)", "spin" }, root.Children.Select(n => n.Name));
        var rule = Assert.Single(root.Children[0].Children);
        Assert.Equal(OutlineKind.CssRule, rule.Kind);
        Assert.Equal(".a,\r\n  .b", rule.Name);
        Assert.Empty(rule.Children);
        Assert.Empty(root.Children[1].Children);
    }

    [Theory]
    [InlineData("panel.jsx")]
    [InlineData("panel.tsx")]
    public async Task DistinguishesConstComponentsFromFunctions(string fileName)
    {
        const string source = """
            export function SummitPanel() {
                const Metric = () => <b/>;
                return <Metric/>;
            }
            export const TrailHeader = () => <h1/>;
            let render = () => <div/>;
            """;
        var format = OutlineParser.GetFormat(fileName)!.Value;
        var root = await OutlineWorker.ParseAsync(new object(), format, source, CancellationToken.None);

        Assert.Collection(root.Children,
            panel =>
            {
                Assert.Equal(OutlineKind.Function, panel.Kind);
                var metric = Assert.Single(panel.Children);
                Assert.Equal("Metric", metric.Name);
                Assert.Equal(OutlineKind.Constant, metric.Kind);
            },
            header => Assert.Equal(OutlineKind.Constant, header.Kind),
            render => Assert.Equal(OutlineKind.Function, render.Kind));
    }

    [Fact]
    public async Task PreservesTypeAliasAndItsMembers()
    {
        const string source = "type Props = { elevation: number };";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Tsx, source, CancellationToken.None);
        var alias = Assert.Single(root.Children);
        Assert.Equal(OutlineKind.TypeAlias, alias.Kind);
        Assert.Equal(OutlineKind.Property, Assert.Single(alias.Children).Kind);
    }

    [Fact]
    public async Task EditsAndGrammarSwitchesAgreeWithFreshParses()
    {
        var document = new object();
        const string initial = "# \uD83D\uDE80\r\nclass Station:\r\n    def lookup(self): return 42\r\n";
        var edited = initial.Replace("\uD83D\uDE80", "\uD83D\uDE81");
        var renamed = edited.Replace("lookup", "find_trail");
        var root = await OutlineWorker.ParseAsync(document, OutlineFormat.Python, initial, CancellationToken.None);
        Assert.Equal("lookup", Assert.Single(Assert.Single(root.Children).Children).Name);
        await OutlineWorker.ParseAsync(document, OutlineFormat.Python, edited, CancellationToken.None);
        var changed = await OutlineWorker.ParseAsync(document, OutlineFormat.Python, renamed, CancellationToken.None);
        var ts = await OutlineWorker.ParseAsync(document, OutlineFormat.TypeScript, "interface A { go(): void }", CancellationToken.None);
        Assert.Equal(OutlineKind.Interface, Assert.Single(ts.Children).Kind);
        var clean = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Python, renamed, CancellationToken.None);
        var method = Assert.Single(Assert.Single(changed.Children).Children);
        var reference = Assert.Single(Assert.Single(clean.Children).Children);
        Assert.Equal("find_trail", method.Name);
        Assert.Equal(OutlineKind.Method, method.Kind);
        Assert.Equal(reference.NameSpan, method.NameSpan);
        Assert.Equal(reference.FullSpan, method.FullSpan);
    }

    [Fact]
    public async Task IncrementalOutlineKeepsNamesKindsAndShiftedSiblings()
    {
        const string prefix = "// \uD83C\uDF3F\r\nexport type Props = { title: string };\r\n";
        const string suffix = "export function Footer() { return <hr/>; }\r\n";
        const string panel = "export const Panel = () => { const inner = () => <b/>; return inner(); };\r\n";
        await AssertMatchesFreshOutlines(OutlineFormat.Tsx,
            prefix + panel + suffix,
            prefix + panel.Replace("Panel", "Label") + suffix,
            prefix + panel.Replace("Panel", "SummitPanel") + suffix,
            prefix + panel.Replace("const Panel", "let Panel") + suffix,
            prefix + panel.Replace("return inner();", "function go() {} return inner();") + suffix,
            prefix + suffix,
            prefix + panel + suffix,
            panel + suffix,
            panel);
    }

    [Fact]
    public async Task IncrementalOutlineHandlesReparentingAndErrorRecovery()
    {
        const string first = "def first(): pass\n\n";
        const string station = "class Station:\n    def start(self): pass\n";
        const string read = "def read(): pass\n";
        const string last = "\ndef last(): pass\n";
        await AssertMatchesFreshOutlines(OutlineFormat.Python,
            first + station + read + last,
            first + station + "    " + read + last,
            first + station + "    @staticmethod\n    " + read + last,
            first + station + "    def read(" + last,
            first + station + read + last,
            first + last);
    }

    [Fact]
    public async Task HandlesVarAndObjectFunctionsWithOptionalFields()
    {
        const string source = "var load = function() {}; const service = { read: () => 1 };";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.JavaScript, source, CancellationToken.None);
        Assert.Equal(new[] { "load", "read" }, root.Children.Select(child => child.Name));
    }

    [Fact]
    public async Task RemovingComputedMethodDoesNotExtendPreviousMethodOverComments()
    {
        const string prefix = "class C {\n    a() {}\n /* n */\n";
        const string member = " [key]() {}\n";
        const string comment = " /* n */\n";
        const string suffix = "}\n";
        await AssertMatchesFreshOutlines(OutlineFormat.JavaScript,
            prefix + member + comment + comment + suffix,
            prefix + member + comment + suffix,
            prefix + comment + comment + suffix);
    }

    private static async Task AssertMatchesFreshOutlines(OutlineFormat format, params string[] snapshots)
    {
        var document = new object();
        var results = new List<OutlineNode>();
        foreach (var source in snapshots)
        {
            results.Add(await OutlineWorker.ParseAsync(document, format, source, CancellationToken.None));
        }

        for (int i = 0; i < snapshots.Length; i++)
        {
            var fresh = await OutlineWorker.ParseAsync(new object(), format, snapshots[i], CancellationToken.None);
            AssertSameOutline(fresh, results[i]);
        }
    }

    private static void AssertSameOutline(OutlineNode expected, OutlineNode actual)
    {
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Kind, actual.Kind);
        Assert.Equal(expected.NameSpan, actual.NameSpan);
        Assert.Equal(expected.FullSpan, actual.FullSpan);
        Assert.Equal(expected.IsTruncated, actual.IsTruncated);
        Assert.Equal(expected.Children.Count, actual.Children.Count);
        for (int i = 0; i < expected.Children.Count; i++)
        {
            AssertSameOutline(expected.Children[i], actual.Children[i]);
        }
    }

    [Fact]
    public async Task PartialOutlineMarksOnlyTheAffectedAncestors()
    {
        var document = new object();
        var methods = string.Concat(Enumerable.Range(0, OutlineProtocol.MaxNodes - 2).Select(i => $"m{i}() {{}}\n"));
        string initial = "class Complete {}\nclass Partial {\n" + methods + "}";
        string source = initial.Replace("m5()", "added() {}\nm5()");
        var complete = await OutlineWorker.ParseAsync(document, OutlineFormat.JavaScript, initial, CancellationToken.None);
        Assert.False(complete.IsTruncated);

        var root = await OutlineWorker.ParseAsync(document, OutlineFormat.JavaScript, source, CancellationToken.None);
        Assert.True(root.IsTruncated);
        Assert.False(root.Children[0].IsTruncated);
        Assert.True(root.Children[1].IsTruncated);
        Assert.Equal(OutlineProtocol.MaxNodes - 2, root.Children[1].Children.Count);

        var restored = await OutlineWorker.ParseAsync(document, OutlineFormat.JavaScript, initial, CancellationToken.None);
        AssertSameOutline(complete, restored);
    }

    [Fact]
    public async Task IncompleteEditKeepsPreviousDeclarations()
    {
        const string source = "class Station:\n  def read(self): return 42\n  def broken(";
        var root = await OutlineWorker.ParseAsync(new object(), OutlineFormat.Python, source, CancellationToken.None);
        Assert.Equal(new[] { "Station", "read" }, root.PathAt(source.IndexOf("42", StringComparison.Ordinal)).Select(n => n.Name));
    }
#endif
}
