// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.TextManager.Interop;

namespace JPSoftworks.EditorBar.Controls;

[Guid("4F3A62B3-82C0-49CB-96EF-116959003443")]
public sealed class DocumentOutlineWindow : ToolWindowPane
{
    private readonly DocumentOutlineView _outline = new();
    private IWpfTextView? _view;
    private EditorBarViewSession? _session;
    private OutlineStructureProvider? _provider;
    private IDisposable? _subscription;
    private int _selectionVersion;
    private Action? _pendingLocate;

    public DocumentOutlineWindow()
        : base(null)
    {
        this.Caption = "Editor Bar Outline";
        this.BitmapImageMoniker = KnownMonikers.DocumentOutline;
        this.Content = this._outline;
        this._outline.IsVisibleChanged += this.OnVisibilityChanged;
        this._outline.LocateRequested += (_, _) => this.LocateAsync().FireAndForget();
        this._outline.Filter.TextChanged += (_, _) => this._pendingLocate = null;
        this._outline.IsKeyboardFocusWithinChanged += (_, e) =>
        {
            if (!(bool)e.NewValue)
            {
                this._pendingLocate = null;
                this._outline.CancelLocate();
            }
        };
    }

    internal void FocusFilter()
    {
        this._pendingLocate = null;
        this._outline.FocusFilter();
    }

    internal Task LocateAsync(SnapshotSpan? target = null)
    {
        this.FocusFilter();
        this._outline.Filter.Clear();
        return this.SelectDocumentAsync(locate: true, target: target);
    }

    protected override void Dispose(bool disposing)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (disposing)
        {
            this._outline.IsVisibleChanged -= this.OnVisibilityChanged;
            this.StopTracking();
        }

        base.Dispose(disposing);
    }

    private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (this._outline.IsVisible)
        {
            VS.Events.WindowEvents.ActiveFrameChanged += this.OnFrameChanged;
            EditorBarViewSession.Focused += this.OnFocused;
            this.SelectDocumentAsync().FireAndForget();
        }
        else
        {
            this.StopTracking();
        }
    }

    private void StopTracking()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._selectionVersion++;
        VS.Events.WindowEvents.ActiveFrameChanged -= this.OnFrameChanged;
        EditorBarViewSession.Focused -= this.OnFocused;
        this.SelectView(null);
    }

    private void OnFrameChanged(ActiveFrameChangeEventArgs args)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.SelectDocumentAsync().FireAndForget();
    }

    private async Task SelectDocumentAsync(bool locate = false, SnapshotSpan? target = null)
    {
        int version = ++this._selectionVersion;
        try
        {
            var manager = await VS.GetRequiredServiceAsync<SVsTextManager, IVsTextManager>();
            var adapters = await VS.GetMefServiceAsync<IVsEditorAdaptersFactoryService>();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (version == this._selectionVersion)
            {
                // The filter or another tool window can have keyboard focus.
                var view = ErrorHandler.Succeeded(manager.GetActiveView(0, null, out var native)) && native != null
                    ? adapters.GetWpfTextView(native)
                    : null;
                this.SelectView(view);
                if (locate && this._provider is { } provider && this._outline.Filter.IsKeyboardFocused && this._outline.Filter.Text.Length == 0)
                {
                    // The newly opened outline may still be waiting for its first snapshot.
                    this._pendingLocate = () =>
                    {
                        if (target == null || target.Value.Snapshot == view?.TextSnapshot)
                        {
                            this._outline.LocateCurrentSymbol(provider, target);
                        }
                    };
                    this.RefreshTree();
                }
            }
        }
        catch (Exception exception)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (version == this._selectionVersion)
            {
                this.SelectView(null);
            }

            exception.Log();
        }
    }

    private void OnFocused(IWpfTextView view)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._selectionVersion++;
        this.SelectView(view);
    }

    private void OnClosed(object sender, EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.SelectView(null);
        this.SelectDocumentAsync().FireAndForget();
    }

    private void SelectView(IWpfTextView? view)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (view == this._view && view != null)
        {
            return;
        }

        if (this._view != null)
        {
            this._view.Closed -= this.OnClosed;
        }

        if (this._session != null)
        {
            this._session.Changed -= this.OnSessionChanged;
            this._session = null;
        }

        this._view = view is { IsClosed: false } ? view : null;
        if (this._view != null)
        {
            this._view.Closed += this.OnClosed;
            if (this._view.Properties.TryGetProperty(typeof(EditorBarViewSession), out EditorBarViewSession session))
            {
                this._session = session;
                session.Changed += this.OnSessionChanged;
            }
        }

        this.RefreshProvider();
    }

    private void OnSessionChanged(object sender, EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this.RefreshProvider();
    }

    private void RefreshProvider()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        this._pendingLocate = null;
        this._subscription?.Dispose();
        this._subscription = null;
        this._provider?.Dispose();
        this._provider = null;
        this._outline.Filter.Tag = "Filter outline";
        if (this._view is not { IsClosed: false } view || view.GetTextDocumentFromDocumentBuffer()?.FilePath is not { } path)
        {
            this._outline.Clear("Open a document to see its outline.");
            return;
        }

        try
        {
            this._outline.Filter.Tag = "Filter " + Path.GetFileName(path);
            this._provider = OutlineStructureProviderFactory.Acquire(view, forWindow: true);
            if (this._provider == null)
            {
                this._outline.Clear("No outline is available for this file type.");
                return;
            }

            this._outline.Clear("Loading outline...");
            this._subscription = this._provider.BreadcrumbsChanged.Subscribe(_ => this.RefreshTree());
        }
        catch (Exception exception)
        {
            this._outline.Clear("Could not load the document outline.");
            exception.Log();
        }
    }

    private void RefreshTree()
    {
        if (this._provider?.GetSubtree() is not { } hierarchy)
        {
            return;
        }

        var message = this._view!.TextSnapshot.Length > this._provider.SizeLimit
            ? "This file exceeds the outline size limit."
            : "No symbols found in this document.";
        this._outline.Refresh(hierarchy, this._view, message);
        var locate = this._pendingLocate;
        this._pendingLocate = null;
        locate?.Invoke();
    }
}
