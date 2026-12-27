// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

#if NET48
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class COutlineTests
{
    [Fact]
    public async Task DistinguishesPrototypesFunctionsAndVariablesAndSkipsLocals()
    {
        const string prototype = "const char *lookup(int key);";
        const string function = "int run(void) { int local = 42; typedef int Index; struct Local { int id; } item; " +
            "enum { First, Last }; return local; }";
        const string source = "static int count, limit = 30;\nint (*callback)(int);\n" + prototype + "\n" + function;
        var root = await ParseAsync(source);
        var symbols = root.Children;
        Assert.Equal(new[] { "count", "limit", "callback", "lookup", "run" }, symbols.Select(n => n.Name));
        Assert.All(symbols.Take(3), n => Assert.Equal(OutlineKind.Field, n.Kind));
        Assert.All(symbols.Skip(3), n => Assert.Equal(OutlineKind.Function, n.Kind));
        Assert.Equal(prototype, source.Substring(symbols[3].FullSpan.Start, symbols[3].FullSpan.Length));
        Assert.Equal(function, source.Substring(symbols[4].FullSpan.Start, symbols[4].FullSpan.Length));
        Assert.Empty(symbols[4].Children);
    }

    [Fact]
    public async Task PreservesStructUnionAndEnumHierarchy()
    {
        const string source = "struct Trail { struct Trail *next; int length; };\n" +
            "union Value { int number; char letter; };\nenum Kind { Site, Station = 42 };";
        var root = await ParseAsync(source);
        Assert.Equal(new[] { "Trail", "Value", "Kind" }, root.Children.Select(n => n.Name));
        Assert.Equal(new[] { OutlineKind.Struct, OutlineKind.Struct, OutlineKind.Enum }, root.Children.Select(n => n.Kind));
        Assert.Equal(new[] { "next", "length" }, root.Children[0].Children.Select(n => n.Name));
        Assert.Equal(new[] { "number", "letter" }, root.Children[1].Children.Select(n => n.Name));
        Assert.Equal(new[] { "Kind", "Station" }, root.PathAt(source.IndexOf("42", StringComparison.Ordinal)).Select(n => n.Name));
        Assert.All(root.Children[2].Children, n => Assert.Equal(OutlineKind.Constant, n.Kind));
    }

    [Fact]
    public async Task TypedefsOwnTheirBodiesWithoutRepeatingMatchingTags()
    {
        const string source = "typedef struct { int x, y; } Point, *PointPtr;\n" +
            "typedef enum Mode { Walk, Ride } Mode;\ntypedef int (*Callback)(int);\ntypedef unsigned long Size;";
        var root = await ParseAsync(source);
        var symbols = root.Children;
        Assert.Equal(new[] { "Point", "PointPtr", "Mode", "Callback", "Size" }, symbols.Select(n => n.Name));
        Assert.Equal(new[] { OutlineKind.Struct, OutlineKind.TypeAlias, OutlineKind.Enum, OutlineKind.TypeAlias, OutlineKind.TypeAlias },
            symbols.Select(n => n.Kind));
        Assert.Equal(new[] { "x", "y" }, symbols[0].Children.Select(n => n.Name));
        Assert.Equal(new[] { "Walk", "Ride" }, symbols[2].Children.Select(n => n.Name));
    }

    [Fact]
    public async Task TracksMacroNamesAndDefinitionSpansThroughEdits()
    {
        const string constant = "#define MAX_SIZE 10";
        const string macro = "#define SQUARE(x) \\\r\n  ((x) * (x))";
        const string source = "#ifndef MAP_H\r\n" + constant + "\r\n" + macro + "\r\nint run(void);\r\n#endif\r\n";
        var document = new object();
        var original = await ParseAsync(source, document);
        Assert.Equal(new[] { "MAX_SIZE", "SQUARE", "run" }, original.Children.Select(n => n.Name));
        Assert.Equal(OutlineKind.Constant, original.Children[0].Kind);
        Assert.Equal(OutlineKind.Function, original.Children[1].Kind);
        Assert.Equal(constant, source.Substring(original.Children[0].FullSpan.Start, original.Children[0].FullSpan.Length));
        Assert.Equal(macro, source.Substring(original.Children[1].FullSpan.Start, original.Children[1].FullSpan.Length));

        var edited = source.Replace("SQUARE", "SQUARE_VALUE");
        var changed = await ParseAsync(edited, document);
        Assert.Equal(new[] { "MAX_SIZE", "SQUARE_VALUE", "run" }, changed.Children.Select(n => n.Name));
        var fresh = await ParseAsync(edited);
        Assert.Equal(fresh.Children.Select(n => n.FullSpan), changed.Children.Select(n => n.FullSpan));
    }

    private static async Task<OutlineNode> ParseAsync(string source, object? document = null)
    {
        var root = await OutlineWorker.ParseAsync(document ?? new object(), OutlineFormat.C, source, CancellationToken.None);
        Assert.False(root.IsTruncated);
        foreach (var node in root.Children.Concat(root.Children.SelectMany(n => n.Children)))
        {
            Assert.Same(node, root.Find(node.NameSpan));
            Assert.Equal(node.Name, source.Substring(node.NameSpan.Start, node.NameSpan.Length));
        }

        return root;
    }
}
#endif
