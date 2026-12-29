// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Collections.Specialized;
using System.IO;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using JPSoftworks.EditorBar.Commands;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.VisualStudio;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.Events;
using JPSoftworks.EditorBar.Helpers.Presentation;
using JPSoftworks.EditorBar.Helpers.VisualStudio;
using JPSoftworks.EditorBar.Options;
using JPSoftworks.EditorBar.ViewModels;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Threading;

namespace JPSoftworks.EditorBar.Controls;

/// <summary>
/// Interaction logic for EditorBarControl.xaml
/// </summary>
internal partial class EditorBarControl : IDisposable
{
    private readonly SingleActionGatedExecutor _delayedSettingsApplicator;
    private readonly CompositeDisposable _disposables = [];
    private readonly JoinableTaskFactory _joinableTaskFactory;
    private readonly EditorBarRow _row;
    private readonly IWpfTextView _textView;
    private readonly EditorBarViewModel _viewModel;
    private readonly EditorBarRowPanel _panel;
    private readonly Button _moreButton;
    private readonly BreadcrumbPopupPreferences _preferences;
    private readonly Dictionary<string, EditorBarBreadcrumbs> _crumbs = new();
    private readonly Dictionary<string, ContextLabel> _contextLabels = new();
    private bool _visible;
    private bool _disposed;

    private PlacementMode PopupPlacement => this._row.Surface == EditorBarSurface.Top
        ? PlacementMode.Bottom
        : PlacementMode.Top;

    internal EditorBarControl(
        IWpfTextView textView,
        JoinableTaskFactory joinableTaskFactory,
        EditorBarViewModel viewModel,
        LayoutRowKey key,
        RowLayout layout)
    {
        var row = viewModel.Profile.Layouts.GetRow(key);
        this._textView = textView;
        this._joinableTaskFactory = joinableTaskFactory;
        this._row = new EditorBarRow(viewModel.Profile.Id, key);
        this.DataContext = this._viewModel = viewModel;
        this.InitializeComponent();
        this._preferences = new BreadcrumbPopupPreferences(this._row, row);

        this._moreButton = CreateButton("More Editor Bar items", KnownMonikers.Ellipsis, null);
        this._moreButton.Click += (_, _) => this.ShowOverflow();
        this._moreButton.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Down)
            {
                this.ShowOverflow();
                e.Handled = true;
            }
        };
        this.OverflowPopup.PlacementTarget = this._moreButton;
        this.OverflowPopup.Placement = this.PopupPlacement;
        this._panel = new EditorBarRowPanel(layout, this.CreateElement, this._moreButton);
        this._panel.SizeChanged += (_, _) => this.OverflowPopup.IsOpen = false;
        this.RowHost.Content = this._panel;
        this._delayedSettingsApplicator = new SingleActionGatedExecutor(this.ApplySettings);
        this._delayedSettingsApplicator.RequestExecution();
        var refresh = new SettingsRefreshAggregator();
        refresh.SettingsRefreshRequested += (_, _) => this._delayedSettingsApplicator.RequestExecution();
        refresh.AddTo(this._disposables);
        this.IsVisibleChanged += this.OnIsVisibleChanged;
        if (key.Surface == EditorBarSurface.Top)
        {
            this._textView.BackgroundBrushChanged += this.OnEditorBackgroundChanged;
        }
    }

    public void Dispose()
    {
        if (this._disposed)
        {
            return;
        }

        this._disposed = true;
        this.IsVisibleChanged -= this.OnIsVisibleChanged;
        if (this._row.Surface == EditorBarSurface.Top)
        {
            this._textView.BackgroundBrushChanged -= this.OnEditorBackgroundChanged;
        }

        this.OverflowPopup.IsOpen = false;
        this._disposables.Dispose();
        if (this._visible)
        {
            this.SetRowVisible(false);
        }
    }

    internal static Border CreateSeparator()
    {
        var separator = new Border
        {
            Width = 1,
            Height = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.3,
            IsHitTestVisible = false,
            SnapsToDevicePixels = true,
        };
        separator.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
        return separator;
    }

    private FrameworkElement CreateElement(RowItem item)
    {
        var element = item.Element;
        switch (element.ElementId)
        {
            case BuiltInElementIds.FlexibleSpace:
            case BuiltInElementIds.Separator:
                return CreateSeparator();
            case BuiltInElementIds.LocationBreadcrumbs:
            case BuiltInElementIds.StructureBreadcrumbs:
                var appearance = this._viewModel.Profile.Appearance;
                var crumbs = new EditorBarBreadcrumbs(item.ResolveBreadcrumbStyle(appearance), appearance.BreadcrumbSeparator)
                {
                    Icons = appearance.BreadcrumbIcons,
                    MemberPopupPlacement = this.PopupPlacement,
                    Preferences = this._preferences,
                };
                if (item.Continuation == null)
                {
                    crumbs.EllipsisButton.ToolTip = element.ElementId == BuiltInElementIds.LocationBreadcrumbs
                        ? "Show hidden location breadcrumbs"
                        : "Show hidden code breadcrumbs";
                }

                var items = new CompositeCollection();
                this.AddBreadcrumbSource(element, items);
                if (item.Continuation is { } continuation)
                {
                    this.AddBreadcrumbSource(continuation, items);
                }

                crumbs.BreadcrumbsItemsControl.ItemsSource = items;

                crumbs.SetBinding(BackgroundProperty, new Binding(nameof(this.Background)) { Source = this });
                ((INotifyCollectionChanged)crumbs.BreadcrumbsItemsControl.Items).CollectionChanged += (_, _) =>
                {
                    if (this.OverflowPopup.IsOpen && this._panel.OverflowItems.Contains(item))
                    {
                        this.OverflowPopup.IsOpen = false;
                    }
                };
                this._crumbs.Add(element.ElementId, crumbs);
                if (item.Continuation != null)
                {
                    this._crumbs.Add(item.Continuation.ElementId, crumbs);
                }

                return crumbs;

            case BuiltInElementIds.OutlineDialect:
            case BuiltInElementIds.CustomLabel or BuiltInElementIds.AgentStatus or BuiltInElementIds.GitBranchLabel or
                BuiltInElementIds.GitRepositoryLabel or BuiltInElementIds.SolutionLabel:
                return this.CreateContextLabel(item);

            case BuiltInElementIds.FileLabel:
                return new LegacyFileLabel { DataContext = this._viewModel.LocationBreadcrumbs.GetLabel(element.InstanceId) };
            default:
                return this.CreateAction(element);
        }
    }

    private ContextLabel CreateContextLabel(RowItem item)
    {
        var id = item.Element.ElementId;
        var label = new ContextLabel(item.Element);
        this._contextLabels.Add(item.Element.InstanceId, label);
        if (item.Element.Settings is CustomLabelElementSettings customLabel)
        {
            this._viewModel.ObserveCustomLabel(customLabel).Subscribe(text =>
            {
                label.ShowCustomText(text);
                CloseOverflow();
            }).AddTo(this._disposables);
        }
        else if (id == BuiltInElementIds.OutlineDialect)
        {
            this._viewModel.DialectMenu.Subscribe(menu =>
            {
                label.ShowDialect(menu?.Status, new DispatchedDelegateCommand(_ =>
                {
                    if (!this._disposed && menu != null && menu.Validate())
                    {
                        var location = GetMenuLocation(label) ?? GetMenuLocation(this._moreButton);
                        (menu with { Location = location }).ShowMenu();
                    }
                }));
                CloseOverflow();
            }).AddTo(this._disposables);
        }
        else if (id == BuiltInElementIds.AgentStatus)
        {
            this._viewModel.AgentChat.Subscribe(chat =>
            {
                var command = chat == null ? null : new DispatchedDelegateCommand(_ => GitActions.OpenAgentChat(chat));
                if (label.UpdateAgent(chat, command))
                {
                    CloseOverflow();
                }
            }).AddTo(this._disposables);
        }
        else if (id == BuiltInElementIds.SolutionLabel)
        {
            this._viewModel.SolutionPath.Subscribe(path => Update(
                Path.GetFileNameWithoutExtension(path),
                path,
                new DispatchedDelegateCommand(_ => Launcher.OpenFolder(Path.GetDirectoryName(path))))).AddTo(this._disposables);
        }
        else if (id == BuiltInElementIds.GitBranchLabel)
        {
            label.GlobalBranchRules = ConfigurationHost.Current.Portable.GitBranch;
            this._viewModel.BranchLabel.Subscribe(state =>
            {
                var repository = state.Repository;
                label.LocalMark = state.Mark;
                label.EditMarksCommand = repository == null ? null : new DispatchedDelegateCommand(
                    _ => GitActions.EditBranchMarksAsync(repository).FireAndForget());
                Update(repository?.Revision, repository?.Root, repository == null ? null : new DispatchedDelegateCommand(
                    _ => new FileActionMenuContext(repository, GetMenuLocation(label)).ShowMenu()));
            }).AddTo(this._disposables);
        }
        else
        {
            this._viewModel.Repository.Subscribe(repository => Update(
                Path.GetFileName(repository?.Root),
                repository?.Root,
                this._viewModel.OpenGitRepositoryFolderCommand)).AddTo(this._disposables);
        }

        return label;

        void Update(string? name, string? path, ICommand? command)
        {
            label.Update(name, path, command);
            CloseOverflow();
        }

        void CloseOverflow()
        {
            if (this.OverflowPopup.IsOpen && this._panel.OverflowItems.Contains(item))
            {
                this.OverflowPopup.IsOpen = false;
            }
        }
    }

    private void AddBreadcrumbSource(LayoutElement element, CompositeCollection items)
    {
        var structure = this._viewModel.StructuralBreadcrumbs;
        if (element.Settings is LocationBreadcrumbElementSettings location)
        {
            items.Add(new CollectionContainer { Collection = this._viewModel.LocationBreadcrumbs.GetLocation(element.InstanceId) });
            if (location.ShowFileName && structure != null)
            {
                items.Add(new CollectionContainer { Collection = structure.FileBreadcrumbs });
            }
        }
        else if (structure != null)
        {
            items.Add(new CollectionContainer { Collection = structure.StructuralBreadcrumbs });
        }
    }

    private (string Title, ImageMoniker Icon, ICommand Command) GetAction(LayoutElement element)
    {
        (ImageMoniker Icon, ICommand Command) action = element.ElementId switch
        {
            BuiltInElementIds.ShowDocumentOutline => (KnownMonikers.DocumentOutline, this._viewModel.ShowDocumentOutlineCommand),
            BuiltInElementIds.LocateInOutline => (KnownMonikers.GoToCurrentLine, this._viewModel.LocateInOutlineCommand),
            BuiltInElementIds.LocateInSolutionExplorer => (KnownMonikers.SwitchSourceOrTarget, this._viewModel.LocateInSolutionExplorerCommand),
            BuiltInElementIds.DebugInformation => (KnownMonikers.StatusInformation, this._viewModel.ShowDebugInformationCommand),
            BuiltInElementIds.OpenDefaultEditor => (KnownMonikers.OpenFile, this._viewModel.OpenDefaultEditorCommand),
            BuiltInElementIds.OpenExternalEditor => (KnownMonikers.OpenFileDialog, this._viewModel.OpenExternalEditorCommand),
            BuiltInElementIds.OpenContainingFolder => (KnownMonikers.OpenFolder, this._viewModel.OpenContainingFolderCommand),
            BuiltInElementIds.OpenTerminal => (KnownMonikers.Console, this._viewModel.OpenTerminalCommand),
            BuiltInElementIds.CopyGitBranchName => (KnownMonikers.Branch, this._viewModel.CopyGitBranchNameCommand),
            BuiltInElementIds.CopyGitRepositoryPath => (KnownMonikers.Repository, this._viewModel.CopyGitRepositoryPathCommand),
            BuiltInElementIds.CopyGitRelativePath => (KnownMonikers.Copy, this._viewModel.CopyGitRelativePathCommand),
            BuiltInElementIds.OpenGitRepositoryFolder => (KnownMonikers.TeamProjectRepositoryFolder, this._viewModel.OpenGitRepositoryFolderCommand),
            BuiltInElementIds.OpenGitRepositoryTerminal => (KnownMonikers.Console, this._viewModel.OpenGitRepositoryTerminalCommand),
            BuiltInElementIds.ShowGitWorktrees => (KnownMonikers.BranchGroup, this._viewModel.ShowGitWorktreesCommand),
            BuiltInElementIds.Options => (KnownMonikers.Settings, new DispatchedDelegateCommand(_ => this.ShowSettingsMenu())),
            _ => throw new InvalidOperationException("Unsupported Editor Bar element."),
        };
        var title = LayoutElementCatalog.Find(element.ElementId)!.DisplayName;
        return (title, action.Icon, action.Command);
    }

    private Button CreateAction(LayoutElement element)
    {
        var action = this.GetAction(element);
        var button = CreateButton(action.Title, action.Icon, action.Command);
        if (this._row.Surface != EditorBarSurface.StatusBar &&
            element.ElementId is BuiltInElementIds.LocateInSolutionExplorer or BuiltInElementIds.DebugInformation or BuiltInElementIds.OpenDefaultEditor)
        {
            button.PreviewGotKeyboardFocus += this.UIElement_OnPreviewGotKeyboardFocus;
        }

        return button;
    }

    private static Button CreateButton(string title, ImageMoniker icon, ICommand? command)
    {
        var button = new Button
        {
            ToolTip = title,
            Content = new CrispImage { Moniker = icon },
            Command = command,
        };
        AutomationProperties.SetName(button, title);
        button.SetResourceReference(StyleProperty, "NoBorderButtonStyle");
        return button;
    }

    protected override void OnContextMenuOpening(ContextMenuEventArgs e)
    {
        base.OnContextMenuOpening(e);

        // Popups can route events through the row but have their own visual tree.
        if (e.Handled || this._disposed || e.OriginalSource is not UIElement source ||
            (source != this && !this.IsAncestorOf(source)))
        {
            return;
        }

        e.Handled = true;
        this.ShowSettingsMenu(e.CursorLeft == -1 && e.CursorTop == -1 ? GetMenuLocation(source) : null);
    }

    private static System.Drawing.Point? GetMenuLocation(UIElement source)
    {
        if (!source.IsVisible)
        {
            return null;
        }

        var point = source.PointToScreen(new Point(0, source.RenderSize.Height));
        return new System.Drawing.Point((int)Math.Round(point.X), (int)Math.Round(point.Y));
    }

    private void ShowSettingsMenu(System.Drawing.Point? location = null) =>
        new SettingsMenuContext(this._textView, this._row, location).ShowMenu();

    private void ShowOverflow(BreadcrumbModel? target = null)
    {
        var items = this.GetOverflowItems().ToArray();
        var index = target == null ? 0 : Array.IndexOf(items, target);
        this.OverflowPopup.ShowOverflow(items, this._preferences, "Filter Editor Bar items", index);
    }

    private IEnumerable<object> GetOverflowItems()
    {
        foreach (var item in this._panel.OverflowItems)
        {
            if (this._crumbs.TryGetValue(item.Element.ElementId, out var crumbs))
            {
                foreach (BreadcrumbModel crumb in crumbs.BreadcrumbsItemsControl.Items)
                {
                    yield return crumb;
                }
            }
            else if (this._contextLabels.TryGetValue(item.Element.InstanceId, out var label))
            {
                if (label.OverflowItem is { } entry)
                {
                    yield return entry;
                }
            }
            else if (item.Element.ElementId == BuiltInElementIds.FileLabel)
            {
                yield return this._viewModel.LocationBreadcrumbs.GetLabel(item.Element.InstanceId);
            }
            else
            {
                var action = this.GetAction(item.Element);
                yield return new MemberListItemViewModel
                {
                    PrimaryName = action.Title,
                    SearchText = action.Title,
                    ImageMoniker = action.Icon,
                    Command = action.Command,
                };
            }
        }
    }

    private void ReapplySettings()
    {
        if (this._disposed)
        {
            return;
        }

        this.ReloadThemeResources();

        // Allow the top bar to follow the editor appearance. Bottom positions use the chrome of their actual host.
        switch (this._row.Surface)
        {
            case EditorBarSurface.Top:
                ApplyTopRowAppearance(
                    this,
                    this._viewModel.Profile.Appearance.Row,
                    EditorAppearanceHelper.GetCurrentMode(this._textView),
                    this._textView.Background);
                break;

            case EditorBarSurface.StatusBar:
                this.SetBinding(BackgroundProperty, new Binding(nameof(Panel.Background))
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(DockPanel), 1),
                    TargetNullValue = Brushes.Transparent,
                });
                this.BorderThickness = new Thickness(0);
                break;

            case EditorBarSurface.Bottom:
                this.Background = (Brush)this.FindResource(VsBrushes.CommandBarGradientKey!)!;
                this.BorderBrush = Brushes.Transparent;
                this.BorderThickness = new Thickness(0);
                break;

            case EditorBarSurface.BottomControl:
            case EditorBarSurface.BottomControlRight:
                this.Background = (Brush)this.FindResource(VsBrushes.ScrollBarBackgroundKey!)!;
                this.BorderBrush = Brushes.Transparent;
                this.BorderThickness = new Thickness(0);
                break;

            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private void OnEditorBackgroundChanged(object sender, BackgroundBrushChangedEventArgs e) =>
        this._delayedSettingsApplicator.RequestExecution();

    private static void ApplyTopRowAppearance(Control control, RowAppearance row, EditorColorMode mode, Brush? editorBackground)
    {
        // Use the effective background for image theming even when the row is transparent.
        control.Background = row.Background switch
        {
            VisualStyle.FullRowTransparent => editorBackground ?? Brushes.Transparent,
            VisualStyle.FullRowCommandBar => (Brush)control.FindResource(VsBrushes.CommandBarGradientKey!)!,
            VisualStyle.FullRowToolWindow => (Brush)control.FindResource(VsBrushes.ToolWindowBackgroundKey!)!,
            VisualStyle.FullRowCustom => row.GetBackground(mode) is { A: > 0 } fill
                ? new SolidColorBrush(fill.ToMediaColor())
                : editorBackground ?? Brushes.Transparent,
            _ => throw new ArgumentOutOfRangeException(nameof(row)),
        };

        control.BorderThickness = row.ShowEdge ? new Thickness(0, 0, 0, 1) : new Thickness(0);
        control.BorderBrush = !row.ShowEdge ? Brushes.Transparent
            : row.UseCustomEdgeColor ? new SolidColorBrush(row.GetEdge(mode).ToMediaColor())
            : (Brush)control.FindResource(SearchControlColors.PopupBorderBrushKey!)!;
    }

    private void ReloadThemeResources()
    {
        StyleHelper.ReplaceResourceDictionary(
            this.Resources.MergedDictionaries,
            "/Themes/EditorBar.",
            $"{this._viewModel.Profile.Layouts.GetRow(this._row.Key).Density}.xaml");
        this.ForceReloadResources();
    }

    private void SetRowVisible(bool visible)
    {
        this._visible = visible;
        this._viewModel.SetRowVisible(visible);
        if (this._crumbs.ContainsKey(BuiltInElementIds.StructureBreadcrumbs))
        {
            this._viewModel.StructuralBreadcrumbs?.SetRowVisible(visible);
        }
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var isVisible = (bool)e.NewValue;
        this.SetRowVisible(isVisible);
        if (isVisible)
        {
            this._delayedSettingsApplicator.OpenGate();
        }
        else
        {
            this.OverflowPopup.IsOpen = false;
            this._delayedSettingsApplicator.CloseGate();
        }
    }

    private void ApplySettings()
    {
        this._joinableTaskFactory.RunAsync(async () =>
        {
            try
            {
                await this._joinableTaskFactory.SwitchToMainThreadAsync();
                this.ReapplySettings();
            }
            catch (Exception ex)
            {
                await ex.LogAsync();
            }
        }).FireAndForget();
    }

    internal bool FocusAndOpenProjectCrumb() =>
        this.FocusCrumb<ProjectContainerBreadcrumbModel>(BuiltInElementIds.LocationBreadcrumbs);

    internal bool FocusAndOpenFirstSymbolCrumb() =>
        this.FocusCrumb<StructureBreadcrumbViewModel>(BuiltInElementIds.LocationBreadcrumbs) ||
        this.FocusCrumb<StructureBreadcrumbViewModel>(BuiltInElementIds.StructureBreadcrumbs);

    internal bool FocusAndOpenLastSymbolCrumb() =>
        this.FocusCrumb<StructureBreadcrumbViewModel>(BuiltInElementIds.StructureBreadcrumbs, true) ||
        this.FocusCrumb<StructureBreadcrumbViewModel>(BuiltInElementIds.LocationBreadcrumbs, true);

    private bool FocusCrumb<T>(string elementId, bool last = false)
        where T : BreadcrumbModel
    {
        if (!this._crumbs.TryGetValue(elementId, out var crumbs))
        {
            return false;
        }

        var matches = crumbs.BreadcrumbsItemsControl.Items.OfType<T>().Where(crumb => crumb.CanHaveChildren);
        var target = last ? matches.LastOrDefault() : matches.FirstOrDefault();
        if (target == null)
        {
            return false;
        }

        if (this._panel.OverflowItems.Any(item => item.Contains(elementId)))
        {
            this.ShowOverflow(target);
        }
        else
        {
            crumbs.FocusBreadcrumb(target);
        }

        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            this.OverflowPopup.IsOpen = false;
            this._textView.VisualElement?.Focus();
        }
    }

    private void UIElement_OnPreviewGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Hotfix: when VS fires View.NavigateBackwards or View.NavigateForwards command from keyboard shortcut,
        // the change of active tab causes VS to change the focus. It moves focus to the first control, which is
        // usually the first button in the editor bar. But the expected behavior is to keep the focus in the editor,
        // so we need to move the focus back to the editor.
        // This event will be raised multiple times, with different sources and old focuses, so I'm
        // going to do the absolutely dumb thing here to make it reliable.

        // Let's assume that we can accept focus changes from buttons that are before or after our button.
        if (e.OldFocus != null && e.OldFocus is not Button)
        {
            this._joinableTaskFactory.RunAsync(async () =>
            {
                await Task.Yield();
                await this._joinableTaskFactory.SwitchToMainThreadAsync();
                this._textView.VisualElement?.Focus();
            }).FireAndForget();
            e.Handled = true;
        }
    }
}
