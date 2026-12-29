// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Text;
using System.Windows.Input;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.Persistence;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.Events;
using JPSoftworks.EditorBar.Services;
using JPSoftworks.EditorBar.Services.StructureProviders;
using Microsoft;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Threading;

namespace JPSoftworks.EditorBar.ViewModels;

internal class EditorBarViewModel : ObservableObject, IDisposable
{
    private readonly CompositeDisposable _disposables = [];

    private readonly IWpfTextView _textView;
    private readonly IWorkspaceMonitor _workspaceMonitor;
    private readonly BehaviorSubject<bool> _suspendedChanged = new(true);

    private int _visibleRows;
    private bool _isUpdateSuspended = true;

    public LocationBreadcrumbsViewModel LocationBreadcrumbs { get; }

    public StructuralBreadcrumbsViewModel? StructuralBreadcrumbs { get; }

    internal EditorBarProfile Profile { get; }

    internal IObservable<bool> SuspendedChanged => this._suspendedChanged;

    internal IObservable<GitRepository?> Repository { get; }

    internal IObservable<WorktreeChat?> AgentChat { get; }

    internal IObservable<OutlineDialectMenu?> DialectMenu { get; }

    internal IObservable<string?> SolutionPath { get; }

    internal IObservable<(GitRepository? Repository, LabelStyleRule? Mark)> BranchLabel { get; }

    public ICommand ShowDebugInformationCommand { get; }

    public ICommand ShowDocumentOutlineCommand { get; }

    public ICommand LocateInOutlineCommand { get; }

    public ICommand LocateInSolutionExplorerCommand { get; }

    public ICommand OpenContainingFolderCommand { get; }

    public ICommand OpenTerminalCommand { get; }

    public ICommand CopyGitBranchNameCommand { get; }

    public ICommand CopyGitRepositoryPathCommand { get; }

    public ICommand CopyGitRelativePathCommand { get; }

    public ICommand OpenGitRepositoryFolderCommand { get; }

    public ICommand OpenGitRepositoryTerminalCommand { get; }

    public ICommand ShowGitWorktreesCommand { get; }

    public ICommand OpenExternalEditorCommand { get; }

    public ICommand OpenDefaultEditorCommand { get; }

    public bool IsUpdateSuspended
    {
        get => this._isUpdateSuspended;
        private set
        {
            if (this.SetProperty(ref this._isUpdateSuspended, value))
            {
                this._suspendedChanged.OnNext(this._isUpdateSuspended);
            }
        }
    }

    public EditorBarViewModel(
        IWpfTextView textView,
        ITextDocument textDocument,
        JoinableTaskFactory joinableTaskFactory,
        IStructureProviderService structureProviderService,
        EditorBarProfile profile)
    {
        this.Profile = profile;
        this._textView = Requires.NotNull(textView);
        Requires.NotNull(textDocument);
        Requires.NotNull(joinableTaskFactory);
        Requires.NotNull(structureProviderService);

        var activation = Observable.FromEventPattern(
                handler => textView.GotAggregateFocus += handler,
                handler => textView.GotAggregateFocus -= handler)
            .Select(_ => Unit.Default)
            .StartWith(Unit.Default);

        var fileRenamed = Observable.FromEventPattern<TextDocumentFileActionEventArgs>(
                handler => textDocument.FileActionOccurred += handler,
                handler => textDocument.FileActionOccurred -= handler)
            .Where(change => (change.EventArgs.FileActionType & FileActionTypes.DocumentRenamed) != 0)
            .Select(change => change.EventArgs.FilePath);

        // Labels share their source across rows and release it when the view is hidden.
        this.Repository = this.SuspendedChanged
            .Select(suspended => suspended
                ? Observable.Return<GitRepository?>(null)
                : activation.Select(_ => textDocument.FilePath)
                    .Merge(fileRenamed)
                    .Select(path => GitBranchMonitor.Observe(path)
                        .Catch<GitRepository?, Exception>(LabelUnavailable<GitRepository>)).Switch())
            .Switch()
            .ObserveOnDispatcher()
            .DistinctUntilChanged(repository => (repository?.Root, repository?.Revision, repository?.FilePath, repository?.HasFile))
            .Replay(1)
            .RefCount();

        this.DialectMenu = this.SuspendedChanged
            .Select(suspended => suspended
                ? Observable.Return<OutlineDialectMenu?>(null)
                : Observable.Defer(() =>
                    {
                        ThreadHelper.ThrowIfNotOnUIThread();
                        return OutlineDialectMenu.Observe(textDocument);
                    })
                    .Catch<OutlineDialectMenu?, Exception>(LabelUnavailable<OutlineDialectMenu>))
            .Switch()
            .ObserveOnDispatcher()
            .DistinctUntilChanged()
            .Replay(1)
            .RefCount();

        this.AgentChat = this.Repository
            .DistinctUntilChanged(repository => repository?.Root, StringComparer.OrdinalIgnoreCase)
            .Select(repository => !FeatureFlags.AgentIntegration || repository == null
                ? Observable.Return<WorktreeChat?>(null)
                : WorktreeChatMonitor.Observe(repository)
                    .Catch<WorktreeChat?, Exception>(LabelUnavailable<WorktreeChat>)
                    .StartWith((WorktreeChat?)null))
            .Switch()
            .ObserveOnDispatcher()
            .DistinctUntilChanged(chat => (chat?.Link, chat?.State, chat?.Title, chat?.Updated))
            .Replay(1)
            .RefCount();

        this.SolutionPath = this.SuspendedChanged
            .Select(suspended => suspended ? Observable.Return<string?>(null) : ObserveSolution(activation))
            .Switch()
            .ObserveOnDispatcher()
            .DistinctUntilChanged()
            .Replay(1)
            .RefCount();

        var changes = Observable.FromEventPattern(
                handler => GitActions.BranchMarksChanged += handler,
                handler => GitActions.BranchMarksChanged -= handler)
            .Select(_ => Unit.Default)
            .StartWith(Unit.Default);
        this.BranchLabel = this.Repository.CombineLatest(this.SolutionPath, changes, (repository, solution, _) =>
                ObserveMark(repository, solution).Select(mark => (repository, mark)))
            .Switch()
            .ObserveOnDispatcher()
            .Replay(1)
            .RefCount();

        this._workspaceMonitor = new WorkspaceMonitor(this._textView);
        this._workspaceMonitor.AddTo(this._disposables);

        var settingsRefreshAggregator = new SettingsRefreshAggregator();
        settingsRefreshAggregator.AddTo(this._disposables);

        this.LocationBreadcrumbs = new LocationBreadcrumbsViewModel(
            this,
            this._workspaceMonitor,
            textDocument,
            textView,
            joinableTaskFactory,
            settingsRefreshAggregator);
        this.LocationBreadcrumbs.AddTo(this._disposables);

        try
        {
            this.StructuralBreadcrumbs = new StructuralBreadcrumbsViewModel(
                textView,
                this._workspaceMonitor,
                structureProviderService,
                settingsRefreshAggregator,
                this.SuspendedChanged,
                profile);
            this.StructuralBreadcrumbs.AddTo(this._disposables);
        }
        catch (Exception ex)
        {
            ex.Log();
        }

        this.ShowDebugInformationCommand = new DispatchedDelegateCommand(this.ExecuteShowDebugInfo);
        this.ShowDocumentOutlineCommand = new DispatchedDelegateCommand(
            _ => VS.Commands.ExecuteAsync(PackageGuids.EditorBarCmdSet, PackageIds.ShowDocumentOutlineCommand).FireAndForget());
        this.LocateInOutlineCommand = new DispatchedDelegateCommand(
            _ =>
            {
                // In a split editor, the other view may still own the active caret.
                this._textView.VisualElement?.Focus();
                VS.Commands.ExecuteAsync(PackageGuids.EditorBarCmdSet, PackageIds.LocateInOutlineCommand).FireAndForget();
            });
        this.LocateInSolutionExplorerCommand = new DispatchedDelegateCommand(
            _ => ProjectProperties.SelectInSolutionExplorerAsync(textDocument.FilePath).FireAndForget());
        this.OpenContainingFolderCommand
            = new DispatchedDelegateCommand(_ => Launcher.OpenContaingFolder(textDocument.FilePath));
        this.OpenTerminalCommand
            = new DispatchedDelegateCommand(_ => Launcher.OpenTerminal(textDocument.FilePath));
        this.CopyGitBranchNameCommand = CreateGitCommand(GitActions.CopyGitBranchNameAsync);
        this.CopyGitRepositoryPathCommand = CreateGitCommand(GitActions.CopyGitRepositoryPathAsync);
        this.CopyGitRelativePathCommand = CreateGitCommand(GitActions.CopyGitRelativePathAsync);
        this.OpenGitRepositoryFolderCommand = CreateGitCommand(GitActions.OpenGitRepositoryFolderAsync);
        this.OpenGitRepositoryTerminalCommand = CreateGitCommand(GitActions.OpenGitRepositoryTerminalAsync);
        this.ShowGitWorktreesCommand = CreateGitCommand(GitActions.ShowGitWorktreesAsync);
        this.OpenExternalEditorCommand
            = new DispatchedDelegateCommand(_ => Launcher.OpenInExternalEditor(textDocument.FilePath));
        this.OpenDefaultEditorCommand
            = new DispatchedDelegateCommand(_ => Launcher.OpenInDefaultEditor(textDocument.FilePath));

        ICommand CreateGitCommand(Func<GitRepository, Task> action) =>
            new DispatchedDelegateCommand(_ => GitActions.ExecuteAsync(textDocument.FilePath, action).FireAndForget());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this._disposables.Dispose();
        this._suspendedChanged.Dispose();
    }

    internal void SetRowVisible(bool visible)
    {
        if (visible)
        {
            if (++this._visibleRows == 1)
            {
                this.IsUpdateSuspended = false;
                this.LocationBreadcrumbs.InitializeAsync().FireAndForget();
            }
        }
        else if (--this._visibleRows == 0)
        {
            this.IsUpdateSuspended = true;
        }
    }

    internal IObservable<string> ObserveCustomLabel(CustomLabelElementSettings label)
    {
        if (!label.ExpandVariables)
        {
            return Observable.Return(label.Text);
        }

        var fileName = ProfileResolver.GetFileName(this._textView.GetTextDocumentFromDocumentBuffer()?.FilePath);
        var git = label.UsesGit ? this.Repository : Observable.Return<GitRepository?>(null);
        var solution = label.UsesSolution ? this.SolutionPath : Observable.Return<string?>(null);
        return git.CombineLatest(solution, (repository, path) => label.Render(
                fileName,
                Path.GetFileNameWithoutExtension(path),
                ProfileResolver.GetFileName(repository?.Root),
                repository?.Revision))
            .DistinctUntilChanged();
    }

    private static IObservable<LabelStyleRule?> ObserveMark(GitRepository? repository, string? solution)
    {
        if (repository?.BranchName == null || string.IsNullOrEmpty(solution))
        {
            return Observable.Return<LabelStyleRule?>(null);
        }

        return Observable.Start(() =>
        {
            if (SolutionBranchMarks.GetFilePath(solution) == null)
            {
                return null;
            }

            var marks = SolutionBranchMarks.Load(solution!, repository.GetCommonDirectory());
            return marks.Find(repository.BranchName);
        }).Catch<LabelStyleRule?, Exception>(LabelUnavailable<LabelStyleRule>);
    }

    private static IObservable<string?> ObserveSolution(IObservable<Unit> activation)
    {
        var events = VS.Events.SolutionEvents;
        var opened = Observable.FromEvent<Solution?>(
            handler => events.OnAfterOpenSolution += handler,
            handler => events.OnAfterOpenSolution -= handler);
        var closed = Observable.FromEvent(
            handler => events.OnAfterCloseSolution += handler,
            handler => events.OnAfterCloseSolution -= handler);
        return activation.Merge(opened.Select(_ => Unit.Default)).Merge(closed)
            .Select(_ => Observable.FromAsync(async () => (await VS.Solutions.GetCurrentSolutionAsync())?.FullPath)
                .Catch<string?, Exception>(LabelUnavailable<string>))
            .Switch();
    }

    private static IObservable<T?> LabelUnavailable<T>(Exception exception)
        where T : class
    {
        exception.Log();
        return Observable.Return<T?>(null);
    }

    private void ExecuteShowDebugInfo(object obj)
    {
        var sb = new StringBuilder();

        sb.AppendLine(this._textView.GetTextDocumentFromDocumentBuffer()?.FilePath ?? "(null file name)")
            .AppendLine();

        sb.AppendLine("--------------------------------");
        sb.AppendLine("Workspace: " + this._workspaceMonitor.CurrentWorkspace?.GetType());

        var roles = this._textView.Roles;
        if (roles != null)
        {
            sb.AppendLine("--------------------------------");
            sb.AppendLine("Roles:");
            foreach (var role in roles.OrderBy(static t => t))
            {
                sb.AppendFormat(" - {0}", role).AppendLine();
            }
        }

        // show message box:
        VS.MessageBox.Show(
            sb.ToString(),
            string.Empty,
            OLEMSGICON.OLEMSGICON_INFO,
            OLEMSGBUTTON.OLEMSGBUTTON_OK);
    }
}
