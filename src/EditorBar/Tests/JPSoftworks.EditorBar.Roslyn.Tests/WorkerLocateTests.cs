// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

#if NET48
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class WorkerLocateTests
{
    [Fact]
    public async Task LocatesNestedPowerShellFunctionAfterTheNormalRowLimit()
    {
        string functions = string.Concat(Enumerable.Repeat("function f {}\n", OutlineProtocol.MaxNodes + 1));
        string text = functions + "function Get-Trail { function Get-Summit { return 'mountain' } }\n";
        var path = await LocateAsync(OutlineFormat.PowerShell, text, "mountain", "Get-Summit", OutlineDialect.WindowsPowerShell);
        Assert.Equal(new[] { "Get-Trail", "Get-Summit" }, path.Select(node => node.Name));
        Assert.Equal(OutlineKind.Function, path[1].Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LocatesNestedPowerShellDataKeyAfterTheNormalRowLimit(bool parentIndexed)
    {
        string keys = string.Concat(Enumerable.Range(0, OutlineProtocol.MaxNodes + 1).Select(i => "Key" + i + " = 0\n"));
        const string data = "PrivateData = @{ PSData = @{ 'Tags' = 'mountain' } }\n";
        string text = "@{\n" + (parentIndexed ? data + keys : keys + data) + "}";
        var path = await LocateAsync(OutlineFormat.PowerShellData, text, "mountain", "Tags");
        Assert.Equal(new[] { "PrivateData", "PSData", "Tags" }, path.Select(node => node.Name));
        Assert.Equal(OutlineKind.Property, path[2].Kind);
    }

    [Fact]
    public async Task LocatesYamlSequenceItemWithItsOriginalOrdinalAndNestedMapping()
    {
        const int preceding = OutlineProtocol.MaxNodes + 3;
        string rows = string.Concat(Enumerable.Repeat("  - item\n", preceding));
        string text = "steps:\n" + rows + "  - config:\n      name: Summit\n  - next\n";
        var path = await LocateAsync(OutlineFormat.Yaml, text, "Summit", "name");
        Assert.Equal(new[] { "steps", $"[{preceding}]", "config", "name" }, path.Select(node => node.Name));
        Assert.Equal(OutlineKind.ArrayItem, path[1].Kind);
        Assert.Equal(text.IndexOf("- config", StringComparison.Ordinal), path[1].NameSpan.Start);
    }

    [Fact]
    public async Task LocatesYamlKeyAfterExcessiveDepth()
    {
        const int depth = OutlineProtocol.MaxLocateDepth + 200;
        string text = "data: " + new string('[', depth) + "0" + new string(']', depth) + "\nlate: Summit";
        var path = await LocateAsync(OutlineFormat.Yaml, text, "Summit", "late");
        Assert.Single(path);
    }

    [Fact]
    public async Task KeepsYamlRootOrdinalsAcrossDocuments()
    {
        string rows = string.Concat(Enumerable.Repeat("- item\n", OutlineProtocol.MaxNodes));
        string text = "---\ntop: 1\n---\n" + rows + "- name: Summit\n";
        var path = await LocateAsync(OutlineFormat.Yaml, text, "Summit", "name");
        Assert.Equal(new[] { $"[{OutlineProtocol.MaxNodes + 1}]", "name" }, path.Select(node => node.Name));
    }

    [Fact]
    public async Task LocatesYamlKeyBelowTheNormalDepthLimit()
    {
        const int depth = OutlineProtocol.MaxDepth + 8;
        string text = "data: " + new string('[', depth) + "{beacon: Summit}" + new string(']', depth);
        var path = await LocateAsync(OutlineFormat.Yaml, text, "Summit", "beacon");
        Assert.Equal(depth + 2, path.Length);
        Assert.Equal("data", path[0].Name);
        Assert.All(path.Skip(1).Take(depth), node => Assert.Equal("[0]", node.Name));
    }

    [Theory]
    [InlineData(nameof(OutlineDialect.TransactSql), "[Summit]", "[Elevation]")]
    [InlineData(nameof(OutlineDialect.PostgreSql), "\"Summit\"", "\"Elevation\"")]
    [InlineData(nameof(OutlineDialect.MySql), "\u0060Summit\u0060", "\u0060Elevation\u0060")]
    [InlineData(nameof(OutlineDialect.Sqlite), "[Summit]", "\u0060Elevation\u0060")]
    public async Task LocatesLateSqlColumnUsingTheSelectedDialect(string preference, string table, string column)
    {
        var dialect = (OutlineDialect)Enum.Parse(typeof(OutlineDialect), preference);
        string tables = string.Concat(Enumerable.Range(0, (OutlineProtocol.MaxNodes / 2) + 1)
            .Select(i => "CREATE TABLE T" + i + " (id int);\n"));
        string text = "-- dialect: postgres\n" + tables + $"CREATE TABLE {table} (id int, {column} int DEFAULT 12345);";
        var path = await LocateAsync(OutlineFormat.Sql, text, "12345", column, dialect);
        Assert.Equal(new[] { table, column }, path.Select(node => node.Name));
        Assert.Equal(OutlineKind.Table, path[0].Kind);
        Assert.Equal(OutlineKind.Column, path[1].Kind);
        Assert.Equal(text.IndexOf(table, StringComparison.Ordinal), path[0].NameSpan.Start);
    }

    private static async Task<OutlineNode[]> LocateAsync(
        OutlineFormat format,
        string source,
        string marker,
        string name,
        OutlineDialect dialect = OutlineDialect.Automatic)
    {
        Assert.InRange(source.Length, 1, OutlineProtocol.MaxCharacters);
        int caret = source.LastIndexOf(marker, StringComparison.Ordinal);
        int start = source.LastIndexOf(name, StringComparison.Ordinal);
        var document = new object();
        var original = await OutlineWorker.ParseAsync(document, format, source, CancellationToken.None, dialect: dialect);
        Assert.True(original.IsTruncated);
        Assert.Null(original.FindDeclaration(new(start, name.Length)));
        var existing = original.PathAt(caret).LastOrDefault();
        Assert.True(OutlineParser.NeedsLocate(format, original, existing, fromCaret: true));
        if (existing != null)
        {
            Assert.False(OutlineParser.NeedsLocate(format, original, existing, fromCaret: false));
        }

        var focused = await OutlineWorker.ParseAsync(document, format, source, CancellationToken.None, dialect: dialect, locatePosition: caret);
        var path = focused.PathAt(caret).ToArray();
        Assert.InRange(path.Length, 1, OutlineProtocol.MaxLocateDepth);
        Assert.InRange(focused.Children.Count, 1, 17);
        Assert.All(path, node => Assert.InRange(node.Children.Count, 0, 17));
        var target = path.Last();
        Assert.Equal(name, target.Name);
        Assert.Equal(start, target.NameSpan.Start);
        Assert.Equal(name, source.Substring(target.NameSpan.Start, target.NameSpan.Length));
        Assert.Same(target, focused.FindDeclaration(target.NameSpan));
        return path;
    }
}
#endif
