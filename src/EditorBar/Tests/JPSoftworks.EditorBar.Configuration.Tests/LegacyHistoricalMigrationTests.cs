// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class LegacyHistoricalMigrationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void AllKnownLegacySchemasAreAcceptedWithoutChangingTheirSource(int version)
    {
        var local = new Dictionary<string, object?> { ["Version"] = version };
        var result = MigrationTestData.Migrate(local);
        Assert.Equal(version, result.SourceSchemaVersion);
        Assert.Equal(version, result.Source.LocalValues["Version"]);
        Assert.Equal(version, local["Version"]);
        Assert.True(result.Configuration.State.WelcomeCompleted);
    }

    [Theory]
    [InlineData(0, true, FileLabel.Hidden)]
    [InlineData(1, true, FileLabel.Hidden)]
    [InlineData(0, false, FileLabel.AbsolutePath)]
    [InlineData(1, false, FileLabel.AbsolutePath)]
    public void PreV2PathPreferenceUsesTheExistingHistoricalConversion(int version, bool relative, FileLabel expected)
    {
        var local = new Dictionary<string, object?> { ["Version"] = version, ["ShowPathRelativeToSolutionRoot"] = relative };
        Assert.Equal(expected, LayoutElementTestData.LegacyFileLabel(MigrationTestData.Migrate(local).Configuration.Portable.Profiles.Single()));
    }

    [Theory]
    [InlineData(2, FileLabel.FileName, FileLabel.Hidden)]
    [InlineData(2, FileLabel.AbsolutePath, FileLabel.AbsolutePath)]
    [InlineData(2, FileLabel.RelativePathInProject, FileLabel.RelativePathInProject)]
    [InlineData(3, FileLabel.FileName, FileLabel.FileName)]
    public void FilenameReplacementOnlyAppliesBeforeV3(int version, FileLabel before, FileLabel after)
    {
        var local = new Dictionary<string, object?> { ["Version"] = version, ["FileLabelStyle"] = before };
        Assert.Equal(after, LayoutElementTestData.LegacyFileLabel(MigrationTestData.Migrate(local).Configuration.Portable.Profiles.Single()));
    }

    [Fact]
    public void PreV4EmptyTerminalConfigurationIsNormalized()
    {
        var local = new Dictionary<string, object?> { ["Version"] = 3, ["TerminalCommand"] = " ", ["TerminalCommandArguments"] = null };
        var machine = MigrationTestData.Migrate(local).Configuration.Machine;
        Assert.Equal("wt.exe", machine.TerminalCommand);
        Assert.Equal("-d \"$(WorkingDirectory)\"", machine.TerminalCommandArguments);
        Assert.Equal(TerminalProfile.WindowsTerminal, machine.TerminalProfile);
        Assert.Equal(" ", local["TerminalCommand"]);
        Assert.Null(local["TerminalCommandArguments"]);
    }

    [Theory]
    [InlineData("WT.EXE", "-d \"$(WorkingDirectory)\"", TerminalProfile.WindowsTerminal)]
    [InlineData("wt.exe", "", TerminalProfile.WindowsTerminal)]
    [InlineData("wt.exe", "--custom-args", TerminalProfile.Custom)]
    [InlineData("custom-terminal.exe", "-here", TerminalProfile.Custom)]
    public void PreV5TerminalProfileIsInferredWithoutChangingCustomCommands(string command, string arguments, TerminalProfile expected)
    {
        var local = new Dictionary<string, object?> { ["Version"] = 4, ["TerminalCommand"] = command, ["TerminalCommandArguments"] = arguments };
        var machine = MigrationTestData.Migrate(local).Configuration.Machine;
        Assert.Equal(expected, machine.TerminalProfile);
        Assert.Equal(command, machine.TerminalCommand);
        Assert.Equal(arguments, machine.TerminalCommandArguments);
    }

    [Fact]
    public void ExplicitBackportedAdditiveChoicesSurviveOlderSchemaMarkers()
    {
        var local = new Dictionary<string, object?>
        {
            ["Version"] = 4,
            ["TerminalProfile"] = TerminalProfile.PowerShell,
            ["ShowMemberListFilterBoxWhenEmpty"] = true,
            ["MemberTreeSearchResultViewDefault"] = MemberTreeSearchResultView.List,
            ["LastUsedMemberTreeSearchResultViewIsList"] = true
        };
        var configuration = MigrationTestData.Migrate(local).Configuration;
        var structure = LayoutElementTestData.Settings<StructureBreadcrumbElementSettings>(
            configuration.Portable.Profiles.Single(),
            BuiltInElementIds.StructureBreadcrumbs);
        Assert.Equal(TerminalProfile.PowerShell, configuration.Machine.TerminalProfile);
        Assert.True(structure.ShowFilterBoxWhenEmpty);
        var location = LayoutElementTestData.Settings<LocationBreadcrumbElementSettings>(
            configuration.Portable.Profiles.Single(),
            BuiltInElementIds.LocationBreadcrumbs);
        Assert.True(location.ShowFilterBoxWhenEmpty);
        Assert.Equal(MemberTreeSearchResultView.List, location.SearchResultViewDefault);
        Assert.True(configuration.State.LastUsedMemberTreeSearchResultViewIsList);
    }

    [Fact]
    public void PreV7CustomSharedColorsPopulateMissingLightColors()
    {
        var local = new Dictionary<string, object?> { ["Version"] = 6, ["SolutionBackground"] = Color.Red, ["ProjectForeground"] = Color.Aqua };
        var appearance = MigrationTestData.Migrate(local).Configuration.Portable.Profiles.Single().Appearance;
        Assert.Equal(Color.Red, appearance.DarkColors.SolutionBackground);
        Assert.Equal(Color.Red, appearance.LightColors.SolutionBackground);
        Assert.Equal(Color.Aqua, appearance.DarkColors.ProjectForeground);
        Assert.Equal(Color.Aqua, appearance.LightColors.ProjectForeground);
        Assert.Equal(Color.Gold, appearance.LightColors.SolutionFolderBackground);
    }

    [Fact]
    public void PreV7ExplicitLightColorsAreNotOverwritten()
    {
        var local = new Dictionary<string, object?> { ["Version"] = 6, ["SolutionBackground"] = Color.Red, ["LightSolutionBackground"] = Color.Blue };
        var appearance = MigrationTestData.Migrate(local).Configuration.Portable.Profiles.Single().Appearance;
        Assert.Equal(Color.Red, appearance.DarkColors.SolutionBackground);
        Assert.Equal(Color.Blue, appearance.LightColors.SolutionBackground);
    }

    [Fact]
    public void PreV8OnlyTheWholeOldDefaultPaletteChangesToDarkDefaults()
    {
        var local = new Dictionary<string, object?> { ["Version"] = 7 };
        foreach (var setting in LegacySettingsCatalog.Settings.Where(setting => setting.ValueType == typeof(Color) && !setting.Name.StartsWith("Light", StringComparison.Ordinal)))
        {
            local.Add(setting.Name, LegacySettingsCatalog.ByName["Light" + setting.Name].DefaultValue);
        }

        var defaults = MigrationTestData.Migrate(local).Configuration.Portable.Profiles.Single().Appearance.DarkColors;
        Assert.Equal(Color.FromArgb(92, 58, 145), defaults.SolutionBackground);
        Assert.Equal(Color.WhiteSmoke, defaults.SolutionForeground);

        local["ProjectBackground"] = Color.HotPink;
        var customized = MigrationTestData.Migrate(local).Configuration.Portable.Profiles.Single().Appearance.DarkColors;
        Assert.Equal(Color.Purple, customized.SolutionBackground);
        Assert.Equal(Color.HotPink, customized.ProjectBackground);
    }

    [Fact]
    public void CurrentProfileValuesAreAppliedAfterOldLocalNormalization()
    {
        var local = new Dictionary<string, object?> { ["Version"] = 1, ["ShowPathRelativeToSolutionRoot"] = true, ["SolutionBackground"] = Color.Red };
        var profile = new Dictionary<string, object?>
        {
            ["FileLabelStyle"] = FileLabel.FileName,
            ["DarkSolutionBackground"] = Color.Blue,
            ["LightSolutionBackground"] = Color.Green,
            ["ShowMemberListFilterBoxWhenEmpty"] = true,
            ["MemberTreeSearchResultViewDefault"] = MemberTreeSearchResultView.RememberLastUsed
        };
        var result = MigrationTestData.Migrate(local, profile).Configuration.Portable.Profiles.Single();
        var structure = LayoutElementTestData.Settings<StructureBreadcrumbElementSettings>(result, BuiltInElementIds.StructureBreadcrumbs);
        Assert.Equal(FileLabel.FileName, LayoutElementTestData.LegacyFileLabel(result));
        Assert.Equal(Color.Blue, result.Appearance.DarkColors.SolutionBackground);
        Assert.Equal(Color.Green, result.Appearance.LightColors.SolutionBackground);
        Assert.True(structure.ShowFilterBoxWhenEmpty);
        var location = LayoutElementTestData.Settings<LocationBreadcrumbElementSettings>(result, BuiltInElementIds.LocationBreadcrumbs);
        Assert.True(location.ShowFilterBoxWhenEmpty);
        Assert.Equal(MemberTreeSearchResultView.RememberLastUsed, location.SearchResultViewDefault);
    }
}
