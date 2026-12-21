// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Drawing;
using System.Linq;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration.Migration;

/// <summary>
/// Frozen v9 constructor defaults and persisted names. Do not change these when product defaults change.
/// </summary>
internal static class LegacySettingsCatalog
{
    internal const int LatestSchemaVersion = 9;
    internal const string DefaultTerminalCommand = "wt.exe";
    internal const string DefaultTerminalArguments = "-d \"$(WorkingDirectory)\"";

    internal static readonly ImmutableArray<LegacySettingDefinition> Settings = CreateSettings();
    internal static readonly ImmutableDictionary<string, LegacySettingDefinition> ByName =
        Settings.ToImmutableDictionary(setting => setting.Name, StringComparer.Ordinal);

    private static ImmutableArray<LegacySettingDefinition> CreateSettings()
    {
        var settings = new List<LegacySettingDefinition>
        {
            Define<BarPosition>("BarPosition", BarPosition.Top, ConfigurationScope.Portable, "Profile.Layouts (selected surface)", "Designer", "BarPosition"),
            Define<bool>("ShowPathRelativeToSolutionRoot", true, ConfigurationScope.Portable, "Recovery source; pre-v2 FileLabelStyle normalization", "None", "ShowPathRelativeToSolutionRoot"),
            Define<FileLabel>("FileLabelStyle", FileLabel.Hidden, ConfigurationScope.Portable, "Profile.Layouts file-label presence/Settings.Display", "Designer", "FileLabelStyle"),
            Define<bool>("ShowSolutionFolders", true, ConfigurationScope.Portable, "Profile.Layouts.location-breadcrumbs.Settings.ShowSolutionFolders", "Designer", "ShowSolutionFolders"),
            Define<bool>("ShowProjectFolders", true, ConfigurationScope.Portable, "Profile.Layouts.location-breadcrumbs.Settings.ShowProjectFolders", "Designer", "ShowProjectFolders"),
            Define<bool>("ShowParentFolder", true, ConfigurationScope.Portable, "Profile.Layouts.location-breadcrumbs.Settings.ShowParentFolder", "Designer", "ShowParentFolder"),
            Define<bool>("ShowSolutionRoot", true, ConfigurationScope.Portable, "Profile.Layouts.location-breadcrumbs.Settings.ShowSolutionRoot", "Designer", "ShowSolutionRoot"),
            Define<bool>("ShowProject", true, ConfigurationScope.Portable, "Profile.Layouts.location-breadcrumbs.Settings.ShowProject", "Designer", "ShowProject"),
            Define<DisplayStyle>("DisplayStyle", DisplayStyle.Normal, ConfigurationScope.Portable, "Profile.Layouts.*.Density", "Designer", "DisplayStyle"),
            Define<VisualStyle>("VisualStyle", VisualStyle.FullRowTransparent, ConfigurationScope.Portable, "Profile.Appearance.Row.Background", "Appearance", "VisualStyle"),
            Define<bool>("ShowCodeStructureBreadcrumbs", true, ConfigurationScope.Portable, "Profile.Layouts structure-breadcrumbs presence", "Designer", "ShowCodeStructureBreadcrumbs"),
            Define<bool>("ShowFileNameBreadcrumb", true, ConfigurationScope.Portable, "Profile.Layouts.location-breadcrumbs.Settings.ShowFileName", "Designer", "ShowFileNameBreadcrumb"),
            Define<bool>("Enabled", true, ConfigurationScope.Portable, "General.Enabled (bootstrap projection required)", "General", "Enabled"),
            Define<bool>("ShowLocateInSolutionExplorerButton", true, ConfigurationScope.Portable, "Profile.Layouts locate-in-solution-explorer presence", "Designer", "ShowLocateInSolutionExplorerButton"),
            Define<bool>("ShowOpenDefaultEditorButton", true, ConfigurationScope.Portable, "Profile.Layouts open-default-editor presence", "Designer", "ShowOpenDefaultEditorButton"),
            Define<bool>("ShowOpenExternalEditorButton", true, ConfigurationScope.Portable, "Profile.Layouts open-external-editor presence", "Designer", "ShowOpenExternalEditorButton"),
            Define<bool>("ShowOpenContainingFolderButton", true, ConfigurationScope.Portable, "Profile.Layouts open-containing-folder presence", "Designer", "ShowOpenContainingFolderButton"),
            Define<bool>("ShowOpenTerminalButton", true, ConfigurationScope.Portable, "Profile.Layouts open-terminal presence", "Designer", "ShowOpenTerminalButton"),
            Define<string>("ExternalEditorCommand", "notepad.exe", ConfigurationScope.Machine, "Machine.ExternalEditorCommand", "Integrations", null),
            Define<string>("ExternalEditorCommandArguments", "$(FilePath)", ConfigurationScope.Machine, "Machine.ExternalEditorCommandArguments", "Integrations", null),
            Define<TerminalProfile>("TerminalProfile", TerminalProfile.WindowsTerminal, ConfigurationScope.Machine, "Machine.TerminalProfile", "Integrations", null),
            Define<string>("TerminalCommand", DefaultTerminalCommand, ConfigurationScope.Machine, "Machine.TerminalCommand", "Integrations", null),
            Define<string>("TerminalCommandArguments", DefaultTerminalArguments, ConfigurationScope.Machine, "Machine.TerminalCommandArguments", "Integrations", null),
            Define<bool>("DisplayInDiffViews", false, ConfigurationScope.Portable, "General.DisplayInDiffViews", "General", "DisplayInDiffViews"),
            Define<bool>("DisplayInAuxiliaryDocuments", false, ConfigurationScope.Portable, "General.DisplayInAuxiliaryDocuments", "General", "DisplayInAuxiliaryDocuments"),
            Define<bool>("DisplayInNonEditableDocuments", false, ConfigurationScope.Portable, "General.DisplayInNonEditableDocuments", "General", "DisplayInNonEditableDocuments"),
            Define<bool>("DisplayInBlame", false, ConfigurationScope.Portable, "General.DisplayInBlame", "General", "DisplayInBlame"),
            Define<bool>("DisplayInTempFiles", false, ConfigurationScope.Portable, "General.DisplayInTempFiles", "General", "DisplayInTempFiles"),
            Define<FileAction>("FileAction", FileAction.OpenContainingFolder, ConfigurationScope.Portable, "Profile.Layouts.file-label.Settings.DoubleClickAction", "Designer", "FileAction"),
            Define<FileAction>("AlternateFileAction", FileAction.OpenInExternalEditor, ConfigurationScope.Portable, "Profile.Layouts.file-label.Settings.ControlDoubleClickAction", "Designer", "AlternateFileAction"),
            Define<bool>("ShowMemberListFilterBoxWhenEmpty", false, ConfigurationScope.Portable, "Profile.Layouts.location-breadcrumbs.Settings.ShowFilterBoxWhenEmpty, Profile.Layouts.structure-breadcrumbs.Settings.ShowFilterBoxWhenEmpty", "Designer", "ShowMemberListFilterBoxWhenEmpty"),
            Define<MemberTreeSearchResultView>("MemberTreeSearchResultViewDefault", MemberTreeSearchResultView.Tree, ConfigurationScope.Portable, "Profile.Layouts.location-breadcrumbs.Settings.SearchResultViewDefault", "Designer", "MemberTreeSearchResultViewDefault"),
            Define<bool>("DebugMode", false, ConfigurationScope.Machine, "Machine.DebugMode", "Advanced", "DebugMode"),
            Define<int>("Version", 0, ConfigurationScope.MigrationMetadata, "SourceSchemaVersion", "None", null),
            Define<string>("VsixVersion", null, ConfigurationScope.ApplicationState, "State.LastAcknowledgedReleaseVersion", "None", null),
            Define<int>("RatingRequests", 0, ConfigurationScope.ApplicationState, "State.RatingRequests", "None", null),
            Define<bool>("LastUsedMemberTreeSearchResultViewIsList", false, ConfigurationScope.ApplicationState, "State.LastUsedMemberTreeSearchResultViewIsList", "None", null)
        };

        AddColorPair(settings, "SolutionBackground", Color.FromArgb(92, 58, 145), Color.Purple);
        AddColorPair(settings, "SolutionForeground", Color.WhiteSmoke, SystemColors.ControlText);
        AddColorPair(settings, "NonSolutionRootBackground", Color.FromArgb(96, 96, 96), Color.Silver);
        AddColorPair(settings, "NonSolutionRootForeground", Color.WhiteSmoke, SystemColors.ControlText);
        AddColorPair(settings, "ProjectBackground", Color.FromArgb(48, 111, 160), Color.LightSkyBlue);
        AddColorPair(settings, "ProjectForeground", Color.WhiteSmoke, SystemColors.ControlText);
        AddColorPair(settings, "SolutionFolderBackground", Color.FromArgb(173, 131, 40), Color.Gold);
        AddColorPair(settings, "SolutionFolderForeground", Color.WhiteSmoke, SystemColors.ControlText);
        AddColorPair(settings, "ParentFolderBackground", Color.FromArgb(102, 134, 57), Color.YellowGreen);
        AddColorPair(settings, "ParentFolderForeground", Color.WhiteSmoke, SystemColors.ControlText);
        AddColorPair(settings, "ProjectFoldersBackground", Color.FromArgb(92, 120, 69), Color.FromArgb(192, 218, 138));
        AddColorPair(settings, "ProjectFoldersForeground", Color.WhiteSmoke, SystemColors.ControlText);
        AddColorPair(settings, "FileBreadcrumbBackground", Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
        AddColorPair(settings, "FileBreadcrumbForeground", Color.Gainsboro, SystemColors.ControlText);
        AddColorPair(settings, "StructureBreadcrumbBackground", Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
        AddColorPair(settings, "StructureBreadcrumbForeground", Color.Gainsboro, SystemColors.ControlText);

        return settings.ToImmutableArray();
    }

    private static LegacySettingDefinition Define<T>(
        string name,
        T? defaultValue,
        ConfigurationScope scope,
        string destination,
        string optionsPage,
        string? profileName)
    {
        return new LegacySettingDefinition(name, typeof(T), defaultValue, scope, destination, optionsPage, profileName);
    }

    private static void AddColorPair(
        ICollection<LegacySettingDefinition> settings,
        string name,
        Color darkDefault,
        Color lightDefault)
    {
        settings.Add(Define(name, darkDefault, ConfigurationScope.Portable, "Profile.Appearance.DarkColors." + name, "Appearance", "Dark" + name));
        settings.Add(Define("Light" + name, lightDefault, ConfigurationScope.Portable, "Profile.Appearance.LightColors." + name, "Appearance", "Light" + name));
    }
}
