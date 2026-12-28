// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Controls;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Threading;

namespace JPSoftworks.EditorBar.Services;

/// <summary>Shares the active profile, workspace and structure provider across a view's editor bars.</summary>
internal sealed class EditorBarViewSession : IDisposable
{
    private readonly IWpfTextView _view;
    private readonly JoinableTaskFactory _factory;
    private readonly IStructureProviderService _providers;
    private readonly Dictionary<EditorBarSurface, List<EditorBarControl>> _controls = new();
    private ITextDocument? _document;
    private EditorBarViewModel? _model;
    private bool _disposed;

    internal EditorBarViewSession(IWpfTextView view, JoinableTaskFactory factory, IStructureProviderService providers)
    {
        this._view = view;
        this._factory = factory;
        this._providers = providers;
        view.Closed += this.OnClosed;
        view.GotAggregateFocus += this.OnFocus;
        view.TextBuffer.ContentTypeChanged += this.OnContentTypeChanged;
        ConfigurationHost.SettingsChanged += this.OnSettingsChanged;
        this.Resolve();
    }

    internal static event Action<IWpfTextView>? Focused;

    internal event EventHandler? Changed;

    internal bool IsSupported { get; set; }

    internal EditorBarProfile? Profile { get; private set; }

    internal IEnumerable<EditorBarControl> Controls => this._controls.Values.SelectMany(rows => rows);

    internal IReadOnlyList<EditorBarControl> CreateRows(EditorBarSurface surface)
    {
        if (this._disposed || this._document == null || this.Profile == null)
        {
            return Array.Empty<EditorBarControl>();
        }

        var controls = new List<EditorBarControl>();
        var settings = ConfigurationHost.Current;
        var language = OutlineStructureProviderFactory.GetWindowFormat(this._view);
        var showStructure = settings.Portable.IsEnabled(StructureFeature.Breadcrumbs, language);
        var showOutline = settings.Portable.IsEnabled(StructureFeature.Outline, language);
        try
        {
            foreach (var row in this.Profile.Layouts.GetRows(surface))
            {
                var layout = new RowLayout(row, settings.Machine, showStructure, showOutline);
                if (!layout.IsDisplayed)
                {
                    continue;
                }

                this._model ??= new EditorBarViewModel(this._view, this._document, this._factory, this._providers, this.Profile);
                var key = new LayoutRowKey(surface, row.Id);
                controls.Add(new EditorBarControl(this._view, this._factory, this._model, key, layout));
            }

            if (controls.Count > 0)
            {
                this._controls.Add(surface, controls);
            }

            return controls;
        }
        catch
        {
            this.DisposeControls(controls);
            throw;
        }
    }

    internal void ReleaseRows(EditorBarSurface surface)
    {
        if (this._controls.TryGetValue(surface, out var controls))
        {
            this._controls.Remove(surface);
            this.DisposeControls(controls);
        }
    }

    private void DisposeControls(List<EditorBarControl> controls)
    {
        foreach (var control in controls)
        {
            control.Dispose();
        }

        if (this._controls.Count == 0)
        {
            this._model?.Dispose();
            this._model = null;
        }
    }

    public void Dispose()
    {
        if (this._disposed)
        {
            return;
        }

        this._disposed = true;
        this._view.Closed -= this.OnClosed;
        this._view.GotAggregateFocus -= this.OnFocus;
        this._view.TextBuffer.ContentTypeChanged -= this.OnContentTypeChanged;
        ConfigurationHost.SettingsChanged -= this.OnSettingsChanged;
        if (this._document != null)
        {
            this._document.FileActionOccurred -= this.OnFileAction;
        }

        this.ReleaseRows();
        this.Changed = null;
    }

    private void OnClosed(object sender, EventArgs e) => this.Dispose();

    private void OnFocus(object sender, EventArgs e) => Focused?.Invoke(this._view);

    private void OnFileAction(object sender, TextDocumentFileActionEventArgs e)
    {
        if ((e.FileActionType & FileActionTypes.DocumentRenamed) != 0)
        {
            this.RefreshAsync().FireAndForget();
        }
    }

    private void OnContentTypeChanged(object sender, ContentTypeChangedEventArgs e) => this.RefreshAsync().FireAndForget();

    private void OnSettingsChanged(object sender, EventArgs e) => this.RefreshAsync().FireAndForget();

    private async Task RefreshAsync()
    {
        await this._factory.SwitchToMainThreadAsync();
        if (this._disposed || this._view.IsClosed)
        {
            return;
        }

        this.ReleaseRows();
        this.Resolve();
        this.Changed?.Invoke(this, EventArgs.Empty);
    }

    private void ReleaseRows()
    {
        foreach (var surface in this._controls.Keys.ToArray())
        {
            this.ReleaseRows(surface);
        }
    }

    private void Resolve()
    {
        if (this._document != null)
        {
            this._document.FileActionOccurred -= this.OnFileAction;
        }

        this._document = this._view.GetTextDocumentFromDocumentBuffer();
        if (this._document != null)
        {
            this._document.FileActionOccurred += this.OnFileAction;
        }

        this.Profile = ConfigurationHost.IsReady
            ? ProfileResolver.Resolve(ConfigurationHost.Current.Portable, this._document?.FilePath, this._view.TextBuffer.ContentType.IsOfType)
            : null;
    }
}
