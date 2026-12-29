// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.ObjectModel;
using System.Threading;
using System.Windows.Input;
using JPSoftworks.EditorBar.Commands;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.ViewModels;

internal sealed class StructureTreeItems : ReadOnlyCollection<MemberTreeItemViewModel>
{
    private readonly StructureHierarchy _hierarchy;
    private readonly IWpfTextView? _view;
    private readonly HashSet<OutlineNode> _activePath;

    public string? GetNotice(OutlineSearch? search = null)
    {
        const string partial = "Partial outline. Size or nesting limit reached.";
        if (this._hierarchy.Root.IsTruncated)
        {
            return search?.Notice is { } notice ? $"{partial} {notice}" : partial;
        }

        return search?.Notice;
    }

    internal OutlinePopupPage? Page { get; }

    internal StructureTreeItems? PreviousPage() =>
        this.Page?.Previous is { } previous && this._hierarchy.IsCurrent()
            ? new StructureTreeItems(this._hierarchy, null, page: previous)
            : null;

    public StructureTreeItems(StructureHierarchy hierarchy)
        : this(hierarchy, null, page: OutlinePopupPage.Create(hierarchy.Root, hierarchy.CaretPosition))
    {
    }

    internal StructureTreeItems(
        StructureHierarchy hierarchy,
        IWpfTextView? view,
        OutlineSplit? split = null,
        OutlineNode? memberScope = null,
        OutlinePopupPage? page = null)
        : base(new List<MemberTreeItemViewModel>())
    {
        this._view = view;
        this._hierarchy = hierarchy;
        this.Page = page;
        var root = page?.Root ?? hierarchy.Root;
        this._activePath = new HashSet<OutlineNode>();
        foreach (var node in root.PathAt(hierarchy.CaretPosition))
        {
            this._activePath.Add(node);
            if (node == page?.Target)
            {
                break;
            }
        }

        var nodes = root.Children;
        if (split != null && memberScope != null)
        {
            nodes = split.Members(memberScope);
            split = null;
        }
        else if (split != null)
        {
            nodes = split.Containers(hierarchy.Root);
            if (split.HasFileMembers)
            {
                this.Items.Add(new MemberTreeItemViewModel
                {
                    PrimaryName = "File members",
                    SearchText = "File members",
                    ImageMoniker = KnownMonikers.Document,
                    Symbol = hierarchy.Root,
                });
            }
        }

        foreach (var item in this.CreateLevel(nodes, 1, null, split))
        {
            this.Items.Add(item);
        }
    }

    public async Task<OutlineSearch?> SearchAsync(string filter, CancellationToken cancellationToken)
    {
        var root = this._hierarchy.Root;
        var result = await Task.Run(() => OutlineSearch.Run(root, filter, cancellationToken), cancellationToken);
        return this._hierarchy.IsCurrent() ? result : null;
    }

    public IList<MemberTreeItemViewModel> FilteredTree(OutlineSearch search) =>
        this.CreateLevel(this._hierarchy.Root.Children, 1, search);

    public List<MemberTreeItemViewModel> FilteredList(OutlineSearch search)
    {
        var items = new List<MemberTreeItemViewModel>(search.Matches.Count);
        foreach (var path in search.Matches)
        {
            var node = path[path.Length - 1];
            items.Add(new MemberTreeItemViewModel
            {
                PrimaryName = OutlineStructureProvider.GetLabel(node) + node.Signature,
                SecondaryName = string.Join(" > ", path.Take(path.Length - 1).Select(OutlineStructureProvider.GetLabel)),
                SearchText = node.Name,
                ImageMoniker = OutlineStructureProvider.GetIcon(node),
                ContextCommand = this.CreateMenuCommand(node),
                Command = new DispatchedDelegateCommand(_ => this._hierarchy.Navigate(node.NameSpan.Start))
            });
        }

        return items;
    }

    private ICommand? CreateMenuCommand(OutlineNode node) =>
        this._view is { } view ? new DispatchedDelegateCommand(_ =>
        {
            if (this._hierarchy.IsCurrent())
            {
                new StructureBreadcrumbMenuContext(null, view)
                {
                    Outline = this._hierarchy with { Root = node }
                }.ShowMenu();
            }
        }) : null;

    private List<MemberTreeItemViewModel> CreateLevel(
        IReadOnlyList<OutlineNode> nodes,
        int depth,
        OutlineSearch? search,
        OutlineSplit? containers = null,
        int start = 0,
        int? length = null)
    {
        var items = new List<MemberTreeItemViewModel>();
        if (search != null && length == null)
        {
            // Group only matching paths, so every range opens onto results.
            nodes = nodes.Where(search.Visible.Contains).ToList();
        }

        int end = start + (length ?? nodes.Count);

        // Continue deep branches in the same popup without nesting more WPF containers.
        bool newPage = depth >= OutlineSearch.MaxTreeDepth;
        int childDepth = newPage ? 1 : depth + 1;
        if ((search == null || search.PreferList) && end - start > OutlinePopupPage.MaxSiblings)
        {
            int rangeSize = OutlinePopupPage.RangeSize(end - start);

            for (int i = start; i < end; i += rangeSize)
            {
                int offset = i;
                int count = Math.Min(rangeSize, end - offset);
                var first = nodes[offset];
                var last = nodes[offset + count - 1];
                string range = $"{first.Name.CropSafe(30)} ... {last.Name.CropSafe(30)}";
                var group = new MemberTreeItemViewModel
                {
                    PrimaryName = range,
                    GroupSpan = new AnchorPointTextSpan(first.FullSpan.Start, last.FullSpan.End - first.FullSpan.Start),
                    SearchText = range,
                    ImageMoniker = KnownMonikers.StructureCollection,
                    ExpandOnActivate = true,
                    OpenChildrenAsRoot = newPage,
                    AutoExpand = search == null && !newPage && this._hierarchy.CaretPosition >= first.FullSpan.Start &&
                                 (this._hierarchy.CaretPosition < last.FullSpan.End || this._activePath.Contains(last)),
                    ChildrenProvider = () => Task.FromResult<IList<MemberTreeItemViewModel>>(this._hierarchy.IsCurrent()
                        ? this.CreateLevel(nodes, childDepth, search, containers, offset, count)
                        : [])
                };
                group.PrepareForDisplay();
                items.Add(group);
            }

            return items;
        }

        for (int i = start; i < end; i++)
        {
            var node = nodes[i];
            bool hasChildren = containers != null
                ? node.Children.Any(containers.IsContainer)
                : node.Children.Count > 0 && (search == null || node.Children.Any(search.Visible.Contains));
            var item = new MemberTreeItemViewModel
            {
                PrimaryName = OutlineStructureProvider.GetLabel(node),
                Signature = node.Signature,
                SearchText = node.Name,
                ImageMoniker = OutlineStructureProvider.GetIcon(node),
                Symbol = node,
                OpenChildrenAsRoot = newPage && hasChildren,
                AutoExpand = !newPage && hasChildren && (search == null
                    ? node != this.Page?.Target && this._activePath.Contains(node)
                    : !search.PreferList),
                ContextCommand = this.CreateMenuCommand(node),
                Command = new DispatchedDelegateCommand(_ => this._hierarchy.Navigate(node.NameSpan.Start)),
                ChildrenProvider = hasChildren
                    ? () => Task.FromResult<IList<MemberTreeItemViewModel>>(this._hierarchy.IsCurrent()
                        ? this.CreateLevel(containers?.Containers(node) ?? node.Children, childDepth, search, containers)
                        : [])
                    : null
            };
            item.PrepareForDisplay();
            items.Add(item);
        }

        return items;
    }
}
