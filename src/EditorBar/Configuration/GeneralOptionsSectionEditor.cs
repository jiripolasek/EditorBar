// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Projects the global options section onto the latest shared configuration draft.
/// </summary>
internal sealed class GeneralOptionsSectionEditor
{
    private readonly OptionsDialogCoordinator _coordinator;

    internal GeneralOptionsSectionEditor(OptionsDialogCoordinator coordinator)
    {
        this._coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
    }

    internal bool Enabled
    {
        get => this.General.Enabled;
        set => this.SetValue(this.General.Enabled, value, general => general with { Enabled = value });
    }

    internal bool DisplayInDiffViews
    {
        get => this.General.DisplayInDiffViews;
        set => this.SetValue(this.General.DisplayInDiffViews, value, general => general with { DisplayInDiffViews = value });
    }

    internal bool DisplayInAuxiliaryDocuments
    {
        get => this.General.DisplayInAuxiliaryDocuments;
        set => this.SetValue(this.General.DisplayInAuxiliaryDocuments, value, general => general with { DisplayInAuxiliaryDocuments = value });
    }

    internal bool DisplayInNonEditableDocuments
    {
        get => this.General.DisplayInNonEditableDocuments;
        set => this.SetValue(this.General.DisplayInNonEditableDocuments, value, general => general with { DisplayInNonEditableDocuments = value });
    }

    internal bool DisplayInBlame
    {
        get => this.General.DisplayInBlame;
        set => this.SetValue(this.General.DisplayInBlame, value, general => general with { DisplayInBlame = value });
    }

    internal bool DisplayInTempFiles
    {
        get => this.General.DisplayInTempFiles;
        set => this.SetValue(this.General.DisplayInTempFiles, value, general => general with { DisplayInTempFiles = value });
    }

    private GeneralConfiguration General => this._coordinator.Draft.Portable.General;

    internal void SetStructureChoice(StructureFeature feature, OutlineFormat? language, bool? enabled)
    {
        this._coordinator.UpdateDraft(draft => draft with
        {
            Portable = draft.Portable.WithChoice(feature, language, enabled)
        });
    }

    private void SetValue(bool currentValue, bool newValue, Func<GeneralConfiguration, GeneralConfiguration> update)
    {
        if (currentValue == newValue)
        {
            return;
        }

        this._coordinator.UpdateDraft(
            draft => draft with
            {
                Portable = draft.Portable with
                {
                    General = update(draft.Portable.General),
                },
            });
    }
}
