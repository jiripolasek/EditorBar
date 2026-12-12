# Shared options editing

Status: the shared transaction, internal-section coordinator, inactive WPF shell, and all six section editors are implemented and tested without registering new Visual Studio pages or changing the live options UI. The new configuration service remains inactive until the coordinated consumer cutover.

## Ownership and lifecycle

Create one `OptionsEditingSession` from an initialized, readable `ConfigurationService` when opening the options dialog. Pass the same session to every page. Do not recreate it on page activation or persist an automation object per page.

The session owns the opening `Baseline` and one immutable `ConfigurationDraft` containing only `Portable` and `Machine`. `ApplicationState` is not an editable draft property. Pages update typed slices of the latest shared draft:

```csharp
session.UpdateDraft(draft => draft with
{
    Portable = draft.Portable with
    {
        General = draft.Portable.General with { DisplayInBlame = true },
    },
});

// Another page edits the same draft, not another copy of persisted settings.
session.UpdateDraft(draft => draft with
{
    Machine = draft.Machine with { ExternalEditorCommand = command },
});

await session.ApplyAsync(cancellationToken);
```

`UpdateDraft` callbacks must be quick, pure, and non-reentrant. The session serializes mutations and rejects edits, cancellation/discard, or another async operation while Apply/refresh/reload is in flight. The host must disable those actions and await completion before releasing the dialog. An operation's cancellation token is distinct from the dialog's `Cancel` action.

| Action | Draft and baseline | Preferences in storage |
| --- | --- | --- |
| Navigate between pages | Retain the same session and all edits | Unchanged |
| Update | Change the draft; retain the baseline | Unchanged |
| Apply | Validate every edited scope, then adopt the actual committed snapshot as the new baseline and clean draft | One atomic service transaction |
| Cancel | Discard edits since opening or the last successful Apply | Unchanged; never undo a previous Apply |
| Refresh | Retain the draft, validation errors, and original baseline | Read/validate the current head; may repair the bootstrap projection |
| Reload and discard | Replace draft/baseline only after successful reload | Preferences unchanged |

The host releases the shared session on dialog close. Reopening creates a new session from the current service snapshot; cancellation is not a storage reload. A clean/repeated Apply is safe: the service treats untouched documents as untouched and returns the latest head without creating another generation.

## Visual Studio page boundary

Keep the existing registered `GeneralOptionPage` identity and host all six sections inside its WPF child. `OptionsDialogCoordinator` owns exactly one `OptionsEditingSession` and one selected internal section for each open-dialog lifetime. It routes aggregate validation to General, Appearance, Designer, Matching, Integrations, or Advanced without giving those section controls their own persistence callbacks.

`OptionsShellControl` is the compiled but inactive WPF host for that boundary. It requires exactly one distinct content element for each coordinator section, keeps those elements alive while navigating, and presents the coordinator's aggregate validation and busy state. `EditorBarOptionsControl` is the single future page child and composition owner: it constructs all six section controls, attaches them to the same coordinator before attaching the shell, exposes one pending-binding commit boundary, and detaches/disposes every control together. Navigation commits the active WPF `BindingGroup` before changing sections; a binding conversion error keeps the current section selected. Coordinator invalidations may arrive on a worker thread, so the shell coalesces and marshals them back to its dispatcher before touching controls. Attaching, detaching, and committing bindings remain UI-thread operations.

The branch-only `EditorBar.PreviewV5Options` command hosts that same composition root in a Visual Studio-themed dialog. Its configuration service uses a freshly seeded in-memory store for each dialog lifetime. "Apply to preview" exercises validation and transaction behavior without writing the live legacy model, Visual Studio settings, roaming data, migration files, or active Editor Bars; closing the dialog discards the entire preview authority.

`GeneralOptionsSectionEditor` reads every value from the latest shared draft and updates only `Portable.General`. It owns no copied settings object and performs no save. `GeneralOptionsSectionControl` exposes only global enable plus eligibility for comparison, auxiliary, non-editable, blame, and temporary-file views. Shared appearance remains profile-owned; surface composition and the settings of each element instance remain Designer-owned data inside that profile. The reusable section-control base marshals coordinator invalidations before raising WPF binding notifications; a no-op assignment does not invalidate the session, and reverting all General fields clears dirty state.

`ProfilesOptionsSectionEditor` keeps selection as dialog-local state keyed by the profile's stable `Id`; rename and default changes never replace that identity. Create starts from current product defaults, while Duplicate copies the selected complete profile under a fresh identity. Both choose readable unique names without making names part of the reference contract. Delete is deliberately conservative: it refuses the last profile, the current default, or any profile referenced by a matching rule. The user must first choose another default or explicitly retarget/remove the matching rule, so collection editing cannot silently discard or redirect existing behavior. Successful collection operations still update only the shared portable draft and are reversible through dialog Cancel until Apply.

`ProfilesOptionsSectionControl` is presented as Appearance and exposes the profile foundation as one cardless workspace. A compact selector and inline name field replace the permanent list/details split; New remains visible while Set default, Duplicate, and guarded Delete live in the selected profile's More menu. The body contains only appearance shared by every row in that profile: background treatment and the complete dark/light breadcrumb palettes shown directly under Breadcrumb colors. Row density, element content, file-label presentation/actions, and member-list behavior belong to Designer. Color changes replace a complete palette rather than mutating a snapshot or duplicated profile in place; copy/reset actions are scoped to one selected profile and one palette.

`DesignerOptionsSectionControl` gives layouts a dedicated row workspace. The shell navigation is a compact horizontal strip; Top, Bottom, and Bottom Controls are adjacent, always-visible row canvases; and Elements plus Properties share one hideable context dock. Each row is one ordered sequence. Dragging the structural Flexible space within that sequence visibly allocates the remaining width and therefore determines where trailing elements begin; there are no separate leading/trailing drop targets or alignment property. Dragging from Elements adds functionality; dragging an existing tile reorders it or moves its stable instance across rows; holding Ctrl copies it to another row under a fresh identity; and dragging to the flat remove target deletes it when the safety contract permits. A laid-out tile's context menu exposes the same move, copy, order, and remove actions. Each row header owns Normal/Compact density plus a More menu for moving contents into an empty row, swapping contents with a populated row, or clearing the row. Move and swap keep density attached to the physical row. Selecting a Location, File label, or Code structure tile exposes that exact instance's content and behavior in Properties alongside its responsive layout policy. Flexible space instead explains its structural behavior and offers only order/remove actions. The same element type may appear once on each row, and copied instances retain the source settings while remaining independently editable. Empty and spacer-only rows remain drop targets in Designer but have no runtime presence; all three populated rows may be active together without another enable/position switch. If any functional element exists, at least one row ends with Editor Bar options; edits repair that ordering, and the final entry point cannot be removed unless the canvas becomes empty. Reset to default replaces only the selected profile's three rows.

Each placed functional element explicitly chooses Keep visible, Automatic, or Overflow first. Overflow first candidates leave before Automatic candidates, then Keep visible; within a policy, elements nearest Flexible space leave before elements nearest an outer edge. Flexible space never enters overflow. Unavailable element IDs remain visible, editable, movable, and preserved. The renderer-owned overflow affordance is not persisted as an element and is omitted from the designer until a measured preview can show it truthfully.

`MatchingOptionsSectionEditor` owns dialog-local rule selection by stable rule ID and edits `Portable.Rules` as an ordered first-match-wins list. Add starts with an intentionally empty pattern so Apply remains blocked until the user enters a real extension/content type; it targets the current default profile without copying profile settings. Duplicate, delete, and move operations transform the latest shared rule array atomically. Rule targets are complete existing profile IDs, and the UI states explicitly that individual settings are not merged or inherited.

`IntegrationsOptionsSectionEditor` owns only device-specific external-editor and terminal fields in `MachineConfiguration`. Terminal presets share one catalog with the runtime launcher, so their displayed executable, arguments, and guidance cannot drift. Built-in commands are read-only; switching presets retains the stored custom command and arguments for a later switch back to Custom. Executable browsing remains a WPF concern and does not touch the draft until the user selects a file.

`AdvancedOptionsSectionEditor` owns only machine-local debug mode plus strict import/export of the current portable draft. Export includes unsaved portable edits but no executable paths, diagnostics, or application state. Import replaces only `Portable`, participates in the same Cancel/Apply transaction, and leaves `Machine` intact. The Advanced UI explicitly excludes welcome progress, release acknowledgements, rating counters, and last-used editor state.

At cutover, `OnActivate` creates the coordinator only when a new dialog lifetime begins. Internal navigation never recreates it. The synchronous Visual Studio Apply callback must flush any active binding edit and bridge once to `ApplyAsync` through the package's `JoinableTaskFactory`; individual controls must not block on tasks. A successful Apply leaves the coordinator open with a new clean baseline. `OnClosed` disposes and releases it after any in-flight Apply has completed; dropping an unapplied in-memory draft is the Cancel behavior and does not require a storage reload or save.

The old uncompiled `ColorsOptionPage` is not another section host and must not be revived. The current `GeneralOptionPage`/`GeneralOptionsControl` remain active until startup, commands, consumers, portable Import/Export, and this new host switch to `ConfigurationService` together.

## Validation and dirty state

`IsPortableDirty` and `IsMachineDirty` compare canonical document content with the baseline, not record/array/color-object reference equality. Reverting a value clears its dirty state. Distinct known/named/ARGB color identities remain distinct even if their displayed ARGB values match.

Invalid drafts remain available for correction. The shared persistence validator supplies all independent errors with a scope, property path, and value-free message. Paths such as `Profiles[0].Name` or `Rules[1].ProfileId` allow the UI to navigate to the relevant editor. Missing parents prune only their own subtree. Unsupported enum values, missing references, and duplicate identities block Apply; unavailable but well-formed element IDs remain valid.

`CanApply` requires changes, no validation errors, no in-flight operation, and no outstanding service refresh requirement. Invalid Apply throws `ConfigurationValidationException` containing the aggregate errors before calling persistence or bootstrap. The UI must also flush pending control edits and check binding/type-conversion errors before invoking Apply; those errors are not representable in the typed configuration graph.

`Changed` is an invalidation event, not a persisted-change event or a captured UI snapshot. Subscribers reread current session properties and marshal to the UI thread. Handler/diagnostic failures are contained so they cannot make a committed save appear to fail. The session does not subscribe to service changes or automatically replace/rebase a dirty draft when an external update arrives.

## Defaults, future resets, and preservation

Reset remains page-owned rather than a session-wide operation. Designer's Reset to default replaces only the selected profile's Top, Bottom, and Bottom Control layouts through the shared draft; it does not replace that profile's appearance, other profiles, matching rules, general preferences, or machine integrations.

`ConfigurationDefaults` reserves current product defaults for future fresh-install initialization independently of the frozen legacy migration catalog. Its initial values match the current product defaults, including color identity and the classic top-only layout. Migration still uses its frozen historical defaults; this slice does not change fresh-install initialization or migrate a live store.

Apply always omits `ConfigurationEdit.State`, so onboarding, acknowledged release, rating count, and last-used member-list state cannot be edited by options pages. Even lifecycle changes made after opening options survive. Original legacy sources, backups, and commit history remain untouched by the editing session.

## Conflicts and failures

The session delegates conflict detection and atomic persistence to the existing service. A conflicting portable or machine document prevents the entire Apply; both drafts and the baseline remain intact. Untouched documents adopt the latest stored values, and a proposal already committed elsewhere is a no-op. There is no per-property merge or implicit overwrite/rebase.

Known failed saves, cancellation before commit, and failed reloads retain the user's draft. Cancellation after a confirmed commit returns success and adopts that committed baseline. A post-commit bootstrap-repair failure likewise does not make Apply fail; the host must still surface `BootstrapRepairRequired`.

An uncertain commit leaves the draft intact and requires a validated refresh. `RefreshAsync` checks storage without discarding edits or changing the original conflict baseline. Retrying Apply can then recognize an already committed proposal without saving twice. Use `ReloadAndDiscardChangesAsync` only for an explicit discard/reload decision, never on navigation or as an automatic conflict fallback. Cancel cannot undo a save that may already have committed.

## Next integration slice

The six completed sections are assembled in the inactive shell. Connect them to the registered page only with the coordinated service cutover. Matching rules already select complete profiles; sparse per-setting inheritance is not part of the first schema. Every editor updates the shared draft, and the page host must call `TryCommitPendingEdit` before invoking Apply once. Individual section callbacks must not save independently, reset on activation, or call the old `GeneralOptionsModel` path.

Keep page/service activation separate until startup, commands, editor refresh, integrations, rating, OOBE, and Import/Export can switch together. Profile rule resolution, responsive renderer measurement, element factories, multi-surface rendering, and real-host lifecycle/roaming validation remain later work. The isolated session tests and VSIX build do not prove Visual Studio dialog-close or per-page Apply callback behavior.
