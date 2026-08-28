# Persistence and migration recovery

This infrastructure is deliberately not connected to package startup. It supports migration and ordinary edits through `ConfigurationService`, without activating a second writer alongside the existing runtime bridge.

## Legacy capture

`LegacySettingsReader` enumerates actually persisted property names through separate `ILegacySettingsStore` adapters for local and profile data. A missing collection produces an empty snapshot; access errors, unsupported value types, or read failures propagate. It never constructs an options model, supplies defaults, or invokes a legacy save/upgrade method.

`VisualStudioLegacySettingsStore` adapts the read-only registry `SettingsStore` for the frozen local collection `JPSoftworks.EditorBar.Options.GeneralPage`.

The current SDK's `DialogPage` uses **`ISettingsManager`**, not the historical `SettingsRegistryPath`, for this automation class. `VisualStudioSharedSettingsStore` captures the actual page's `SharedSettingsStorePath` using `NamesStartingWith(path + ".")` and `TryGetValue<object>`. Only successfully read, enumerated values count as present. A read error or a key disappearing during capture stops migration instead of substituting a default. [ISettingsManager documentation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.settings.isettingsmanager?view=visualstudiosdk-2022).

This was verified against the resolved `Microsoft.VisualStudio.Shell.15.0` 17.14.40264 assembly: `SaveSetting`, `LoadSettingFromStorage`, `GetSharedSettingsStorePath`, and `ConvertPropertyValueToPersistableType`. `TrySaveToRegistry` requires a property-level `RegistrySettingPathAttribute`, which the legacy automation class does not have. `SettingsRegistryPath` already includes `DialogPage\`; it must not be prefixed again or substituted for the shared-store path. Historical registry data is left untouched, not activated as another fallback authority.

The backup retains original key spelling and host-exposed value kinds/values for known and unknown properties in both sources. Registry kinds are Int32, Int64, string, binary, and multi-string. Backup schema 2 also supports native Boolean, Color, and Null from the shared API. Known option enums retain their integer value, with their declared type fixed by the catalog; arbitrary CLR type names or object deserialization are not part of the backup format. Unsupported objects stop capture rather than being dropped.

Signed integer representations retain all bits, including values exposed through unsigned APIs; Int64 is encoded as an invariant string in JSON to avoid recovery tools rounding it through floating point. Binary and multi-string inputs are copied into immutable arrays. Native colors use the same lossless color codec as new preferences. The shared adapter captures API-materialized values, not the SDK's private serialized backing bytes. [SettingsType documentation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.settings.settingstype?view=visualstudiosdk-2022).

Decoding is separate from capture:

- Toolkit local values use the cached 17.0.545 `OptionModelPropertyWrapper` storage contract: booleans/enums/integers/ARGB colors in Int32, strings in string storage. Nonzero booleans match the SDK's behavior.
- Historical string profile values use the declared property's invariant `TypeConverter`. Current native shared values are decoded according to that declared type. The SDK preserves native property values unless a property-level custom converter applies; these automation properties have none. [DialogPage persistence documentation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.shell.dialogpage.savesettingstostorage?view=visualstudiosdk-2022).
- Known keys are canonicalized case-insensitively for migration; raw backup names are not rewritten.
- A bad known value is an error, not a missing property. Converter/JSON exception text is not retained when it could expose private values.

The toolkit's historical ARGB storage already discarded named/empty color identity and converted null strings to empty strings. Migration preserves what is actually stored; it cannot reconstruct information already discarded by the old format. Profile color strings can still retain named/system/empty identity.

## New document format

Portable, machine, and application-state documents each have their own `schemaVersion`. The current schemas are all 1; they are unrelated to a VSIX release. The commit marker schema is still 1. Backup schema 2 adds native shared value kinds, while schema-1 backups remain readable and are never rewritten. A compatible backup-encoding version change alone is not source drift.

The codec uses the already-resolved Newtonsoft.Json 13.0.3 version as an explicit dependency. It uses its own serializer settings, never another extension's process-global defaults. It does not deserialize CLR type names.

Documents are complete snapshots, not patches: all fields must be present, null strings are preserved, and scalar JSON types must match. Missing fields, null structural objects, invalid enums/references/identities, duplicate property names, unsupported schemas, and unknown JSON fields fail closed. This first version does not merge unknown new-format fields and write them back: it refuses the document so it cannot silently discard them. Unknown raw legacy keys and unavailable layout element IDs are retained.

Colors have an explicit kind: `empty`, `known` (including system colors, identified by name), `named`, or `argb`. This keeps `Color.Empty`, transparent ARGB, named colors, and system colors distinct.

Only `portable.json` is eligible for `PortableConfigurationTransfer`. Machine paths, application state, backups, revision IDs, and migration provenance must never be exported or roamed as preferences.

## Commit boundary

The host factory derives an installation-local directory from the actual package's `UserLocalDataPath`. Package startup does not call the factory or open a real user directory yet.

```text
<local configuration directory>/
  migration.lock
  legacy-backup.json
  current.json
  history/<previous generation GUID>.json
  generations/<opaque GUID>/
    portable.json
    machine.json
    state.json
```

`ConfigurationMigrationCoordinator.MigrateIfNeededAsync` holds an exclusive file lease through the entire operation. The synchronous overload is for pure synchronous callers:

1. If a commit marker exists, validate and load exactly that generation. Do not capture legacy settings or write anything.
2. Otherwise, refuse remigration if commit history exists but the head is missing. Retain the first source backup before decoding; a retry reuses it, including when the earlier attempt failed validation.
3. Decode, normalize, and project the backup through the pure migrator.
4. Write the three documents into a new immutable generation and verify their contents by reading them back.
5. Validate the exact on-disk documents and backup. Construct provenance containing the legacy schema, conflicting/unknown key names, and SHA-256 hashes.
6. Read the live legacy sources again and compare raw values with the backup. If they changed during this attempt or after a previous failed attempt, stop without committing or replacing the backup. Property ordering is not a change.
7. Publish `current.json` last. This is the commit point. Read back and verify the completed result.

Migration writes each file to a same-directory, uniquely named temporary file, flushes with `Flush(true)`, and publishes using a create-only rename. It does not replace an existing backup, generation file, or marker. Only a temporary file owned by that write may be cleaned up. The exclusive handle prevents competing migration/save operations; process termination releases it without stale-lock deletion. The original `migration.lock` filename remains the shared lock for both workflows.

## Ordinary saves

`ConfigurationRepository` uses the same codec, hashes, backup, lease, and generation structure:

1. Load and validate the current committed generation under the lease. Never remigrate during an ordinary read or save.
2. The service validates/merges the edit against its baseline and the latest documents. Unedited scopes retain the latest values; conflicting edits to the same document are rejected.
3. Serialize and verify all three documents in a new immutable generation. Equal contents are a no-op.
4. Revalidate the staged generation and check cancellation before the commit boundary.
5. Compare the expected marker, archive it create-only as `history/<old generation>.json`, and verify the archive. An identical archive from an interrupted attempt is reusable; a different one is an error.
6. Flush a temporary marker, then atomically replace only `current.json` with `File.Replace`.
7. Read the actual marker. If the new marker is present, the save succeeded even if the write reported an error afterward. If the old marker is present, failure is known and the old snapshot remains authoritative. An unreadable or unexpected marker yields `ConfigurationCommitUncertainException`; the service blocks reads/saves until a validated refresh.

Cancellation is not reported after a successful commit. Old backups, documents, and head history remain available; no automatic rollback, reset, history cleanup, or generation garbage collection is implemented. The UI must not reinterpret a save error as permission to discard user settings.

The source recheck is a drift guard, not a transaction over the old stores. The host must keep legacy writers quiescent through cutover and coordinate instances using the same settings scope; old writers do not participate in the new file lease.

Incomplete generations and orphaned temporary files are not active. A retry may leave an old incomplete generation in place and create a new one. This slice deliberately does not garbage-collect recovery artifacts. An exception after the commit marker is published is safe to retry: the next attempt loads the committed generation without re-projecting legacy data.

An unreadable/corrupt backup or committed document, a missing committed file, a hash mismatch, or a future schema is an error requiring recovery, never a fresh-install signal or permission to reset settings. Source data is retained. A missing first-ever marker with no archived history is indistinguishable from an interrupted initial migration; a missing marker after an ordinary save is detected by history. This is process-interruption recovery; physical power-loss behavior and real host lifecycle tests remain part of cutover validation.

## Next integration gate

- Invoke the host factory before the legacy startup code can save or upgrade either source, with all legacy writers quiescent. Use its actual per-instance directory and shared-profile backend.
- Switch all readers/writers to the service together, including the second `UpgradeAsync` call in `EditorBarViewModel`, commands, options, rating, and What's New.
- Define the failed-migration UI/recovery path, including an explicit way to reconcile a retained backup with newer legacy edits. The coordinator currently refuses this source drift instead of choosing a value or activating stale preferences.
- Handle bootstrap repair failures explicitly before completing cutover; `RefreshAsync` retries the projection.
- Register the portable XML adapter, retain old-format import compatibility, and verify actual roaming support instead of assuming `ProvideProfile` enables it.
- Test real Visual Studio first install, upgrade, restart, import/export, failure recovery, and multiple instances before removing the #159 bridge.

The test suite covers pure migration, all legacy property mappings, native shared capture through the actual SDK interface, codec identity/preservation, strict rejection, stale/concurrent edits, interrupted and uncertain saves, retry behavior, real-file replacement/history/locking, and safe paths. The .NET Framework script tests the built VSIX codec and ordinary file-save path without loading a Visual Studio hive.
