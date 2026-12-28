// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using JPSoftworks.EditorBar.Configuration;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Composes every internal Editor Bar options section around one shared dialog coordinator.
/// </summary>
public sealed class EditorBarOptionsControl : UserControl, IDisposable
{
    private readonly OptionsShellControl _shell = new();
    private readonly GeneralOptionsSectionControl _general = new();
    private readonly LanguagesOptionsSectionControl _languages = new();
    private readonly ProfilesOptionsSectionControl _profiles = new();
    private readonly DesignerOptionsSectionControl _designer = new();
    private readonly MatchingOptionsSectionControl _matching = new();
    private readonly IntegrationsOptionsSectionControl _integrations = new();
    private readonly AdvancedOptionsSectionControl _advanced = new();
    private readonly IReadOnlyDictionary<OptionsSection, FrameworkElement> _sectionContents;
    private readonly OptionsSectionControlBase[] _sections;
    private OptionsDialogCoordinator? _coordinator;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditorBarOptionsControl" /> class.
    /// </summary>
    public EditorBarOptionsControl()
    {
        this._sections =
        [
            this._general,
            this._languages,
            this._profiles,
            this._designer,
            this._matching,
            this._integrations,
            this._advanced,
        ];
        this._sectionContents = new Dictionary<OptionsSection, FrameworkElement>
        {
            [OptionsSection.General] = this._general,
            [OptionsSection.Languages] = this._languages,
            [OptionsSection.Profiles] = this._profiles,
            [OptionsSection.Designer] = this._designer,
            [OptionsSection.Matching] = this._matching,
            [OptionsSection.Integrations] = this._integrations,
            [OptionsSection.Advanced] = this._advanced,
        };
        this.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        this.VerticalContentAlignment = VerticalAlignment.Stretch;
        AutomationProperties.SetName(this, "Editor Bar options");
        this.Content = this._shell;
    }

    internal void Attach(OptionsDialogCoordinator coordinator)
    {
        this.Dispatcher.VerifyAccess();
        this.RequireNotDisposed();
        if (coordinator == null)
        {
            throw new ArgumentNullException(nameof(coordinator));
        }

        if (this._coordinator != null)
        {
            throw new InvalidOperationException("The Editor Bar options control is already attached.");
        }

        var attachedSections = 0;
        try
        {
            foreach (var section in this._sections)
            {
                section.Attach(coordinator);
                attachedSections++;
            }

            this._shell.Attach(coordinator, this._sectionContents);
            this._coordinator = coordinator;
        }
        catch (Exception)
        {
            this._shell.Detach();
            for (var index = attachedSections - 1; index >= 0; index--)
            {
                this._sections[index].Detach();
            }

            throw;
        }
    }

    internal bool TryCommitPendingEdit()
    {
        this.Dispatcher.VerifyAccess();
        this.RequireAttached();
        return this._shell.TryCommitPendingEdit();
    }

    internal void Detach()
    {
        this.Dispatcher.VerifyAccess();
        if (this._coordinator == null)
        {
            return;
        }

        this._shell.Detach();
        for (var index = this._sections.Length - 1; index >= 0; index--)
        {
            this._sections[index].Detach();
        }

        this._coordinator = null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this.Dispatcher.VerifyAccess();
        if (this._disposed)
        {
            return;
        }

        this.Detach();
        foreach (var section in this._sections)
        {
            section.Dispose();
        }

        this._shell.Dispose();
        this._disposed = true;
    }

    private void RequireAttached()
    {
        this.RequireNotDisposed();
        if (this._coordinator == null)
        {
            throw new InvalidOperationException("Attach the Editor Bar options control before using it.");
        }
    }

    private void RequireNotDisposed()
    {
        if (this._disposed)
        {
            throw new ObjectDisposedException(nameof(EditorBarOptionsControl));
        }
    }
}
