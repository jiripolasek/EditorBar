# Configuration foundation

Status: side-by-side foundation only. The live extension still uses `GeneralOptionsModel` and the #159 synchronization bridge. Nothing here reads, saves, deletes, or activates user settings yet.

## Ownership contract

One future configuration service will publish an immutable `EditorBarConfiguration` and be the only writer. Options pages and the designer edit drafts; they do not own persistence. One portable adapter serves Import/Export and roaming, subject to host validation.

| Document | Contents | Options surface |
| --- | --- | --- |
| Portable | Global enable/eligibility, named profiles, appearance, behavior, layouts, ordered profile rules | General, Profiles, Matching & Overrides, Designer |
| Machine | External editor and terminal configuration; debug mode | Integrations, Advanced |
| Application state | Welcome completion, last acknowledged release, rating count, last-used member-tree view | Not normal preferences |

The master `Enabled` value remains portable to preserve existing Import/Export behavior. Its early-queryable scalar at `JPSoftworks.EditorBar.Options.GeneralPage\\Enabled` is a service-owned bootstrap projection, not another authority. That query must keep working before package initialization.

A profile owns location-breadcrumb choices, file-label actions/style, member-list defaults, display style, both color palettes, and the three surface layouts. The layouts have permanent Top, Bottom, and BottomControl identities with independently enabled leading/trailing element lists. The old selected position enables exactly one surface; globally disabling the bar does not forget that selection.

Element IDs describe existing functionality, not controls or CLR types. Entries have per-surface instance IDs. Hidden commands remain disabled entries in the classic order, preserving their position. Debug and external-editor availability are runtime capability gates; device-specific paths/debug mode do not leak into the portable layout.

Profile rules will use ordered first-match-wins content-type or normalized extension matching. The first version has no profile inheritance or sparse property patches.

## Migration preservation contract

Migration is required. An upgrade must retain customized choices, not replace them with new defaults.

The pure migration boundary accepts decoded scalar values from both legacy stores. A key must be present only if it was actually persisted; never pass a default-initialized automation object as if all its values were stored. Absent, false, zero, empty string, null, and transparent/empty colors are distinct.

1. Snapshot both stores without mutating them.
2. Fill missing legacy values using the frozen v9 constructor defaults, not `DefaultValueAttribute` (the file-label defaults differ).
3. Normalize historical local schemas 0-8 using the existing compatibility semantics. Additive settings use their new defaults only when absent; explicit backported values survive.
4. Overlay explicitly present profile keys, including the historical `Dark*` aliases. This preserves the current startup precedence for overlapping values while preventing old schema transforms from overwriting explicitly imported current-format profile settings.
5. Record every conflicting value from both stores. The effective/profile value wins, but the local alternative stays in the source snapshot for recovery; there are no timestamps from which to infer the newest choice.
6. Project the normalized values into one classic default profile, machine settings, and local application state.
7. Reject invalid known values or unknown newer legacy schemas instead of silently resetting them. Preserve unknown keys and the original values in the source snapshot for the future backup writer.
8. The future persistence coordinator must back up the original sources, validate and durably save all new documents, and only then mark migration committed. On retry, resume/rebuild the same result; never remigrate over an already committed new configuration.

Legacy local `Version` is the old schema, not a VSIX release. It belongs to migration provenance, not the new document's `SchemaVersion`. `VsixVersion` is the last acknowledged What's New release and maps to local `LastAcknowledgedReleaseVersion` without being advanced during migration.

Only actual local legacy data establishes an existing local installation. A profile-only import can supply preferences without suppressing first-run welcome on a new machine. Existing local data sets `WelcomeCompleted`; an unknown old release remains unknown. The future OOBE integration must preserve pending first-run welcome until shown/dismissed and must not use absence of the new config document as install detection.

No legacy data may be deleted at cutover. Preference reset/import/roaming must not reset local onboarding or rating state.

The [full property inventory](MIGRATION-INVENTORY.md) records all 69 model properties and 60 profile properties. The cached documentation for Community.VisualStudio.Toolkit 17.0.545 confirms that `OptionModelPropertyWrapper.Load` leaves a property unchanged when its stored key is missing; this is why the constructor initializers, rather than UI default attributes, are the baseline.

## Scope of this first slice

- Immutable target contracts.
- Exhaustive legacy property inventory (including scope, page, default, and aliases).
- Pure historical normalization and migration, with source/conflict retention.
- Host-independent tests, including source-coverage checks against both actual legacy classes.

Not yet implemented: Visual Studio store decoding/adapters, versioned document serialization, durable backup/commit/recovery, the canonical service, shared options draft lifecycle, OOBE cutover, rule resolver, new pages, or multi-surface rendering. The legacy runtime path must remain until those pieces and host smoke tests are complete.

## Remaining sequence

1. Versioned serialization and lossless backup format (including named/system/empty colors).
2. Presence-aware read-only legacy store adapters and a migration persistence coordinator.
3. Canonical configuration service, bootstrap projection, and actual Import/Export/roaming validation.
4. Shared options editing session; split pages and consumer cutover.
5. OOBE state cutover and restart/upgrade/recovery validation.
6. Profile resolver and management UI.
7. Shared editor session, element catalog/renderers, independent surfaces.
8. Layout designer and removal of obsolete runtime models.

## Validation

Run the isolated tests from the extension directory:

```powershell
dotnet test .\\Tests\\JPSoftworks.EditorBar.Configuration.Tests\\JPSoftworks.EditorBar.Configuration.Tests.csproj
```

The test project links the same pure source files compiled into the VSIX and uses the actual legacy source declarations for coverage. It does not load a Visual Studio hive. Build the VSIX with VS MSBuild and `DeployExtension=false`; this slice does not require installing or launching a new extension build.
