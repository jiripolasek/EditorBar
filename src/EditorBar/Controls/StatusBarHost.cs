// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Services;
using Microsoft.VisualStudio.Language.Intellisense;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>Hosts the active editor's compact row alongside the shell's status controls.</summary>
internal sealed class StatusBarHost : Decorator, IDisposable
{
    private const double MessageWidth = 240;
    private const double IndicatorPadding = 8;

    private readonly Grid _strip = new();
    private readonly Decorator _row = new();
    private readonly Border _leading = EditorBarControl.CreateSeparator();
    private readonly Border _trailing = EditorBarControl.CreateSeparator();
    private StatusBarPlacement _placement;
    private IWpfTextView? _view;
    private EditorBarViewSession? _session;
    private int _selectionVersion;
    private bool _reportedMissingPanel;

    private StatusBarHost(IWpfKeyboardTrackingService keyboard)
    {
        this.KeyboardService = keyboard;
        this.ClipToBounds = true;
        this._strip.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        this._strip.ColumnDefinitions.Add(new ColumnDefinition());
        this._strip.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(this._row, 1);
        Grid.SetColumn(this._trailing, 2);
        this._leading.Margin = this._trailing.Margin = new Thickness(4, 0, 4, 0);
        this._leading.Visibility = this._trailing.Visibility = Visibility.Collapsed;
        this._strip.Children.Add(this._leading);
        this._strip.Children.Add(this._row);
        this._strip.Children.Add(this._trailing);

        this.SetPlacement(StatusBarPlacement.Right);
        AutomationProperties.SetName(this, "Editor Bar");
    }

    internal IWpfKeyboardTrackingService KeyboardService { get; }

    internal static StatusBarHost Start(IWpfKeyboardTrackingService keyboard)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var host = new StatusBarHost(keyboard);
        VS.Events.WindowEvents.ActiveFrameChanged += host.OnFrameChanged;
        EditorBarViewSession.Focused += host.OnFocused;
        host.SelectFrameAsync().FireAndForget();
        return host;
    }

    public void Dispose()
    {
        this._selectionVersion++;
        VS.Events.WindowEvents.ActiveFrameChanged -= this.OnFrameChanged;
        EditorBarViewSession.Focused -= this.OnFocused;
        this.SelectView(null);
        (this.Parent as DockPanel)?.Children.Remove(this);
    }

    private void SetPlacement(StatusBarPlacement placement)
    {
        this._placement = placement;
        DockPanel.SetDock(this, placement == StatusBarPlacement.Left ? Dock.Left : Dock.Right);
        this.InvalidateMeasure();
    }

    private void SetRow(UIElement? row)
    {
        this.LayoutUpdated -= this.OnLayoutUpdated;
        this._row.Child = row;
        this.Child = row == null ? null : this._strip;
        if (row != null)
        {
            this.LayoutUpdated += this.OnLayoutUpdated;
        }
    }

    private void OnLayoutUpdated(object sender, EventArgs e)
    {
        // The native message fills the last slot and can change without resizing our row.
        if (this.Parent is not DockPanel panel || panel.Children.Count == 0 ||
            panel.Children[panel.Children.Count - 1] is not FrameworkElement { Name: "StatusBarContainer" } message ||
            !this.IsArrangeValid || this._strip.Visibility != Visibility.Visible)
        {
            return;
        }

        var slot = LayoutInformation.GetLayoutSlot(this);
        var messageSlot = LayoutInformation.GetLayoutSlot(message);
        var left = this._placement == StatusBarPlacement.Left;
        var hasRow = this._row.ActualWidth > 0;
        var hasMessage = message.Visibility == Visibility.Visible && message.DesiredSize.Width > 0;
        var before = left ? slot.Left > 0 : hasMessage && message.DesiredSize.Width >= messageSlot.Width - 1;
        var after = left
            ? hasMessage
            : hasRow && this._strip.ActualWidth >= slot.Width - 1 && HasRightIndicator(panel, slot.Right);
        SetVisible(this._leading, hasRow && before);
        SetVisible(this._trailing, hasRow && after);

        static void SetVisible(Border separator, bool visible)
        {
            var visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (separator.Visibility != visibility)
            {
                separator.Visibility = visibility;
            }
        }
    }

    private static bool HasRightIndicator(DockPanel panel, double edge)
    {
        // VS 2022 can reserve a wide slot with the Git controls aligned to its far end.
        for (var index = panel.Children.Count - 1; index >= 0; index--)
        {
            if (panel.Children[index] is FrameworkElement indicator && DockPanel.GetDock(indicator) == Dock.Right &&
                Math.Abs(LayoutInformation.GetLayoutSlot(indicator).Left - edge) <= 1 &&
                HasContentNearEdge(indicator, edge + IndicatorPadding))
            {
                return true;
            }
        }

        return false;

        static bool HasContentNearEdge(Visual visual, double limit)
        {
            limit -= VisualTreeHelper.GetOffset(visual).X;
            if (limit < 0 || (visual is UIElement element &&
                (element.Visibility != Visibility.Visible || element.Opacity == 0 || element.RenderSize.Width <= 0)))
            {
                return false;
            }

            var count = VisualTreeHelper.GetChildrenCount(visual);
            if (count == 0)
            {
                var bounds = VisualTreeHelper.GetContentBounds(visual);
                return bounds.Left <= limit && bounds.Width > 0 && bounds.Height > 0;
            }

            for (var i = 0; i < count; i++)
            {
                if (VisualTreeHelper.GetChild(visual, i) is Visual child && HasContentNearEdge(child, limit))
                {
                    return true;
                }
            }

            return false;
        }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (this.Child == null)
        {
            return default;
        }

        // Native indicators measure first. Leave room for status messages and progress.
        var width = Math.Min(constraint.Width * 0.6, constraint.Width - MessageWidth);
        if (width < 44)
        {
            this.Child.Visibility = Visibility.Collapsed;
            return default;
        }

        // Only the native controls should determine the height of the status bar.
        this.Child.Visibility = Visibility.Visible;
        var size = base.MeasureOverride(new Size(width, constraint.Height));
        var rowWidth = Math.Min(size.Width, width);
        if (this._placement == StatusBarPlacement.Center && rowWidth > 0 && !double.IsInfinity(constraint.Width))
        {
            // Reserve a trailing gap to center the row without covering native messages.
            var free = constraint.Width - rowWidth;
            return new Size(rowWidth + Math.Min(free / 2, free - MessageWidth), 0);
        }

        return new Size(rowWidth, 0);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (this._placement != StatusBarPlacement.Center || this.Child == null)
        {
            return base.ArrangeOverride(arrangeSize);
        }

        var width = Math.Min(this.Child.DesiredSize.Width, arrangeSize.Width);
        this.Child.Arrange(new Rect(0, 0, width, arrangeSize.Height));
        return arrangeSize;
    }

    private static DockPanel? FindPanel(DependencyObject parent)
    {
        if (parent is DockPanel { Name: "StatusBarPanel", LastChildFill: true } panel &&
            panel.Children.Count > 0 && panel.Children[panel.Children.Count - 1] is FrameworkElement { Name: "StatusBarContainer" })
        {
            return panel;
        }

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            if (FindPanel(VisualTreeHelper.GetChild(parent, index)) is { } match)
            {
                return match;
            }
        }

        return null;
    }

    private bool TryAttach(DependencyObject? root)
    {
        if (this.Parent is DockPanel { IsLoaded: true })
        {
            return true;
        }

        // Visual Studio exposes no public insertion point. Keep the native message as the fill child.
        if (root == null || FindPanel(root) is not { } panel)
        {
            return false;
        }

        (this.Parent as DockPanel)?.Children.Remove(this);
        panel.Children.Insert(panel.Children.Count - 1, this);
        return true;
    }

    private void OnFrameChanged(ActiveFrameChangeEventArgs args) => this.SelectFrameAsync().FireAndForget();

    private async Task SelectFrameAsync()
    {
        var version = ++this._selectionVersion;
        try
        {
            var frame = await VS.Windows.GetCurrentWindowAsync();
            var document = frame == null ? null : await frame.GetDocumentViewAsync();
            if (version == this._selectionVersion)
            {
                this.SelectView(document?.TextView as IWpfTextView);
            }
        }
        catch (Exception exception)
        {
            if (version == this._selectionVersion)
            {
                this.SelectView(null);
            }

            exception.Log();
        }
    }

    private void OnFocused(IWpfTextView view)
    {
        // Split panes can change focus without changing the active window frame.
        this._selectionVersion++;
        this.SelectView(view);
    }

    private void OnClosed(object sender, EventArgs e) => this.SelectView(null);

    private void SelectView(IWpfTextView? view)
    {
        if (view == this._view)
        {
            return;
        }

        this.SetRow(null);
        if (this._view != null)
        {
            this._view.Closed -= this.OnClosed;
            this._view = null;
        }

        if (this._session != null)
        {
            this._session.Changed -= this.Refresh;
            this._session.ReleaseRows(EditorBarSurface.StatusBar);
            this._session = null;
        }

        if (view is { IsClosed: false } && view.Properties.TryGetProperty(typeof(EditorBarViewSession), out EditorBarViewSession session))
        {
            this._view = view;
            this._view.Closed += this.OnClosed;
            this._session = session;
            session.Changed += this.Refresh;
            this.Refresh(session, EventArgs.Empty);
        }
    }

    private void Refresh(object sender, EventArgs e)
    {
        this.SetRow(null);
        try
        {
            if (this._session is not { IsSupported: true, Profile: { } profile } session || !profile.Layouts.StatusBar[0].IsDisplayed)
            {
                return;
            }

            if (this.TryAttach(Application.Current?.MainWindow))
            {
                this.SetPlacement(profile.Layouts.StatusBar[0].Placement);
                this.SetRow(session.CreateRows(EditorBarSurface.StatusBar).SingleOrDefault());
            }
            else if (!this._reportedMissingPanel)
            {
                this._reportedMissingPanel = true;
                VS.StatusBar.ShowMessageAsync("Editor Bar could not find a compatible Visual Studio status bar.").FireAndForget();
            }
        }
        catch (Exception exception)
        {
            this._session?.ReleaseRows(EditorBarSurface.StatusBar);
            exception.Log();
        }
    }
}
