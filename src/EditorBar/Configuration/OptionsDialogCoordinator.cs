// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;

namespace JPSoftworks.EditorBar.Configuration;

/// <summary>
/// Owns one shared options transaction and the internal navigation state for one dialog lifetime.
/// </summary>
internal sealed class OptionsDialogCoordinator : IDisposable
{
    private static readonly ImmutableArray<OptionsSection> OrderedSections = CreateOrderedSections();

    private readonly OptionsEditingSession _session;
    private readonly ConfigurationService _service;
    private readonly Action<Exception> _reportFailure;
    private readonly object _gate = new();
    private OptionsSection _selectedSection = OptionsSection.Designer;
    private bool _disposed;

    internal OptionsDialogCoordinator(
        ConfigurationService service,
        Action<Exception> reportFailure,
        EditorBarRow? row = null,
        EditorFileContext? file = null,
        FileTypeCatalog? catalog = null,
        RoamingSettings? roaming = null)
    {
        this._reportFailure = reportFailure ?? throw new ArgumentNullException(nameof(reportFailure));
        this._service = service ?? throw new ArgumentNullException(nameof(service));
        this._session = new OptionsEditingSession(service, reportFailure);
        this.ProfilesEditor = new ProfilesOptionsSectionEditor(this);
        this.File = file;
        this.Catalog = catalog ?? FileTypeCatalog.Fallback;
        this.MatchingEditor = new MatchingOptionsSectionEditor(this);
        if (row?.Find(this.Draft.Portable) != null)
        {
            this.ProfilesEditor.TrySelectProfile(row.ProfileId);
            this.InitialRow = row.Key;
        }
        else if (this.MatchingEditor.ActiveRule is { } rule)
        {
            this.ProfilesEditor.TrySelectProfile(rule.ProfileId);
        }

        this._session.Changed += this.OnSessionChanged;
        this.Roaming = roaming;
        if (roaming != null)
        {
            roaming.StatusChanged += this.OnSessionChanged;
        }
    }

    internal event EventHandler? Changed;

    internal static ImmutableArray<OptionsSection> Sections => OrderedSections;

    internal static ImmutableArray<OptionsSectionDefinition> SectionDefinitions => OptionsSectionDefinition.Ordered;

    internal RoamingSettings? Roaming { get; }

    internal ProfilesOptionsSectionEditor ProfilesEditor { get; }

    internal MatchingOptionsSectionEditor MatchingEditor { get; }

    internal EditorFileContext? File { get; }

    internal FileTypeCatalog Catalog { get; }

    internal LayoutRowKey? InitialRow { get; }

    internal ImmutableHashSet<ToolboxCategory> CollapsedToolboxGroups => this._service.Current.Configuration.State.CollapsedToolboxGroups;

    internal async Task SetToolboxGroupsExpandedAsync(ImmutableArray<ToolboxCategory> categories, bool expanded)
    {
        this.RequireActive();
        try
        {
            await this._service.UpdateApplicationStateAsync(state => state with
            {
                CollapsedToolboxGroups = expanded
                    ? state.CollapsedToolboxGroups.Except(categories)
                    : state.CollapsedToolboxGroups.Union(categories),
            }).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            this.ReportFailure(exception);
        }
    }

    internal OptionsSection SelectedSection
    {
        get
        {
            lock (this._gate)
            {
                this.RequireActive();
                return this._selectedSection;
            }
        }
    }

    internal ConfigurationDraft Draft
    {
        get
        {
            this.RequireActive();
            return this._session.Draft;
        }
    }

    internal ImmutableArray<ConfigurationValidationError> ValidationErrors
    {
        get
        {
            this.RequireActive();
            return this._session.ValidationErrors;
        }
    }

    internal bool IsDirty
    {
        get
        {
            this.RequireActive();
            return this._session.IsDirty;
        }
    }

    internal bool IsPortableDirty => this._session.IsPortableDirty;

    internal ContextLabelSettings GlobalBranchRules
    {
        get => this.Draft.Portable.GitBranch;
        set => this.UpdateDraft(draft => draft with { Portable = draft.Portable with { GitBranch = value } });
    }

    internal SettingsSyncMode SavedSettingsSync => this._session.Baseline.Configuration.Machine.SettingsSync;

    internal bool IsSyncChangePending => this.Draft.Machine.SettingsSync != this.SavedSettingsSync;

    internal bool IsBusy
    {
        get
        {
            this.RequireActive();
            return this._session.IsBusy;
        }
    }

    internal bool CanApply
    {
        get
        {
            this.RequireActive();
            return this._session.CanApply;
        }
    }

    internal void SelectLayout(string? profileId)
    {
        if (this.ProfilesEditor.TrySelectProfile(profileId))
        {
            this.RaiseChanged();
        }
    }

    internal void NavigateTo(OptionsSection section)
    {
        if (!Enum.IsDefined(typeof(OptionsSection), section))
        {
            throw new ArgumentOutOfRangeException(nameof(section));
        }

        var changed = false;
        lock (this._gate)
        {
            this.RequireActive();
            if (this._selectedSection != section)
            {
                if (section == OptionsSection.Matching && this._selectedSection is OptionsSection.Designer or OptionsSection.Profiles)
                {
                    this.MatchingEditor.SelectRuleForLayout();
                }

                this._selectedSection = section;
                changed = true;
            }
        }

        if (changed)
        {
            this.RaiseChanged();
        }
    }

    internal void UpdateDraft(Func<ConfigurationDraft, ConfigurationDraft> update)
    {
        this.RequireActive();
        this._session.UpdateDraft(update);
    }

    internal bool NavigateToFirstError()
    {
        this.RequireActive();
        var errors = this._session.ValidationErrors;
        if (errors.IsEmpty)
        {
            return false;
        }

        this.NavigateTo(GetSection(errors[0]));
        return true;
    }

    internal async Task<ConfigurationSnapshot> ApplyAsync(CancellationToken cancellationToken = default)
    {
        this.RequireActive();
        try
        {
            return await this._session.ApplyAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConfigurationValidationException)
        {
            this.NavigateToFirstError();
            throw;
        }
    }

    internal void Cancel()
    {
        this.RequireActive();
        this._session.Cancel();
    }

    internal Task<ConfigurationSnapshot> RefreshAsync(CancellationToken cancellationToken = default)
    {
        this.RequireActive();
        return this._session.RefreshAsync(cancellationToken);
    }

    internal Task<ConfigurationSnapshot> ReloadAndDiscardChangesAsync(CancellationToken cancellationToken = default)
    {
        this.RequireActive();
        return this._session.ReloadAndDiscardChangesAsync(cancellationToken);
    }

    internal Task<ConfigurationSnapshot> ResolveRoamingAsync(RoamingStatus expected, bool useSynced)
    {
        this.RequireActive();
        var roaming = this.Roaming ?? throw new InvalidOperationException("Settings sync is unavailable.");
        return this._session.ResolveRoamingAsync(roaming, expected, useSynced);
    }

    internal void ReportFailure(Exception exception)
    {
        if (exception == null)
        {
            throw new ArgumentNullException(nameof(exception));
        }

        try
        {
            this._reportFailure(exception);
        }
        catch (Exception)
        {
            // Diagnostic failures cannot change an options UI or persistence outcome.
        }
    }

    public void Dispose()
    {
        lock (this._gate)
        {
            if (this._disposed)
            {
                return;
            }

            this._disposed = true;
            this._session.Changed -= this.OnSessionChanged;
            if (this.Roaming != null)
            {
                this.Roaming.StatusChanged -= this.OnSessionChanged;
            }
        }
    }

    private static ImmutableArray<OptionsSection> CreateOrderedSections()
    {
        var builder = ImmutableArray.CreateBuilder<OptionsSection>(OptionsSectionDefinition.Ordered.Length);
        foreach (var definition in OptionsSectionDefinition.Ordered)
        {
            builder.Add(definition.Section);
        }

        return builder.MoveToImmutable();
    }

    private static OptionsSection GetSection(ConfigurationValidationError error)
    {
        if (error.Scope == ConfigurationScope.Machine)
        {
            return string.IsNullOrEmpty(error.Path) ||
                IsPathOrChild(error.Path, "SchemaVersion") ||
                IsPathOrChild(error.Path, "DebugMode") ||
                IsPathOrChild(error.Path, "SettingsSync")
                ? OptionsSection.Advanced
                : OptionsSection.Integrations;
        }

        if (error.Scope != ConfigurationScope.Portable)
        {
            return OptionsSection.Advanced;
        }

        if (IsPathOrChild(error.Path, "General"))
        {
            return OptionsSection.General;
        }

        if (IsProfileLayoutsPath(error.Path) || IsPathOrChild(error.Path, "GitBranch"))
        {
            return OptionsSection.Designer;
        }

        if (IsPathOrChild(error.Path, "Profiles") ||
            IsPathOrChild(error.Path, "DefaultProfileId"))
        {
            return OptionsSection.Profiles;
        }

        if (IsPathOrChild(error.Path, "Rules"))
        {
            return OptionsSection.Matching;
        }

        return OptionsSection.Advanced;
    }

    private static bool IsPathOrChild(string path, string root) =>
        string.Equals(path, root, StringComparison.Ordinal) ||
        path.StartsWith(root + ".", StringComparison.Ordinal) ||
        path.StartsWith(root + "[", StringComparison.Ordinal);

    private static bool IsProfileLayoutsPath(string path) =>
        path.StartsWith("Profiles[", StringComparison.Ordinal) &&
        path.IndexOf("].Layouts", StringComparison.Ordinal) >= 0;

    private void OnSessionChanged(object? sender, EventArgs e) => this.RaiseChanged();

    private void RequireActive()
    {
        lock (this._gate)
        {
            if (this._disposed)
            {
                throw new ObjectDisposedException(nameof(OptionsDialogCoordinator));
            }
        }
    }

    private void RaiseChanged()
    {
        EventHandler? handlers;
        lock (this._gate)
        {
            if (this._disposed)
            {
                return;
            }

            handlers = this.Changed;
        }

        if (handlers == null)
        {
            return;
        }

        foreach (EventHandler handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, EventArgs.Empty);
            }
            catch (Exception exception)
            {
                this.ReportFailure(exception);
            }
        }
    }
}
