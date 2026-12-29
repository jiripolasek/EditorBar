// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using System.Reflection;

namespace JPSoftworks.EditorBar.Commands.Abstractions;

/// <summary>
/// Base record for all menu context objects.
/// </summary>
internal abstract record MenuContext
{
    // Commands share one context key even when shown in different menus.
    internal MenuId ContextId =>
        this.GetType().GetCustomAttribute<MenuIdAttribute>()?.MenuId
        ?? throw new InvalidOperationException($"Context type {this.GetType().Name} is missing MenuId attribute");

    public virtual MenuId MenuId => this.ContextId;

    // A shared command group can have its own context in several menus.
    public MenuContext? SubmenuContext { get; protected set; }

    /// <summary>
    /// Gets an optional screen location where the menu should be shown.
    /// </summary>
    public virtual Point? ScreenLocation => null;

    public virtual Task PrepareAsync() => Task.CompletedTask;

    /// <summary>
    /// Validates the context before use.
    /// </summary>
    /// <returns>Returns <c>true</c> if menu context parametersa are valid and menu can be shown.</returns>
    public virtual bool Validate()
    {
        return true;
    }
}
