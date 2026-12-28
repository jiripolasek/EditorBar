// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using JPSoftworks.EditorBar.Configuration;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Edits the global enable and document-eligibility slice of the shared options draft.
/// </summary>
public partial class GeneralOptionsSectionControl
{
    private GeneralOptionsSectionEditor? _editor;
    private GeneralConfiguration? _presentedConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="GeneralOptionsSectionControl" /> class.
    /// </summary>
    public GeneralOptionsSectionControl()
    {
        this.InitializeComponent();
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar is globally enabled.
    /// </summary>
    public bool Enabled
    {
        get => this.Editor.Enabled;
        set => this.Editor.Enabled = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar may appear in comparison views.
    /// </summary>
    public bool DisplayInDiffViews
    {
        get => this.Editor.DisplayInDiffViews;
        set => this.Editor.DisplayInDiffViews = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar may appear in auxiliary document views.
    /// </summary>
    public bool DisplayInAuxiliaryDocuments
    {
        get => this.Editor.DisplayInAuxiliaryDocuments;
        set => this.Editor.DisplayInAuxiliaryDocuments = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar may appear in non-editable documents.
    /// </summary>
    public bool DisplayInNonEditableDocuments
    {
        get => this.Editor.DisplayInNonEditableDocuments;
        set => this.Editor.DisplayInNonEditableDocuments = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar may appear in annotation and blame views.
    /// </summary>
    public bool DisplayInBlame
    {
        get => this.Editor.DisplayInBlame;
        set => this.Editor.DisplayInBlame = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether Editor Bar may appear for temporary files.
    /// </summary>
    public bool DisplayInTempFiles
    {
        get => this.Editor.DisplayInTempFiles;
        set => this.Editor.DisplayInTempFiles = value;
    }

    private GeneralOptionsSectionEditor Editor =>
        this._editor ?? throw new InvalidOperationException("Attach the General options section before using it.");

    internal override void OnAttached()
    {
        this._editor = new GeneralOptionsSectionEditor(this.Coordinator);
        this._presentedConfiguration = null;
        this.DataContext = this;
    }

    internal override void OnCoordinatorChangedOnUIThread()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var configuration = this.Coordinator.Draft.Portable.General;
        if (configuration == this._presentedConfiguration)
        {
            return;
        }

        this._presentedConfiguration = configuration;
        this.RaisePropertyChanged(
            nameof(this.Enabled),
            nameof(this.DisplayInDiffViews),
            nameof(this.DisplayInAuxiliaryDocuments),
            nameof(this.DisplayInNonEditableDocuments),
            nameof(this.DisplayInBlame),
            nameof(this.DisplayInTempFiles));
    }

    internal override void OnDetached()
    {
        this.DataContext = null;
        this._presentedConfiguration = null;
        this._editor = null;
    }
}
