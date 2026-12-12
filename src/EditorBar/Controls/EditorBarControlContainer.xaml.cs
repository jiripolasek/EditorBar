// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Services;

namespace JPSoftworks.EditorBar.Controls;

internal partial class EditorBarControlContainer : IDisposable
{
    private readonly EditorBarViewSession _session;
    private readonly EditorBarSurface _surface;

    internal EditorBarControlContainer(EditorBarViewSession session, EditorBarSurface surface)
    {
        this._session = session;
        this._surface = surface;
        this.InitializeComponent();
        this.Visibility = Visibility.Collapsed;
    }

    internal bool Refresh(bool enabled)
    {
        this._session.ReleaseRow(this._surface);
        this.Content = null;
        this.Visibility = Visibility.Collapsed;
        if (enabled && this._session.CreateRow(this._surface) is { } control)
        {
            this.Content = control;
            this.Visibility = Visibility.Visible;
            return true;
        }

        return false;
    }

    public void Dispose() => this.Refresh(false);
}
