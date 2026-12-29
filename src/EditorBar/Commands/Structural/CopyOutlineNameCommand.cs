// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Helpers;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarStructureBreadcrumbMenuCopyName)]
internal sealed class CopyOutlineNameCommand : BaseMenuContextCommand<StructureBreadcrumbMenuContext, CopyOutlineNameCommand>
{
    protected override Task ExecuteCoreAsync(StructureBreadcrumbMenuContext context)
    {
        if (context.Outline is not { Root: var node } || context.CurrentTextView?.TextSnapshot is not { } snapshot)
        {
            return Task.CompletedTask;
        }

        var name = OutlineSymbolText.Name(node, snapshot.GetText);
        return ClipboardHelper.SetTextAsync(name, "Name copied to clipboard");
    }
}
