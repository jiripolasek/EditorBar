// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Globalization;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows;
using JPSoftworks.EditorBar.Commands;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.Events;
using JPSoftworks.EditorBar.Helpers.Events.Abstractions;
using JPSoftworks.EditorBar.Helpers.VisualStudio;
using JPSoftworks.EditorBar.Services;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline;
using JPSoftworks.EditorBar.Services.StructureProviders.Roslyn;
using JPSoftworks.EditorBar.Services.StructureProviders.Xml.Models;
using Microsoft;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.Language.Intellisense;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;

namespace JPSoftworks.EditorBar.ViewModels;

internal class StructuralBreadcrumbsViewModel : ObservableObject, IDisposable
{
    private static readonly FileNameToImageMonikerConverter FileNameToImageMonikerConverter = new();

    private readonly SerialDisposable _refreshSubscription = new();
    private readonly SerialDisposable _breadcrumbSubscription = new();
    private readonly ITextDocument _document;
    private readonly IStructureProviderService _structureProviderService;
    private readonly IWpfTextView _textView;
    private readonly IObservable<int> _appearanceChanges;
    private readonly IWorkspaceMonitor _workspaceMonitor;

    private readonly EditorBarProfile _profile;
    private readonly bool _showFile;

    private IStructureProvider? _activeStructureProvider;
    private CancellationDisposable? _childRequests;
    private int _visibleRows;
    private bool _isDisposed;
    private int _previousAppearanceRevision = -1;
    private List<BaseStructureModel> _previousStructure = [];

    internal BulkObservableCollection<BreadcrumbModel> FileBreadcrumbs { get; } = [];

    public BulkObservableCollection<BreadcrumbModel> StructuralBreadcrumbs { get; } = [];

    public StructuralBreadcrumbsViewModel(
        IWpfTextView textView,
        IWorkspaceMonitor workspaceMonitor,
        IStructureProviderService structureProviderService,
        SettingsRefreshAggregator settingsRefreshAggregator,
        EditorBarProfile profile)
    {
        this._profile = profile;
        this._showFile = profile.Layouts.AllElements.Any(element => element.Settings is LocationBreadcrumbElementSettings { ShowFileName: true });
        this._textView = Requires.NotNull(textView);
        this._workspaceMonitor = Requires.NotNull(workspaceMonitor);
        this._structureProviderService = Requires.NotNull(structureProviderService);
        Requires.NotNull(settingsRefreshAggregator);

        this._document = this._textView.GetTextDocumentFromDocumentBuffer()
            ?? throw new InvalidOperationException("Text view has no associated text document.");
        this._appearanceChanges = Observable.FromEventPattern(
                settingsRefreshAggregator,
                nameof(ISettingsRefreshAggregator.SettingsRefreshRequested))
            .Select(static (_, index) => index + 1)
            .StartWith(0);

        this.UpdateFileStructureProvider();
    }

    // Only rows with Code structure participate. The file name belongs to Location.
    internal void SetRowVisible(bool visible)
    {
        if (this._isDisposed)
        {
            return;
        }

        var wasVisible = this._visibleRows > 0;
        this._visibleRows += visible ? 1 : -1;
        if (wasVisible == (this._visibleRows > 0))
        {
            return;
        }

        this._refreshSubscription.Disposable = visible
            ? Observable.Using(
                    () => new StructureRefreshAggregator(this._textView, this._workspaceMonitor),
                    source => Observable.FromEventPattern<EventArgs>(source, nameof(IStructureRefreshAggregator.RefreshRequested)))
                .ObserveOnDispatcher()
                .Subscribe(_ => this.UpdateFileStructureProvider())
            : null;
        this.UpdateFileStructureProvider();
    }

    public void Dispose()
    {
        if (this._isDisposed)
        {
            return;
        }

        this._isDisposed = true;
        this._refreshSubscription.Dispose();
        this._breadcrumbSubscription.Dispose();

        if (ReferenceEquals(this._textView.GetCurrentFileStructureProvider(), this._activeStructureProvider))
        {
            this._textView.SetCurrentFileStructureProvider(null);
        }

        this.ReleaseProvider();
    }

    private void ReleaseProvider()
    {
        this._childRequests?.Dispose();
        this._childRequests = null;
        this._activeStructureProvider?.Dispose();
        this._activeStructureProvider = null;
    }

    private void UpdateFileStructureProvider()
    {
        if (this._isDisposed || this._textView.IsClosed)
        {
            return;
        }

        IStructureProvider provider = NullBreadcrumbProvider.Instance;
        if (this._visibleRows > 0)
        {
            try
            {
                provider = this._structureProviderService.CreateProvider(this._textView, this._workspaceMonitor.CurrentWorkspace);
            }
            catch (Exception ex)
            {
                ex.Log("Initialize code structure breadcrumbs");
            }
        }

        this._breadcrumbSubscription.Disposable = null;
        this.ReleaseProvider();
        this._activeStructureProvider = provider;
        this._textView.SetCurrentFileStructureProvider(provider);
        this._previousAppearanceRevision = -1;

        this._breadcrumbSubscription.Disposable = provider.BreadcrumbsChanged
            .CombineLatest(this._appearanceChanges, static (breadcrumbs, revision) => (breadcrumbs, revision))
            .LogAndRetry("Combine active structure provider and settings")
            .ObserveOnDispatcher()
            .Subscribe(tuple => this.UpdateFileStructure(tuple.breadcrumbs, tuple.revision));
    }

    private void UpdateFileStructure(
        StructureNavModel breadcrumbs,
        int appearanceRevision)
    {
        if (this._isDisposed || this._textView.IsClosed)
        {
            return;
        }

        var currentBreadcrumbs = new List<BaseStructureModel>();

        if (this._showFile)
        {
            var fileCrumb = FileModel.Create(this._document.FilePath ?? string.Empty, breadcrumbs.CanRootHaveChildren);
            currentBreadcrumbs.Add(fileCrumb);
        }

        currentBreadcrumbs.AddRange(breadcrumbs.Breadcrumbs);

        if (this._previousAppearanceRevision == appearanceRevision &&
            this._previousStructure.SequenceEqual(currentBreadcrumbs))
        {
            return;
        }

        this._previousAppearanceRevision = appearanceRevision;
        this._previousStructure = currentBreadcrumbs;
        var structureBreadcrumbs = currentBreadcrumbs
            .Select(this.BuildCrumb)
            .ToArray();
        this.FileBreadcrumbs.SetRange(structureBreadcrumbs.Take(this._showFile ? 1 : 0));
        this.StructuralBreadcrumbs.SetRange(structureBreadcrumbs.Skip(this._showFile ? 1 : 0));
    }

    private BreadcrumbModel BuildCrumb(BaseStructureModel baseStructureModel)
    {
        var colors = this._profile.Appearance.GetColorSet(EditorAppearanceHelper.GetCurrentMode(this._textView));
        bool useTree = baseStructureModel.CanHaveChildren && this._activeStructureProvider is IHierarchicalStructureProvider
        {
            SupportsHierarchy: true
        };
        var crumb = baseStructureModel switch
        {
            FileModel fileModel => new StructureBreadcrumbViewModel(
                fileModel,
                fileModel.DisplayName,
                colors.FileBreadcrumbBackground,
                colors.FileBreadcrumbForeground)
            {
                TreeItemsProvider = useTree ? () => this.GetTreeItemsAsync(fileModel) : null,
                ItemsProvider = !useTree && fileModel.CanHaveChildren ? () => this.GetChildrenItemsAsync(fileModel) : null,
                ImageMoniker = GetMonikerForFile(fileModel),
                ContextCommand = new DispatchedDelegateCommand(this.OpenContextMenuOnFileCrumb)
            },
            TypeModel typeModel => new StructureBreadcrumbViewModel(
                typeModel,
                typeModel.DisplayName,
                colors.StructureBreadcrumbBackground,
                colors.StructureBreadcrumbForeground)
            {
                ItemsProvider = typeModel.CanHaveChildren ? () => this.GetChildrenItemsAsync(typeModel) : null,
                ContextCommand = new DispatchedDelegateCommand(this.OpenContextMenuOnTypeCrumb)
            },
            FunctionModel methodModel => new StructureBreadcrumbViewModel(
                methodModel,
                methodModel.DisplayName,
                colors.StructureBreadcrumbBackground,
                colors.StructureBreadcrumbForeground)
            {
                ContextCommand = new DispatchedDelegateCommand(this.OpenContextMenuOnMemberCrumb)
            },
            TypeMemberModel memberModel => new StructureBreadcrumbViewModel(
                memberModel,
                memberModel.DisplayName,
                colors.StructureBreadcrumbBackground,
                colors.StructureBreadcrumbForeground)
            {
                ContextCommand = new DispatchedDelegateCommand(this.OpenContextMenuOnMemberCrumb)
            },
            { } model => new StructureBreadcrumbViewModel(
                baseStructureModel,
                baseStructureModel.DisplayName,
                colors.StructureBreadcrumbBackground,
                colors.StructureBreadcrumbForeground)
            {
                TreeItemsProvider = useTree ? () => this.GetTreeItemsAsync(model) : null,
                ItemsProvider = !useTree && model.CanHaveChildren ? () => this.GetChildrenItemsAsync(model) : null,
                ContextCommand = this._activeStructureProvider switch
                {
                    OutlineStructureProvider => new DispatchedDelegateCommand(_ => this.OpenOutlineMenu(model)),
                    _ when model.AnchorPoint is XmlNodeStructureModel.ElementAnchor =>
                        new DispatchedDelegateCommand(_ => new StructureBreadcrumbMenuContext(model, this._textView).ShowMenu()),
                    _ => null
                }
            }
        };

        if (crumb.ImageMoniker.IsEmpty && crumb.Icon == null && !baseStructureModel.ImageMoniker.IsEmpty)
        {
            crumb.ImageMoniker = baseStructureModel.ImageMoniker;
        }

        return crumb;
    }

    private static ImageMoniker GetMonikerForFile(FileModel fileModel)
    {
        return (ImageMoniker?)FileNameToImageMonikerConverter.Convert(
            fileModel.AnchorPoint.FilePath,
            typeof(ImageMoniker),
            null,
            CultureInfo.CurrentCulture) ?? default;
    }

    private Task<IList<MemberTreeItemViewModel>> GetTreeItemsAsync(BaseStructureModel model)
    {
        var provider = this._activeStructureProvider as IHierarchicalStructureProvider;
        var hierarchy = provider?.GetHierarchy(model);
        return Task.FromResult<IList<MemberTreeItemViewModel>>(
            hierarchy == null ? Array.Empty<MemberTreeItemViewModel>() : new StructureTreeItems(hierarchy));
    }

    private async Task<IList<MemberListItemViewModel>> GetChildrenItemsAsync(BaseStructureModel model)
    {
        var currentProvider = this._activeStructureProvider;
        if (currentProvider == null)
        {
            return [];
        }

        var token = (this._childRequests ??= new CancellationDisposable()).Token;
        IEnumerable<FileStructureElementModel> childItems;
        try
        {
            childItems = await currentProvider.GetChildItemsAsync(model, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return [];
        }

        if (token.IsCancellationRequested || this._textView.IsClosed)
        {
            return [];
        }

        var childItemViewModel = childItems
            .Select(t =>
            {
                var viewModel = MemberListItemViewModel.FromModel(t);
                viewModel.Command = new DispatchedDelegateCommand(_ => t.NavigationAction(this._textView));

                if (t is SymbolFileStructureElementModel symbolModel &&
                    symbolModel.TargetSymbol is { } targetSymbol &&
                    symbolModel.Location is { IsInSource: true, SourceTree: not null } location &&
                    FileStructureHelper.CreateStructureModel(new SymbolAnchorPoint(targetSymbol, location)) is { } structureModel)
                {
                    viewModel.ContextCommand = new DispatchedDelegateCommand(
                        _ => new StructureBreadcrumbMenuContext(structureModel, this._textView).ShowMenu());
                }

                return viewModel;
            });

        return [.. childItemViewModel];
    }

    private void OpenContextMenuOnFileCrumb(object obj)
    {
        var doc = this._textView.GetTextDocumentFromDocumentBuffer();
        if (doc is null)
        {
            return;
        }

        new FileActionMenuContext(doc, this._textView).ShowMenu();
    }

    private void OpenOutlineMenu(BaseStructureModel model)
    {
        if (this._activeStructureProvider is OutlineStructureProvider provider && provider.GetSubtree(model) is { } outline)
        {
            new StructureBreadcrumbMenuContext(model, this._textView) { Outline = outline }.ShowMenu();
        }
    }

    private void OpenContextMenuOnMemberCrumb(object obj)
    {
        var breadcrumbModel = (obj as FrameworkElement)?.DataContext as StructureBreadcrumbViewModel;
        if (breadcrumbModel?.Model == null)
        {
            return;
        }

        new StructureBreadcrumbMenuContext(breadcrumbModel.Model, this._textView).ShowMenu();
    }

    private void OpenContextMenuOnTypeCrumb(object obj)
    {
        var breadcrumbModel = (obj as FrameworkElement)?.DataContext as StructureBreadcrumbViewModel;
        var typeModel = breadcrumbModel?.Model as TypeModel;
        if (typeModel == null)
        {
            return;
        }

        new StructureBreadcrumbMenuContext(typeModel, this._textView).ShowMenu();
    }
}
