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
        var values = new Dictionary<string, object?>
        {
            ["BarPosition"] = position,
            ["ShowPathRelativeToSolutionRoot"] = profile.FileLabel.ShowPathRelativeToSolutionRoot,
            ["FileLabelStyle"] = profile.FileLabel.Style,
            ["ShowSolutionFolders"] = profile.Breadcrumbs.ShowSolutionFolders,
            ["ShowProjectFolders"] = profile.Breadcrumbs.ShowProjectFolders,
            ["ShowParentFolder"] = profile.Breadcrumbs.ShowParentFolder,
            ["ShowSolutionRoot"] = profile.Breadcrumbs.ShowSolutionRoot,
            ["ShowProject"] = profile.Breadcrumbs.ShowProject,
            ["DisplayStyle"] = profile.Appearance.DisplayStyle,
            ["VisualStyle"] = profile.Appearance.VisualStyle,
            ["ShowCodeStructureBreadcrumbs"] = elements[BuiltInElementIds.StructureBreadcrumbs].Enabled,
            ["ShowFileNameBreadcrumb"] = profile.Breadcrumbs.ShowFileNameBreadcrumb,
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
            ["FileAction"] = profile.FileLabel.Action,
            ["AlternateFileAction"] = profile.FileLabel.AlternateAction,
            ["ShowMemberListFilterBoxWhenEmpty"] = profile.MemberList.ShowFilterBoxWhenEmpty,
            ["MemberTreeSearchResultViewDefault"] = profile.MemberList.SearchResultViewDefault,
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
}
