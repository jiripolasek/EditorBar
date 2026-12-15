// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Reactive.Disposables;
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
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Helpers.Events;
using JPSoftworks.EditorBar.Helpers.Presentation;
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
    private readonly Dictionary<string, EditorBarBreadcrumbs> _crumbs = new();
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
        this._textView = textView;
        this._joinableTaskFactory = joinableTaskFactory;
        this._row = new EditorBarRow(viewModel.Profile.Id, key);
        this.DataContext = this._viewModel = viewModel;
        this.InitializeComponent();
        this._moreButton = CreateButton("More Editor Bar items", KnownMonikers.Ellipsis, null);
        this._moreButton.Click += (_, _) => this.ShowOverflow();
        this.OverflowPopup.PlacementTarget = this._moreButton;
        this.OverflowPopup.Placement = this.PopupPlacement;
        this._panel = new EditorBarRowPanel(layout, element => this.CreateElement(element, false), this._moreButton);
        this.RowHost.Content = this._panel;
        this._delayedSettingsApplicator = new SingleActionGatedExecutor(this.ApplySettings);
        this._delayedSettingsApplicator.RequestExecution();
        var refresh = new SettingsRefreshAggregator();
        refresh.SettingsRefreshRequested += (_, _) => this._delayedSettingsApplicator.RequestExecution();
        refresh.AddTo(this._disposables);
        this.IsVisibleChanged += this.OnIsVisibleChanged;
    }

    public void Dispose()
    {
        if (this._disposed)
        {
            return;
        }

        this._disposed = true;
        this.IsVisibleChanged -= this.OnIsVisibleChanged;
        this.OverflowPopup.IsOpen = false;
        this._disposables.Dispose();
        if (this._visible)
        {
            this._viewModel.SetRowVisible(false);
        }
    }

    private FrameworkElement CreateElement(LayoutElement element, bool overflow)
    {
        switch (element.ElementId)
        {
            case BuiltInElementIds.FlexibleSpace:
                return new Border();
            case BuiltInElementIds.LocationBreadcrumbs:
            case BuiltInElementIds.StructureBreadcrumbs:
                var crumbs = new EditorBarBreadcrumbs { MemberPopupPlacement = this.PopupPlacement };
                crumbs.SetBinding(BackgroundProperty, new Binding(nameof(this.Background)) { Source = this });
                var items = new CompositeCollection();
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

                crumbs.BreadcrumbsItemsControl.ItemsSource = items;

                // Both the location tree and the symbol list use this row's member preferences.
                var owner = this._viewModel.Profile.Layouts.GetRow(this._row.Key).Elements
                    .FirstOrDefault(candidate => candidate.Settings is StructureBreadcrumbElementSettings);
                if (owner?.Settings is StructureBreadcrumbElementSettings settings)
                {
                    crumbs.Preferences = new MemberListPreferences(this._row, owner.InstanceId, settings);
                }

                if (!overflow)
                {
                    this._crumbs.Add(element.ElementId, crumbs);
                }

                return crumbs;

            case BuiltInElementIds.FileLabel:
                return new LegacyFileLabel { DataContext = this._viewModel.LocationBreadcrumbs.GetLabel(element.InstanceId) };
            default:
                return this.CreateAction(element, overflow);
        }
    }

    private Button CreateAction(LayoutElement element, bool overflow)
    {
        (ImageMoniker Icon, ICommand? Command) action = element.ElementId switch
        {
            BuiltInElementIds.LocateInSolutionExplorer => (KnownMonikers.SwitchSourceOrTarget, this._viewModel.LocateInSolutionExplorerCommand),
            BuiltInElementIds.DebugInformation => (KnownMonikers.StatusInformation, this._viewModel.ShowDebugInformationCommand),
            BuiltInElementIds.OpenDefaultEditor => (KnownMonikers.OpenFile, this._viewModel.OpenDefaultEditorCommand),
            BuiltInElementIds.OpenExternalEditor => (KnownMonikers.OpenFileDialog, this._viewModel.OpenExternalEditorCommand),
            BuiltInElementIds.OpenContainingFolder => (KnownMonikers.OpenFolder, this._viewModel.OpenContainingFolderCommand),
            BuiltInElementIds.OpenTerminal => (KnownMonikers.Console, this._viewModel.OpenTerminalCommand),
            BuiltInElementIds.Options => (KnownMonikers.Settings, null),
            _ => throw new InvalidOperationException("Unsupported Editor Bar element."),
        };
        var title = LayoutElementCatalog.Find(element.ElementId)!.DisplayName;
        var button = CreateButton(title, action.Icon, action.Command);
        if (overflow)
        {
            button.Content = title;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Padding = new Thickness(8, 4, 8, 4);
            button.Click += (_, _) => this.OverflowPopup.IsOpen = false;
        }
        else if (element.ElementId is BuiltInElementIds.LocateInSolutionExplorer or BuiltInElementIds.DebugInformation or BuiltInElementIds.OpenDefaultEditor)
        {
            button.PreviewGotKeyboardFocus += this.UIElement_OnPreviewGotKeyboardFocus;
        }

        if (element.ElementId == BuiltInElementIds.Options)
        {
            button.Click += (_, _) => this.ShowSettingsMenu();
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
        System.Drawing.Point? location = null;
        if (e.CursorLeft == -1 && e.CursorTop == -1)
        {
            var point = source.PointToScreen(new Point(0, source.RenderSize.Height));
            location = new System.Drawing.Point((int)Math.Round(point.X), (int)Math.Round(point.Y));
        }

        this.ShowSettingsMenu(location);
    }

    private void ShowSettingsMenu(System.Drawing.Point? location = null) =>
        new SettingsMenuContext(this._textView, this._row, location).ShowMenu();

    private void ShowOverflow()
    {
        this.OverflowItems.Children.Clear();
        foreach (var element in this._panel.OverflowElements)
        {
            this.OverflowItems.Children.Add(this.CreateElement(element, true));
        }

        this.OverflowPopup.IsOpen = this.OverflowItems.Children.Count > 0;
    }

    private void OverflowPopup_OnOpened(object sender, EventArgs e) =>
        this.OverflowItems.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));

    private void OverflowPopup_OnClosed(object sender, EventArgs e) => this.OverflowItems.Children.Clear();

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
                switch (this._viewModel.Profile.Appearance.VisualStyle)
                {
                    case VisualStyle.FullRowCommandBar:
                        this.Background = (Brush)this.FindResource(VsBrushes.CommandBarGradientKey!)!;
                        this.BorderBrush = (Brush)this.FindResource(SearchControlColors.PopupBorderBrushKey!)!;
                        this.BorderThickness = new Thickness(0, 0, 0, 1);
                        break;
                    case VisualStyle.FullRowTransparent:
                        // Copy the editor background so ImageThemingUtilities can theme images against it.
                        this.Background = this._textView.Background ?? Brushes.Transparent;
                        this.BorderBrush = (Brush)this.FindResource(SearchControlColors.PopupBorderBrushKey!)!;
                        this.BorderThickness = new Thickness(0, 0, 0, 1);
                        break;
                    case VisualStyle.FullRowToolWindow:
                        this.Background = (Brush)this.FindResource(VsBrushes.ToolWindowBackgroundKey!)!;
                        this.BorderBrush = (Brush)this.FindResource(SearchControlColors.PopupBorderBrushKey!)!;
                        this.BorderThickness = new Thickness(0, 0, 0, 1);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }

                break;

            case EditorBarSurface.Bottom:
                this.Background = (Brush)this.FindResource(VsBrushes.CommandBarGradientKey!)!;
                this.BorderBrush = Brushes.Transparent;
                this.BorderThickness = new Thickness(0);
                break;

            case EditorBarSurface.BottomControl:
                this.Background = (Brush)this.FindResource(VsBrushes.ScrollBarBackgroundKey!)!;
                this.BorderBrush = Brushes.Transparent;
                this.BorderThickness = new Thickness(0);
                break;

            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private void ReloadThemeResources()
    {
        StyleHelper.ReplaceResourceDictionary(
            this.Resources.MergedDictionaries,
            "/Themes/EditorBar.",
            $"{this._viewModel.Profile.Layouts.GetRow(this._row.Key).Density}.xaml");
        this.ForceReloadResources();
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var isVisible = (bool)e.NewValue;
        if (isVisible)
        {
            this._visible = true;
            this._viewModel.SetRowVisible(true);
            this._delayedSettingsApplicator.OpenGate();
        }
        else
        {
            this._visible = false;
            this._viewModel.SetRowVisible(false);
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
        if (!this._crumbs.TryGetValue(elementId, out var crumbs) ||
            !crumbs.BreadcrumbsItemsControl.Items.OfType<T>().Any(crumb => crumb.CanHaveChildren))
        {
            return false;
        }

        if (this._panel.IsOverflowed(elementId))
        {
            this.ShowOverflow();
            var index = this._panel.OverflowElements.ToList().FindIndex(element => element.ElementId == elementId);
            if (index < 0 || this.OverflowItems.Children[index] is not EditorBarBreadcrumbs overflow)
            {
                return false;
            }

            crumbs = overflow;
            crumbs.UpdateLayout();
        }

        if (last)
        {
            crumbs.FocusLastBreadcrumbOfType<T>(crumb => crumb.CanHaveChildren);
        }
        else
        {
            crumbs.FocusFirstBreadcrumbOfType<T>(crumb => crumb.CanHaveChildren);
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
