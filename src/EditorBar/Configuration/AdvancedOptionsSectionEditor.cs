// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using JPSoftworks.EditorBar.Configuration.Persistence;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Edits local preferences and transfers portable settings through the shared options draft.
/// </summary>
internal sealed class AdvancedOptionsSectionEditor
{
    private readonly OptionsDialogCoordinator _coordinator;

    internal AdvancedOptionsSectionEditor(OptionsDialogCoordinator coordinator)
    {
        this._coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
    }

    internal bool SyncSettings
    {
        get => this._coordinator.Draft.Machine.SettingsSync != SettingsSyncMode.Disabled;
        set
        {
            if (value == this.SyncSettings)
            {
                return;
            }

            var mode = (value, this._coordinator.SavedSettingsSync) switch
            {
                (false, _) => SettingsSyncMode.Disabled,
                (true, SettingsSyncMode.Automatic) => SettingsSyncMode.Automatic,
                _ => SettingsSyncMode.Enabled,
            };
            this._coordinator.UpdateDraft(draft => draft with { Machine = draft.Machine with { SettingsSync = mode } });
        }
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

    internal string GetSyncStatusText(RoamingState? state) => state switch
    {
        _ when this._coordinator.IsSyncChangePending => "Choose Apply or OK to save your sync preference on this device.",
        _ when !this.SyncSettings => "Sync is off on this device. Your settings stay on this PC.",
        RoamingState.Checking or RoamingState.LocalOnly => "Checking Visual Studio settings...",
        RoamingState.Disabled => "Sync is paused because settings sync is turned off in Visual Studio.",
        RoamingState.Waiting => "Sync starts when you save a change or Visual Studio delivers settings from another device.",
        RoamingState.Unpublished => "No synced copy is available yet. Your next change to portable settings will start sync.",
        RoamingState.Current when this._coordinator.Draft.Portable.HasUnknownSettings =>
            "Some synced settings require a newer version of Editor Bar. They are preserved but do not apply on this PC.",
        RoamingState.Current => "Saved settings match the Visual Studio copy on this PC.",
        RoamingState.Conflict when this._coordinator.IsDirty => "Apply or discard your edits before choosing which settings to sync.",
        RoamingState.Conflict => "Sync paused. This PC and Visual Studio have different settings. Choose which copy to keep.",
        RoamingState.UpdateRequired => "Settings sync paused. Another device is using a newer version of Editor Bar. " +
            "Update Editor Bar on this PC to resume sync.\n\n" +
            "Your local settings are safe. Changes you make here stay on this PC until sync resumes.",
        RoamingState.Invalid => "Sync paused. Editor Bar could not read the synced settings. Your local settings are unchanged.",
        _ => "Settings sync is unavailable. Reopen Editor Bar Settings to retry. Local settings still work.",
    };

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
