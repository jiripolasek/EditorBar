# Editor Bar 5.0 compatibility samples

These are fixed inputs for future readers. Preserve them when changing the writer or adding a new schema. Add samples for later releases separately.

- `portable.json` contains two layouts. The `.cs` and `.csx` extensions and the `CSharp` content type share a layout with two top rows, custom colors and per-element settings.
- `machine.json` contains synthetic paths and arguments for a custom editor and terminal. These values stay local.
- `disabled.vssettings` contains the Editor Bar category exported from Visual Studio 2026 in an isolated profile. All unrelated categories were removed.

The v5 .NET Framework serializer wrote both JSON documents. The compatibility tests read these files directly, and the VSIX check verifies the registration against the exported category.
