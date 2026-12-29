# Shared options editing

In **Tools > Options > Editor Bar**, choose **Open Editor Bar Settings**. Visual Studio's Unified Settings page runs the existing `EditorBar.Options` command directly. The category in `UnifiedSettings/registration.json` stays visible without exposing individual preferences. The classic Options dialog keeps its General launcher for older hosts. Both routes use the same standalone editor.

Editor Bar Settings opens on **Editor bars**. From a row, it selects that row and its layout. From Tools > Options or the settings command, it selects the layout that matches the active document, or the default layout if no rule matches.

New layouts follow the default layout's **Appearance**. Select **Override** beside **Breadcrumbs**, **Row background** or **Breadcrumb colors** to customize just that section. It starts with a copy of the current settings. Clear **Override** to follow the default again. **Breadcrumbs** includes the style, icons and path separator. **Breadcrumb colors** includes both dark and light palettes.

When you change the default layout, the former default keeps its own appearance. If you want the old layout to follow the new default, clear its **Override** boxes.

In **Appearance**, choose the breadcrumb style for the selected layout. **Chevrons** is the initial default. **Tags** shows separate rounded labels with the same icons and colors. **Text** shows a plain path using the configured foreground colors. **Underline** adds a 2 px line in each breadcrumb's background color. In **Editor bars**, select **Location breadcrumbs** or **Code structure** and choose **Style** in **Properties**. **Inherit** follows the layout's style.

A chain marks adjacent breadcrumb segments that share a style. **Linked to** names the other segment. The first explicit style in the trail wins. Joining segments preserves their separate choices until you change **Style**, which updates both together. Move them apart or insert a separator or flexible space to style them independently.

Select **Location breadcrumbs** to choose **Tree**, **List** or **Remember last used** for filtered file and folder results. **Remember last used** follows your last choice across layouts. Code members always appear in a list. Each segment has its own **Show the filter box before typing** setting, even when styles are linked. The file name belongs to Location breadcrumbs.

The default top row includes **Show Editor Bar Outline** next to **Locate in Solution Explorer**. When upgrading from 5.1 or earlier, each layout gets the button on its first row with **Code structure**, or on its first nonempty bar if none has **Code structure**. To move or remove the button, open **Editor bars**. You can add it back from **Navigation**.

In **Settings > Languages**, **Document structure** enables the outline and makes structural breadcrumbs available to layouts. **All languages (default)** starts checked. To skip JSON, type `json` in **Filter languages** and clear **Document structure** in the **JSON / JSONC** row. The file name and location actions stay available.

Choose **Show overrides only** to review customized languages. Choose **Reset** beside a language to follow the default again. Changes apply to open documents when you choose **Apply** or **OK**.

To restore document structure immediately, choose **Enable for JSON / JSONC** in the outline window. This leaves other languages and your layouts unchanged. To use the outline without structural breadcrumbs, remove **Code structure** from the relevant layout in **Editor bars**. Analysis stops when neither the outline window nor a row with **Code structure** is visible.

**Icons** starts at **Style default**. Chevrons and Tags show the available file and code icons. Text and Underline hide them. **Show all** and **Show none** apply to every breadcrumb. **Show last** follows the final item in each connected path, such as the active member or file. **Show location** includes the path through the file. With **Custom**, open **Choose icons** to toggle location items, types and members. The menu stays open for multiple changes. Hover over the count to see the selections. Switching presets keeps them.

For **Text** and **Underline**, choose a **Path separator** such as a slash, backslash, bullet or dash, or type your own. Choose **Spacing only** or clear the field for a gap. **Reset** restores the small greater-than sign (U+FE65).

**Row background** applies to the top editor bar. Choose **Custom** for separate dark and light editor fills. Clear **Show edge** to hide the bottom line, or choose **Custom** beside it to set its dark and light colors.

To give C# files different rows, open settings in a `.cs` editor and choose **Customize .cs files**. This copies the current rows and assigns the new layout to `.cs`. Copies of the default layout follow its appearance. Copies of customized layouts keep their overrides. Changes to the copy leave the original layout intact. If the extension already has a dedicated layout, edit it directly.

To add a rule from **Editor bars** or **Appearance**, open the **...** menu beside Layout, choose **Assign file types** and select **File name** or **Content type**. Separate entries with commas or semicolons. Type a prefix or press Ctrl+Space for extension or content type suggestions from Visual Studio. Use the arrow keys and Tab or Enter to complete one entry. Choose **Assign** to add the rule to this layout.

**File types** lists the rules in priority order. The first match wins. Choose **Edit layout** to edit the shared layout or **Create separate layout** to give the selected rule its own copy. **All other files** is a permanent last rule. Select it to change the fallback layout. Neither the active fallback nor the built-in layout can be deleted. Apply or OK saves the changes.

**File name** accepts mixed lists such as `.cs, Dockerfile, appsettings*.json`. Use a leading dot for extensions. Accepting an extension suggestion adds the dot for you. Bare names match exactly. To match only the file `.env`, enter `".env"`. Matching ignores case and checks the whole file name. Use `*` for zero or more characters and `?` for one character. Folder paths are unsupported.

To hide the bar in generated C# files, create a layout and clear each populated row. Assign `*.Designer.cs, *.g.cs` to it using **File name**. In **File types**, place that rule above any general `.cs` or `CSharp` rule. Other C# files keep their layout. When a more specific name wins, use **File types** to edit its rule. The **Customize .cs files** shortcut is hidden for that file.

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

The registered `GeneralOptionPage` launches the standalone `EditorBarOptionsDialog` and handles Visual Studio settings files. The editor commands and welcome screen open the dialog directly. `OptionsDialogCoordinator` owns exactly one `OptionsEditingSession` and one selected internal section for each open-dialog lifetime. It routes validation to Editor bars, Appearance, File types, or the relevant page in Settings.

`OptionsShellControl` is the WPF host for that boundary. It requires exactly one distinct content element for each coordinator section, keeps those elements alive while navigating, and presents the coordinator's aggregate validation and busy state. `EditorBarOptionsControl` is the dialog content. It constructs all section controls, attaches them to the same coordinator before attaching the shell, exposes one pending-binding commit boundary, and detaches/disposes every control together. Navigation commits the active WPF `BindingGroup` before changing sections; a binding conversion error keeps the current section selected. Coordinator invalidations may arrive on a worker thread, so the shell coalesces and marshals them back to its dispatcher before touching controls. Attaching, detaching, and committing bindings remain UI-thread operations.

`GeneralOptionsSectionEditor` reads every value from the latest shared draft and updates only `Portable.General`. It owns no copied settings object and performs no save. `GeneralOptionsSectionControl` exposes only global enable plus eligibility for comparison, auxiliary, non-editable, blame, and temporary-file views. Each layout owns its rows and element settings even when it inherits its appearance. The reusable section-control base marshals coordinator invalidations before raising WPF binding notifications; a no-op assignment does not invalidate the session, and reverting all General fields clears dirty state.

`ProfilesOptionsSectionEditor` keeps selection as dialog-local state keyed by the profile's stable `Id`; rename and default changes never replace that identity. Create starts with the product default rows and inherits the active default layout's appearance. Duplicate copies the selected layout under a fresh identity. Both choose readable unique names without making names part of the reference contract. Delete protects the built-in layout, the last layout, the current fallback, and any layout used by a rule. The user must first choose another default or explicitly retarget/remove the matching rule, so collection editing cannot silently discard or redirect existing behavior. Successful collection operations still update only the shared portable draft and are reversible through dialog Cancel until Apply.

Editor bars and Appearance share a single layout selector. Its menu supports New, Duplicate, Rename, Set as default, and guarded Delete. Each `EditorBarProfile` stores its appearance and one inheritance flag per section. A layout promoted to default keeps its effective appearance. Other layouts follow the new default for the sections they inherit.

The Designer lists bars in the order they appear in Visual Studio. The **Top editor bar** sits above the document. The **Bottom controls bar (left)** fits between Zoom and the horizontal scrollbar. The **Bottom controls bar (right)** sits after the scrollbar. The **Bottom editor bar** spans the editor below both. The left and right controls share up to half of the editor width when both are populated.

In the Designer, **Bottom controls bar** groups **Left** and **Right** on separate full-width rows. The 100% sample and scrollbar previews show where each side sits in Visual Studio. Use the scrollbar below a long row to reach more segments.

The **Status bar** has one compact row for the active editor. It starts empty. Drag a segment such as **Code structure** there, or move an entire row with **Position** > **Status bar**.

Open the placement menu beside **Status bar** to choose **Left** before the status message, **Center** in the available space, or **Right** (the default) before the native indicators. Separators appear automatically where the row meets Visual Studio messages or controls. On narrow windows, the centered row shifts right to leave room for messages. The row hides when space is too tight.

The editor margins can hold multiple rows. Open the row menu to **Add row below** or **Duplicate row**. A duplicate copies the density and settings with fresh row and element IDs. Drag a grip or use Move row up and Move row down to reorder within the group. Reordering keeps each row intact. Remove row deletes a sibling. The last slot at each location remains available as a drop target and segment picker when cleared. Empty slots keep their density.

Select a Toolbox heading to collapse or expand the category. Use **...** next to Toolbox or right-click a category heading for **Expand all** or **Collapse all**. During search these commands affect only the matching groups until the search changes. Editor Bar remembers these choices locally across layouts, even if you cancel pending layout edits. Searching opens matching groups temporarily. Clearing the search restores the previous state. Small icons on the right distinguish labels, buttons, and breadcrumb dropdowns. Hover over a tool to see its type and description. Search by name, category, type ("label", "button", or "dropdown"), or an alias such as "divider". Press Esc to clear the search. The Toolbox and Properties stay visible together. When space is tight, both move below the rows. Drag the divider to adjust their height. Drag a tool to a row. To pick a destination from a menu, click the tool or press Enter while it has focus. Select a tile in a row to see its settings in Properties. Expand **Advanced** for responsive overflow.

Right-click **Git branch** to open **Git Branch Rules**. Use **Add solution rule** for this repository in the current solution. These rules stay in the solution's `.vs` folder. Use **Add global rule** to apply a rule to every Git branch label across all layouts and solutions. You can also select a Git branch label in the Designer and choose **Edit global rules**.

Under **Icons**, choose a shape or an emoji. Shapes use the accent as their fill. Emoji show the accent beside them. Choose **...** in the **Emoji** row to paste an emoji or use the Windows emoji picker. **Inherit** uses the next matching icon or the default branch icon. **None** hides the icon.

**Preview** shows which rule supplies the color and which supplies the icon. Each uses the exact solution rule first, then matching solution patterns in order, then matching global rules in order. A solution rule can give one branch a star and inherit blue from a global `feature/*` rule.

Drag **Custom label** from **Layout** onto a row and enter a single line in **Properties** under **Text**. You can add or duplicate several labels on the same row and edit each message independently. Labels use the available width and shorten as the bar narrows. Hover over a shortened label to read the full message.

Turn on **Expand variables** for a label and choose **Insert variable** to add `$(FileName)`, `$(SolutionName)`, `$(GitRepository)`, `$(GitBranch)` or a Visual Studio process environment variable such as `%COMPUTERNAME%`. The preview uses sample file, solution and Git values and your local environment. The editor uses the current document. Missing solution or Git values become empty, and a blank label disappears. Unknown variables stay as typed. Only the original text and the expansion setting are saved.

**File name**, **Relative path**, and **Full path** add the same **File name or path** label with different display settings. **Relative path** starts at the solution folder. In Properties, you can switch to the project folder or another display format and set **Double-click** and **Ctrl + double-click** independently for each copy. Hover over the label in the editor to see its full path and shortcuts. Right-click for more file actions.

Each long bar scrolls horizontally on its own. Use Ctrl+Z and Ctrl+Y to undo or redo edits to the current layout's rows and segment settings. The Designer keeps up to 50 steps in memory. A new edit replaces the redo history.

Each row is one ordered sequence. Dragging the structural Flexible space within that sequence visibly allocates the remaining width and therefore determines where trailing elements begin; there are no separate leading/trailing drop targets or alignment property. Dragging an existing tile reorders it or moves its stable instance across rows. Hold Ctrl to copy it with a new identity. Drag a tile to **Drop here to remove** to delete it when allowed. A laid-out tile's context menu exposes the same move, copy, order, and remove actions. Each row header has Normal/Compact density and a menu for moving contents into an empty row, swapping contents with a populated row, clearing the row, or resetting it to its defaults. Moving or swapping contents keeps density on the physical row. The editor position commands only move the invoking row contents to the first empty slot at another location. A spacer counts as content. Selecting a **Location breadcrumbs**, **File name or path**, or **Code structure** tile exposes that exact instance's content and behavior in Properties alongside its responsive layout policy. Flexible space instead explains its structural behavior and offers only order/remove actions. Copied instances retain the source settings and can be edited independently. Labels, commands and separators can repeat within a row. Add another from the Toolbox, Ctrl-drag a tile, or choose **Duplicate** from its context menu. For example, show the file name on one side and its solution-relative path on the other. Each row has one alignment split and one keyboard navigation target for each breadcrumb type, so Flexible space, Location breadcrumbs and Code structure are limited to one each. Separators appear between visible elements and hide when space runs out. Rows with only separators or Flexible space remain drop targets in Editor bars and stay hidden in the editor. If any functional element exists, at least one row ends with Editor Bar options; edits repair that ordering, and the final entry point cannot be removed unless the canvas becomes empty.

Each placed functional element explicitly chooses Keep visible, Automatic, or Overflow first. Overflow first candidates leave before Automatic candidates, then Keep visible; within a policy, elements nearest Flexible space leave before elements nearest an outer edge. Flexible space never enters overflow. Unavailable element IDs remain visible, editable, movable, and preserved. The renderer-owned overflow affordance is not persisted as an element and is omitted from the designer until a measured preview can show it truthfully.

`MatchingOptionsSectionEditor` owns rule selection by stable ID and edits `Portable.Rules` in priority order. New rules in File types start with the default layout and need a pattern before Apply. Inline assignments reject duplicates and insert file name patterns before broader extension and content type rules. Adding an extension keeps leading patterns in place. Existing rules retain their relative order. The fallback is a view of `DefaultProfileId` and never enters the ordered rule collection. Creating a separate layout copies the source and updates the rule in one draft edit. For a new extension, the shortcut places the new rule before the matching editor type. If an earlier editor rule takes priority over an existing extension rule, use File types to review the order. The shortcut leaves those assignments intact. Splitting an extension out of a group keeps the remaining alternatives in the original rule. The document context is local to the dialog.

`IntegrationsOptionsSectionEditor` owns only device-specific external-editor and terminal fields in `MachineConfiguration`. Terminal presets share one catalog with the runtime launcher, so their displayed executable, arguments, and guidance cannot drift. Built-in commands are read-only; switching presets retains the stored custom command and arguments for a later switch back to Custom. Executable browsing remains a WPF concern and does not touch the draft until the user selects a file.

`AdvancedOptionsSectionEditor` owns machine-local debug mode and transfer of the portable draft. Export includes unsaved portable edits but no executable paths, diagnostics, or application state. It writes and flushes a temporary file before replacing the destination. Import validates the file first, then asks before replacing pending portable edits. Declining keeps the draft intact. Accepting replaces only `Portable` in the same Cancel/Apply transaction. Machine-only edits do not trigger a replacement prompt.

Opening the standalone window refreshes the committed snapshot and creates one coordinator. Navigation retains the draft. Apply and OK flush pending bindings and save once. Apply keeps the dialog open. OK closes it after a successful save. Cancel and the window close button discard only unapplied changes. The host blocks closing while a save is in flight.

The legacy General and Colors controls have no persistence role. Visual Studio settings import and export use the registered page's XML overrides.

## Validation and dirty state

`IsPortableDirty` and `IsMachineDirty` compare canonical document content with the baseline, not record/array/color-object reference equality. Reverting a value clears its dirty state. Distinct known/named/ARGB color identities remain distinct even if their displayed ARGB values match.

Invalid drafts remain available for correction. The shared persistence validator supplies all independent errors with a scope, property path, and value-free message. Paths such as `Profiles[0].Name` or `Rules[1].ProfileId` allow the UI to navigate to the relevant editor. Missing parents prune only their own subtree. Unsupported enum values, missing references, and duplicate identities block Apply; unavailable but well-formed element IDs remain valid.

`CanApply` requires changes, no validation errors, no in-flight operation, and no outstanding service refresh requirement. Invalid Apply throws `ConfigurationValidationException` containing the aggregate errors before calling persistence or bootstrap. The UI must also flush pending control edits and check binding/type-conversion errors before invoking Apply; those errors are not representable in the typed configuration graph.

`Changed` is an invalidation event, not a persisted-change event or a captured UI snapshot. Subscribers reread current session properties and marshal to the UI thread. Handler/diagnostic failures are contained so they cannot make a committed save appear to fail. The session does not subscribe to service changes or automatically replace/rebase a dirty draft when an external update arrives.

## Defaults, future resets, and preservation

**Reset row** in a row's menu restores its default size and contents for that location. Top rows get the standard set of elements. The bottom editor bar and both controls bars start empty. A row keeps the last Editor Bar options button if other rows still need it. The row stays in place and the other rows keep their settings.

In Editor bars, choose **Reset all rows** from the **...** menu beside Layout to restore the selected layout's rows at every location. Appearance, other layouts, file type rules, general preferences, and machine integrations stay unchanged.

`ConfigurationDefaults` reserves current product defaults for fresh installs independently of the frozen legacy migration catalog. Its initial values match the current product defaults, including color identity and the classic top-only layout. Migration of existing installations uses the frozen historical defaults.

Apply always omits `ConfigurationEdit.State`, so onboarding, acknowledged release, rating count, and last-used member-list state cannot be edited by options pages. Even lifecycle changes made after opening options survive. Original legacy sources, backups, and commit history remain untouched by the editing session.

## Conflicts and failures

The session delegates conflict detection and atomic persistence to the existing service. A conflicting portable or machine document prevents the entire Apply; both drafts and the baseline remain intact. Untouched documents adopt the latest stored values, and a proposal already committed elsewhere is a no-op. There is no per-property merge or implicit overwrite/rebase.

Known failed saves, cancellation before commit, and failed reloads retain the user's draft. Cancellation after a confirmed commit returns success and adopts that committed baseline. A post-commit bootstrap-repair failure likewise does not make Apply fail; the host must still surface `BootstrapRepairRequired`.

An uncertain commit leaves the draft intact and requires a validated refresh. `RefreshAsync` checks storage without discarding edits or changing the original conflict baseline. Retrying Apply can then recognize an already committed proposal without saving twice. Use `ReloadAndDiscardChangesAsync` only for an explicit discard/reload decision, never on navigation or as an automatic conflict fallback. Cancel cannot undo a save that may already have committed.

## Host checks

Open Editor Bar Options, edit multiple sections and navigate away and back. Verify that Apply updates active rows and Cancel leaves the last applied settings intact. Change portable preferences from a second process while a draft is open and confirm that a conflict retains edits until the user explicitly chooses to reload. Repeat after a restart.
