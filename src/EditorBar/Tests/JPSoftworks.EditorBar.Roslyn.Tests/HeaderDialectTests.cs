// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class HeaderDialectTests
{
    [Theory]
    [InlineData("api.h", "C", "C", true)]
    [InlineData("api.H", "C/C++", "Cpp", true)]
    [InlineData("api.hpp", "C", "Cpp", true)]
    [InlineData("main.c", "C/C++", "C", false)]
    [InlineData("main.cpp", "C", "Cpp", false)]
    public void LimitsOverridesToHeaders(string file, string editor, string name, bool editable)
    {
        var format = OutlineParser.GetFormat(file, editor)!.Value;
        Assert.Equal(name, format.ToString());
        Assert.Equal(editable, format.HasDialect(file));
        Assert.False(format.Supports(OutlineDialect.PowerShell7));
        Assert.False(format.Supports(OutlineDialect.GenericSql));
        Assert.False(OutlineFormat.Sql.Supports(OutlineDialect.C));
    }

    [Fact]
    public void HeaderSelectionAndStatusAgree()
    {
        var status = OutlineDialectStatus.Header(OutlineFormat.Cpp, OutlineDialect.C);
        Assert.True(status.IsOverride);
        Assert.Equal("C", status.Name);
        Assert.Equal("C++", status.Detected);
        Assert.Equal(OutlineFormat.C, OutlineDialects.ResolveHeader(OutlineFormat.Cpp, OutlineDialect.C));
        Assert.Equal(OutlineFormat.Cpp, OutlineDialects.ResolveHeader(OutlineFormat.C, OutlineDialect.Cpp));
        Assert.Equal(OutlineFormat.C, OutlineDialects.ResolveHeader(OutlineFormat.C, OutlineDialect.Automatic));
    }

#if NET48
    [Fact]
    public async Task ReplacesCachedGrammarWhenTheSameHeadersDialectChanges()
    {
        const string text = "#define MAX_HEIGHT 42\nint height(void);";
        var document = new object();
        async Task<string[]> Names(OutlineDialect choice) =>
            (await OutlineWorker.ParseAsync(document, OutlineFormat.Cpp, text, CancellationToken.None, dialect: choice))
                .Children.Select(n => n.Name).ToArray();

        Assert.Equal(new[] { "height" }, await Names(OutlineDialect.Automatic));
        Assert.Equal(new[] { "MAX_HEIGHT", "height" }, await Names(OutlineDialect.C));
        Assert.Equal(new[] { "height" }, await Names(OutlineDialect.Cpp));
    }
#endif
}
