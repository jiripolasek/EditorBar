# Cross-version settings sync

## Rules for a release

- A released portable format stays readable. Use one migration from the last published schema to the next. Keep existing release samples fixed. Development formats need no compatibility readers.
- Reading or upgrading settings alone must never publish an edit. Preserve the device's startup switch, tools, diagnostics, sync choice and local UI state. Solution rules and worktree preferences stay in `.vs`.
- Compare the local preferences with the local baseline. Check the incoming history against the original published hash. Changing the serialization, field order or normalization requires the same compatibility checks as changing the schema.
- Accept one-sided changes when the last shared version is known. Keep both copies untouched on competing edits or a missing link in history. A user choice applies only to the copies shown.
- A reader that cannot understand a newer document pauses sync. It must keep its local settings, leave the shared copy and baseline intact, and allow local edits. When it upgrades, recheck both copies before writing.
- Before each release, test the current reader against the next schema number with an unknown preference. Keep the version, history and device exclusions recognizable. Show an update hint for a newer format and a separate error for malformed data. Verify recovery with and without local edits during the pause.
- For each new format, name the minimum Editor Bar release in the publishing hint. Show it only after the first successful upload that needs that format. Verify that neither status bar hint repeats after a restart or travels to other devices.
- Only a real edit or an explicit sync choice can publish preferences. For automatic sync, use schema 6 only if the released reader accepts every element and the complete preferences survive a read back through the current migrator. Otherwise publish the complete current schema. Local saves and manual exports use the current writer.
- Record the hash of the document actually sent. Preserve the previous writer's hash in the 32-entry history across changes of format. Test a compatible edit in both directions and a newer-only edit that makes the old reader pause.

## Run the checks

The configuration test suite runs `CrossVersionRoamingTests` using [recorded releases](../JPSoftworks.EditorBar.Configuration.Tests/Fixtures/Roaming). It uses the real local store reader and sync service with an in-memory Visual Studio settings manager. It also simulates a future writer so the regular build tests forward compatibility in a shallow checkout.

For a two-way check, run this from `src/EditorBar` on Windows with the local release tag available.

```powershell
.\Tests\CrossVersion\Test-RoamingCompatibility.ps1 -Release v5.0.0
```

The script compiles the tagged configuration code in a temporary directory and compares its local file and two uploads with the recorded samples. The current version renames a layout. The released version must receive that edit, change a display preference, and return it for the current version to apply without echoing. A separate exchange switches the breadcrumb style to Underline and back to Chevrons. Version 5.0 must pause on Underline, resume on compatible settings if untouched, and ask which copy to keep if both PCs edited settings. All settings are synthetic. The test leaves installed extensions and Visual Studio accounts alone.

## Add a released version

After a release ships, run the same command with its tag and `-Capture`. This creates a new fixture directory and refuses to replace an existing one. Review the samples, add the tag to `CrossVersionRoamingTests.Releases`, and run the two-way check without `-Capture`. Keep the old tags in the suite. If the test adapter needs updating, preserve the released production code.

For actual delivery timing, also follow the [two-device check](../../Configuration/SERVICE.md#sync-across-editor-bar-versions).
