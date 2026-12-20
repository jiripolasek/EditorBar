// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.Presentation;
using Microsoft.VisualStudio.Imaging;
using DrawingColor = System.Drawing.Color;

namespace JPSoftworks.EditorBar.ViewModels;

public class BreadcrumbModel
{
    public bool IsFirst { get; set; }

    public bool IsLast { get; set; }

    public bool IsMiddle => !this.IsFirst && !this.IsLast;

    public BreadcrumbModel? PreviousBreadcrumb { get; set; }

    public BreadcrumbModel? NextBreadcrumb { get; set; }

    public Brush Background { get; set; }

    public Brush Foreground { get; }

    public string Text { get; }

    public virtual string PathText => this.Text;

    public ICommand? Command { get; }

    public ICommand? ContextCommand { get; init; }

    public string? AssociatedFile { get; init; }

    public string? AssociatedDirectory { get; init; }

    public UIElement? Icon { get; set; }

    public StackedImageMoniker ImageMoniker { get; set; }

    internal BreadcrumbIconKind IconKind { get; set; }

    public StackedImageMoniker InlineImageMoniker => !this.ImageMoniker.IsEmpty || this.Icon != null ? this.ImageMoniker : this.IconKind switch
    {
        BreadcrumbIconKind.SolutionRoot => KnownMonikers.Solution,
        BreadcrumbIconKind.Project => KnownMonikers.SolutionExplorerViews,
        BreadcrumbIconKind.File => KnownMonikers.Document,
        BreadcrumbIconKind.Type => KnownMonikers.Type,
        BreadcrumbIconKind.Member => KnownMonikers.Member,
        _ => KnownMonikers.FolderClosed,
    };

    public StackedImageMoniker MenuImageMoniker => !this.ImageMoniker.IsEmpty ? this.ImageMoniker : this switch
    {
        ProjectContainerBreadcrumbModel => KnownMonikers.SolutionExplorerViews,
        PhysicalDirectoryBreadcrumbModel { Model.SolutionExplorerPath: not null } => KnownMonikers.Solution,
        { TreeItemsProvider: not null } => KnownMonikers.FolderClosed,
        _ => StackedImageMoniker.Empty,
    };

    public Func<Task<IList<MemberListItemViewModel>>>? ItemsProvider { get; init; }

    public Func<Task<IList<MemberTreeItemViewModel>>>? TreeItemsProvider { get; init; }

    public bool CanHaveChildren => this.ItemsProvider != null || this.TreeItemsProvider != null;

    public BreadcrumbModel(string text, Brush background, Brush foreground)
    {
        this.Text = text;
        this.Background = background;
        this.Foreground = foreground;
        this.Command = null;
    }

    public BreadcrumbModel(string text, DrawingColor background, DrawingColor foreground)
    {
        this.Text = text;
        this.Background = new SolidColorBrush(background.ToMediaColor());
        this.Background.Freeze();

        this.Foreground = new SolidColorBrush(foreground.ToMediaColor());
        this.Foreground.Freeze();
        this.Command = null;
    }
}
