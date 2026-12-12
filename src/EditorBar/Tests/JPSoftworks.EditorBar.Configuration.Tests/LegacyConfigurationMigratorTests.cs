// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Options;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class LegacyConfigurationMigratorTests
{
    public static IEnumerable<object[]> LocalSettingNames =>
        LegacySettingsCatalog.Settings.Select(setting => new object[] { setting.Name });

    public static IEnumerable<object[]> ProfileSettingNames =>
        LegacySettingsCatalog.Settings.Where(setting => setting.ProfileName != null).Select(setting => new object[] { setting.Name });

    [Theory]
    [MemberData(nameof(LocalSettingNames))]
    public void EveryLocalSettingRetainsItsCustomizedValue(string name)
    {
        var local = MigrationTestData.LocalV9();
        local[name] = MigrationTestData.Customized(LegacySettingsCatalog.ByName[name]);
        var result = MigrationTestData.Migrate(local);
        Assert.Equal(local[name], MigrationTestData.ProjectBack(result)[name]);
        Assert.Equal(local.Count, MigrationTestData.ProjectBack(result).Count);
        Assert.Empty(result.UnknownLocalKeys);
        Assert.Empty(result.Conflicts);
    }

    [Theory]
    [MemberData(nameof(ProfileSettingNames))]
    public void EveryProfileSettingOverridesItsLocalCounterpartWithoutLosingEitherSource(string name)
    {
        var setting = LegacySettingsCatalog.ByName[name];
        var local = MigrationTestData.LocalV9();
        var value = MigrationTestData.Customized(setting);
        var profile = new Dictionary<string, object?> { [setting.ProfileName!] = value };
        var result = MigrationTestData.Migrate(local, profile);

        Assert.Equal(value, MigrationTestData.ProjectBack(result)[name]);
        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal(name, conflict.Name);
        Assert.Equal(local[name], conflict.LocalValue);
        Assert.Equal(value, conflict.ProfileValue);
        Assert.Equal(local[name], result.Source.LocalValues[name]);
        Assert.Equal(value, result.Source.ProfileValues[setting.ProfileName!]);
    }

    [Fact]
    public void AllCustomizedValuesSurviveTogether()
    {
        var local = LegacySettingsCatalog.Settings.ToDictionary(setting => setting.Name, MigrationTestData.Customized);
        var result = MigrationTestData.Migrate(local);
        var projected = MigrationTestData.ProjectBack(result);
        Assert.Equal(local.Count, projected.Count);
        foreach (var pair in local)
        {
            Assert.Equal(pair.Value, projected[pair.Key]);
        }
    }

    [Fact]
    public void MissingValuesUseConstructorDefaultsRatherThanAutomationObjectZeroes()
    {
        var result = MigrationTestData.Migrate();
        var projected = MigrationTestData.ProjectBack(result);
        foreach (var setting in LegacySettingsCatalog.Settings)
        {
            Assert.Equal(setting.DefaultValue, projected[setting.Name]);
        }

        Assert.True(result.Configuration.Portable.General.Enabled);
        Assert.Equal(FileLabel.Hidden, LayoutElementTestData.LegacyFileLabel(result.Configuration.Portable.Profiles.Single()));
        Assert.False(result.Configuration.State.WelcomeCompleted);
    }

    [Fact]
    public void SupersededPathPreferenceRemainsRecoverableWithoutBecomingACurrentOption()
    {
        var local = MigrationTestData.LocalV9();
        local["ShowPathRelativeToSolutionRoot"] = false;

        var result = MigrationTestData.Migrate(local);

        Assert.False((bool)result.Source.LocalValues["ShowPathRelativeToSolutionRoot"]!);
        Assert.DoesNotContain(
            "showPathRelativeToSolutionRoot",
            ConfigurationJsonSerializer.SerializePortable(result.Configuration.Portable),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void APartialProfileDoesNotResetUnspecifiedLocalSettings()
    {
        var local = MigrationTestData.LocalV9();
        local["ShowProject"] = false;
        local["FileLabelStyle"] = FileLabel.RelativePathInSolution;
        local["LightSolutionBackground"] = Color.MediumPurple;
        var profile = new Dictionary<string, object?> { ["Enabled"] = false };
        var actual = MigrationTestData.ProjectBack(MigrationTestData.Migrate(local, profile));

        Assert.False((bool)actual["Enabled"]!);
        Assert.False((bool)actual["ShowProject"]!);
        Assert.Equal(FileLabel.RelativePathInSolution, actual["FileLabelStyle"]);
        Assert.Equal(Color.MediumPurple, actual["LightSolutionBackground"]);
    }

    [Fact]
    public void ExplicitNullEmptyFalseZeroAndEmptyColorAreNotTreatedAsMissing()
    {
        var local = MigrationTestData.LocalV9();
        local["ExternalEditorCommand"] = null;
        local["ExternalEditorCommandArguments"] = string.Empty;
        local["TerminalCommand"] = "  ";
        local["FileAction"] = FileAction.None;
        local["RatingRequests"] = 0;
        var profile = new Dictionary<string, object?>
        {
            ["Enabled"] = false,
            ["DarkSolutionBackground"] = Color.Empty,
            ["LightSolutionBackground"] = Color.FromArgb(0, 1, 2, 3)
        };
        var actual = MigrationTestData.ProjectBack(MigrationTestData.Migrate(local, profile));

        Assert.Null(actual["ExternalEditorCommand"]);
        Assert.Equal(string.Empty, actual["ExternalEditorCommandArguments"]);
        Assert.Equal("  ", actual["TerminalCommand"]);
        Assert.Equal(FileAction.None, actual["FileAction"]);
        Assert.Equal(0, actual["RatingRequests"]);
        Assert.False((bool)actual["Enabled"]!);
        Assert.Equal(Color.Empty, actual["SolutionBackground"]);
        Assert.Equal(Color.FromArgb(0, 1, 2, 3), actual["LightSolutionBackground"]);
    }

    [Fact]
    public void NamedAndSystemColorsKeepTheirIdentityNotJustArgb()
    {
        var local = MigrationTestData.LocalV9();
        local["SolutionBackground"] = Color.Purple;
        local["LightSolutionForeground"] = SystemColors.ControlText;
        var actual = MigrationTestData.ProjectBack(MigrationTestData.Migrate(local));

        Assert.True(((Color)actual["SolutionBackground"]!).IsNamedColor);
        Assert.True(((Color)actual["LightSolutionForeground"]!).IsSystemColor);
        Assert.Equal(Color.Purple, actual["SolutionBackground"]);
        Assert.Equal(SystemColors.ControlText, actual["LightSolutionForeground"]);
    }

    [Theory]
    [InlineData(BarPosition.Top)]
    [InlineData(BarPosition.Bottom)]
    [InlineData(BarPosition.BottomControl)]
    public void SelectedSurfaceSurvivesEvenWhenTheMasterSwitchIsDisabled(BarPosition position)
    {
        var local = MigrationTestData.LocalV9();
        local["BarPosition"] = position;
        local["Enabled"] = false;
        var result = MigrationTestData.Migrate(local);
        var layouts = result.Configuration.Portable.Profiles.Single().Layouts;

        Assert.False(result.Configuration.Portable.General.Enabled);
        Assert.Equal(position == BarPosition.Top, layouts.Top.HasElements);
        Assert.Equal(position == BarPosition.Bottom, layouts.Bottom.HasElements);
        Assert.Equal(position == BarPosition.BottomControl, layouts.BottomControl.HasElements);
        var selected = position switch
        {
            BarPosition.Top => layouts.Top,
            BarPosition.Bottom => layouts.Bottom,
            _ => layouts.BottomControl,
        };
        Assert.False(selected.Leading.IsEmpty);
        Assert.All(
            new[] { layouts.Top, layouts.Bottom, layouts.BottomControl }.Where(layout => !ReferenceEquals(layout, selected)),
            layout =>
            {
                Assert.Empty(layout.Leading);
                Assert.Empty(layout.Trailing);
                Assert.False(layout.IsDisplayed);
            });
    }

    [Fact]
    public void ClassicOrderHiddenEntriesAndInstanceIdsArePreservedOnTheSelectedSurface()
    {
        var local = MigrationTestData.LocalV9();
        local["ShowCodeStructureBreadcrumbs"] = false;
        local["ShowOpenDefaultEditorButton"] = false;
        local["ShowOpenTerminalButton"] = false;
        var layouts = MigrationTestData.Migrate(local).Configuration.Portable.Profiles.Single().Layouts;
        var surface = layouts.Top;
        var instanceIds = new HashSet<string>(StringComparer.Ordinal);

        Assert.Equal(new[] { "location-breadcrumbs", "structure-breadcrumbs", "file-label" }, surface.Leading.Select(item => item.ElementId));
        Assert.Equal(
            new[] { "locate-in-solution-explorer", "debug-information", "open-default-editor", "open-external-editor", "open-containing-folder", "open-terminal", "options" },
            surface.Trailing.Select(item => item.ElementId));
        Assert.False(surface.Leading[1].Enabled);
        Assert.False(surface.Trailing[2].Enabled);
        Assert.False(surface.Trailing[5].Enabled);
        Assert.True(surface.Trailing[1].Enabled); // Machine.DebugMode controls availability, not the portable layout.
        Assert.True(surface.Trailing[6].Enabled);
        Assert.All(surface.Leading.Concat(surface.Trailing), item => Assert.True(instanceIds.Add(item.InstanceId)));
        Assert.Equal(10, instanceIds.Count);
        Assert.Empty(layouts.Bottom.Leading);
        Assert.Empty(layouts.Bottom.Trailing);
        Assert.Empty(layouts.BottomControl.Leading);
        Assert.Empty(layouts.BottomControl.Trailing);
    }

    [Fact]
    public void PortableOnlyInputCannotInjectMachineCommandsOrApplicationHistory()
    {
        var profile = new Dictionary<string, object?>
        {
            ["Enabled"] = false,
            ["ExternalEditorCommand"] = "untrusted.exe",
            ["VsixVersion"] = "99.0.0",
            ["RatingRequests"] = 500,
            ["Version"] = 999
        };
        var result = MigrationTestData.Migrate(profile: profile);

        Assert.False(result.Configuration.Portable.General.Enabled);
        Assert.Equal("notepad.exe", result.Configuration.Machine.ExternalEditorCommand);
        Assert.False(result.Configuration.State.WelcomeCompleted);
        Assert.Null(result.Configuration.State.LastAcknowledgedReleaseVersion);
        Assert.Equal(0, result.Configuration.State.RatingRequests);
        Assert.Equal(0, result.SourceSchemaVersion);
        Assert.Equal(new[] { "ExternalEditorCommand", "RatingRequests", "Version", "VsixVersion" }, result.UnknownProfileKeys);
        Assert.Equal("untrusted.exe", result.Source.ProfileValues["ExternalEditorCommand"]);
    }

    [Fact]
    public void ExistingLegacyInstallationIsNotReclassifiedAsFreshOrAcknowledgedAsCurrent()
    {
        var local = new Dictionary<string, object?> { ["Version"] = 9, ["VsixVersion"] = "4.5.0" };
        var result = MigrationTestData.Migrate(local);

        Assert.True(result.Configuration.State.WelcomeCompleted);
        Assert.Equal("4.5.0", result.Configuration.State.LastAcknowledgedReleaseVersion);
        Assert.Equal(9, result.SourceSchemaVersion);
        Assert.Equal(ConfigurationSchema.Portable, result.Configuration.Portable.SchemaVersion);
        Assert.Equal(1, result.Configuration.Machine.SchemaVersion);
        Assert.Equal(1, result.Configuration.State.SchemaVersion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-version")]
    public void ExistingInstallationWithUnknownSeenReleaseRetainsItsEvidence(string? seenVersion)
    {
        var result = MigrationTestData.Migrate(new Dictionary<string, object?> { ["Version"] = 9, ["VsixVersion"] = seenVersion });
        Assert.True(result.Configuration.State.WelcomeCompleted);
        Assert.Equal(seenVersion, result.Configuration.State.LastAcknowledgedReleaseVersion);
    }

    [Fact]
    public void SnapshotAndMigrationDoNotMutateOrRetainWritableInputDictionaries()
    {
        var local = new Dictionary<string, object?> { ["Version"] = 1, ["ShowPathRelativeToSolutionRoot"] = false, ["UnknownLocal"] = "keep me" };
        var profile = new Dictionary<string, object?> { ["UnknownProfile"] = 123 };
        var source = new LegacySettingsSnapshot(local, profile);
        local["ShowPathRelativeToSolutionRoot"] = true;
        local["UnknownLocal"] = "changed";
        profile.Clear();
        var result = LegacyConfigurationMigrator.Migrate(source);

        Assert.Equal(FileLabel.AbsolutePath, LayoutElementTestData.LegacyFileLabel(result.Configuration.Portable.Profiles.Single()));
        Assert.Equal(1, result.Source.LocalValues["Version"]);
        Assert.Equal("keep me", result.Source.LocalValues["UnknownLocal"]);
        Assert.Equal(123, result.Source.ProfileValues["UnknownProfile"]);
        Assert.Equal(new[] { "UnknownLocal" }, result.UnknownLocalKeys);
        Assert.Equal(new[] { "UnknownProfile" }, result.UnknownProfileKeys);
    }

    [Fact]
    public void RepeatingThePureMigrationProducesTheSameValuesAndIdentities()
    {
        var local = MigrationTestData.LocalV9();
        local["BarPosition"] = BarPosition.BottomControl;
        var source = new LegacySettingsSnapshot(local, new Dictionary<string, object?>());
        var first = LegacyConfigurationMigrator.Migrate(source);
        var second = LegacyConfigurationMigrator.Migrate(source);

        Assert.Equal(MigrationTestData.ProjectBack(first).OrderBy(pair => pair.Key), MigrationTestData.ProjectBack(second).OrderBy(pair => pair.Key));
        Assert.Equal(first.Configuration.Portable.DefaultProfileId, second.Configuration.Portable.DefaultProfileId);
        Assert.Equal(
            first.Configuration.Portable.Profiles.Single().Layouts.BottomControl.Trailing.ToArray(),
            second.Configuration.Portable.Profiles.Single().Layouts.BottomControl.Trailing.ToArray());
        Assert.Same(source, first.Source);
        Assert.Same(source, second.Source);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    [InlineData(int.MaxValue)]
    public void UnsupportedSchemaFailsWithoutAReplacementConfiguration(int version)
    {
        var local = new Dictionary<string, object?> { ["Version"] = version };
        Assert.Throws<InvalidDataException>(() => MigrationTestData.Migrate(local));
        Assert.Equal(version, local["Version"]);
    }

    [Theory]
    [InlineData("Enabled", "false")]
    [InlineData("Version", "9")]
    [InlineData("SolutionBackground", "red")]
    [InlineData("RatingRequests", null)]
    public void InvalidKnownLocalValuesFailInsteadOfResettingToDefaults(string name, object? value)
    {
        var local = MigrationTestData.LocalV9();
        local[name] = value;
        var error = Assert.Throws<InvalidDataException>(() => MigrationTestData.Migrate(local));
        Assert.Contains(name, error.Message);
    }

    [Fact]
    public void InvalidProfileValuesAndUnknownEnumValuesFailWithoutBeingDiscarded()
    {
        Assert.Throws<InvalidDataException>(() =>
            MigrationTestData.Migrate(profile: new Dictionary<string, object?> { ["Enabled"] = "secret incorrect value" }));
        Assert.Throws<InvalidDataException>(() =>
            MigrationTestData.Migrate(new Dictionary<string, object?> { ["BarPosition"] = (BarPosition)999 }));
        var error = Assert.Throws<InvalidDataException>(() =>
            MigrationTestData.Migrate(profile: new Dictionary<string, object?> { ["VisualStyle"] = "secret incorrect value" }));
        Assert.DoesNotContain("secret incorrect value", error.Message);
    }
}
