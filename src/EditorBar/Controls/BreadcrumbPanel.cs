// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.PlatformUI;

namespace JPSoftworks.EditorBar.Controls;

internal sealed class BreadcrumbPanel : Panel
{
    private static readonly DataTemplateKey CrumbTemplate = new(typeof(BreadcrumbModel));
    private readonly Dictionary<int, MethodLabel> _methods = [];
    private EditorBarBreadcrumbs? _owner;
    private bool _fittingLabel;

    private EditorBarBreadcrumbs Owner => this._owner ??= this.FindAncestor<EditorBarBreadcrumbs>();

    protected override void OnChildDesiredSizeChanged(UIElement child)
    {
        // A constrained label must not replace the natural widths used by the row.
        if (!this._fittingLabel)
        {
            base.OnChildDesiredSizeChanged(child);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var constraint = new Size(double.PositiveInfinity, availableSize.Height);
        var widths = new double[this.InternalChildren.Count];
        foreach (var previous in this._methods.Values)
        {
            previous.Fit(previous.FullWidth);
        }

        this._methods.Clear();
        var height = 0d;
        for (var index = 0; index < widths.Length; index++)
        {
            var child = this.InternalChildren[index];
            child.Measure(constraint);
            widths[index] = child.DesiredSize.Width;
            if (child is ContentPresenter { Content: StructureBreadcrumbViewModel method } presenter &&
                method.Model is FunctionModel { CompactDisplayName: { } compact } &&
                MethodLabel.Measure(presenter, method.Text, compact, constraint) is { } label)
            {
                this._methods.Add(index, label);
            }

            KeyboardNavigation.SetTabNavigation(child, KeyboardNavigationMode.Local);
            KeyboardNavigation.SetTabIndex(child, index);
            height = Math.Max(height, child.DesiredSize.Height);
        }

        var owner = this.Owner;
        double[]? compactWidths = null;
        if (this._methods.Count != 0)
        {
            compactWidths = (double[])widths.Clone();
            foreach (var method in this._methods)
            {
                compactWidths[method.Key] = method.Value.CompactWidth;
            }
        }

        var layout = new BreadcrumbLayout(widths, owner.EllipsisButton.Width, compactWidths);
        owner.Trail = layout;
        if (owner.Parent is EditorBarRowPanel row)
        {
            // Ancestors can change width without changing the last crumb.
            row.InvalidateMeasure();
            return new Size(layout.MinimumWidth, height);
        }

        return new Size(layout.FullWidth, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var owner = this.Owner;
        var fit = owner.Trail.Fit(finalSize.Width);
        var x = 0d;
        for (var index = 0; index < this.InternalChildren.Count; index++)
        {
            var child = this.InternalChildren[index];
            if (fit.IsHidden(index))
            {
                if (index == fit.HiddenStart)
                {
                    Canvas.SetLeft(owner.EllipsisButton, x);
                    x += owner.EllipsisButton.Width;
                }

                child.Visibility = Visibility.Hidden;
                continue;
            }

            child.Visibility = Visibility.Visible;
            var width = owner.Trail.GetWidth(index, fit);
            var shortened = this._methods.TryGetValue(index, out var method) && method.Fit(width);

            if (width != child.DesiredSize.Width || !child.IsMeasureValid)
            {
                this._fittingLabel = true;
                try
                {
                    var constraint = shortened || index == fit.TrimmedIndex ? width : double.PositiveInfinity;
                    child.Measure(new Size(constraint, finalSize.Height));
                }
                finally
                {
                    this._fittingLabel = false;
                }
            }

            if (child is FrameworkElement { DataContext: BreadcrumbModel crumb } presenter)
            {
                presenter.ToolTip = shortened || index == fit.TrimmedIndex ? crumb.Text : null;
            }

            child.Arrange(new Rect(x, 0, width, finalSize.Height));
            x += width;
        }

        owner.SetOverflow(fit);
        return finalSize;
    }

    private sealed record MethodLabel(TextBlock Label, TextBlock End, string Full, string Compact, double FullWidth, double CompactWidth)
    {
        internal static MethodLabel? Measure(ContentPresenter presenter, string full, string compact, Size constraint)
        {
            if (presenter.TryFindResource(CrumbTemplate) is not DataTemplate template ||
                template.FindName("MemberName", presenter) is not TextBlock label ||
                template.FindName("ParameterListEnd", presenter) is not TextBlock end)
            {
                return null;
            }

            // Measure just the text in the active font and DPI. The icon and chevron stay the same.
            var textWidth = label.DesiredSize.Width;
            label.SetCurrentValue(TextBlock.TextProperty, compact);
            label.Measure(constraint);
            var saving = textWidth - label.DesiredSize.Width;
            label.SetCurrentValue(TextBlock.TextProperty, full);
            label.Measure(constraint);
            var width = presenter.DesiredSize.Width;
            return saving > 0 ? new MethodLabel(label, end, full, compact, width, width - saving) : null;
        }

        internal bool Fit(double width)
        {
            var shortened = width < this.FullWidth;
            var compact = width <= this.CompactWidth;

            // While WPF trims the parameters, keep the closing parenthesis outside the trimmed text.
            this.End.Visibility = shortened && !compact ? Visibility.Visible : Visibility.Collapsed;
            var text = compact ? this.Compact : this.Full;
            if (this.Label.Text != text)
            {
                this.Label.SetCurrentValue(TextBlock.TextProperty, text);
            }

            return shortened;
        }
    }
}
