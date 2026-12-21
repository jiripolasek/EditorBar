// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.PlatformUI;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Interaction logic for EditorBarBreadcrumbs.xaml
/// </summary>
public partial class EditorBarBreadcrumbs
{
    private static readonly DependencyProperty IsContinuationProperty = DependencyProperty.Register(
        nameof(IsContinuation), typeof(bool), typeof(EditorBarBreadcrumbs));

    private BreadcrumbFit _fit;

    internal BreadcrumbLayout Trail { get; set; } = new([], 0);

    internal BreadcrumbScrollBar? ScrollBar { get; set; }

    /// <summary>Gets a value indicating whether the first crumb joins the previous visible section.</summary>
    public bool IsContinuation
    {
        get => (bool)this.GetValue(IsContinuationProperty);
        internal set => this.SetValue(IsContinuationProperty, value);
    }

    /// <summary>Gets the placement of the member list relative to the row.</summary>
    public PlacementMode MemberPopupPlacement { get; internal set; }

    internal BreadcrumbPopupPreferences? Preferences { get; set; }

    internal BreadcrumbIconSettings Icons { get; init; } = BreadcrumbIconSettings.Default;

    /// <summary>Gets a value indicating whether this trail uses text labels and separators.</summary>
    public bool IsTextPath { get; }

    /// <summary>Gets a value indicating whether the labels have colored underlines.</summary>
    public bool IsUnderlined { get; }

    /// <summary>Gets a value indicating whether breadcrumbs are separate rounded tags.</summary>
    public bool IsTagStyle { get; }

    /// <summary>Gets the separator between labels in the text path.</summary>
    public string Separator { get; }

    public EditorBarBreadcrumbs()
        : this(BreadcrumbStyle.Chevrons, ConfigurationDefaults.BreadcrumbSeparator)
    {
    }

    internal EditorBarBreadcrumbs(BreadcrumbStyle style, string separator)
    {
        this.IsTextPath = style is BreadcrumbStyle.Underline or BreadcrumbStyle.Text;
        this.IsUnderlined = style == BreadcrumbStyle.Underline;
        this.IsTagStyle = style == BreadcrumbStyle.Tags;
        this.Separator = separator;
        this.InitializeComponent();
        ((INotifyCollectionChanged)this.BreadcrumbsItemsControl.Items).CollectionChanged += (_, _) =>
        {
            this.HiddenPopup.IsOpen = false;
            this.ScrollBar?.FollowCurrent();
        };
        this.IsVisibleChanged += (_, _) =>
        {
            if (!this.IsVisible)
            {
                this.HiddenPopup.IsOpen = false;
            }
        };
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (e.NewFocus is FrameworkElement target && this.IsAncestorOf(target))
        {
            this.ScrollBar?.Reveal(target);
        }
    }

    internal void SetOverflow(BreadcrumbFit fit)
    {
        if (this._fit == fit)
        {
            return;
        }

        this.HiddenPopup.IsOpen = false;
        this._fit = fit;
        this.EllipsisButton.TabIndex = fit.HiddenStart;
        this.EllipsisButton.Visibility = fit.HiddenCount > 0 ? Visibility.Visible : Visibility.Hidden;
    }

    private void EllipsisButton_OnClick(object sender, RoutedEventArgs e) => this.ShowHiddenCrumbs(0);

    private void EllipsisButton_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down)
        {
            this.ShowHiddenCrumbs(0);
            e.Handled = true;
        }
    }

    private void ShowHiddenCrumbs(int focusIndex)
    {
        // The collection can change between layout and keyboard activation.
        if (this._fit.HiddenCount == 0 || this._fit.HiddenStart + this._fit.HiddenCount > this.BreadcrumbsItemsControl.Items.Count)
        {
            return;
        }

        var crumbs = this.BreadcrumbsItemsControl.Items.Cast<BreadcrumbModel>()
            .Skip(this._fit.HiddenStart).Take(this._fit.HiddenCount).ToArray();
        this.HiddenPopup.Placement = this.MemberPopupPlacement;
        this.HiddenPopup.ShowOverflow(crumbs, this.Preferences, "Filter breadcrumbs", focusIndex);
    }

    public void FocusFirstBreadcrumbOfType<TBreadcrumb>(Func<TBreadcrumb, bool>? condition = null)
    {
        this.FocusBreadcrumb(this.BreadcrumbsItemsControl.Items.Cast<object>().FirstOrDefault(
            item => item is TBreadcrumb crumb && (condition == null || condition(crumb))));
    }

    public void FocusLastBreadcrumbOfType<TBreadcrumb>(Func<TBreadcrumb, bool>? condition = null)
    {
        this.FocusBreadcrumb(this.BreadcrumbsItemsControl.Items.Cast<object>().LastOrDefault(
            item => item is TBreadcrumb crumb && (condition == null || condition(crumb))));
    }

    internal void FocusBreadcrumb(object? model)
    {
        if (model == null)
        {
            return;
        }

        var index = this.BreadcrumbsItemsControl.Items.IndexOf(model);
        if (this._fit.IsHidden(index))
        {
            this.ShowHiddenCrumbs(index - this._fit.HiddenStart);
        }
        else if (this.BreadcrumbsItemsControl.ItemContainerGenerator.ContainerFromIndex(index) is UIElement uiElement)
        {
            uiElement.AcquireWin32Focus(out _);
            uiElement.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        }
    }
}
