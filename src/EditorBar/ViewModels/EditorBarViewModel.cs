// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Reactive.Disposables;
using System.Reactive.Subjects;
using System.Text;
using System.Windows.Input;
using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Configuration;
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

    public ICommand ShowDebugInformationCommand { get; }

    public ICommand LocateInSolutionExplorerCommand { get; }

    public ICommand OpenContainingFolderCommand { get; }

    public ICommand OpenTerminalCommand { get; }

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
        this.LocateInSolutionExplorerCommand = new DispatchedDelegateCommand(
            _ => ProjectProperties.SelectInSolutionExplorerAsync(textDocument.FilePath).FireAndForget());
        this.OpenContainingFolderCommand
            = new DispatchedDelegateCommand(_ => Launcher.OpenContaingFolder(textDocument.FilePath));
        this.OpenTerminalCommand
            = new DispatchedDelegateCommand(_ => Launcher.OpenTerminal(textDocument.FilePath));
        this.OpenExternalEditorCommand
            = new DispatchedDelegateCommand(_ => Launcher.OpenInExternalEditor(textDocument.FilePath));
        this.OpenDefaultEditorCommand
            = new DispatchedDelegateCommand(_ => Launcher.OpenInDefaultEditor(textDocument.FilePath));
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
