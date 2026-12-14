// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Controls;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Services;

namespace JPSoftworks.EditorBar.Controls;

internal partial class EditorBarControlContainer : IDisposable
{
    private readonly StackPanel _rows = new();
    private readonly EditorBarViewSession _session;
    private readonly EditorBarSurface _surface;

    internal EditorBarControlContainer(EditorBarViewSession session, EditorBarSurface surface)
    {
        this._session = session;
        this._surface = surface;
        this.InitializeComponent();
        this.Content = this._rows;
        this.Visibility = Visibility.Collapsed;
    }

    internal bool Refresh(bool enabled)
    {
        this._session.ReleaseRows(this._surface);
        this._rows.Children.Clear();
        this.Visibility = Visibility.Collapsed;
        if (enabled)
        {
            var rows = this._session.CreateRows(this._surface);
            foreach (var control in rows)
            {
                if (rows.Count > 1)
                {
                    control.SetResourceReference(Control.PaddingProperty, "StackedRowPadding");
                }

                this._rows.Children.Add(control);
            }
        }

        var visible = this._rows.Children.Count > 0;
        this.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        return visible;
    }

    public void Dispose() => this.Refresh(false);
}
