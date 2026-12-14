// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.IO;
using System.Windows;
using JPSoftworks.EditorBar.Configuration;
using Microsoft.VisualStudio.Shell;
using Microsoft.Win32;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Presents portable draft transfer and machine-local diagnostics.
/// </summary>
public partial class AdvancedOptionsSectionControl
{
    private const string SettingsFilter = "Editor Bar settings (*.editorbar.json)|*.editorbar.json|JSON files (*.json)|*.json|All files (*.*)|*.*";

    private AdvancedOptionsSectionEditor? _editor;
    private MachineConfiguration? _presentedMachine;
    private PortableConfiguration? _presentedPortable;
    private string _transferStatus = string.Empty;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdvancedOptionsSectionControl" /> class.
    /// </summary>
    public AdvancedOptionsSectionControl()
    {
        this.InitializeComponent();
    }

    /// <summary>Gets or sets a value indicating whether device-local diagnostics are enabled.</summary>
    public bool DebugMode
    {
        get => this.Editor.DebugMode;
        set => this.Editor.DebugMode = value;
    }

    /// <summary>Gets a concise summary of the current portable draft.</summary>
    public string PortableSummary
    {
        get
        {
            var portable = this.Coordinator.Draft.Portable;
            var profileCount = portable.Profiles.IsDefault ? 0 : portable.Profiles.Length;
            var ruleCount = portable.Rules.IsDefault ? 0 : portable.Rules.Length;
            return $"{profileCount} {Pluralize(profileCount, "layout", "layouts")}, {ruleCount} {Pluralize(ruleCount, "file type rule", "file type rules")}";
        }
    }

    /// <summary>Gets the result of the latest interactive transfer.</summary>
    public string TransferStatus => this._transferStatus;

    private AdvancedOptionsSectionEditor Editor =>
        this._editor ?? throw new InvalidOperationException("Attach the Advanced options section before using it.");

    internal override void OnAttached()
    {
        this._editor = new AdvancedOptionsSectionEditor(this.Coordinator);
        this._presentedMachine = null;
        this._presentedPortable = null;
        this._transferStatus = string.Empty;
        this.DataContext = this;
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var draft = this.Coordinator.Draft;
        if (draft.Machine != this._presentedMachine)
        {
            this._presentedMachine = draft.Machine;
            this.RaisePropertyChanged(nameof(this.DebugMode));
        }

        if (draft.Portable != this._presentedPortable)
        {
            this._presentedPortable = draft.Portable;
            this.RaisePropertyChanged(nameof(this.PortableSummary));
        }
    }

    internal override void OnDetached()
    {
        this.DataContext = null;
        this._presentedMachine = null;
        this._presentedPortable = null;
        this._transferStatus = string.Empty;
        this._editor = null;
    }

    private static string Pluralize(int count, string singular, string plural) => count == 1 ? singular : plural;

    private void ExportButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var dialog = new SaveFileDialog
        {
            AddExtension = true,
            DefaultExt = ".editorbar.json",
            FileName = "EditorBar.settings.editorbar.json",
            Filter = SettingsFilter,
            OverwritePrompt = true,
            Title = "Export Editor Bar portable settings",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            this.Editor.ExportPortable(dialog.FileName);
            this.SetTransferStatus("Portable settings exported.");
        }
        catch (Exception exception)
        {
            this.Coordinator.ReportFailure(exception);
            this.SetTransferStatus("Editor Bar could not export the selected file.");
        }
    }

    private void ImportButton_OnClick(object sender, System.Windows.RoutedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var dialog = new OpenFileDialog
        {
            CheckFileExists = true,
            CheckPathExists = true,
            Filter = SettingsFilter,
            Multiselect = false,
            Title = "Import Editor Bar portable settings",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            if (!this.Editor.ImportPortable(File.ReadAllText(dialog.FileName), this.ConfirmReplaceDraft))
            {
                this.SetTransferStatus("Import cancelled. Your edits are unchanged.");
                return;
            }

            this.SetTransferStatus("Portable settings imported into this dialog. Choose Apply to save them.");
        }
        catch (Exception exception)
        {
            this.Coordinator.ReportFailure(exception);
            this.SetTransferStatus("The selected file is not a valid Editor Bar portable settings file.");
        }
    }

    private bool ConfirmReplaceDraft() => MessageBox.Show(
        Window.GetWindow(this),
        "Replace your unsaved layouts, file type rules and general settings with the imported settings?",
        "Import Editor Bar Settings",
        MessageBoxButton.YesNo,
        MessageBoxImage.Warning,
        MessageBoxResult.No) == MessageBoxResult.Yes;

    private void SetTransferStatus(string status)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (string.Equals(this._transferStatus, status, StringComparison.Ordinal))
        {
            return;
        }

        this._transferStatus = status;
        this.RaisePropertyChanged(nameof(this.TransferStatus));
    }
}
