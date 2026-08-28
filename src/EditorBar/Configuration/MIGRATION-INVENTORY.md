# Legacy migration inventory

This is the reviewed inventory for legacy schema 9 (69 model properties, 60 profile properties). The executable source of truth is `Migration/LegacySettingsCatalog.cs`; tests compare it with the actual declarations and alias assignments in both legacy classes.

`Profile` destinations refer to the single migrated classic default profile. All three disabled/enabled surface recipes preserve the same legacy choices, with only the selected surface enabled. Defaults are frozen from the actual v9 constructor initializers and checked by tests, not inferred from UI attributes.

## Settings and local history

| Legacy model property | Profile property | New scope | Destination | Options page |
| --- | --- | --- | --- | --- |
| `BarPosition` | `BarPosition` | Portable | Profile.Layouts (selected surface) | Profiles |
| `ShowPathRelativeToSolutionRoot` | `ShowPathRelativeToSolutionRoot` | Portable | Profile.FileLabel.ShowPathRelativeToSolutionRoot | Profiles |
| `FileLabelStyle` | `FileLabelStyle` | Portable | Profile.FileLabel.Style | Profiles |
| `ShowSolutionFolders` | `ShowSolutionFolders` | Portable | Profile.Breadcrumbs.ShowSolutionFolders | Profiles |
| `ShowProjectFolders` | `ShowProjectFolders` | Portable | Profile.Breadcrumbs.ShowProjectFolders | Profiles |
| `ShowParentFolder` | `ShowParentFolder` | Portable | Profile.Breadcrumbs.ShowParentFolder | Profiles |
| `ShowSolutionRoot` | `ShowSolutionRoot` | Portable | Profile.Breadcrumbs.ShowSolutionRoot | Profiles |
| `ShowProject` | `ShowProject` | Portable | Profile.Breadcrumbs.ShowProject | Profiles |
| `DisplayStyle` | `DisplayStyle` | Portable | Profile.Appearance.DisplayStyle | Profiles |
| `VisualStyle` | `VisualStyle` | Portable | Profile.Appearance.VisualStyle | Profiles |
| `ShowCodeStructureBreadcrumbs` | `ShowCodeStructureBreadcrumbs` | Portable | Profile.Layouts.structure-breadcrumbs.Enabled | Designer |
| `ShowFileNameBreadcrumb` | `ShowFileNameBreadcrumb` | Portable | Profile.Breadcrumbs.ShowFileNameBreadcrumb | Profiles |
| `Enabled` | `Enabled` | Portable | General.Enabled (bootstrap projection required) | General |
| `ShowLocateInSolutionExplorerButton` | `ShowLocateInSolutionExplorerButton` | Portable | Profile.Layouts.locate-in-solution-explorer.Enabled | Designer |
| `ShowOpenDefaultEditorButton` | `ShowOpenDefaultEditorButton` | Portable | Profile.Layouts.open-default-editor.Enabled | Designer |
| `ShowOpenExternalEditorButton` | `ShowOpenExternalEditorButton` | Portable | Profile.Layouts.open-external-editor.Enabled | Designer |
| `ShowOpenContainingFolderButton` | `ShowOpenContainingFolderButton` | Portable | Profile.Layouts.open-containing-folder.Enabled | Designer |
| `ShowOpenTerminalButton` | `ShowOpenTerminalButton` | Portable | Profile.Layouts.open-terminal.Enabled | Designer |
| `ExternalEditorCommand` | — | Machine | Machine.ExternalEditorCommand | Integrations |
| `ExternalEditorCommandArguments` | — | Machine | Machine.ExternalEditorCommandArguments | Integrations |
| `TerminalProfile` | — | Machine | Machine.TerminalProfile | Integrations |
| `TerminalCommand` | — | Machine | Machine.TerminalCommand | Integrations |
| `TerminalCommandArguments` | — | Machine | Machine.TerminalCommandArguments | Integrations |
| `DisplayInDiffViews` | `DisplayInDiffViews` | Portable | General.DisplayInDiffViews | General |
| `DisplayInAuxiliaryDocuments` | `DisplayInAuxiliaryDocuments` | Portable | General.DisplayInAuxiliaryDocuments | General |
| `DisplayInNonEditableDocuments` | `DisplayInNonEditableDocuments` | Portable | General.DisplayInNonEditableDocuments | General |
| `DisplayInBlame` | `DisplayInBlame` | Portable | General.DisplayInBlame | General |
| `DisplayInTempFiles` | `DisplayInTempFiles` | Portable | General.DisplayInTempFiles | General |
| `FileAction` | `FileAction` | Portable | Profile.FileLabel.Action | Profiles |
| `AlternateFileAction` | `AlternateFileAction` | Portable | Profile.FileLabel.AlternateAction | Profiles |
| `ShowMemberListFilterBoxWhenEmpty` | `ShowMemberListFilterBoxWhenEmpty` | Portable | Profile.MemberList.ShowFilterBoxWhenEmpty | Profiles |
| `MemberTreeSearchResultViewDefault` | `MemberTreeSearchResultViewDefault` | Portable | Profile.MemberList.SearchResultViewDefault | Profiles |
| `DebugMode` | `DebugMode` | Machine | Machine.DebugMode | Advanced |
| `Version` | — | MigrationMetadata | SourceSchemaVersion | None |
| `VsixVersion` | — | ApplicationState | State.LastAcknowledgedReleaseVersion | None |
| `RatingRequests` | — | ApplicationState | State.RatingRequests | None |
| `LastUsedMemberTreeSearchResultViewIsList` | — | ApplicationState | State.LastUsedMemberTreeSearchResultViewIsList | None |

## Colors

Colors retain their full `System.Drawing.Color` identity in this first in-memory mapping (including named/system/empty colors). The serialization adapter must preserve that identity or introduce an equivalent explicit color representation; converting every value to ARGB is not sufficient for a lossless backup.

| Legacy model property | Profile property | Destination |
| --- | --- | --- |
| `SolutionBackground` | `DarkSolutionBackground` | Profile.Appearance.DarkColors.SolutionBackground |
| `LightSolutionBackground` | `LightSolutionBackground` | Profile.Appearance.LightColors.SolutionBackground |
| `SolutionForeground` | `DarkSolutionForeground` | Profile.Appearance.DarkColors.SolutionForeground |
| `LightSolutionForeground` | `LightSolutionForeground` | Profile.Appearance.LightColors.SolutionForeground |
| `NonSolutionRootBackground` | `DarkNonSolutionRootBackground` | Profile.Appearance.DarkColors.NonSolutionRootBackground |
| `LightNonSolutionRootBackground` | `LightNonSolutionRootBackground` | Profile.Appearance.LightColors.NonSolutionRootBackground |
| `NonSolutionRootForeground` | `DarkNonSolutionRootForeground` | Profile.Appearance.DarkColors.NonSolutionRootForeground |
| `LightNonSolutionRootForeground` | `LightNonSolutionRootForeground` | Profile.Appearance.LightColors.NonSolutionRootForeground |
| `ProjectBackground` | `DarkProjectBackground` | Profile.Appearance.DarkColors.ProjectBackground |
| `LightProjectBackground` | `LightProjectBackground` | Profile.Appearance.LightColors.ProjectBackground |
| `ProjectForeground` | `DarkProjectForeground` | Profile.Appearance.DarkColors.ProjectForeground |
| `LightProjectForeground` | `LightProjectForeground` | Profile.Appearance.LightColors.ProjectForeground |
| `SolutionFolderBackground` | `DarkSolutionFolderBackground` | Profile.Appearance.DarkColors.SolutionFolderBackground |
| `LightSolutionFolderBackground` | `LightSolutionFolderBackground` | Profile.Appearance.LightColors.SolutionFolderBackground |
| `SolutionFolderForeground` | `DarkSolutionFolderForeground` | Profile.Appearance.DarkColors.SolutionFolderForeground |
| `LightSolutionFolderForeground` | `LightSolutionFolderForeground` | Profile.Appearance.LightColors.SolutionFolderForeground |
| `ParentFolderBackground` | `DarkParentFolderBackground` | Profile.Appearance.DarkColors.ParentFolderBackground |
| `LightParentFolderBackground` | `LightParentFolderBackground` | Profile.Appearance.LightColors.ParentFolderBackground |
| `ParentFolderForeground` | `DarkParentFolderForeground` | Profile.Appearance.DarkColors.ParentFolderForeground |
| `LightParentFolderForeground` | `LightParentFolderForeground` | Profile.Appearance.LightColors.ParentFolderForeground |
| `ProjectFoldersBackground` | `DarkProjectFoldersBackground` | Profile.Appearance.DarkColors.ProjectFoldersBackground |
| `LightProjectFoldersBackground` | `LightProjectFoldersBackground` | Profile.Appearance.LightColors.ProjectFoldersBackground |
| `ProjectFoldersForeground` | `DarkProjectFoldersForeground` | Profile.Appearance.DarkColors.ProjectFoldersForeground |
| `LightProjectFoldersForeground` | `LightProjectFoldersForeground` | Profile.Appearance.LightColors.ProjectFoldersForeground |
| `FileBreadcrumbBackground` | `DarkFileBreadcrumbBackground` | Profile.Appearance.DarkColors.FileBreadcrumbBackground |
| `LightFileBreadcrumbBackground` | `LightFileBreadcrumbBackground` | Profile.Appearance.LightColors.FileBreadcrumbBackground |
| `FileBreadcrumbForeground` | `DarkFileBreadcrumbForeground` | Profile.Appearance.DarkColors.FileBreadcrumbForeground |
| `LightFileBreadcrumbForeground` | `LightFileBreadcrumbForeground` | Profile.Appearance.LightColors.FileBreadcrumbForeground |
| `StructureBreadcrumbBackground` | `DarkStructureBreadcrumbBackground` | Profile.Appearance.DarkColors.StructureBreadcrumbBackground |
| `LightStructureBreadcrumbBackground` | `LightStructureBreadcrumbBackground` | Profile.Appearance.LightColors.StructureBreadcrumbBackground |
| `StructureBreadcrumbForeground` | `DarkStructureBreadcrumbForeground` | Profile.Appearance.DarkColors.StructureBreadcrumbForeground |
| `LightStructureBreadcrumbForeground` | `LightStructureBreadcrumbForeground` | Profile.Appearance.LightColors.StructureBreadcrumbForeground |

All color rows are portable, profile-scoped values edited from Profiles/Designer. No stored property is intentionally dropped. The old schema `Version` remains migration provenance in the retained source/result rather than becoming the new document version. Unknown names stay in the original source snapshot and are reported for the future backup/diagnostics layer.
