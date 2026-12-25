# Cross-version settings sync

## Rules for a release

- A released portable format stays readable. Use one migration from the last published schema to the next. Keep existing release samples fixed. Development formats need no compatibility readers.
- Reading or upgrading settings alone must never publish an edit. Preserve the device's startup switch, tools, diagnostics, sync choice and local UI state. Solution rules and worktree preferences stay in `.vs`.
- Compare the local preferences with the local baseline. Check the incoming history against the original published hash. Changing the serialization, field order or normalization requires the same compatibility checks as changing the schema.
- Accept one-sided changes when the last shared version is known. Keep both copies untouched on competing edits or a missing link in history. A user choice applies only to the copies shown.
- A reader that cannot understand a newer document pauses sync. It must keep its local settings, leave the shared copy and baseline intact, and allow local edits. When it upgrades, recheck both copies before writing.
- Before each release, test the current reader against the next schema number with an unknown preference. Keep the version, history and device exclusions recognizable. Show an update hint for a newer format and a separate error for malformed data. Verify recovery with and without local edits during the pause.
- Only a portable edit or an explicit sync choice can publish preferences. Write the current schema on every upload. Changing only the startup switch must preserve the previous sync history, even before the first download.
- Show a one-time publishing hint only when replacing an older shared format. Name the minimum Editor Bar release. Verify that neither status bar hint repeats after a restart or travels to other devices.
- Record the hash of the document actually sent. Preserve the previous writer's hash in the 32-entry history. Test the old reader's pause, local edits while paused and recovery after upgrading. Versions using the same schema must exchange edits in both directions.
- For an independent new preference, follow the [extras contract](../../Configuration/PERSISTENCE.md#new-document-format). Verify that a reader which ignores it can still edit, save and restart without changing its representation. New choices in existing lists and new fields on known toolbar items require a schema bump.

## Run the checks

The configuration test suite runs `CrossVersionRoamingTests` using [recorded releases](../JPSoftworks.EditorBar.Configuration.Tests/Fixtures/Roaming). It uses the real local store reader and sync service with an in-memory Visual Studio settings manager. It also simulates a future writer so the regular build tests forward compatibility in a shallow checkout.

For a check against the actual released reader, run this from `src/EditorBar` on Windows with the local release tag available.

```powershell
.\Tests\CrossVersion\Test-RoamingCompatibility.ps1 -Release v5.0.0
.\Tests\CrossVersion\Test-RoamingCompatibility.ps1 -Release v5.1.0
```

The script compiles the tagged configuration code in a temporary directory and compares its local file and two uploads with the recorded samples. The current version reads the shared copy, renames a layout, adds a linked layout and changes the default colors. Versions 5.0 and 5.1 must pause sync when they receive schema 8 and keep the shared copy and baseline intact. The script makes an edit on the paused device and opens that saved file with the current reader. It must ask which copy to keep. A released reader that supports the current schema must instead return an edit without an echo.

`PortableExtrasTests` simulates a future writer using the current schema with nested extras, unusual property order and precise decimals. It checks hashes and history through edits, duplication, resets and restart. When testing additions to schema 7, also check that the tagged 5.1 reader preserves them. All settings are synthetic. The test leaves installed extensions and Visual Studio accounts alone.

## Add a released version

After a release ships, run the same command with its tag and `-Capture`. This creates a new fixture directory and refuses to replace an existing one. Review the samples, add the tag to `CrossVersionRoamingTests.Releases`, and run the cross-version check without `-Capture`. Keep the old tags in the suite. If the test adapter needs updating, preserve the released production code.

For actual delivery timing, also follow the [two-device check](../../Configuration/SERVICE.md#sync-across-editor-bar-versions).
