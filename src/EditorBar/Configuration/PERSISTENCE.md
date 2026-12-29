# Persistence and migration recovery

Package startup initializes `ConfigurationService` before any preference or application-state writes. Startup and ordinary edits use the same local transaction protocol.

## Legacy capture

`LegacySettingsReader` enumerates actually persisted property names through separate `ILegacySettingsStore` adapters for local and profile data. A missing collection produces an empty snapshot; access errors, unsupported value types, or read failures propagate. It never constructs an options model, supplies defaults, or invokes a legacy save/upgrade method.

`LegacySettingsKeys` keeps the historical local collection `JPSoftworks.EditorBar.Options.GeneralPage` and shared profile `JPSoftworks.EditorBar.Options.GeneralOptionPageSettings` independent of the current UI types. The autoload query and the bootstrap writer use the same local `Enabled` key. Only migration resolves the legacy Options page and shared store.

The current SDK's `DialogPage` uses **`ISettingsManager`**, not the historical `SettingsRegistryPath`, for this automation class. `VisualStudioSharedSettingsStore` captures the previous automation type's full name, which was the legacy page's `SharedSettingsStorePath`, using `NamesStartingWith(path + ".")` and `TryGetValue<object>`. Only successfully read, enumerated values count as present. A read error or a key disappearing during capture stops migration instead of substituting a default. [ISettingsManager documentation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.settings.isettingsmanager?view=visualstudiosdk-2022).

This was verified against the resolved `Microsoft.VisualStudio.Shell.15.0` 17.14.40264 assembly: `SaveSetting`, `LoadSettingFromStorage`, `GetSharedSettingsStorePath`, and `ConvertPropertyValueToPersistableType`. `TrySaveToRegistry` requires a property-level `RegistrySettingPathAttribute`, which the legacy automation class does not have. `SettingsRegistryPath` already includes `DialogPage\`; it must not be prefixed again or substituted for the shared-store path. Historical registry data is left untouched, not activated as another fallback authority.

The backup retains original key spelling and host-exposed value kinds/values for known and unknown properties in both sources. Its only current schema supports registry Int32, Int64, string, binary, and multi-string values plus native Boolean, Color, and Null values from the shared API. Known option enums retain their integer value, with their declared type fixed by the catalog; arbitrary CLR type names or object deserialization are not part of the backup format. Unsupported objects stop capture rather than being dropped.

Signed integer representations retain all bits, including values exposed through unsigned APIs; Int64 is encoded as an invariant string in JSON to avoid recovery tools rounding it through floating point. Binary and multi-string inputs are copied into immutable arrays. Native colors use the same lossless color codec as new preferences. The shared adapter captures API-materialized values, not the SDK's private serialized backing bytes. [SettingsType documentation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.settings.settingstype?view=visualstudiosdk-2022).

Decoding is separate from capture:

- Toolkit local values use the cached 17.0.545 `OptionModelPropertyWrapper` storage contract: booleans/enums/integers/ARGB colors in Int32, strings in string storage. Nonzero booleans match the SDK's behavior.
- Historical string profile values use the declared property's invariant `TypeConverter`. Current native shared values are decoded according to that declared type. The SDK preserves native property values unless a property-level custom converter applies; these automation properties have none. [DialogPage persistence documentation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.shell.dialogpage.savesettingstostorage?view=visualstudiosdk-2022).
- Known keys are canonicalized case-insensitively for migration; raw backup names are not rewritten.
- Local file actions in schemas prior to 4 use the original order. Values 3, 4 and 5 mean copy relative path, copy absolute path and open in the default editor. The first release had no version key. If that key is missing, a known 4.x release keeps the newer order. Shared values apply after this translation. The raw backup retains the original integers.
- Each enum string must name one declared member. Comma-separated combinations are rejected before conversion.
- A bad known value is an error, not a missing property. Converter/JSON exception text is not retained when it could expose private values.

The toolkit stored local colors as ARGB integers and converted null strings to empty strings. Migration compares colors by their full ARGB value, including alpha, when checking for conflicts between the two legacy stores. For example, `WhiteSmoke` and its equivalent ARGB integer agree. The profile value wins and retains any named, system, or empty color identity. The backup keeps both original representations.

## New document format

Portable, machine, application-state, recovery-backup, and commit documents each have their own `schemaVersion`, unrelated to a VSIX release. Portable settings use schema 8. Machine schema 2 adds the device-specific `settingsSync` preference. Schema 1 machine documents load with `Automatic` and upgrade on the next save. Application state schema 2 stores collapsed Toolbox categories locally. Schema 1 loads with every category expanded. Backup and commit documents use schema 1.

A strict portable v1 reader first adds the explicit catalog-derived overflow policy to every layout element. The v2-to-v3 step then copies the former profile-global Location, File label, and member-list choices into typed settings on the corresponding historical element instances and removes those obsolete profile fields. The v3-to-v4 step copies the former profile-wide display density to each permanent row, removes the redundant surface-enable switch, and expresses a disabled surface by disabling its retained elements in the intermediate v4 shape. The v4-to-v5 step omits disabled entries and merges each row's retained leading and trailing arrays into one ordered `elements` array. When retained trailing entries exist, it inserts one non-overflowing Flexible space with a deterministic collision-safe instance ID between the arrays; trailing-only rows receive the spacer first. A spacer alone never creates runtime presence. If retained functionality has no trailing Editor Bar options element, migration restores that safety entry point. The v5-to-v6 step wraps each former row in an array under the same location key. It assigns stable row IDs `top`, `bottom`, and `bottom-control`, preserving existing density, element settings, instance IDs, and order. The v6-to-v7 step adds `bottomControlRight` with one empty row at Normal density. Its ID is `bottom-control-right` with a numeric suffix if that ID already exists. The four arrays each require at least one slot. A slot can be empty. Row IDs and element instance IDs must each be unique within the profile. Labels, commands and separators can repeat within a row. When agent integration is disabled, existing `agent-status` labels retain their settings and may still repeat. Flexible space, each breadcrumb type and other unavailable element types can appear once per row. Each separator has its own instance ID, empty settings and the `KeepVisible` policy.

Editor Bar 5.0 writes portable schema 6. The same upgrade to schema 7 also updates appearance and search settings.

- Preserve the top bar background in `appearance.row` and keep the theme edge visible. Use Chevrons, separator U+FE65 and `StyleDefault` icons. Each breadcrumb segment starts with `Inherit`.
- The default layout owns all appearance sections. Other layouts inherit Breadcrumbs. They inherit Row background when the style matches the default and Breadcrumb colors when both palettes match.
- Move the filtered results view from Code structure to Location on the same row and copy the filter box setting. A lone Code structure keeps its filter setting and its 5.0 search view in `standaloneSearchResultView`. A lone Location uses Tree and a hidden filter box, or the profile preferences for schema 1 and 2 imports.
- Initialize `gitBranch.rules` to an empty list. All layouts share these rules.

Solution rules stay in `.vs/EditorBar/<solution>.branches.json` and never sync. Both scopes store one `icon` per rule. Null inherits the next matching icon, an empty string hides it, and other values hold a shape or emoji.

The worktree picker keeps sorting, grouping and collapsed groups in `.vs/EditorBar/<solution>.worktrees.json` using its own schema 1.

The v7-to-v8 upgrade adds one empty Compact row to `statusBar` in each layout. Its ID is `status-bar` with a numeric suffix if that ID already exists. Placement defaults to `Right` and also supports `Left` and `Center`. Existing rows keep their settings and order.

The same upgrade adds **Show Editor Bar Outline** once per layout. It picks the first row with **Code structure**, falling back to the first row with a functional element. Layouts with no such row or an existing button stay unchanged. The button goes after Flexible space, or at the end before any trailing Options button. Legacy settings use the single populated bar. Removing the button in schema 8 keeps it removed.

Placement determines visibility from schema 5 onward. Settings belonging only to an omitted legacy element remain recoverable in the original migration source instead of making the element unexpectedly visible. The already-superseded `ShowPathRelativeToSolutionRoot` flag likewise remains only in that source rather than becoming a nonfunctional current option. Unavailable placed-element settings are retained as raw JSON objects for a future renderer/version. Hybrid prior-schema shapes, malformed documents, duplicate non-repeatable element types within a row, and unknown future versions are rejected rather than guessed. The next portable edit publishes the upgraded document atomically while retaining the previous generation. For schemas that supported sync, saving only machine settings or application state keeps the original portable bytes so the next startup can still recognize the last shared copy.

The codec uses the already-resolved Newtonsoft.Json 13.0.3 version as an explicit dependency. It uses its own serializer settings, never another extension's process-global defaults. It does not deserialize CLR type names.

Documents are complete snapshots. Required fields must be present, null strings are preserved, and scalar JSON types must match. Invalid references, ambiguous names, unknown fields and unsupported versions fail closed. Unknown legacy keys remain in the backup.

Schemas 7 and 8 permit an optional `extras` object at the root and on each layout (`profiles[i]`). Missing and empty objects are equivalent. Writers omit both. A nonempty object participates in the portable hash. Retain its property order, nested values and exact fractional digits through local saves, exports and sync. Interpret future features separately from the serialized settings so that both versions compute the same hash.

Use `extras` only for independent preferences an older reader can safely ignore. Never use it to override an existing setting, extend an enum, or target a row, toolbar item or rule. New toolbar item types already carry their own opaque settings. Changes to known item settings or existing choices require a new schema.

The root `extras` object stores the **Document structure** default in `structure.Outline`. A missing default means enabled. Keys with a language suffix such as `structure.Outline.Json` override that default across layouts. Selecting **Reset** beside an override removes the language key. SQL dialects share the `Sql` suffix. The layout's **Code structure** element controls breadcrumb visibility. Older readers preserve the keys without applying them.

Renaming a layout, changing its appearance or resetting its rows keeps its extras. A new or duplicated layout starts without extras. Deleting a layout removes its extras. Import replaces both scopes and Reset All clears them.

Colors have an explicit kind: `empty`, `known` (including system colors, identified by name), `named`, or `argb`. This keeps `Color.Empty`, transparent ARGB, named colors, and system colors distinct.

Only `portable.json` is eligible for `PortableConfigurationTransfer`. Machine paths, application state, backups, revision IDs, and migration provenance must never be exported or roamed as preferences.

## Commit boundary

At startup the host uses `JPSoftworks.EditorBar/Configuration` under the package's `UserLocalDataPath`. Each Visual Studio instance and experimental root suffix has its own directory.

```text
<local configuration directory>/
  migration.lock
  legacy-backup.json
  current.json
  history/<previous generation GUID>.json
  history/before-<current portable hash>.editorbar.json
  generations/<opaque GUID>/
    portable.json
    machine.json
    state.json
```

`ConfigurationMigrationCoordinator.MigrateIfNeededAsync` holds an exclusive file lease through the entire operation:

1. If a commit marker exists, validate and load exactly that generation. Do not capture legacy settings, require the recovery backup, or write anything.
2. Otherwise, refuse remigration if commit history exists but the head is missing. Capture the live legacy stores and create or atomically refresh the pending backup before decoding. A retry therefore uses newer stable legacy edits instead of freezing the first failed attempt forever.
3. Decode, normalize, and project the backup through the pure migrator.
4. Write the three documents into a new immutable generation and verify their contents by reading them back.
5. Validate the exact on-disk documents and backup. Construct provenance containing the legacy schema, conflicting/unknown key names, and SHA-256 hashes.
6. Read the live legacy sources again and compare raw values with the attempt's verified backup. If they changed during this attempt, stop without committing. Property ordering is not a change; the next retry starts from a fresh capture.
7. Publish `current.json` last. This is the commit point. Read back and verify the completed result.

Migration writes each file to a same-directory, uniquely named temporary file and flushes with `Flush(true)`. Generation files and the first marker use a create-only rename. A pending backup may be atomically replaced only while no current marker exists; after commit it is immutable recovery data. Only a temporary file owned by that write may be cleaned up. The exclusive handle prevents competing migration/save operations; process termination releases it without stale-lock deletion. The original `migration.lock` filename remains the shared lock for both workflows.

Readers allow another process to replace an open file while they finish reading the original. If a solution file briefly disappears while a writer holds its lock, readers retry before reporting an error. When Windows is still deleting the previous lock, writers retry creating it without deleting another writer's lock.

Only Windows sharing violations (32) and failures to remove the replaced file (1175) trigger replacement retries. After delays of 5, 15 and 40 ms, each retry checks that the destination still matches the original and reuses the flushed temporary file. The writer keeps its lease. Retries never repeat the global settings save or delete the destination.

When exporting over an existing file, the initial hash and every retry read allow other programs to keep the file open for writing and replacement. Reads retry brief sharing violations. A changed destination stops the retry.

## Ordinary saves

`ConfigurationRepository` uses the same codec, hashes, lease, and generation structure. Ordinary reads and saves do not depend on the legacy recovery backup:

1. Load and validate the current committed generation under the lease. Never remigrate during an ordinary read or save.
2. The service validates/merges the edit against its baseline and the latest documents. Unedited scopes retain the latest values; conflicting edits to the same document are rejected.
3. Write and verify all three documents in a new immutable generation. An unchanged portable document keeps its original bytes. If only the startup switch changes before a portable edit, update `general.enabled` in the original schema so the sync baseline survives a restart. Equal contents are a no-op.
4. Revalidate the staged generation and check cancellation before the commit boundary.
5. Compare the expected marker, archive it create-only as `history/<old generation>.json`, and verify the archive. An identical archive from an interrupted attempt is reusable; a different one is an error.
6. When the portable hash changes, save and verify the previous portable document in `history/before-<new portable hash>.editorbar.json`. Keying the copy by the new hash keeps the active recovery copy intact if the marker replacement fails.
7. Flush a temporary marker, then atomically replace only `current.json` with `File.Replace`.
8. Read the actual marker. If the new marker is present, the save succeeded even if the write reported an error afterward. If the old marker is present, failure is known and the old snapshot remains authoritative. An unreadable or unexpected marker yields `ConfigurationCommitUncertainException`. The service blocks reads and saves until a validated refresh.

To recover the previous layouts, read `portableHash` in `current.json` and import the corresponding `history/before-<portableHash>.editorbar.json` through Advanced in Editor Bar Settings. Review the draft before applying. This copy survives machine and application-state writes. A successful portable change rotates it. A failed or interrupted write can leave an unused copy under a different hash.

Cancellation is not reported after a successful commit. The store retains the current generation and one immediately previous confirmed head/generation. After a successful commit it removes older files whose names are valid generation GUIDs; unknown directories are preserved for forward compatibility. Retention cleanup is outside the commit boundary, so inability to delete obsolete files cannot turn a confirmed preference save into failure. There is no automatic rollback or reset. The UI must not reinterpret a save error as permission to discard user settings.

The source recheck is a drift guard, not a transaction over the old stores. The host must keep legacy writers quiescent through cutover and coordinate instances using the same settings scope; old writers do not participate in the new file lease.

Incomplete generations and orphaned temporary files are not active. A retry may temporarily leave an incomplete generation, but the next successful commit prunes obsolete GUID-named generations. An exception after the commit marker is published is safe to retry: the next attempt loads the committed generation without re-projecting legacy data.

Before migration commits, an unreadable/missing backup, source drift, or an invalid staged document is an error and no marker is published. After commit, a missing/corrupt backup degrades legacy recovery but does not invalidate the active configuration; committed document damage, missing committed files, hash mismatches, and future schemas still require recovery and never signal a fresh install. A missing first-ever marker with no archived history is indistinguishable from an interrupted initial migration; a missing marker after an ordinary save is detected by the retained previous head. This is process-interruption recovery; physical power-loss behavior and real host lifecycle tests remain part of cutover validation.

## Host verification

On migration failure the package reports the error and the Options page can retry. Bootstrap failures surface in the status bar. Verify restart, old and new imports, backup recovery, simultaneous Visual Studio instances and online roaming independently. Keep the legacy sources until host verification is complete.

The test suite covers pure migration, all legacy property mappings, native shared capture through the actual SDK interface, codec identity/preservation, strict rejection, stale/concurrent edits, interrupted and uncertain saves, retry behavior, real-file replacement/history/locking, and safe paths. The .NET Framework script tests the built VSIX codec and ordinary file-save path without loading a Visual Studio hive.
