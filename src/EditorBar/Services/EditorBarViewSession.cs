// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Controls;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Threading;

namespace JPSoftworks.EditorBar.Services;

/// <summary>Shares the active profile, workspace and structure provider across a view's margins.</summary>
internal sealed class EditorBarViewSession : IDisposable
{
    private readonly IWpfTextView _view;
    private readonly JoinableTaskFactory _factory;
    private readonly IStructureProviderService _providers;
    private readonly Dictionary<EditorBarSurface, EditorBarControl> _controls = new();
    private ITextDocument? _document;
    private EditorBarViewModel? _model;
    private bool _disposed;

    internal EditorBarViewSession(IWpfTextView view, JoinableTaskFactory factory, IStructureProviderService providers)
    {
        this._view = view;
        this._factory = factory;
        this._providers = providers;
        view.Closed += this.OnClosed;
        view.TextBuffer.ContentTypeChanged += this.OnContentTypeChanged;
        ConfigurationHost.SettingsChanged += this.OnSettingsChanged;
        this.Resolve();
    }

    internal event EventHandler? Changed;

    internal EditorBarProfile? Profile { get; private set; }

    internal IEnumerable<EditorBarControl> Controls => this._controls.Values;

    internal EditorBarControl? CreateRow(EditorBarSurface surface)
    {
        if (this._disposed || this._document == null || this.Profile == null)
        {
            return null;
        }

        var row = new RowLayout(this.Profile.Layouts.GetSurface(surface), ConfigurationHost.Current.Machine);
        if (!row.IsDisplayed)
        {
            return null;
        }

        this._model ??= new EditorBarViewModel(this._view, this._document, this._factory, this._providers, this.Profile);
        var control = new EditorBarControl(this._view, this._factory, this._model, surface, row);
        this._controls.Add(surface, control);
        return control;
    }

    internal void ReleaseRow(EditorBarSurface surface)
    {
        if (this._controls.TryGetValue(surface, out var control))
        {
            this._controls.Remove(surface);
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
            this.ReleaseRow(surface);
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
