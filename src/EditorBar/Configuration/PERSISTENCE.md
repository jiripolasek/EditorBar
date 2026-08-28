# Persistence and migration recovery

This slice is deliberately not connected to package startup. It supplies the persistence boundary that the future configuration service can use at cutover. It does not replace the existing runtime bridge or implement ordinary user edits yet.

## Legacy capture

`LegacySettingsReader` enumerates actually persisted property names in two collections through `ILegacySettingsStore`. A missing collection produces an empty snapshot; access errors, unsupported storage types, or read failures propagate. It never constructs an options model, supplies defaults, or invokes a legacy save/upgrade method.

`VisualStudioLegacySettingsStore` adapts a host-supplied read-only `SettingsStore`. The local collection is the frozen `JPSoftworks.EditorBar.Options.GeneralPage` path. The host must supply the actual profile page's `SettingsRegistryPath`; neither a UI category name nor a guessed registry hive is acceptable. The SDK defines that path separately from the page label. [SettingsRegistryPath documentation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.shell.dialogpage.settingsregistrypath?view=visualstudiosdk-2022).

The backup retains original key spelling, raw storage types, and values for known and unknown properties in both collections. The supported raw kinds are Int32, Int64, string, binary, and multi-string. Signed integer representations retain all bits, including values originally stored through unsigned APIs; Int64 is encoded as an invariant string in JSON to avoid recovery tools rounding it through floating point. Binary and multi-string inputs are copied into immutable arrays. The raw kinds follow the SDK's storage model. [SettingsType documentation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.settings.settingstype?view=visualstudiosdk-2022).

Decoding is separate from capture:

- Toolkit local values use the cached 17.0.545 `OptionModelPropertyWrapper` storage contract: booleans/enums/integers/ARGB colors in Int32, strings in string storage. Nonzero booleans match the SDK's behavior.
- Profile values use the actual property type's invariant `TypeConverter`, matching `DialogPage` string persistence. These legacy automation properties do not specify custom converters. [DialogPage persistence documentation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.shell.dialogpage.savesettingstostorage?view=visualstudiosdk-2022).
- Known keys are canonicalized case-insensitively for migration; raw backup names are not rewritten.
- A bad known value is an error, not a missing property. Converter/JSON exception text is not retained when it could expose private values.

The toolkit's historical ARGB storage already discarded named/empty color identity and converted null strings to empty strings. Migration preserves what is actually stored; it cannot reconstruct information already discarded by the old format. Profile color strings can still retain named/system/empty identity.

## New document format

Portable, machine, and application-state documents each have their own `schemaVersion`. The current schemas are all 1; they are unrelated to a VSIX release. The backup and commit marker have independent format versions.

The codec uses the already-resolved Newtonsoft.Json 13.0.3 version as an explicit dependency. It uses its own serializer settings, never another extension's process-global defaults. It does not deserialize CLR type names.

Documents are complete snapshots, not patches: all fields must be present, null strings are preserved, and scalar JSON types must match. Missing fields, null structural objects, invalid enums/references/identities, duplicate property names, unsupported schemas, and unknown JSON fields fail closed. This first version does not merge unknown new-format fields and write them back: it refuses the document so it cannot silently discard them. Unknown raw legacy keys and unavailable layout element IDs are retained.

Colors have an explicit kind: `empty`, `known` (including system colors, identified by name), `named`, or `argb`. This keeps `Color.Empty`, transparent ARGB, named colors, and system colors distinct.

Only `portable.json` is eligible for a future portable adapter. Machine paths, application state, backups, and migration provenance must never be exported or roamed as preferences.

## Commit boundary

The host supplies an absolute, installation-local directory. No real user directory is selected or opened by package startup in this slice.

```text
<local configuration directory>/
  migration.lock
  legacy-backup.json
  current.json
  generations/<opaque GUID>/
    portable.json
    machine.json
    state.json
```

`ConfigurationMigrationCoordinator.MigrateIfNeeded` holds an exclusive file lease through the entire operation:

1. If a commit marker exists, validate and load exactly that generation. Do not capture legacy settings or write anything.
2. Otherwise, retain the first raw backup before decoding. A retry reuses this backup, including when the earlier attempt failed validation.
3. Decode, normalize, and project the backup through the pure migrator.
4. Write the three documents into a new immutable generation and verify their contents by reading them back.
5. Validate the exact on-disk documents and backup. Construct provenance containing the legacy schema, conflicting/unknown key names, and SHA-256 hashes.
6. Read the live legacy sources again and compare raw values with the backup. If they changed during this attempt or after a previous failed attempt, stop without committing or replacing the backup. Property ordering is not a change.
7. Publish `current.json` last. This is the commit point. Read back and verify the completed result.

Every file is written to a same-directory, uniquely named temporary file, flushed with `Flush(true)`, and published using a create-only rename. No existing backup, generation file, or commit marker is replaced. Only a temporary file owned by that write may be cleaned up. The exclusive handle prevents competing migration coordinators from publishing concurrently; process termination releases the handle without stale-lock deletion.

The source recheck is a drift guard, not a transaction over the old stores. The host must keep legacy writers quiescent through cutover and coordinate instances using the same settings scope; old writers do not participate in the new file lease.

Incomplete generations and orphaned temporary files are not active. A retry may leave an old incomplete generation in place and create a new one. This slice deliberately does not garbage-collect recovery artifacts. An exception after the commit marker is published is safe to retry: the next attempt loads the committed generation without re-projecting legacy data.

An unreadable/corrupt backup or committed document, a missing committed file, a hash mismatch, or a future schema is an error requiring recovery, never a fresh-install signal or permission to reset settings. The new documents and original legacy stores remain untouched. This is process-interruption recovery; physical power-loss behavior and real host lifecycle tests remain part of cutover validation.

## Next integration gate

- Resolve the actual per-instance local directory and profile collection from Visual Studio, and capture before the legacy startup code can save or upgrade either source.
- Add the canonical service, immutable snapshot publication, and an ordinary save transaction API. The create-only migration store is not the ordinary settings writer.
- Define the failed-migration UI/recovery path, including an explicit way to reconcile a retained backup with newer legacy edits. The coordinator currently refuses this source drift instead of choosing a value or activating stale preferences.
- Keep the bootstrap `Enabled` query working before package load, with one owner for the projection.
- Wire portable Import/Export and verify actual roaming support instead of assuming `ProvideProfile` enables it.
- Test real Visual Studio first install, upgrade, restart, import/export, failure recovery, and multiple instances before removing the #159 bridge.

The test suite covers pure migration, all legacy property mappings, codec identity/preservation, strict rejection, write interruptions, retry behavior, real-file create-only semantics, locking, and safe path handling. The separate .NET Framework script runs against the built VSIX assembly without loading a Visual Studio hive.
