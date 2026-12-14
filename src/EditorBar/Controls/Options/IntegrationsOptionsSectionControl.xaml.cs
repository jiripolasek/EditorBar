// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Options;
using Microsoft.VisualStudio.Shell;
using Microsoft.Win32;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Presents device-specific external editor and terminal settings over the shared options draft.
/// </summary>
public partial class IntegrationsOptionsSectionControl
{
    private IntegrationsOptionsSectionEditor? _editor;
    private MachineConfiguration? _presentedMachine;

    /// <summary>
    /// Initializes a new instance of the <see cref="IntegrationsOptionsSectionControl" /> class.
    /// </summary>
    public IntegrationsOptionsSectionControl()
    {
        this.InitializeComponent();
    }

    /// <summary>Gets the supported terminal presets.</summary>
    public IEnumerable TerminalPresets => TerminalPresetCatalog.Supported;

    /// <summary>Gets or sets the external editor executable.</summary>
    public string ExternalEditorCommand
    {
        get => this.Editor.ExternalEditorCommand;
        set => this.Editor.ExternalEditorCommand = value;
    }

    /// <summary>Gets or sets the external editor arguments.</summary>
    public string ExternalEditorCommandArguments
    {
        get => this.Editor.ExternalEditorCommandArguments;
        set => this.Editor.ExternalEditorCommandArguments = value;
    }

    /// <summary>Gets or sets the selected terminal preset.</summary>
    public TerminalProfile SelectedTerminalProfile
    {
        get => TerminalPresetCatalog.NormalizeSupportedProfile(this.Editor.TerminalProfile);
        set => this.Editor.TerminalProfile = TerminalPresetCatalog.NormalizeSupportedProfile(value);
    }

    /// <summary>Gets a value indicating whether a custom terminal is selected.</summary>
    public bool IsCustomTerminalSelected => this.Editor.TerminalProfile == TerminalProfile.Custom;

    /// <summary>Gets a value indicating whether the selected preset owns its command.</summary>
    public bool IsTerminalPresetLocked => !this.IsCustomTerminalSelected;

    /// <summary>Gets or sets the presented terminal executable.</summary>
    public string TerminalCommandDisplay
    {
        get => this.IsCustomTerminalSelected
            ? this.Editor.TerminalCommand
            : this.CurrentTerminalPreset?.Command ?? string.Empty;
        set
        {
            if (this.IsCustomTerminalSelected)
            {
                this.Editor.TerminalCommand = value;
            }
        }
    }

    /// <summary>Gets or sets the presented terminal arguments.</summary>
    public string TerminalArgumentsDisplay
    {
        get => this.IsCustomTerminalSelected
            ? this.Editor.TerminalCommandArguments
            : this.CurrentTerminalPreset?.Arguments ?? string.Empty;
        set
        {
            if (this.IsCustomTerminalSelected)
            {
                this.Editor.TerminalCommandArguments = value;
            }
        }
    }

    /// <summary>Gets the selected terminal preset guidance.</summary>
    public string TerminalPresetDescription => this.CurrentTerminalPreset?.Description ??
        "Select a supported terminal preset.";

    private TerminalPresetDefinition? CurrentTerminalPreset =>
        TerminalPresetCatalog.Find(this.Editor.TerminalProfile);

    private IntegrationsOptionsSectionEditor Editor =>
        this._editor ?? throw new InvalidOperationException("Attach the Integrations options section before using it.");

    internal override void OnAttached()
    {
        this._editor = new IntegrationsOptionsSectionEditor(this.Coordinator);
        this._presentedMachine = null;
        this.DataContext = this;
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var machine = this.Coordinator.Draft.Machine;
        if (machine == this._presentedMachine)
        {
            return;
        }

        this._presentedMachine = machine;
        this.RaiseIntegrationProperties();
    }

    internal override void OnDetached()
    {
        this.DataContext = null;
        this._presentedMachine = null;
        this._editor = null;
    }

    private static OpenFileDialog CreateExecutableDialog(string title) => new()
    {
        CheckFileExists = true,
        CheckPathExists = true,
        Filter = "Executable files (*.exe;*.cmd;*.bat)|*.exe;*.cmd;*.bat|All files (*.*)|*.*",
        Multiselect = false,
        Title = title,
    };

    private void BrowseExternalEditorButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var dialog = CreateExecutableDialog("Select external editor executable");
        if (dialog.ShowDialog() == true)
        {
            this.ExternalEditorCommand = dialog.FileName;
        }
    }

    private void BrowseTerminalButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!this.IsCustomTerminalSelected)
        {
            return;
        }

        var dialog = CreateExecutableDialog("Select terminal executable");
        if (dialog.ShowDialog() == true)
        {
            this.TerminalCommandDisplay = dialog.FileName;
        }
    }

    private void RaiseIntegrationProperties()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.RaisePropertyChanged(
            nameof(this.ExternalEditorCommand),
            nameof(this.ExternalEditorCommandArguments),
            nameof(this.SelectedTerminalProfile),
            nameof(this.IsCustomTerminalSelected),
            nameof(this.IsTerminalPresetLocked),
            nameof(this.TerminalCommandDisplay),
            nameof(this.TerminalArgumentsDisplay),
            nameof(this.TerminalPresetDescription));
    }
}
