// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Drawing;
using System.IO;
using System.Linq;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration.Migration;

/// <summary>
/// Produces a deterministic migration proposal from decoded legacy snapshots without touching live state.
/// </summary>
internal static class LegacyConfigurationMigrator
{
    internal const string DefaultProfileId = "default";

    internal static LegacyMigrationResult Migrate(LegacySettingsSnapshot source)
    {
        if (source == null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        var values = ReadLocalValues(source);
        var sourceVersion = Get<int>(values, "Version");
        if (sourceVersion < 0 || sourceVersion > LegacySettingsCatalog.LatestSchemaVersion)
        {
            throw new InvalidDataException("Unsupported legacy configuration schema: " + sourceVersion + ". Original settings must be retained.");
        }

        if (source.HasPriorLocalInstallation)
        {
            NormalizeHistoricalSettings(values, source.LocalValues, sourceVersion);
        }

        var conflicts = ImmutableArray.CreateBuilder<LegacySettingConflict>();
        var profileNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var setting in LegacySettingsCatalog.Settings)
        {
            if (setting.ProfileName == null)
            {
                continue;
            }

            profileNames.Add(setting.ProfileName);
            if (!source.ProfileValues.TryGetValue(setting.ProfileName, out var profileValue))
            {
                continue;
            }

            ValidateValue(setting, profileValue, "profile");
            if (source.LocalValues.TryGetValue(setting.Name, out var localValue) && !LegacyValuesMatch(localValue, profileValue))
            {
                conflicts.Add(new LegacySettingConflict(setting.Name, localValue, profileValue));
            }

            // Overlay only actually persisted profile values, after normalizing older local schemas.
            values[setting.Name] = profileValue;
        }

        return new LegacyMigrationResult(
            CreateConfiguration(values, source.HasPriorLocalInstallation),
            sourceVersion,
            source,
            conflicts.ToImmutable(),
            source.LocalValues.Keys.Where(key => !LegacySettingsCatalog.ByName.ContainsKey(key)).OrderBy(key => key, StringComparer.Ordinal).ToImmutableArray(),
            source.ProfileValues.Keys.Where(key => !profileNames.Contains(key)).OrderBy(key => key, StringComparer.Ordinal).ToImmutableArray());
    }

    // The local store only recorded ARGB. Keep the profile color's identity when applying it.
    private static bool LegacyValuesMatch(object? local, object? profile) =>
        local is Color localColor && profile is Color profileColor
            ? localColor.ToArgb() == profileColor.ToArgb()
            : Equals(local, profile);

    private static Dictionary<string, object?> ReadLocalValues(LegacySettingsSnapshot source)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var setting in LegacySettingsCatalog.Settings)
        {
            if (source.LocalValues.TryGetValue(setting.Name, out var storedValue))
            {
                ValidateValue(setting, storedValue, "local");
                values.Add(setting.Name, storedValue);
            }
            else
            {
                values.Add(setting.Name, setting.DefaultValue);
            }
        }

        return values;
    }

    private static void ValidateValue(LegacySettingDefinition setting, object? value, string store)
    {
        var validType = value == null
            ? !setting.ValueType.IsValueType
            : setting.ValueType.IsInstanceOfType(value);
        if (!validType || (value != null && setting.ValueType.IsEnum && !Enum.IsDefined(setting.ValueType, value)))
        {
            // Do not include values: executable arguments may contain private data.
            throw new InvalidDataException("Invalid " + store + " legacy setting '" + setting.Name + "'. Expected " + setting.ValueType.Name + ".");
        }
    }

    private static void NormalizeHistoricalSettings(
        IDictionary<string, object?> values,
        IReadOnlyDictionary<string, object?> persistedLocalValues,
        int version)
    {
        if (version < 2)
        {
            values["FileLabelStyle"] = Get<bool>(values, "ShowPathRelativeToSolutionRoot") ? FileLabel.FileName : FileLabel.AbsolutePath;
        }

        if (version < 3 && Get<FileLabel>(values, "FileLabelStyle") == FileLabel.FileName)
        {
            values["FileLabelStyle"] = FileLabel.Hidden;
        }

        if (version < 4)
        {
            if (string.IsNullOrWhiteSpace(Get<string?>(values, "TerminalCommand")))
            {
                values["TerminalCommand"] = LegacySettingsCatalog.DefaultTerminalCommand;
            }

            if (string.IsNullOrWhiteSpace(Get<string?>(values, "TerminalCommandArguments")))
            {
                values["TerminalCommandArguments"] = LegacySettingsCatalog.DefaultTerminalArguments;
            }
        }

        if (version < 5 && !persistedLocalValues.ContainsKey("TerminalProfile"))
        {
            var command = Get<string?>(values, "TerminalCommand");
            var arguments = Get<string?>(values, "TerminalCommandArguments");
            var isDefault = string.IsNullOrWhiteSpace(command) ||
                (string.Equals(command, LegacySettingsCatalog.DefaultTerminalCommand, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrWhiteSpace(arguments) ||
                        string.Equals(arguments, LegacySettingsCatalog.DefaultTerminalArguments, StringComparison.Ordinal)));
            values["TerminalProfile"] = isDefault ? TerminalProfile.WindowsTerminal : TerminalProfile.Custom;
        }

        // v6's filter-box default and v9's tree/last-used defaults are supplied only for missing keys.
        // Unlike the old upgrader, explicit backported values must not be reset merely by an older version marker.
        if (version < 7)
        {
            foreach (var setting in LegacySettingsCatalog.Settings)
            {
                if (setting.ValueType != typeof(Color) || setting.Name.StartsWith("Light", StringComparison.Ordinal))
                {
                    continue;
                }

                var lightName = "Light" + setting.Name;
                if (!persistedLocalValues.ContainsKey(lightName))
                {
                    var color = Get<Color>(values, setting.Name);
                    values[lightName] = color.ToArgb() == ((Color)setting.DefaultValue!).ToArgb()
                        ? LegacySettingsCatalog.ByName[lightName].DefaultValue
                        : color;
                }
            }
        }

        if (version < 8)
        {
            var darkSettings = LegacySettingsCatalog.Settings
                .Where(setting => setting.ValueType == typeof(Color) && !setting.Name.StartsWith("Light", StringComparison.Ordinal))
                .ToArray();
            var usesLegacySharedPalette = darkSettings.All(setting =>
                Get<Color>(values, setting.Name).ToArgb() ==
                ((Color)LegacySettingsCatalog.ByName["Light" + setting.Name].DefaultValue!).ToArgb());
            if (usesLegacySharedPalette)
            {
                foreach (var setting in darkSettings)
                {
                    values[setting.Name] = setting.DefaultValue;
                }
            }
        }
    }

    private static EditorBarConfiguration CreateConfiguration(IDictionary<string, object?> values, bool hasPriorLocalInstallation)
    {
        var selectedPosition = Get<BarPosition>(values, "BarPosition");
        var density = Get<DisplayStyle>(values, "DisplayStyle");
        var profile = new EditorBarProfile(
            DefaultProfileId,
            "Default",
            new AppearanceConfiguration(
                RowAppearance.Default with { Background = Get<VisualStyle>(values, "VisualStyle") },
                ReadColors(values, string.Empty),
                ReadColors(values, "Light")),
            new EditorBarLayouts(
                ImmutableArray.Create(CreateLayout("top", selectedPosition == BarPosition.Top, density, values)),
                ImmutableArray.Create(CreateLayout("bottom", selectedPosition == BarPosition.Bottom, density, values)),
                ImmutableArray.Create(CreateLayout("bottom-control", selectedPosition == BarPosition.BottomControl, density, values)),
                ImmutableArray.Create(CreateLayout("bottom-control-right", false, density, values)),
                ImmutableArray.Create(StatusBarLayout.Empty)));

        return new EditorBarConfiguration(
            new PortableConfiguration(
                ConfigurationSchema.Portable,
                new GeneralConfiguration(
                    Get<bool>(values, "Enabled"),
                    Get<bool>(values, "DisplayInDiffViews"),
                    Get<bool>(values, "DisplayInAuxiliaryDocuments"),
                    Get<bool>(values, "DisplayInNonEditableDocuments"),
                    Get<bool>(values, "DisplayInBlame"),
                    Get<bool>(values, "DisplayInTempFiles")),
                DefaultProfileId,
                ImmutableArray.Create(profile),
                ImmutableArray<ProfileRule>.Empty),
            new MachineConfiguration(
                ConfigurationSchema.Machine,
                Get<string?>(values, "ExternalEditorCommand"),
                Get<string?>(values, "ExternalEditorCommandArguments"),
                Get<TerminalProfile>(values, "TerminalProfile"),
                Get<string?>(values, "TerminalCommand"),
                Get<string?>(values, "TerminalCommandArguments"),
                Get<bool>(values, "DebugMode")),
            new ApplicationState(
                ConfigurationSchema.ApplicationState,
                hasPriorLocalInstallation,
                Get<string?>(values, "VsixVersion"),
                Get<int>(values, "RatingRequests"),
                Get<bool>(values, "LastUsedMemberTreeSearchResultViewIsList")));
    }

    private static EditorBarColorSet ReadColors(IDictionary<string, object?> values, string prefix)
    {
        return new EditorBarColorSet
        {
            SolutionBackground = Get<Color>(values, prefix + "SolutionBackground"),
            SolutionForeground = Get<Color>(values, prefix + "SolutionForeground"),
            NonSolutionRootBackground = Get<Color>(values, prefix + "NonSolutionRootBackground"),
            NonSolutionRootForeground = Get<Color>(values, prefix + "NonSolutionRootForeground"),
            ProjectBackground = Get<Color>(values, prefix + "ProjectBackground"),
            ProjectForeground = Get<Color>(values, prefix + "ProjectForeground"),
            SolutionFolderBackground = Get<Color>(values, prefix + "SolutionFolderBackground"),
            SolutionFolderForeground = Get<Color>(values, prefix + "SolutionFolderForeground"),
            ParentFolderBackground = Get<Color>(values, prefix + "ParentFolderBackground"),
            ParentFolderForeground = Get<Color>(values, prefix + "ParentFolderForeground"),
            ProjectFoldersBackground = Get<Color>(values, prefix + "ProjectFoldersBackground"),
            ProjectFoldersForeground = Get<Color>(values, prefix + "ProjectFoldersForeground"),
            FileBreadcrumbBackground = Get<Color>(values, prefix + "FileBreadcrumbBackground"),
            FileBreadcrumbForeground = Get<Color>(values, prefix + "FileBreadcrumbForeground"),
            StructureBreadcrumbBackground = Get<Color>(values, prefix + "StructureBreadcrumbBackground"),
            StructureBreadcrumbForeground = Get<Color>(values, prefix + "StructureBreadcrumbForeground")
        };
    }

    private static SurfaceLayout CreateLayout(
        string surfaceId,
        bool populated,
        DisplayStyle density,
        IDictionary<string, object?> values)
    {
        if (!populated)
        {
            return new SurfaceLayout(
                surfaceId,
                density,
                ImmutableArray<LayoutElement>.Empty);
        }

        var elements = ImmutableArray.CreateBuilder<LayoutElement>();
        void AddElement(string id, bool visible = true)
        {
            if (!visible)
            {
                return;
            }

            elements.Add(new LayoutElement(
                surfaceId + "/" + id,
                id,
                LayoutElementCatalog.GetDefaultOverflowBehavior(id),
                CreateElementSettings(id, values)));
        }

        AddElement(BuiltInElementIds.LocationBreadcrumbs);
        AddElement(BuiltInElementIds.StructureBreadcrumbs, Get<bool>(values, "ShowCodeStructureBreadcrumbs"));
        AddElement(BuiltInElementIds.FileLabel, Get<FileLabel>(values, "FileLabelStyle") != FileLabel.Hidden);
        AddElement(BuiltInElementIds.FlexibleSpace);
        AddElement(BuiltInElementIds.ShowDocumentOutline);
        AddElement(BuiltInElementIds.LocateInSolutionExplorer, Get<bool>(values, "ShowLocateInSolutionExplorerButton"));
        AddElement(BuiltInElementIds.DebugInformation);
        AddElement(BuiltInElementIds.OpenDefaultEditor, Get<bool>(values, "ShowOpenDefaultEditorButton"));
        AddElement(BuiltInElementIds.OpenExternalEditor, Get<bool>(values, "ShowOpenExternalEditorButton"));
        AddElement(BuiltInElementIds.OpenContainingFolder, Get<bool>(values, "ShowOpenContainingFolderButton"));
        AddElement(BuiltInElementIds.OpenTerminal, Get<bool>(values, "ShowOpenTerminalButton"));
        AddElement(BuiltInElementIds.Options);

        return new SurfaceLayout(
            surfaceId,
            density,
            elements.ToImmutable());
    }

    private static LayoutElementSettings CreateElementSettings(string elementId, IDictionary<string, object?> values) =>
        elementId switch
        {
            BuiltInElementIds.LocationBreadcrumbs => new LocationBreadcrumbElementSettings(
                Get<bool>(values, "ShowSolutionFolders"),
                Get<bool>(values, "ShowProjectFolders"),
                Get<bool>(values, "ShowParentFolder"),
                Get<bool>(values, "ShowSolutionRoot"),
                Get<bool>(values, "ShowProject"),
                Get<bool>(values, "ShowFileNameBreadcrumb"))
            {
                ShowFilterBoxWhenEmpty = Get<bool>(values, "ShowMemberListFilterBoxWhenEmpty"),
                SearchResultViewDefault = Get<MemberTreeSearchResultView>(values, "MemberTreeSearchResultViewDefault"),
            },
            BuiltInElementIds.StructureBreadcrumbs => new StructureBreadcrumbElementSettings
            {
                ShowFilterBoxWhenEmpty = Get<bool>(values, "ShowMemberListFilterBoxWhenEmpty"),
            },
            BuiltInElementIds.FileLabel => new FileLabelElementSettings(
                ToFileLabelDisplay(Get<FileLabel>(values, "FileLabelStyle")),
                Get<FileAction>(values, "FileAction"),
                Get<FileAction>(values, "AlternateFileAction")),
            _ => LayoutElementCatalog.CreateDefaultSettings(elementId),
        };

    private static FileLabelDisplay ToFileLabelDisplay(FileLabel value) => value switch
    {
        FileLabel.FileName or FileLabel.Hidden => FileLabelDisplay.FileName,
        FileLabel.RelativePathInProject => FileLabelDisplay.RelativePathInProject,
        FileLabel.RelativePathInSolution => FileLabelDisplay.RelativePathInSolution,
        FileLabel.AbsolutePath => FileLabelDisplay.AbsolutePath,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    private static T Get<T>(IDictionary<string, object?> values, string name)
    {
        return (T)values[name]!;
    }
}
