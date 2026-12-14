// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Edits machine diagnostics and transfers portable settings through the shared options draft.
/// </summary>
internal sealed class AdvancedOptionsSectionEditor
{
    private readonly OptionsDialogCoordinator _coordinator;

    internal AdvancedOptionsSectionEditor(OptionsDialogCoordinator coordinator)
    {
        this._coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
    }

    internal bool DebugMode
    {
        get => this._coordinator.Draft.Machine.DebugMode;
        set
        {
            if (this._coordinator.Draft.Machine.DebugMode == value)
            {
                return;
            }

            this._coordinator.UpdateDraft(
                draft => draft with { Machine = draft.Machine with { DebugMode = value } });
        }
    }

    internal string ExportPortable() =>
        ConfigurationJsonSerializer.SerializePortable(this._coordinator.Draft.Portable);

    internal void ExportPortable(string path) => FileConfigurationStore.WritePortableFile(path, this.ExportPortable());

    internal bool ImportPortable(string contents, Func<bool>? confirmReplace = null)
    {
        var portable = ConfigurationJsonSerializer.DeserializePortable(contents);
        if (this._coordinator.IsPortableDirty && confirmReplace?.Invoke() != true)
        {
            return false;
        }

        this._coordinator.UpdateDraft(draft => draft with { Portable = portable });
        return true;
    }
}
