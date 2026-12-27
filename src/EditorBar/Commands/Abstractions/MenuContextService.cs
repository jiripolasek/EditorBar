// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Reactive.Disposables;
using System.Windows.Forms;
using Community.VisualStudio.Toolkit;
using Microsoft;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace JPSoftworks.EditorBar.Commands.Abstractions;

/// <summary>
/// Service that manages active contexts for menus
/// </summary>
internal class MenuContextService : IMenuContextService
{
    private readonly Dictionary<MenuId, MenuContext> _activeContexts = [];

    /// <summary>
    /// Gets the active context for a specific menu
    /// </summary>
    public T? GetActiveContext<T>(MenuId menuId)
        where T : MenuContext
    {
        if (this._activeContexts.TryGetValue(menuId, out var context) && context is T typedContext)
        {
            return typedContext;
        }

        return null;
    }

    /// <summary>
    /// Shows a context menu
    /// </summary>
    public async Task ShowMenuAsync(MenuContext context)
    {
        Requires.NotNull(context);

        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();

        var point = context.ScreenLocation ?? Cursor.Position;
        await context.PrepareAsync();
        var shell = await VS.Services.GetUIShellAsync();
        var menuId = context.MenuId;
        using var active = this.Activate(context);
        using var submenu = context.SubmenuContext is { } child ? this.Activate(child) : null;

        POINTS[] locationPoints = [new() { x = (short)point.X, y = (short)point.Y }];
        _ = shell.ShowContextMenu(0, menuId.PackageGuid, menuId.CommandId, locationPoints, null!);
    }

    private IDisposable Activate(MenuContext context)
    {
        var key = context.ContextId;
        this._activeContexts.TryGetValue(key, out var previous);
        this._activeContexts[key] = context;
        return Disposable.Create(() =>
        {
            if (previous == null)
            {
                this._activeContexts.Remove(key);
            }
            else
            {
                this._activeContexts[key] = previous;
            }
        });
    }
}
