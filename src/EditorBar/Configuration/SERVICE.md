# Configuration service and host cutover

The package starts `ConfigurationHost` before registering commands. The host publishes the committed snapshot to editor views and coordinates settings updates. The previous `GeneralOptionsModel.Saved` bridge is disconnected.

## Read and edit contract

`InitializeAsync` performs/retries migration, loads the committed head, and repairs the bootstrap projection. `Current` is a synchronous immutable `ConfigurationSnapshot` containing an opaque local revision and all three documents. It throws before initialization or when storage must be refreshed after corruption/an uncertain commit.

`OptionsEditingSession` now owns one baseline and preference draft shared by all future options pages:

```csharp
var session = new OptionsEditingSession(service, reportFailure);
session.UpdateDraft(draft => draft with { Machine = draft.Machine with { DebugMode = true } });
await session.ApplyAsync(cancellationToken);
```

The session sends one `ConfigurationEdit`, omitting unchanged documents and always omitting application state. It retains the draft on failed/conflicting Apply and only advances its baseline after success. See [shared options editing](OPTIONS.md) for validation, refresh/discard, and UI lifecycle requirements.

An edit proposes complete documents. Null means an untouched document, not a profile inheritance patch. At save time, the service rereads the current head under the cross-instance lease:

- Unedited documents use the latest stored value.
- A proposed document identical to the baseline was not actually edited, so it does not revert external changes.
- A proposed document already equal to the latest value is a no-op.
- If baseline, latest, and proposal differ, `ConfigurationConflictException.Scope` identifies the document that must be reloaded/reconciled. Nothing is partially applied.

Comparison uses the validated canonical codec, not record/reference equality. Independent machine and application-state changes therefore survive applying an older portable draft, while conflicting changes inside one portable document are not silently merged.

Commands use `UpdatePortableAsync`, `UpdateMachineAsync`, or `UpdateApplicationStateAsync`. Their synchronous mutator runs against the latest committed document under the same transaction. Mutators must be quick, pure, and non-reentrant; they must not call the service or host APIs. This keeps rating increments and other read-modify-write operations atomic.

Import uses `PortableConfigurationTransfer.ImportAsync(payload, baseline)`. It validates the complete portable document and follows the same conflict/save path. Export contains only portable preferences, never local executable paths, lifecycle state, backups, or local revision IDs.

## Publication and errors

The service serializes in-process operations and performs file IO on a worker thread. The file lease coordinates instances using the same directory; a busy lease fails rather than spinning or deleting lock files. A caller can retry.

`Changed` is queued after a confirmed commit or successful refresh and delivered in publication order after that operation releases its locks. It includes both previous and current immutable snapshots. A no-op produces no notification. Handlers may call the service reentrantly and must marshal any UI work themselves. Another operation may already have advanced `Current`; use the event's snapshot when processing that event.

Subscriber and diagnostic-sink exceptions cannot turn a durable save into a reported failure or suppress other subscribers. Notification delivery may finish after a concurrent/reentrant operation's task completes; it is not an options-Apply transaction boundary.

Known pre-commit failures preserve the previous head. An uncertain outcome sets `RequiresRefresh` and blocks `Current`/new saves until `RefreshAsync` validates storage. Refresh does not remigrate or reset configuration. No filesystem watcher is connected yet; refresh on external-change notifications belongs to host activation.

## Bootstrap ordering

The early autoload query still uses `JPSoftworks.EditorBar.Options.GeneralPage\Enabled`. `VisualStudioConfigurationBootstrap` maintains that scalar. On a fresh profile, the first margin requests the package service when the key is absent. It sets/verifies it through the actual VS `WritableSettingsStore` on the UI thread.

Ordinary saves ensure a true projection before committing enabled preferences. Disabling projects false only after the configuration commit. The same file lease remains held through projection, so another instance's newer enable cannot be overwritten by a stale disable. A known failed enable save attempts to restore the prior projection. An uncertain save never blindly restores false.

Post-commit projection failures are diagnostic/repair failures, not failed preference saves: the committed snapshot is published, `BootstrapRepairRequired` is set, and `RefreshAsync` retries. Initialization also reports this status if its projection repair fails. The host warns through the status bar and retries when the user opens Editor Bar Options.

## Visual Studio boundary

`VisualStudioConfigurationFactory.CreateAsync` obtains the actual package services and creates an uninitialized service. It does not register the service, load or save an options model, or migrate settings:

- Local files: `Path.Combine(package.UserLocalDataPath, "JPSoftworks.EditorBar", "Configuration")`, respecting the active VS instance/root.
- Local legacy source: read-only `SettingsScope.UserSettings`, frozen toolkit collection.
- Profile legacy source: `SVsSettingsPersistenceManager` / `ISettingsManager`, using the existing page's actual `SharedSettingsStorePath`.
- Capture: marshal legacy registry access to the UI thread, finish already pending page work, enumerate only persisted values, and repeat the real capture before migration commit.
- XML adapter: `VisualStudioPortableSettings` reads/writes one `PortableConfiguration` string through `IVsSettingsReader`/`IVsSettingsWriter`, checks HRESULTs, and uses the same portable transfer path.

The SDK service marker is in `Microsoft.Internal.VisualStudio.Shell.Interop`; no guessed registry hive or settings path is used. The exact current SDK storage behavior and backup compatibility are documented in [persistence](PERSISTENCE.md).

The registered page retains its category and GUID. Its XML adapter exports the portable document. Older files use per-property invariant strings and the migration catalog, excluding machine and application state. The settings file format alone does not establish online roaming support.

## Host refresh and validation

The host watches the active configuration directory for changes to `current.json`, coalesces events and asks the service to load a validated snapshot. Only portable and machine changes trigger editor refresh. Opening the standalone settings window refreshes from disk even if the watcher could not start. An open draft retains its original conflict baseline.

Use an experimental Visual Studio root suffix to verify the startup query, migration, Apply and Cancel, restart, old and new settings files, concurrent processes and recovery. Keep the old source stores as recovery data. Test online roaming separately.
