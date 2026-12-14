// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using JPSoftworks.EditorBar.Options;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Edits device-specific external editor and terminal settings in the shared options draft.
/// </summary>
internal sealed class IntegrationsOptionsSectionEditor
{
    private readonly OptionsDialogCoordinator _coordinator;

    internal IntegrationsOptionsSectionEditor(OptionsDialogCoordinator coordinator)
    {
        this._coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
    }

    internal string ExternalEditorCommand
    {
        get => this.Machine.ExternalEditorCommand ?? string.Empty;
        set => this.SetString(
            this.Machine.ExternalEditorCommand,
            value,
            (machine, newValue) => machine with { ExternalEditorCommand = newValue });
    }

    internal string ExternalEditorCommandArguments
    {
        get => this.Machine.ExternalEditorCommandArguments ?? string.Empty;
        set => this.SetString(
            this.Machine.ExternalEditorCommandArguments,
            value,
            (machine, newValue) => machine with { ExternalEditorCommandArguments = newValue });
    }

    internal TerminalProfile TerminalProfile
    {
        get => this.Machine.TerminalProfile;
        set
        {
            if (this.Machine.TerminalProfile == value)
            {
                return;
            }

            this.UpdateMachine(machine => machine with { TerminalProfile = value });
        }
    }

    internal string TerminalCommand
    {
        get => this.Machine.TerminalCommand ?? string.Empty;
        set => this.SetString(
            this.Machine.TerminalCommand,
            value,
            (machine, newValue) => machine with { TerminalCommand = newValue });
    }

    internal string TerminalCommandArguments
    {
        get => this.Machine.TerminalCommandArguments ?? string.Empty;
        set => this.SetString(
            this.Machine.TerminalCommandArguments,
            value,
            (machine, newValue) => machine with { TerminalCommandArguments = newValue });
    }

    private MachineConfiguration Machine => this._coordinator.Draft.Machine;

    private void SetString(
        string? currentValue,
        string? newValue,
        Func<MachineConfiguration, string, MachineConfiguration> update)
    {
        var value = newValue ?? string.Empty;
        if (string.Equals(currentValue ?? string.Empty, value, StringComparison.Ordinal))
        {
            return;
        }

        this.UpdateMachine(machine => update(machine, value));
    }

    private void UpdateMachine(Func<MachineConfiguration, MachineConfiguration> update)
    {
        this._coordinator.UpdateDraft(draft => draft with { Machine = update(draft.Machine) });
    }
}
