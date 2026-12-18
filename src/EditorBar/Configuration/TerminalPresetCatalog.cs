// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Defines the terminal presets supported by the external-process launcher.
/// </summary>
internal static class TerminalPresetCatalog
{
    internal const string DefaultTerminalCommand = "wt.exe";
    internal const string DefaultTerminalArguments = "-d \"$(WorkingDirectory)\"";

    private static readonly ImmutableArray<TerminalPresetDefinition> SupportedPresets = ImmutableArray.Create<TerminalPresetDefinition>(
        new(
            TerminalProfile.WindowsTerminal,
            "Windows Terminal",
            DefaultTerminalCommand,
            DefaultTerminalArguments,
            "Uses Windows Terminal and falls back to cmd.exe if Windows Terminal is unavailable.",
            false),
        new(
            TerminalProfile.CommandPrompt,
            "Command Prompt",
            "cmd.exe",
            string.Empty,
            "Starts cmd.exe in the resolved working directory.",
            false),
        new(
            TerminalProfile.WindowsPowerShell,
            "Windows PowerShell",
            "powershell.exe",
            "-NoExit",
            "Starts Windows PowerShell and keeps the shell open in the resolved working directory.",
            false),
        new(
            TerminalProfile.PowerShell,
            "PowerShell (pwsh)",
            "pwsh.exe",
            "-NoExit",
            "Starts PowerShell (pwsh) and keeps the shell open in the resolved working directory.",
            false),
        new(
            TerminalProfile.DeveloperPowerShell,
            "Developer PowerShell",
            "powershell.exe",
            "-NoExit -ExecutionPolicy Bypass -Command \"& '<Launch-VsDevShell.ps1>'; Set-Location -LiteralPath '$(WorkingDirectory)'\"",
            "Starts Developer PowerShell for the current Visual Studio installation, then switches to the resolved working directory.",
            false),
        new(
            TerminalProfile.Custom,
            "Custom",
            string.Empty,
            string.Empty,
            "Use a custom executable and arguments. $(WorkingDirectory) and $(ItemPath) placeholders are supported.",
            true));

    internal static ImmutableArray<TerminalPresetDefinition> Supported => SupportedPresets;

    internal static TerminalProfile NormalizeSupportedProfile(TerminalProfile profile) =>
        profile == TerminalProfile.VisualStudioIntegratedTerminal
            ? TerminalProfile.WindowsTerminal
            : profile;

    internal static TerminalPresetDefinition? Find(TerminalProfile profile)
    {
        profile = NormalizeSupportedProfile(profile);
        foreach (var preset in SupportedPresets)
        {
            if (preset.Profile == profile)
            {
                return preset;
            }
        }

        return null;
    }

    internal static TerminalPresetDefinition Get(TerminalProfile profile) =>
        Find(profile) ?? throw new ArgumentOutOfRangeException(nameof(profile));
}
