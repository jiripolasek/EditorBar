// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Helpers;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Commands;

internal abstract class BaseGitCommand<TCommand>(Func<GitRepository, Task> action)
    : BaseMenuContextCommand<FileActionMenuContext, TCommand>
    where TCommand : class, new()
{
    protected override void BeforeQueryStatus(EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        base.BeforeQueryStatus(e);
        this.Command.Visible = this.ActiveContext?.Repository != null;
    }

    protected override Task ExecuteCoreAsync(FileActionMenuContext context) =>
        context.Repository is { } repository ? action(repository) : Task.CompletedTask;
}
