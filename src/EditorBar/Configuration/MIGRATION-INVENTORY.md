# Legacy migration inventory

This is the reviewed inventory for legacy schema 9 (69 model properties, 60 profile properties). The executable source of truth is `Migration/LegacySettingsCatalog.cs`; tests compare it with the actual declarations and alias assignments in both legacy classes.

`Profile` destinations refer to the single migrated classic default profile. Only the formerly selected row is populated. The other three remain empty. The legacy density is copied to all four rows so adding content later does not change its size unexpectedly. Defaults are frozen from the actual v9 constructor initializers and checked by tests, not inferred from UI attributes.

## Settings and local history

| Legacy model property | Profile property | New scope | Destination | Options page |
| --- | --- | --- | --- | --- |
| `BarPosition` | `BarPosition` | Portable | Profile.Layouts (selected surface) | Designer |
| `ShowPathRelativeToSolutionRoot` | `ShowPathRelativeToSolutionRoot` | Portable | Recovery source; pre-v2 FileLabelStyle normalization | None |
| `FileLabelStyle` | `FileLabelStyle` | Portable | Profile.Layouts file-label presence/Settings.Display; Hidden is omitted | Designer |
| `ShowSolutionFolders` | `ShowSolutionFolders` | Portable | Profile.Layouts.location-breadcrumbs.Settings.ShowSolutionFolders | Designer |
| `ShowProjectFolders` | `ShowProjectFolders` | Portable | Profile.Layouts.location-breadcrumbs.Settings.ShowProjectFolders | Designer |
| `ShowParentFolder` | `ShowParentFolder` | Portable | Profile.Layouts.location-breadcrumbs.Settings.ShowParentFolder | Designer |
| `ShowSolutionRoot` | `ShowSolutionRoot` | Portable | Profile.Layouts.location-breadcrumbs.Settings.ShowSolutionRoot | Designer |
| `ShowProject` | `ShowProject` | Portable | Profile.Layouts.location-breadcrumbs.Settings.ShowProject | Designer |
| `DisplayStyle` | `DisplayStyle` | Portable | Profile.Layouts.*.Density | Designer |
| `VisualStyle` | `VisualStyle` | Portable | Profile.Appearance.Row.Background | Appearance |
| `ShowCodeStructureBreadcrumbs` | `ShowCodeStructureBreadcrumbs` | Portable | Profile.Layouts structure-breadcrumbs presence | Designer |
| `ShowFileNameBreadcrumb` | `ShowFileNameBreadcrumb` | Portable | Profile.Layouts.location-breadcrumbs.Settings.ShowFileName | Designer |
| `Enabled` | `Enabled` | Portable | General.Enabled (bootstrap projection required) | General |
| `ShowLocateInSolutionExplorerButton` | `ShowLocateInSolutionExplorerButton` | Portable | Profile.Layouts locate-in-solution-explorer presence | Designer |
| `ShowOpenDefaultEditorButton` | `ShowOpenDefaultEditorButton` | Portable | Profile.Layouts open-default-editor presence | Designer |
| `ShowOpenExternalEditorButton` | `ShowOpenExternalEditorButton` | Portable | Profile.Layouts open-external-editor presence | Designer |
| `ShowOpenContainingFolderButton` | `ShowOpenContainingFolderButton` | Portable | Profile.Layouts open-containing-folder presence | Designer |
| `ShowOpenTerminalButton` | `ShowOpenTerminalButton` | Portable | Profile.Layouts open-terminal presence | Designer |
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
| `FileAction` | `FileAction` | Portable | Profile.Layouts.file-label.Settings.DoubleClickAction | Designer |
| `AlternateFileAction` | `AlternateFileAction` | Portable | Profile.Layouts.file-label.Settings.ControlDoubleClickAction | Designer |
| `ShowMemberListFilterBoxWhenEmpty` | `ShowMemberListFilterBoxWhenEmpty` | Portable | Profile.Layouts.location-breadcrumbs.Settings.ShowFilterBoxWhenEmpty, Profile.Layouts.structure-breadcrumbs.Settings.ShowFilterBoxWhenEmpty | Designer |
| `MemberTreeSearchResultViewDefault` | `MemberTreeSearchResultViewDefault` | Portable | Profile.Layouts.location-breadcrumbs.Settings.SearchResultViewDefault | Designer |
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

All color rows are portable, profile-scoped values edited from Appearance. No source value is discarded: the obsolete `ShowPathRelativeToSolutionRoot` flag remains in the recovery source and participates in its historical pre-v2 normalization, but it does not become a fake current setting after `FileLabelStyle` superseded it. The old schema `Version` remains migration provenance in the retained source/result rather than becoming the new document version. Unknown names stay in the original source snapshot and are reported for the future backup/diagnostics layer.
