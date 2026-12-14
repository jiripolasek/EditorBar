// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class ProfileResolverTests
{
    [Theory]
    [InlineData(@"C:\repo\Widget.g.CS", ".cs", "code")]
    [InlineData("Widget.cs", "CS", "code")]
    [InlineData("Widget.cs", "  .Cs ", "code")]
    [InlineData("/tmp/.editorconfig", ".editorconfig", "code")]
    [InlineData("Widget.csx", ".cs", "fallback")]
    [InlineData("Widget.cs", "*.cs", "fallback")]
    [InlineData("Widget.cs", ".s", "fallback")]
    [InlineData("Widget.cs.", ".cs", "fallback")]
    [InlineData(@"C:\repo.cs\README", ".cs", "fallback")]
    [InlineData("folder.cs/file", ".cs", "fallback")]
    [InlineData("Untitled", ".cs", "fallback")]
    [InlineData(null, ".cs", "fallback")]
    public void MatchesOnlyTheFinalExtension(string? path, string pattern, string expected)
    {
        var settings = CreateSettings(new ProfileRule("rule", ProfileMatchKind.FileExtension, pattern, "code"));
        var result = ProfileResolver.Resolve(settings, path, _ => false);

        Assert.Equal(expected, result.Id);
        Assert.Same(settings.Profiles.Single(profile => profile.Id == expected), result);
    }

    [Fact]
    public void FirstMatchingRuleWinsAcrossBothKinds()
    {
        var editor = new ProfileRule("editor", ProfileMatchKind.ContentType, " code ", "code");
        var extension = new ProfileRule("file", ProfileMatchKind.FileExtension, ".cs", "file");
        var settings = CreateSettings(editor, extension);

        Assert.Equal("code", ProfileResolver.Resolve(settings, "Test.cs", type => type == "code").Id);
        Assert.Equal("file", ProfileResolver.Resolve(settings, "Test.cs", _ => false).Id);
        var reordered = settings with { Rules = [extension, editor] };
        Assert.Equal("file", ProfileResolver.Resolve(reordered, "Test.cs", _ => throw new InvalidOperationException()).Id);
    }

    [Fact]
    public void ChangesToNameEditorAndPreferencesAreEffectiveImmediately()
    {
        var settings = CreateSettings(
            new ProfileRule("file", ProfileMatchKind.FileExtension, ".cs", "file"),
            new ProfileRule("editor", ProfileMatchKind.ContentType, "CSharp", "code"));

        Assert.Equal("code", ProfileResolver.Resolve(settings, null, type => type == "CSharp").Id);
        Assert.Equal("file", ProfileResolver.Resolve(settings, "Test.cs", _ => true).Id);
        Assert.Equal("code", ProfileResolver.Resolve(settings, "Test.txt", _ => true).Id);
        Assert.Equal("fallback", ProfileResolver.Resolve(settings, "Test.txt", _ => false).Id);
        var updated = settings with { DefaultProfileId = "file", Rules = [] };
        Assert.Equal("file", ProfileResolver.Resolve(updated, "Test.txt", _ => true).Id);
    }

    private static PortableConfiguration CreateSettings(params ProfileRule[] rules)
    {
        var settings = ConfigurationDefaults.CreatePortable();
        var template = settings.Profiles[0];
        return settings with
        {
            Profiles =
            [
                template with { Id = "code" },
                template with { Id = "fallback" },
                template with { Id = "file" },
            ],
            DefaultProfileId = "fallback",
            Rules = [.. rules],
        };
    }
}
