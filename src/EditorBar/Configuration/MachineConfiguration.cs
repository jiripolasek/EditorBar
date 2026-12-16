// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Device-specific tools, diagnostics and sync preferences.
/// </summary>
internal sealed record MachineConfiguration(
    int SchemaVersion,
    string? ExternalEditorCommand,
    string? ExternalEditorCommandArguments,
    TerminalProfile TerminalProfile,
    string? TerminalCommand,
    string? TerminalCommandArguments,
    bool DebugMode,
    SettingsSyncMode SettingsSync = SettingsSyncMode.Automatic);
