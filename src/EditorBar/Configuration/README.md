# Configuration foundation

The package initializes one configuration service per Visual Studio instance. The standalone settings dialog, commands, integrations, editor views and application state use this service. The old model and automation declarations remain available for migration coverage.

## Ownership contract

`ConfigurationService` publishes immutable, revisioned snapshots and owns all new-format writes. `OptionsEditingSession` owns one shared preference draft and Apply/Cancel lifecycle for all six sections. The registered page supports Visual Studio XML transfer through `PortableConfigurationTransfer`. [Settings sync](SERVICE.md#settings-sync) uses the same validated portable preferences and keeps the startup switch local.

| Document | Contents | Options surface |
| --- | --- | --- |
| Portable | Global visibility, named layouts, appearance, per-item behavior and ordered file type rules | Editor bars, Appearance, File types, Settings > General |
| Machine | External editor, terminal configuration, diagnostics and the sync preference | Settings > External tools and Settings > Advanced |
| Application state | Welcome completion, last acknowledged release, rating count, last-used member-tree view, collapsed Toolbox categories | Not normal preferences |

Manual import and export include `Enabled` for compatibility. Automatic sync preserves the setting on each device. The service projects it to `JPSoftworks.EditorBar.Options.GeneralPage\Enabled` so Visual Studio can check it before loading the package.

A profile owns shared background treatment, both color palettes, and an ordered list of rows at each of Top, BottomControl, BottomControlRight, and Bottom. Each row has a stable ID, Normal or Compact density, and its own ordered element sequence. A structural Flexible space element consumes the remaining width, so its position in that same sequence defines which functional elements appear at the trailing edge without a second hidden alignment model. Each Location, File label, or Code structure entry owns its own typed content/behavior settings, so configuring an element on one row does not silently change an instance on another. Each margin stacks its visible rows from top to bottom. Rows without functional elements take no space in the editor. Whenever any functional element is placed, at least one row must end with Editor Bar options so the configuration remains reachable. Legacy migration copies the old density to every row, populates only the formerly selected row, omits formerly hidden elements, and leaves the other rows empty; globally disabling Editor Bar does not forget that layout.

Element IDs describe functionality or structural elements such as Flexible space and Separator. Entries have profile-wide unique instance IDs and functional entries have an explicit responsive overflow policy: Keep visible, Automatic, or Overflow first. Flexible space and Separator never move into overflow. Labels, Agent status, commands and separators can repeat in one row with independent instance IDs. Each row supports one Flexible space and one of each breadcrumb type. Separators collapse at group edges and when there is no space left. Overflow first candidates leave before Automatic candidates; Keep visible candidates leave only after both. Within Automatic, other elements leave before a compact breadcrumb trail. Otherwise, ties are resolved by moving elements nearest Flexible space first. Placement is visibility: current elements have no independent enable flag, and formerly hidden legacy commands are omitted while the relative order of retained commands is preserved. Debug and external-editor availability are runtime capability gates; device-specific paths/debug mode do not leak into the portable layout. The overflow affordance belongs to the renderer and is not another persisted catalog element.

Profile rules select the first matching file name or content type, falling back to the default profile. Content types use the editor's IsOfType predicate, including base types. File names match case-insensitively. Only `*` (zero or more characters) and `?` (one character) are wildcards. The active file name stays local to the editor and settings dialog.

The File name editor keeps both portable rule formats. Existing `FileExtension` entries such as `cs` appear as `.cs` and keep their original spelling until edited. Extension-only lists still use `FileExtension`. Mixed lists use `FileNamePattern` with `.cs` expanded to `*.cs`. Exact dotfiles such as `.env` appear in quotes to preserve their meaning when editing a list.

## Migration preservation contract

Migration is required. An upgrade must retain customized choices, not replace them with new defaults.

The pure migration boundary accepts decoded scalar values from both legacy stores. A key must be present only if it was actually persisted; never pass a default-initialized automation object as if all its values were stored. Absent, false, zero, empty string, null, and transparent/empty colors are distinct.

1. Snapshot both stores without mutating them.
2. Fill missing legacy values using the frozen v9 constructor defaults, not `DefaultValueAttribute` (the file-label defaults differ).
3. Normalize historical local schemas 0-8 using the existing compatibility semantics. Additive settings use their new defaults only when absent; explicit backported values survive.
4. Overlay explicitly present profile keys, including the historical `Dark*` aliases. This preserves the current startup precedence for overlapping values while preventing old schema transforms from overwriting explicitly imported current-format profile settings.
5. Record every conflicting value from both stores. The effective/profile value wins, but the local alternative stays in the source snapshot for recovery; there are no timestamps from which to infer the newest choice.
6. Project the normalized values into one classic default profile, machine settings, and local application state.
7. Reject invalid known values or unknown newer legacy schemas instead of silently resetting them. Preserve unknown keys and the original raw values in the local backup.
8. The persistence coordinator captures the current sources into a pending recovery backup, validates and durably saves all new documents, and only then marks migration committed. A failed attempt may refresh that pending backup from newer stable legacy settings; an already committed configuration is never remigrated.

Legacy local `Version` is the old schema, not a VSIX release. It belongs to migration provenance, not the new document's `SchemaVersion`. `VsixVersion` is the last acknowledged What's New release and maps to local `LastAcknowledgedReleaseVersion` without being advanced during migration.

Only actual local legacy data establishes an existing local installation. A profile-only import can supply preferences without suppressing first-run welcome on a new machine. Existing local data sets `WelcomeCompleted`; an unknown old release remains unknown. The welcome screen stays pending until shown and dismissed.

No legacy data may be deleted at cutover. Preference reset/import/roaming must not reset local onboarding or rating state.

The [full property inventory](MIGRATION-INVENTORY.md) records all 69 model properties and 60 profile properties. The cached documentation for Community.VisualStudio.Toolkit 17.0.545 confirms that `OptionModelPropertyWrapper.Load` leaves a property unchanged when its stored key is missing; this is why the constructor initializers, rather than UI default attributes, are the baseline.

## Implemented slices

- Immutable target contracts.
- Exhaustive legacy property inventory (including scope, page, default, and aliases).
- Pure historical normalization and migration, with source/conflict retention.
- Host-independent tests, including source-coverage checks against both actual legacy classes.
- Strict versioned JSON for portable settings, machine settings, application state, raw legacy backups, and commit metadata.
- Presence-aware toolkit registry and native Visual Studio shared-settings capture, with separate decoders.
- Migration persistence with an exclusive lease, readback verification, content hashes, and a final atomic commit marker.
- Canonical service, document-level optimistic conflicts, atomic update operations, and ordered post-commit notifications.
- Ordinary saves with immutable generations, retained previous commit markers, atomic head replacement, and explicit uncertain-outcome recovery.
- Enable-before-save/disable-after-save bootstrap projection, with reported repair status.
- Per-instance Visual Studio settings, portable JSON and XML transfer, legacy XML import and change notifications from the active commit marker.
- Shared options session with one immutable preference draft, aggregate validation, content-based dirty tracking, one atomic Apply, and discard on Cancel.
- One dialog coordinator for Editor bars, Appearance, File types and Settings. Settings groups General, External tools and Advanced. Validation errors route to their owning section.
- Visual Studio-themed WPF shell with accessible internal navigation, exact section-content registration, binding commit on navigation, aggregate validation, busy state, and worker-to-UI invalidation marshalling.
- One `EditorBarOptionsControl` composition root that owns the shell and all six live section instances, with transactional attach/detach and one pending-edit commit boundary for the standalone dialog.
- General editor for global enable and five document-eligibility switches, backed directly by `Portable.General`; profile, machine, and application-state fields are excluded.
- Layouts have stable profile IDs. Creating a layout uses current defaults. Duplicating copies the selected layout. The built-in layout, fallback and layouts referenced by rules are protected from deletion.
- New layouts inherit Appearance from the default layout. Override Breadcrumbs (style, icons and separator), Row background or Breadcrumb colors (both palettes) independently. Each breadcrumb segment can override the style. Adjacent breadcrumb segments share a style while linked.
- File types checks ordered File name and Content type rules. File name rules can mix extensions, exact names and patterns. The permanent All other files entry selects the fallback layout.
- External tools offers external-editor browsing, shared terminal presets, read-only built-in commands and a custom command.
- Advanced editor with device-specific sync and diagnostics checkboxes. Portable import and export use the shared draft and exclude application state. Apply saves the draft and Cancel discards pending changes.
- Editor bars supports stacked rows at four locations, independent row sizes, drag and drop from the Toolbox, collapsible categories, Ctrl-drag copying within and across rows and per-item Properties. Empty rows stay hidden. At least one populated row retains a trailing Editor Bar options entry point.
- Portable schema v14 with upgrades from versions 1 through 13. The chain adds catalog-derived overflow behavior, moves active profile-global element behavior into each instance, moves profile-global density to each physical row while removing redundant row enablement, and merges enabled leading/trailing entries into one ordered sequence separated by a deterministic collision-safe Flexible space. Version 6 wraps each former row in an array and assigns a stable ID. Version 7 adds an empty row to the right of the horizontal scrollbar. Version 8 adds breadcrumb styles and a separator. Version 9 introduced layout-wide appearance inheritance. Version 10 tracks inheritance separately for each Appearance section. Version 11 adds custom top row fills and edges. Version 12 adds breadcrumb icon presets and individual icon choices. Version 13 moves the row style to its breadcrumb segments. Version 14 moves the filtered results view to Location and gives each segment an independent filter box setting. Disabled prior-schema entries are omitted, and a missing required Options entry point is restored. Hybrid, malformed, and unknown future documents remain rejected.
- Fresh-install defaults are independent of legacy migration defaults. Reset rows replaces only the selected layout's rows.
- Options lifecycle, cross-instance conflicts, interrupted/uncertain Apply, cancellation, busy-operation guards, and validation-path tests.
- Interruption/retry, corruption, stale drafts, concurrent updates, shared SDK interface capture, real-file tests, and .NET Framework checks against the built VSIX assembly.

See [persistence and recovery](PERSISTENCE.md) for the wire format, disk layout, safety boundaries, and host integration requirements.

See [configuration service and host integration](SERVICE.md) for the edit contract, notifications, bootstrap ordering and SDK findings.

See [shared options editing](OPTIONS.md) for draft ownership, validation, Apply/Cancel semantics, and the page-coordinator contract.

## Runtime and remaining checks

Each editor view shares a workspace and structure provider across all populated margins. A rename, content type change or preference update resolves the profile again. When a row gets narrower, its overflow menu retains the original item order. Widening the row brings items back.

Each configured row stays on one line. Adjacent Location and Code structure elements form one trail in layout order. A spacer or another visible element between them keeps them separate. Each trail keeps its last crumb, preserves the first when possible, and fills the remaining space from the end. Select the inline ellipsis to reach the hidden crumbs in their original order. When even the shortest trail cannot fit, the pair moves into More together using the stronger of its two visibility priorities.

Each shortened trail uses the available width up to the next element. A squeezed Flexible space becomes a narrow divider between visible items. Method and constructor parameter lists shorten down to `Name(...)` before any other crumb is shortened or hidden. Parameterless methods keep their empty parentheses. Hover over a shortened label or scroll sideways to read the full text.

The inline ellipsis and the row's More button open the same searchable member list. The ellipsis shows hidden breadcrumbs in path order. More shows overflowed commands, file labels and breadcrumbs in layout order. Type to filter, use Up and Down to select an entry, and press Enter to invoke it. Right opens the folder tree or member list for a breadcrumb. Right-click a breadcrumb to access its context commands. Colored breadcrumbs keep their configured colors with a tinted fill, outline and stripe on selection.

The thin scrollbar along the top edge becomes more visible on hover. Drag it or use the mouse wheel over the trail to inspect the full path while the action buttons stay in place. Wheel up moves toward the root and wheel down moves toward the end. Shift+wheel and horizontal scrolling also work. Returning to the current crumb or changing the breadcrumb path restores the compact view.

The row menu targets the layout and physical row that opened it. Density stays with that row. Position moves the ordered contents to an empty destination only, checked again under the write lock. Even a single Flexible space counts as occupied. Editor bars also offers an explicit swap.

Before release, verify migration from actual installations, file import/export, recovery, simultaneous Visual Studio processes, keyboard and accessibility behavior and any online roaming support. Keep the legacy declarations until that work is complete.

## Validation

Run the isolated tests from the extension directory:

```powershell
dotnet test .\Tests\JPSoftworks.EditorBar.Configuration.Tests\JPSoftworks.EditorBar.Configuration.Tests.csproj
```

The test project links the same configuration sources compiled into the VSIX and uses the actual legacy source declarations for coverage. It also tests shared-settings capture against the actual SDK interface with a read-only fake. It does not load a Visual Studio hive. Other host adapters are compiled by the main project.

From a Visual Studio Developer PowerShell, rebuild the Release package without deploying. Run the .NET Framework checks in Windows PowerShell 5.1. `-VerifyPackage` checks the version in the VSIX manifest and compares the packaged DLL with the assembly under test.

```powershell
msbuild .\JPSoftworks.EditorBar.csproj /restore /t:Rebuild /p:Configuration=Release /p:Platform=AnyCPU /p:DeployExtension=false /p:CreateVsixContainer=true
& "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -File .\Tests\JPSoftworks.EditorBar.Configuration.Tests\Verify-NetFrameworkSerialization.ps1 -AssemblyPath .\bin\Release\EditorBar.dll -VerifyPackage
```

The smoke script checks configuration codecs, legacy decoding, defaults, validation, the shared draft, atomic saves and recovery in a temporary directory. It exercises resize and overflow, color themes, and all six WPF sections without loading a Visual Studio profile. Omit `-VerifyPackage` for an assembly-only build.

The repository's `Set-WhatsNewSeenVersion.ps1` and `Clear-WhatsNewSeen.ps1` scripts target the legacy store. Use them only before migration. Version 5 tracks acknowledgments in application state.

In an experimental instance, upgrade from a previous version. Choose **Open Settings** on the last page of **What's New**, close Settings and restart. Verify that the upgrade does not repeat and that preferences are unchanged. Reopen **View > Editor Bar > What's New**, advance to **Done** and check that Visual Studio remains usable.
