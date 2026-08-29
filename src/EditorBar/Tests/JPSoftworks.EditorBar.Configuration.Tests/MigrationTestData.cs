// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration.Tests;

internal static class MigrationTestData
{
    internal static Dictionary<string, object?> LocalV9()
    {
        var values = LegacySettingsCatalog.Settings.ToDictionary(setting => setting.Name, setting => setting.DefaultValue);
        values["Version"] = LegacySettingsCatalog.LatestSchemaVersion;
        return values;
    }

    internal static object? Customized(LegacySettingDefinition setting)
    {
        if (setting.ValueType == typeof(bool))
        {
            return !(bool)setting.DefaultValue!;
        }

        if (setting.ValueType == typeof(int))
        {
            return setting.Name == "Version" ? LegacySettingsCatalog.LatestSchemaVersion : 37;
        }

        if (setting.ValueType == typeof(string))
        {
            return setting.Name == "VsixVersion" ? "4.5.0" : "custom value for " + setting.Name;
        }

        if (setting.ValueType == typeof(Color))
        {
            var index = LegacySettingsCatalog.Settings.IndexOf(setting);
            return Color.FromArgb(47, (index * 31) % 256, (index * 59) % 256, (index * 83) % 256);
        }

        return Enum.GetValues(setting.ValueType).Cast<object>().First(value => !Equals(value, setting.DefaultValue));
    }

    internal static LegacyMigrationResult Migrate(
        IReadOnlyDictionary<string, object?>? local = null,
        IReadOnlyDictionary<string, object?>? profile = null)
    {
        return LegacyConfigurationMigrator.Migrate(new LegacySettingsSnapshot(
            local ?? new Dictionary<string, object?>(),
            profile ?? new Dictionary<string, object?>()));
    }

    internal static Dictionary<string, object?> ProjectBack(LegacyMigrationResult result)
    {
        var configuration = result.Configuration;
        var profile = configuration.Portable.Profiles.Single();
        var general = configuration.Portable.General;
        var machine = configuration.Machine;
        var state = configuration.State;
        var position = profile.Layouts.Top.Enabled ? BarPosition.Top :
            profile.Layouts.Bottom.Enabled ? BarPosition.Bottom : BarPosition.BottomControl;
        var layout = position switch
        {
            BarPosition.Top => profile.Layouts.Top,
            BarPosition.Bottom => profile.Layouts.Bottom,
            _ => profile.Layouts.BottomControl
        };
        var elements = layout.Leading.Concat(layout.Trailing).ToDictionary(element => element.ElementId);
        var location = AssertSettings<LocationBreadcrumbElementSettings>(elements[BuiltInElementIds.LocationBreadcrumbs]);
        var structure = AssertSettings<StructureBreadcrumbElementSettings>(elements[BuiltInElementIds.StructureBreadcrumbs]);
        var fileLabelElement = elements[BuiltInElementIds.FileLabel];
        var fileLabel = AssertSettings<FileLabelElementSettings>(fileLabelElement);
        var values = new Dictionary<string, object?>
        {
            ["BarPosition"] = position,
            // This flag was superseded by FileLabelStyle. Verify its retained source value without inventing a current option.
            ["ShowPathRelativeToSolutionRoot"] = GetRetainedSourceValue(result, "ShowPathRelativeToSolutionRoot"),
            ["FileLabelStyle"] = fileLabelElement.Enabled ? ToLegacyFileLabel(fileLabel.Display) : FileLabel.Hidden,
            ["ShowSolutionFolders"] = location.ShowSolutionFolders,
            ["ShowProjectFolders"] = location.ShowProjectFolders,
            ["ShowParentFolder"] = location.ShowParentFolder,
            ["ShowSolutionRoot"] = location.ShowSolutionRoot,
            ["ShowProject"] = location.ShowProject,
            ["DisplayStyle"] = profile.Appearance.DisplayStyle,
            ["VisualStyle"] = profile.Appearance.VisualStyle,
            ["ShowCodeStructureBreadcrumbs"] = elements[BuiltInElementIds.StructureBreadcrumbs].Enabled,
            ["ShowFileNameBreadcrumb"] = location.ShowFileName,
            ["Enabled"] = general.Enabled,
            ["ShowLocateInSolutionExplorerButton"] = elements[BuiltInElementIds.LocateInSolutionExplorer].Enabled,
            ["ShowOpenDefaultEditorButton"] = elements[BuiltInElementIds.OpenDefaultEditor].Enabled,
            ["ShowOpenExternalEditorButton"] = elements[BuiltInElementIds.OpenExternalEditor].Enabled,
            ["ShowOpenContainingFolderButton"] = elements[BuiltInElementIds.OpenContainingFolder].Enabled,
            ["ShowOpenTerminalButton"] = elements[BuiltInElementIds.OpenTerminal].Enabled,
            ["ExternalEditorCommand"] = machine.ExternalEditorCommand,
            ["ExternalEditorCommandArguments"] = machine.ExternalEditorCommandArguments,
            ["TerminalProfile"] = machine.TerminalProfile,
            ["TerminalCommand"] = machine.TerminalCommand,
            ["TerminalCommandArguments"] = machine.TerminalCommandArguments,
            ["DisplayInDiffViews"] = general.DisplayInDiffViews,
            ["DisplayInAuxiliaryDocuments"] = general.DisplayInAuxiliaryDocuments,
            ["DisplayInNonEditableDocuments"] = general.DisplayInNonEditableDocuments,
            ["DisplayInBlame"] = general.DisplayInBlame,
            ["DisplayInTempFiles"] = general.DisplayInTempFiles,
            ["FileAction"] = fileLabel.DoubleClickAction,
            ["AlternateFileAction"] = fileLabel.ControlDoubleClickAction,
            ["ShowMemberListFilterBoxWhenEmpty"] = structure.ShowFilterBoxWhenEmpty,
            ["MemberTreeSearchResultViewDefault"] = structure.SearchResultViewDefault,
            ["DebugMode"] = machine.DebugMode,
            ["Version"] = result.SourceSchemaVersion,
            ["VsixVersion"] = state.LastAcknowledgedReleaseVersion,
            ["RatingRequests"] = state.RatingRequests,
            ["LastUsedMemberTreeSearchResultViewIsList"] = state.LastUsedMemberTreeSearchResultViewIsList
        };

        foreach (var color in typeof(EditorBarColorSet).GetProperties())
        {
            values.Add(color.Name, color.GetValue(profile.Appearance.DarkColors));
            values.Add("Light" + color.Name, color.GetValue(profile.Appearance.LightColors));
        }

        return values;
    }

    private static TSettings AssertSettings<TSettings>(LayoutElement element)
        where TSettings : LayoutElementSettings =>
        element.Settings as TSettings ?? throw new InvalidOperationException("Migrated element settings do not match their element type.");

    private static FileLabel ToLegacyFileLabel(FileLabelDisplay display) => display switch
    {
        FileLabelDisplay.FileName => FileLabel.FileName,
        FileLabelDisplay.RelativePathInProject => FileLabel.RelativePathInProject,
        FileLabelDisplay.RelativePathInSolution => FileLabel.RelativePathInSolution,
        FileLabelDisplay.AbsolutePath => FileLabel.AbsolutePath,
        _ => throw new ArgumentOutOfRangeException(nameof(display)),
    };

    private static object? GetRetainedSourceValue(LegacyMigrationResult result, string name)
    {
        var setting = LegacySettingsCatalog.ByName[name];
        if (setting.ProfileName != null && result.Source.ProfileValues.TryGetValue(setting.ProfileName, out var profileValue))
        {
            return profileValue;
        }

        return result.Source.LocalValues.TryGetValue(name, out var localValue)
            ? localValue
            : setting.DefaultValue;
    }
}
