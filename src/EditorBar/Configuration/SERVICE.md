# Configuration service and host cutover

The package starts `ConfigurationHost` before registering commands. The host publishes the committed snapshot to editor views and coordinates settings updates. The previous `GeneralOptionsModel.Saved` bridge is disconnected.

## Read and edit contract

`InitializeAsync` performs/retries migration, loads the committed head, and repairs the bootstrap projection. `Current` is a synchronous immutable `ConfigurationSnapshot` containing an opaque local revision and all three documents. It throws before initialization or when storage must be refreshed after corruption/an uncertain commit.

`OptionsEditingSession` owns one baseline and preference draft shared by all sections of Editor Bar Settings.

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

The service serializes operations with a single-slot semaphore tied to Visual Studio's joinable task context. A synchronous settings import can then let an earlier background save finish its UI-thread work. File IO runs on a worker thread. Across processes, lease acquisition retries Windows sharing and lock violations with cancellable backoff for up to 4.75 seconds. Other failures propagate immediately.

`Changed` is queued after a confirmed commit or successful refresh and delivered in publication order after that operation releases its locks. It includes both previous and current immutable snapshots. A no-op produces no notification. Handlers may call the service reentrantly and must marshal any UI work themselves. Another operation may already have advanced `Current`; use the event's snapshot when processing that event.

Member list and tree popups read filter visibility from the latest committed profile, row and element when they open. A filter-only change still publishes a snapshot. It leaves the current popup and its owning editor rows in place, including when another instance observes the change.

Subscriber and diagnostic-sink exceptions cannot turn a durable save into a reported failure or suppress other subscribers. Notification delivery may finish after a concurrent/reentrant operation's task completes; it is not an options-Apply transaction boundary.

Known pre-commit failures preserve the previous head. An uncertain outcome sets `RequiresRefresh` and blocks `Current`/new saves until `RefreshAsync` validates storage. Refresh does not remigrate or reset configuration. The host watches the commit marker and requests a refresh when another process writes a generation.

## Bootstrap ordering

The early autoload query still uses `JPSoftworks.EditorBar.Options.GeneralPage\Enabled`. `VisualStudioConfigurationBootstrap` maintains that scalar. On a fresh profile, the first margin requests the package service when the key is absent. It sets/verifies it through the actual VS `WritableSettingsStore` on the UI thread.

Ordinary saves ensure a true projection before committing enabled preferences. Disabling projects false only after the configuration commit. The same file lease remains held through projection, so another instance's newer enable cannot be overwritten by a stale disable. A known failed enable save attempts to restore the prior projection. An uncertain save never blindly restores false.

Post-commit projection failures are diagnostic/repair failures, not failed preference saves: the committed snapshot is published, `BootstrapRepairRequired` is set, and `RefreshAsync` retries. Initialization also reports this status if its projection repair fails. The host warns through the status bar and retries when the user opens Editor Bar Options.

## Visual Studio boundary

`VisualStudioConfigurationFactory.Create` sets up file storage and the startup projection. Only migration needs the legacy Options page. Once the service has a committed snapshot, `ConfigurationHost` connects to the Visual Studio settings manager for automatic sync. If the manager is unavailable, the host keeps local settings usable and retries when the user opens Editor Bar Settings.

- Local files: `Path.Combine(package.UserLocalDataPath, "JPSoftworks.EditorBar", "Configuration")`, respecting the active VS instance/root.
- Local legacy source: read-only `SettingsScope.UserSettings`, frozen toolkit collection.
- The shared profile uses `SVsSettingsPersistenceManager` / `ISettingsManager` with the original automation object path frozen in `LegacySettingsKeys`.
- Capture: marshal legacy registry access to the UI thread, finish already pending page work, enumerate only persisted values, and repeat the real capture before migration commit.
- XML adapter: `VisualStudioPortableSettings` reads/writes one `PortableConfiguration` string through `IVsSettingsReader`/`IVsSettingsWriter`, checks HRESULTs, and uses the same portable transfer path.

The SDK service marker is in `Microsoft.Internal.VisualStudio.Shell.Interop`; no guessed registry hive or settings path is used. The exact current SDK storage behavior and backup compatibility are documented in [persistence](PERSISTENCE.md).

The registered page retains its category and GUID. Its XML adapter exports the portable document. Visual Studio returns `E_FAIL` for the missing modern payload in a 4.5 export. The legacy fallback requires every portable field shared by 4.0 and 4.5. Only `MemberTreeSearchResultViewDefault`, introduced in 4.5, may be absent. A partial set cannot reset layouts to defaults. A present modern payload must parse successfully. Both paths preserve machine and application state.

## Settings sync

With [Visual Studio settings sync](https://learn.microsoft.com/en-us/visualstudio/ide/synchronized-settings-in-visual-studio) enabled, sign in with the same account on both devices. Use regular Visual Studio instances of the same major version for testing. The experimental instance can have sync disabled. Visual Studio controls account eligibility, offline storage, upload timing and delivery.

- Editor Bar registers `JPSoftworks.EditorBar.PortableConfiguration` with `RoamedNotShared` scope and disk storage. It writes the string with `isMachineLocal: false`. A successful write confirms only the local Visual Studio copy. The private `JPSoftworks.EditorBar.RoamingBaseline` records which preferences the device and Visual Studio last agreed on.
- At startup, when opening Settings and after local commits or Visual Studio notifications, `RoamingSettings` compares the latest saved preferences, the Visual Studio copy and the baseline. Explicitly disabling Visual Studio sync pauses both directions. The extension leaves the Visual Studio preference alone.
- The v5 upgrade and manual What's New tours offer **Sync my Editor Bar settings across devices** on their final page. Done and Open Settings save the choice for this device. Closing the window leaves the preference unchanged. A fresh installation keeps the shorter welcome tour.
- The checkbox starts checked in `Automatic` mode. Editor Bar accepts incoming preferences on a new installation and waits for a saved change before sharing existing customizations. An empty Visual Studio store can mean the first download is still pending.
- Confirming the checked box in What's New or re-enabling it under **Settings > Advanced** selects `Enabled`. Editor Bar can then share existing customizations if the first synced copy is missing. It never uploads untouched defaults just because sync was enabled.
- Clearing the checkbox selects `Disabled` on this device. Local edits and incoming sync updates stay separate. Advanced uses the same Apply and Cancel transaction as the other options. Neither choice changes Visual Studio's own sync preference.
- When the copies conflict, **Settings > Advanced** offers a choice of which one to keep. Export a copy first to keep both versions.
- The compact roaming document contains the portable settings except `general.enabled`, plus up to 32 previous content hashes. The hashes identify skipped changes and distinguish competing offline edits after the SDK accepts a local write. When the common history is too old to establish continuity, sync pauses for a choice. The payload is capped at 512 KiB to leave room for SDK serialization. Machine settings, application state, backups and local revision IDs stay on the device.
- An incoming document must pass the portable version, schema and content checks. An invalid document leaves the local settings and baseline intact. A valid update uses a normal `ConfigurationEdit` against the observed snapshot, preserving the local startup switch. Open drafts keep their original baseline. Only saved changes can travel.

### Sync across Editor Bar versions

A schema upgrade can change the serialized settings without changing a preference. Compare local edits against the upgraded copy and check incoming history against the hash produced by the original writer. The private baseline holds a single hash when those match, `localHash:sharedHash` when they differ, and `pending:localHash` while waiting for first contact. The shared history always records the previous writer's hash.

Editor Bar 5.1 writes schema 7 for local edits and manual exports. For automatic sync it first tries the 5.0 format (schema 6). It reads that candidate back, upgrades it, and compares the complete portable preferences with the original after normalizing the device's startup switch. Only an exact match and a layout supported by 5.0 qualify. This lets both versions edit shared settings such as layouts, colors and file rules.

Preferences such as custom breadcrumb styles, custom row backgrounds or repeated commands require schema 7. The 5.0 reader pauses when it receives that document. Its local edits stay on that device. Sync can resume after upgrading or receiving a compatible document again. Competing edits or a missing link in history require a choice under **Settings > Advanced**.

Starting with 5.1, the first upload that needs schema 7 shows a status bar reminder to update Editor Bar on other devices. A PC that receives a newer format shows an update hint in the status bar and keeps the explanation under **Settings > Advanced** while paused. A damaged document gets a separate read error. The machine-local `RoamingPublishNotice` and `RoamingUpdateNotice` values remember the highest format shown for each hint across restarts. Neither value affects the sync baseline.

See [cross-version sync rules and tests](../Tests/CrossVersion/README.md) before changing the portable format or sync behavior.

To verify delivery, save a named layout and a matching rule on one device. On the other, check the selected layout and the rule, edit its appearance, then verify the return trip. Confirm that external tool paths and the startup switch remain independent. Check automatic delivery separately from Visual Studio's manual Sync button.

## Host refresh and validation

The host watches `current.json`, coalesces events and schedules a validated refresh after subscription and on watcher errors. Editors refresh on portable or machine changes and on recovery from an unreadable snapshot, even at the same revision. Opening the standalone settings window refreshes from disk even if the watcher could not start. An open draft retains its original conflict baseline.

Use an experimental Visual Studio root suffix to verify the startup query, migration, Apply and Cancel, restart, old and new settings files, concurrent processes and recovery. Keep the old source stores as recovery data. Test online roaming separately.
