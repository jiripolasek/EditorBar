# Configuration foundation

Status: side-by-side configuration service, migration, ordinary-save persistence, host adapters, shared options editing, and an inactive WPF options shell with all six section editors. The live extension still uses `GeneralOptionsModel` and the #159 synchronization bridge. The new service, adapters, session, coordinator, shell, and section editors are tested/compiled but are not registered or invoked by the live UI or package startup. No live user settings have been migrated or changed.

## Ownership contract

`ConfigurationService` publishes immutable, revisioned snapshots and owns all new-format writes. `OptionsEditingSession` owns one shared preference draft and Apply/Cancel lifecycle for the future pages and designer; pages do not own persistence. `PortableConfigurationTransfer` defines the only eligible Import/Export/roaming payload. The XML adapter exists; registration and actual roaming transport are not active yet.

| Document | Contents | Options surface |
| --- | --- | --- |
| Portable | Global enable/eligibility, named profiles, shared appearance, element-owned behavior/layouts, ordered profile rules | General, Appearance, Matching, Designer |
| Machine | External editor and terminal configuration; debug mode | Integrations, Advanced |
| Application state | Welcome completion, last acknowledged release, rating count, last-used member-tree view | Not normal preferences |

The master `Enabled` value remains portable to preserve existing Import/Export behavior. Its early-queryable scalar at `JPSoftworks.EditorBar.Options.GeneralPage\Enabled` is a service-owned bootstrap projection, not another authority. That query must keep working before package initialization.

A profile owns shared background treatment, both color palettes, and the three permanent Top, Bottom, and BottomControl layouts. Each layout owns Normal/Compact density plus one ordered element sequence. A structural Flexible space element consumes the remaining width, so its position in that same sequence defines which functional elements appear at the trailing edge without a second hidden alignment model. Each Location, File label, or Code structure entry owns its own typed content/behavior settings, so configuring an element on one row does not silently change an instance on another. All three populated rows may be displayed simultaneously; an empty or spacer-only row has no runtime presence. Whenever any functional element is placed, at least one row must end with Editor Bar options so the configuration remains reachable. Legacy migration copies the old density to every row, populates only the formerly selected row, omits formerly hidden elements, and leaves the other two rows empty; globally disabling Editor Bar does not forget that layout.

Element IDs describe existing functionality or the one structural Flexible space, not controls or CLR types. Entries have per-surface instance IDs and functional entries have an explicit responsive overflow policy: Keep visible, Automatic, or Overflow first. Flexible space never overflows and does not make a row visible by itself. Overflow first candidates leave before Automatic candidates; Keep visible candidates leave only after both. Within one policy, functional elements nearest Flexible space leave before elements nearest an outer edge. Placement is visibility: current elements have no independent enable flag, and formerly hidden legacy commands are omitted while the relative order of retained commands is preserved. Debug and external-editor availability are runtime capability gates; device-specific paths/debug mode do not leak into the portable layout. The overflow affordance belongs to the renderer and is not another persisted catalog element.

Profile rules select the first matching content type or final file extension, falling back to the default profile. Content types use the editor's IsOfType predicate, including base types. Extensions are case-insensitive, with an optional leading dot. Rules select complete profiles without inheritance or sparse property patches.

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

Only actual local legacy data establishes an existing local installation. A profile-only import can supply preferences without suppressing first-run welcome on a new machine. Existing local data sets `WelcomeCompleted`; an unknown old release remains unknown. The future OOBE integration must preserve pending first-run welcome until shown/dismissed and must not use absence of the new config document as install detection.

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
- Per-instance VS host factory and portable-only JSON/XML adapters, deliberately inactive until consumer cutover.
- Shared options session with one immutable preference draft, aggregate validation, content-based dirty tracking, one atomic Apply, and discard on Cancel.
- One dialog coordinator with internal General, Appearance, Designer, Matching, Integrations, and Advanced navigation plus validation-error routing; it is not connected to the live page yet.
- Inactive, Visual Studio-themed WPF shell with accessible internal navigation, exact section-content registration, binding commit on navigation, aggregate validation, busy state, and worker-to-UI invalidation marshalling.
- One inactive `EditorBarOptionsControl` composition root that owns the shell and all six live section instances, with transactional attach/detach and one pending-edit commit boundary for the future registered page.
- Inactive General editor for global enable and five document-eligibility switches, backed directly by `Portable.General`; profile, machine, and application-state fields are excluded.
- Inactive profile foundation with ID-stable selection, rename, create-from-current-defaults, complete-profile duplication, fallback-profile selection, and guarded deletion that cannot orphan the default or a matching rule.
- Flattened Appearance workspace for profile identity plus visual settings shared across its rows, including both complete color palettes with palette-scoped copy/reset.
- Ordered first-match-wins Matching editor with stable rule identities, explicit complete-profile targets, live pattern validation, duplication, deletion, and deterministic move-up/move-down operations.
- Machine-local Integrations editor with external-editor browsing, shared runtime terminal presets, read-only built-in commands, and retained Custom command values.
- Advanced editor with machine-local diagnostics and strict portable-draft import/export that participates in the dialog's single Apply/Cancel transaction and excludes application state.
- Dedicated Designer workspace for the permanent Top, Bottom, and Bottom Control surfaces, with a draggable element library, three simultaneous single-sequence canvases, a structural Flexible space, Ctrl-drag copying between rows, tile context actions, row-level move/swap/clear and density actions, selected-profile layout reset, a selected-element inspector, empty-surface suppression, stable instance identities, explicit per-element overflow intent, and instance-owned Location/File label/Code structure settings. At least one populated row retains a trailing Editor Bar options entry point.
- Portable schema v5 plus strict v1-to-v2, v2-to-v3, v3-to-v4, and v4-to-v5 upgrades. The chain adds catalog-derived overflow behavior, moves active profile-global element behavior into each instance, moves profile-global density to each physical row while removing redundant row enablement, and finally merges enabled leading/trailing entries into one ordered sequence separated by a deterministic collision-safe Flexible space. Disabled prior-schema entries are omitted, and a missing required Options entry point is restored. Hybrid, malformed, and unknown future documents remain rejected.
- Current fresh-install defaults kept separate from frozen legacy migration defaults; Designer reset replaces only the selected profile's three layouts.
- Options lifecycle, cross-instance conflicts, interrupted/uncertain Apply, cancellation, busy-operation guards, and validation-path tests.
- Interruption/retry, corruption, stale drafts, concurrent updates, shared SDK interface capture, real-file tests, and .NET Framework checks against the built VSIX assembly.

See [persistence and recovery](PERSISTENCE.md) for the wire format, disk layout, safety boundaries, and host integration requirements.

See [service and host cutover](SERVICE.md) for the edit contract, notifications, bootstrap ordering, SDK findings, and remaining activation gate.

See [shared options editing](OPTIONS.md) for draft ownership, validation, Apply/Cancel semantics, and the page-coordinator contract.

Not yet implemented: host startup/Visual Studio Import-Export/roaming wiring; cross-instance refresh notifications; options page/dialog integration; OOBE cutover; rule resolver; responsive overflow measurement; element renderers; or multi-surface rendering. The legacy runtime path must remain until its consumers can switch together and host smoke tests are complete.

## Remaining sequence

1. Review the completed inactive shell and its designer before dialog-host integration.
2. Coordinated startup/consumer cutover, including commands, editor refresh, integrations, rating, and OOBE; activate portable Import/Export and verify real roaming support.
3. Real-host restart/upgrade/recovery and multiple-instance validation, including error/repair UI.
4. Profile resolver and management UI.
5. Shared editor session, element catalog/renderers, independent surfaces.
6. Remove obsolete runtime settings models only after the coordinated cutover is validated.

## Validation

Run the isolated tests from the extension directory:

```powershell
dotnet test .\Tests\JPSoftworks.EditorBar.Configuration.Tests\JPSoftworks.EditorBar.Configuration.Tests.csproj
```

The test project links the same configuration sources compiled into the VSIX and uses the actual legacy source declarations for coverage. It also tests shared-settings capture against the actual SDK interface with a read-only fake. It does not load a Visual Studio hive. Other host adapters are compiled by the main project.

Build the VSIX with VS MSBuild, `DeployExtension=false`, and `CreateVsixContainer=false`. After building, run the .NET Framework serialization smoke check with Windows PowerShell 5.1:

```powershell
& "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -File .\Tests\JPSoftworks.EditorBar.Configuration.Tests\Verify-NetFrameworkSerialization.ps1 -AssemblyPath .\bin\Debug\EditorBar.dll
```

The smoke script loads the built assembly and known dependencies into its own STA process. It checks codecs, old/native legacy decoding, current fresh-install defaults, aggregate validation, the preference-only draft, an ordinary atomic save/reload with bounded recovery history in a uniquely named temporary directory, and construction/disposal of the compiled WPF shell and all six sections, including the Designer. It then removes only that directory and uses no Visual Studio services. An execution policy requiring signed scripts may require an explicitly approved process-only policy override. This is not a substitute for a later Visual Studio hive/import/export/roaming smoke test.
