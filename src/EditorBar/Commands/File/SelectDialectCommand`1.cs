// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using Microsoft.VisualStudio.Shell;

namespace JPSoftworks.EditorBar.Commands;

internal abstract class SelectDialectCommand<TCommand>(OutlineDialect choice, Func<OutlineFormat, bool>? showFor = null)
    : BaseMenuContextCommand<OutlineDialectMenu, TCommand>
    where TCommand : class, new()
{
    private bool AppliesTo(OutlineFormat format) => showFor?.Invoke(format) ?? format.Supports(choice);

    protected override void BeforeQueryStatus(EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        base.BeforeQueryStatus(e);
        var menu = this.ActiveContext;
        this.Command.Visible = menu != null && this.AppliesTo(menu.Format);
        if (menu == null || !this.Command.Visible)
        {
            return;
        }

        this.Command.Checked = menu.Preference.Selected == choice;
        this.Command.Enabled = choice != OutlineDialect.PowerShell7 || menu.Status.HasPowerShell7;
        if (choice == OutlineDialect.Automatic)
        {
            this.Command.Text = $"Automatic ({menu.Status.Detected})";
        }
        else if (choice == OutlineDialect.PowerShell7)
        {
            this.Command.Text = this.Command.Enabled ? "PowerShell 7" :
                this.Command.Checked ? "PowerShell 7 (unavailable, using 5.1)" : "PowerShell 7 (unavailable)";
        }
    }

    protected override async Task ExecuteCoreAsync(OutlineDialectMenu menu)
    {
        await ThreadHelper.JoinableTaskFactory!.SwitchToMainThreadAsync();
        if (menu.Validate() && this.AppliesTo(menu.Format) &&
            (choice != OutlineDialect.PowerShell7 || menu.Status.HasPowerShell7))
        {
            menu.Preference.Select(choice);
        }
    }
}
