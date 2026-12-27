// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.Events;
using JPSoftworks.EditorBar.Helpers.Events.Abstractions;
using JPSoftworks.EditorBar.Helpers.Presentation;
using JPSoftworks.EditorBar.Helpers.VisualStudio;
using JPSoftworks.EditorBar.Resources;
using JPSoftworks.EditorBar.Services;
using JPSoftworks.EditorBar.Services.LocationProviders;
using Microsoft;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.IO;
using Microsoft.VisualStudio.Language.Intellisense;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Threading;

namespace JPSoftworks.EditorBar.ViewModels;

internal class LocationBreadcrumbsViewModel : ObservableObject, IDisposable
{
    private readonly CompositeDisposable _disposables = [];

    private readonly JoinableTaskFactory _joinableTaskFactory;
    private readonly LocationBreadcrumbEventAggregator _locationBreadcrumbEventAggregator;
    private readonly DispatchedDelegateCommand _openMenuOnPhysicalCrumb;
    private readonly DispatchedDelegateCommand _openMenuOnProjectCrumb;
    private readonly DispatchedDelegateCommand _openMenuOnSolutionFolderCrumb;
    private readonly EditorBarViewModel _parent;
    private readonly SettingsRefreshAggregator _settingsRefreshAggregator;

    private readonly DispatchedDelegateCommand _switchProjectCommand;

    private readonly IWpfTextView _textView;
    private readonly IWorkspaceMonitor _workspaceMonitor;

    private readonly Dictionary<string, BulkObservableCollection<BreadcrumbModel>> _locations = new();
    private readonly Dictionary<string, LegacyLabelViewModel> _labels = new();
    private int _request;

    internal BulkObservableCollection<BreadcrumbModel> GetLocation(string instanceId) => this._locations[instanceId];

    internal LegacyLabelViewModel GetLabel(string instanceId) => this._labels[instanceId];

    public LocationBreadcrumbsViewModel(
        EditorBarViewModel parent,
        IWorkspaceMonitor workspaceMonitor,
        ITextDocument textDocument,
        IWpfTextView textView,
        JoinableTaskFactory joinableTaskFactory,
        SettingsRefreshAggregator settingsRefreshAggregator)
    {
        this._parent = Requires.NotNull(parent);
        this._textView = Requires.NotNull(textView);
        Requires.NotNull(textDocument);
        this._joinableTaskFactory = Requires.NotNull(joinableTaskFactory);
        this._workspaceMonitor = Requires.NotNull(workspaceMonitor);
        this._settingsRefreshAggregator = settingsRefreshAggregator;

        foreach (var element in parent.Profile.Layouts.AllElements)
        {
            if (element.Settings is LocationBreadcrumbElementSettings)
            {
                this._locations.Add(element.InstanceId, []);
            }
            else if (element.Settings is FileLabelElementSettings label)
            {
                this._labels.Add(element.InstanceId, new LegacyLabelViewModel(textDocument, textView, label));
            }
        }

        this._settingsRefreshAggregator.SettingsRefreshRequested += this.HandleSettingsChanged;

        var solutionProjectChangeTracker = new SolutionProjectChangeEventAggregator();
        solutionProjectChangeTracker.AddTo(this._disposables);

        this._locationBreadcrumbEventAggregator =
            new LocationBreadcrumbEventAggregator(textDocument, this._workspaceMonitor, solutionProjectChangeTracker);
        this._locationBreadcrumbEventAggregator.AddTo(this._disposables);

        CreateObservableForLocationChanges()
            .ObserveOnDispatcher()
            .Subscribe()
            .AddTo(this._disposables);

        this._switchProjectCommand = new DispatchedDelegateCommand(this.SwitchProject);
        this._openMenuOnProjectCrumb = new DispatchedDelegateCommand(this.OpenContextMenuOnProjectCrumb);
        this._openMenuOnPhysicalCrumb = new DispatchedDelegateCommand(this.OpenContextMenuOnPhysicalBreadcrumb);
        this._openMenuOnSolutionFolderCrumb = new DispatchedDelegateCommand(this.OpenContextMenuOnSolutionFolderCrumb);

        return;

        IObservable<Unit> CreateObservableForLocationChanges()
        {
            var locationInfoChanges = Observable.FromEventPattern(
                    this._locationBreadcrumbEventAggregator,
                    nameof(this._locationBreadcrumbEventAggregator.RefreshRequested))
                .Replay(1)
                .RefCount();

            var throttled = locationInfoChanges.ThrottleFirst(TimeSpan.FromMilliseconds(500));
            var debounced = locationInfoChanges.Throttle(TimeSpan.FromMilliseconds(50));

            return Observable
                .CombineLatest(throttled, debounced)
                .DistinctUntilChanged()
                .PausableBuffered(this._parent.SuspendedChanged)
                .Select(async _ =>
                {
                    await this.UpdateLocationAsync();
                    return Unit.Default;
                })
                .Switch();
        }
    }

    public async Task InitializeAsync()
    {
        await this.UpdateLocationAsync();
    }

    public void Dispose()
    {
        this._settingsRefreshAggregator.SettingsRefreshRequested -= this.HandleSettingsChanged;
        Interlocked.Increment(ref this._request);
        this._disposables.Dispose();
    }

    private void HandleSettingsChanged(object sender, SettingsRefreshEventArgs e)
    {
        this.UpdateLocationAsync().Forget();
    }

    private async Task UpdateLocationAsync()
    {
        if (this._parent.IsUpdateSuspended || (this._locations.Count == 0 && this._labels.Count == 0))
        {
            return;
        }

        var request = Interlocked.Increment(ref this._request);
        LocationNavModel? locationModel = null;
        try
        {
            var locationProvider = await VS.GetRequiredServiceAsync<ILocationProvider, ILocationProvider>();
            locationModel = await locationProvider.CreateAsync(this._textView, CancellationToken.None);
        }
        catch (Exception ex)
        {
            await ex.LogAsync();
        }

        await this._joinableTaskFactory.SwitchToMainThreadAsync();
        if (request != this._request || this._textView.IsClosed)
        {
            return;
        }

        try
        {
            var currentWorkspace = this._workspaceMonitor.CurrentWorkspace;
            if (currentWorkspace != null)
            {
                // run only on file we know are part of a project
                if (locationModel?.Project is GenericProjectInfo projectWrapper)
                {
                    var projects = this._textView.TextBuffer?.AsTextContainer()
                        .GetProjectsAssociatedWithDocument(currentWorkspace);

                    if (projects?.AlternativeContextDocuments is { Count: > 1 })
                    {
                        projectWrapper.UpdateIntelliSenseContext(projects.Value);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            await ex.LogAsync();
        }

        foreach (var label in this._labels.Values)
        {
            label.LocationNavModel = locationModel;
        }

        foreach (var element in this._parent.Profile.Layouts.AllElements)
        {
            if (element.Settings is LocationBreadcrumbElementSettings settings)
            {
                try
                {
                    this._locations[element.InstanceId].SetRange(locationModel == null
                        ? []
                        : this.RebuildLocationBreadcrumbs(settings, locationModel));
                }
                catch (Exception ex)
                {
                    await ex.LogAsync();
                }
            }
        }
    }

    private List<BreadcrumbModel> RebuildLocationBreadcrumbs(
        LocationBreadcrumbElementSettings options,
        LocationNavModel locationModel)
    {
        Requires.NotNull(options);
        Requires.NotNull(locationModel);

        var project = locationModel.Project;
        var colors = this._parent.Profile.Appearance.GetColorSet(EditorAppearanceHelper.GetCurrentMode(this._textView));

        // Rebuild breadcrumbs
        var breadcrumbs = new List<BreadcrumbModel>();

        // 1) Root
        if (options.ShowSolutionRoot)
        {
            var crumb = project switch
            {
                BaseSolutionProjectInfo s => GetSolutionRootPath(s) is { } solutionRootPath
                    ? new PhysicalDirectoryBreadcrumbModel(
                        new PhysicalDirectoryModel("\\", solutionRootPath)
                        {
                            SolutionExplorerPath = s is GenericProjectInfo genericProject
                                ? genericProject.Solution?.FullPath
                                : null
                        },
                        "\\",
                        colors.SolutionBackground,
                        colors.SolutionForeground)
                    {
                        AssociatedDirectory = solutionRootPath,
                        TreeItemsProvider = project is GenericProjectInfo
                            ? () => LocationBreadcrumbTreeBuilder.CreateSolutionRootItemsAsync(this._textView)
                            : () => LocationBreadcrumbTreeBuilder.CreateDirectoryItemsAsync(solutionRootPath, this._textView),
                        ContextCommand = this._openMenuOnPhysicalCrumb
                    }
                    : new BreadcrumbModel(
                        "\\",
                        colors.SolutionBackground,
                        colors.SolutionForeground),

                FileSystemProjectInfo fsProject when fsProject.DirectoryPath != null => new PhysicalDirectoryBreadcrumbModel(
                    new PhysicalDirectoryModel(fsProject.DisplayName, fsProject.DirectoryPath),
                    fsProject.DisplayName,
                    colors.NonSolutionRootBackground,
                    colors.NonSolutionRootForeground)
                {
                    AssociatedDirectory = fsProject.DirectoryPath,
                    TreeItemsProvider = () => LocationBreadcrumbTreeBuilder.CreateDirectoryItemsAsync(fsProject.DirectoryPath, this._textView),
                    ContextCommand = this._openMenuOnPhysicalCrumb
                },

                FileSystemProjectInfo fsProject => new BreadcrumbModel(
                    fsProject.DisplayName,
                    colors.NonSolutionRootBackground,
                    colors.NonSolutionRootForeground),

                NullProjectInfo => new BreadcrumbModel(
                    Strings.CodeFragment!,
                    colors.NonSolutionRootBackground,
                    colors.NonSolutionRootForeground),

                _ => throw new InvalidOperationException("Invalid project type")
            };
            crumb.IconKind = project is BaseSolutionProjectInfo ? BreadcrumbIconKind.SolutionRoot : BreadcrumbIconKind.NonSolutionRoot;
            breadcrumbs.Add(crumb);
        }

        // 2) Solution folders
        if (options.ShowSolutionFolders && project is GenericProjectInfo genericProjectInfo)
        {
            breadcrumbs.AddRange(
                genericProjectInfo.SolutionFolderItems.Zip(genericProjectInfo.SolutionFolders, (folder, name) =>
                    new BreadcrumbModel<SolutionItem>(
                        folder,
                        name,
                        colors.SolutionFolderBackground,
                        colors.SolutionFolderForeground)
                    {
                        IconKind = BreadcrumbIconKind.SolutionFolder,
                        TreeItemsProvider = () => this.GetSolutionFolderChildrenAsync(folder),
                        ContextCommand = this._openMenuOnSolutionFolderCrumb
                    }));
        }

        // 3) Project
        if (options.ShowProject)
        {
            if (!project.ImplicitProject)
            {
                var crumb = project switch
                {
                    GenericProjectInfo { IntelliSenseAlternativeContextsDocuments.Count: > 1 } p => new
                        ProjectContainerBreadcrumbModel(
                            p,
                            p.DisplayName,
                            colors.ProjectBackground,
                            colors.ProjectForeground)
                        {
                            AssociatedDirectory = p.DirectoryPath,
                            TreeItemsProvider = () => LocationBreadcrumbTreeBuilder.CreateProjectItemsAsync(
                                p,
                                this._switchProjectCommand,
                                this._textView),
                            ContextCommand = this._openMenuOnProjectCrumb
                        },

                    BaseSolutionProjectInfo solutionProject => new ProjectContainerBreadcrumbModel(
                        project,
                        project.DisplayName,
                        colors.ProjectBackground,
                        colors.ProjectForeground)
                    {
                        AssociatedDirectory = project.DirectoryPath,
                        TreeItemsProvider = solutionProject is GenericProjectInfo gp
                            ? () => LocationBreadcrumbTreeBuilder.CreateProjectItemsAsync(gp, this._switchProjectCommand, this._textView)
                            : null,
                        ContextCommand = this._openMenuOnProjectCrumb
                    },

                    _ => null
                };

                if (crumb != null)
                {
                    crumb.IconKind = BreadcrumbIconKind.Project;
                    breadcrumbs.Add(crumb);
                }
            }
        }

        // 4) project folders + parent folder
        if (options.ShowProjectFolders && locationModel.ProjectFolders.Length > 0)
        {
            var partialPath = locationModel.Project.DirectoryPath ?? string.Empty;

            var projectFoldersBackground = new SolidColorBrush(colors.ProjectFoldersBackground.ToMediaColor());
            projectFoldersBackground.Freeze();

            var projectFoldersForeground = new SolidColorBrush(colors.ProjectFoldersForeground.ToMediaColor());
            projectFoldersForeground.Freeze();

            // show in-project path part, if there's more that two elements; skip the last element, if that is the parent folder that is displayed separately
            var endIndex = options.ShowParentFolder
                ? locationModel.ProjectFolders.Length - 1
                : locationModel.ProjectFolders.Length;
            for (var i = 0; i < endIndex; i++)
            {
                var pathSegment = locationModel.ProjectFolders[i];
                partialPath = Path.Combine(partialPath, pathSegment);
                var model = new PhysicalDirectoryModel { FullPath = partialPath, Name = pathSegment };
                breadcrumbs.Add(
                    new PhysicalDirectoryBreadcrumbModel(
                        model,
                        pathSegment,
                        projectFoldersBackground,
                        projectFoldersForeground)
                    {
                        IconKind = BreadcrumbIconKind.ProjectFolder,
                        TreeItemsProvider = () => LocationBreadcrumbTreeBuilder.CreateDirectoryItemsAsync(model.FullPath, this._textView),
                        ContextCommand = this._openMenuOnPhysicalCrumb
                    });
            }
        }

        // 5) immediate parent folder (if enabled explicitly, to be displayed as a breadcrumb with a different color or without
        if (options.ShowParentFolder && locationModel.ProjectFolders.Length > 0)
        {
            var parentFolder = Path.GetDirectoryName(locationModel.FilePath)!;
            var parentFolderName = Path.GetFileName(parentFolder);

            var model = new PhysicalDirectoryModel { FullPath = parentFolder, Name = parentFolderName };
            breadcrumbs.Add(
                new PhysicalDirectoryBreadcrumbModel(
                    model,
                    locationModel.ProjectFolders.Last(),
                    colors.ParentFolderBackground,
                    colors.ParentFolderForeground)
                {
                    IconKind = BreadcrumbIconKind.ParentFolder,
                    TreeItemsProvider = () => LocationBreadcrumbTreeBuilder.CreateDirectoryItemsAsync(model.FullPath, this._textView),
                    ContextCommand = this._openMenuOnPhysicalCrumb
                });
        }

        for (var index = 0; index < breadcrumbs.Count; index++)
        {
            var breadcrumbModel = breadcrumbs[index]!;

            // set IsFirst, IsLast, PreviousBreadcrumb and LastBreadcrumb
            breadcrumbModel.IsFirst = index == 0;
            breadcrumbModel.IsLast = index == breadcrumbs.Count - 1;
            breadcrumbModel.PreviousBreadcrumb = index > 0 ? breadcrumbs[index - 1] : null;
            breadcrumbModel.NextBreadcrumb = index < breadcrumbs.Count - 1 ? breadcrumbs[index + 1] : null;
        }

        return breadcrumbs;
    }

    private async Task<IList<MemberTreeItemViewModel>> GetSolutionFolderChildrenAsync(SolutionItem folder)
    {
        await this._joinableTaskFactory.SwitchToMainThreadAsync();
        try
        {
            return await LocationBreadcrumbTreeBuilder.CreateSolutionItemChildrenAsync(folder, this._textView, folder.FullPath);
        }
        catch (ObjectDisposedException)
        {
            // The folder can disappear between rendering the breadcrumb and opening its popup.
            return [];
        }
    }

    private void SwitchProject(object parameter)
    {
        var currentWorkspace = this._workspaceMonitor.CurrentWorkspace;
        if (currentWorkspace != null && parameter is Document document)
        {
            currentWorkspace.SetDocumentContextHack(document.Id);
        }
    }

    private void OpenContextMenuOnPhysicalBreadcrumb(object obj)
    {
        var breadcrumbModel = (obj as FrameworkElement)?.DataContext as PhysicalDirectoryBreadcrumbModel;
        if (breadcrumbModel?.Model == null)
        {
            return;
        }

        new LocationBreadcrumbMenuContext(breadcrumbModel.Model, this._textView).ShowMenu();
    }

    private void OpenContextMenuOnProjectCrumb(object obj)
    {
        var breadcrumbModel = (obj as FrameworkElement)?.DataContext as ProjectContainerBreadcrumbModel;
        if (breadcrumbModel?.Model == null)
        {
            return;
        }

        new LocationBreadcrumbMenuContext(breadcrumbModel.Model, this._textView).ShowMenu();
    }

    private void OpenContextMenuOnSolutionFolderCrumb(object obj)
    {
        var breadcrumbModel = (obj as FrameworkElement)?.DataContext as BreadcrumbModel<SolutionItem>;
        if (breadcrumbModel?.Model == null)
        {
            return;
        }

        new SolutionFolderBreadcrumbMenuContext(breadcrumbModel.Model, this._textView).ShowMenu();
    }

    private static string? GetSolutionRootPath(BaseSolutionProjectInfo project)
    {
        if (project is GenericProjectInfo { Solution.FullPath: { } solutionFullPath })
        {
            return Path.GetDirectoryName(solutionFullPath);
        }

        return project.DirectoryPath;
    }
}
