# Configuration service and host cutover

The service is implemented but deliberately inactive. Do not add a `GeneralOptionsModel.Saved` listener that mirrors writes into it: that would preserve the two-authority design. Activation requires the old pages, commands, refresh paths, and local lifecycle writers to switch together.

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

The early autoload query still uses `JPSoftworks.EditorBar.Options.GeneralPage\Enabled`. After cutover, `VisualStudioConfigurationBootstrap` will own only that scalar, not the legacy model. It sets/verifies it through the actual VS `WritableSettingsStore` on the UI thread.

Ordinary saves ensure a true projection before committing enabled preferences. Disabling projects false only after the configuration commit. The same file lease remains held through projection, so another instance's newer enable cannot be overwritten by a stale disable. A known failed enable save attempts to restore the prior projection. An uncertain save never blindly restores false.

Post-commit projection failures are diagnostic/repair failures, not failed preference saves: the committed snapshot is published, `BootstrapRepairRequired` is set, and `RefreshAsync` retries. Initialization also reports this status if its projection repair fails. The host must surface and handle it before declaring cutover complete; it cannot rely on a suppressed autoload query to repair itself on a later restart.

## Visual Studio boundary

`VisualStudioConfigurationFactory.CreateAsync` obtains the actual package services and creates an uninitialized service. It does not register the service, load or save an options model, or migrate settings:

- Local files: `Path.Combine(package.UserLocalDataPath, "JPSoftworks.EditorBar", "Configuration")`, respecting the active VS instance/root.
- Local legacy source: read-only `SettingsScope.UserSettings`, frozen toolkit collection.
- Profile legacy source: `SVsSettingsPersistenceManager` / `ISettingsManager`, using the existing page's actual `SharedSettingsStorePath`.
- Capture: marshal legacy registry access to the UI thread, finish already pending page work, enumerate only persisted values, and repeat the real capture before migration commit.
- XML adapter: `VisualStudioPortableSettings` reads/writes one `PortableConfiguration` string through `IVsSettingsReader`/`IVsSettingsWriter`, checks HRESULTs, and uses the same portable transfer path.

The SDK service marker is in `Microsoft.Internal.VisualStudio.Shell.Interop`; no guessed registry hive or settings path is used. The exact current SDK storage behavior and backup compatibility are documented in [persistence](PERSISTENCE.md).

The XML adapter is not a second persistence authority and is not registered on the old page. New-format registration, legacy `.vssettings` import compatibility, and actual roaming eligibility/transport must be connected together with the options/consumer cutover. `ProvideProfile` alone is not evidence of online roaming.

## Next slice and activation checks

The inactive `EditorBarOptionsControl` now composes the shell with General, Appearance, Designer, Matching, Integrations, and Advanced. Designer shows three adjacent independent rows, owns per-row density, supports whole-row move/swap/clear operations, and treats empty layouts as absent at runtime while retaining them as drop targets. Matching rules are an explicit ordered list of complete-profile IDs, and profile deletion blocks referenced profiles instead of silently rewriting them. Connect this completed control to the existing registered page only as part of the coordinated cutover. Share the coordinator draft across internal navigation, call the composed control's binding commit before invoking Apply once, and discard by releasing the coordinator on Cancel. Color resets are deliberately palette-scoped; define equally narrow scope before adding other reset actions. Keep application state outside the options draft, and do not give individual sections their own save authority.

Before activating the service, replace every old writer, not just the package's first load:

- Package startup and the extra `EditorBarViewModel.UpgradeAsync`.
- Options save/import/reset and the #159 bridge.
- Enable/position/appearance commands.
- Editor margin/view-model refresh and integration reads.
- Rating persistence and What's New/OOBE state updates.

Keep old source stores for recovery. Add a user-visible path for failed migration, pending-backup source drift, conflicts, and bootstrap repair. Then validate real VS fresh install, upgrade, Apply/Cancel, restart, old/new Import/Export, roaming, concurrent instances, and recovery before removing the bridge. No live-host, roaming, or power-loss validation has been claimed by the isolated tests.
