// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Xunit;

namespace JPSoftworks.EditorBar.Roslyn.Tests;

public sealed class DockerfileOutlineTests
{
    [Fact]
    public void RecognizesDockerfileVariantsButNotTheirIgnoreFiles()
    {
        Assert.Equal(OutlineFormat.Dockerfile, OutlineParser.GetFormat("Dockerfile.build"));
        Assert.Null(OutlineParser.GetFormat("Dockerfile.build.dockerignore"));
    }

    [Fact]
    public void GroupsInstructionsUnderStageAliasesOrImageNames()
    {
        const string text = """
            ARG BASE=sdk
            FROM --platform=$BUILDPLATFORM $BASE \
                AS build
            WORKDIR /src
            RUN compile && \
                # Reuse cached dependencies
                FROM not-a-stage
            from runtime:1.0
            COPY --from=build /src/app /app
            """;
        var root = OutlineParser.Parse(OutlineFormat.Dockerfile, text);
        Assert.Equal(new[] { "ARG BASE=sdk", "build", "runtime:1.0" }, root.Children.Select(node => node.Name));
        var stage = root.Children[1];
        Assert.Equal(OutlineKind.Section, stage.Kind);
        Assert.Equal("build", text.Substring(stage.NameSpan.Start, stage.NameSpan.Length));
        Assert.Equal(new[] { "WORKDIR /src", "RUN compile &&" }, stage.Children.Select(node => node.Name));
        var run = stage.Children[1];
        Assert.Same(run, root.PathAt(text.IndexOf("not-a-stage", StringComparison.Ordinal)).Last());
        Assert.Equal(text.IndexOf("from runtime", StringComparison.Ordinal), stage.FullSpan.End);
        Assert.Equal("COPY --from=build /src/app /app", Assert.Single(root.Children[2].Children).Name);
        var span = OutlineSymbolText.Definition(run, i => text[i])!.Value;
        Assert.EndsWith("FROM not-a-stage", text.Substring(span.Start, span.Length));
    }

    [Fact]
    public void HandlesQuotedAndTabStrippedHeredocsAndSkipsQuotedOperators()
    {
        const string text = "FROM base AS tools\r\n" +
            "RUN echo \"<<FAKE\" # <<SKIP\r\n" +
            "COPY <<'first' <<-second /dst/\r\nFROM hidden\r\nfirst\r\n\tRUN hidden\r\n\tsecond\r\n" +
            "RUN <<\"DONE\"\r\nFROM hidden\r\nDONE\r\n" +
            "FROM final\r\n";
        var root = OutlineParser.Parse(OutlineFormat.Dockerfile, text);
        Assert.Equal(new[] { "tools", "final" }, root.Children.Select(node => node.Name));
        var items = root.Children[0].Children;
        Assert.Equal(3, items.Count);
        Assert.Same(items[1], root.PathAt(text.IndexOf("RUN hidden", StringComparison.Ordinal)).Last());
        Assert.Same(items[2], root.PathAt(text.LastIndexOf("FROM hidden", StringComparison.Ordinal)).Last());
        Assert.All(items, node => Assert.Same(node, root.Find(node.NameSpan)));
    }

    [Fact]
    public void ShellShiftsAndHereStringsDoNotHideLaterStagesOrRealHeredocs()
    {
        const string text = "FROM alpine\nRUN echo $((1<<2))\nFROM scratch\n" +
            "RUN echo $((1 << 2))\nRUN cat <<<word\nRUN cat 0<<EOF\nFROM hidden\nEOF\nFROM final\n";
        var root = OutlineParser.Parse(OutlineFormat.Dockerfile, text);
        Assert.Equal(new[] { "alpine", "scratch", "final" }, root.Children.Select(node => node.Name));
        var instructions = root.Children[1].Children;
        Assert.Equal(3, instructions.Count);
        Assert.Same(instructions[2], root.PathAt(text.IndexOf("FROM hidden", StringComparison.Ordinal)).Last());
        Assert.All(instructions, node => Assert.False(node.IsTruncated));
    }

    [Fact]
    public void HonorsWindowsEscapeDirectiveAndUnfinishedEdits()
    {
        const string text = "# escape=`\nFROM base\nRUN echo `\nFROM still-running\nWORKDIR C:\\\nRUN <<EOF\nFROM body";
        var root = OutlineParser.Parse(OutlineFormat.Dockerfile, text);
        var stage = Assert.Single(root.Children);
        Assert.Equal(new[] { "RUN echo", "WORKDIR C:\\", "RUN <<EOF" }, stage.Children.Select(node => node.Name));
        Assert.Same(stage.Children[2], root.PathAt(text.Length).Last());
        Assert.True(stage.Children[2].IsTruncated);
        Assert.Null(OutlineSymbolText.Definition(stage.Children[2], i => text[i]));
        var incomplete = OutlineParser.Parse(OutlineFormat.Dockerfile, "FROM base\nRUN test \\");
        var continued = Assert.Single(Assert.Single(incomplete.Children).Children);
        Assert.Equal("RUN test", continued.Name);
        Assert.True(continued.IsTruncated);
    }

    [Fact]
    public void BoundsLabelsAndInstructionsAndHonorsCancellation()
    {
        var stageName = new string('x', 400);
        var text = "FROM " + stageName + "\n" + string.Concat(Enumerable.Repeat("RUN echo ok\n", OutlineParser.MaxNodes));
        var root = OutlineParser.Parse(OutlineFormat.Dockerfile, text);
        var stage = Assert.Single(root.Children);
        Assert.True(root.IsTruncated);
        Assert.True(stage.IsTruncated);
        Assert.Equal(OutlineParser.MaxNodes - 1, stage.Children.Count);
        Assert.True(stage.IsNameTruncated);
        Assert.Equal(stageName, OutlineSymbolText.Name(stage, text.Substring));
        Assert.Throws<OperationCanceledException>(() => DockerfileOutlineParser.Parse(text, root, new CancellationToken(true)));
    }
}
