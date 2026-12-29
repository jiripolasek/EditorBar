// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Commands.Abstractions;
using JPSoftworks.EditorBar.Services;

namespace JPSoftworks.EditorBar.Commands;

[Command(PackageGuids.EditorBarCmdSetString, PackageIds.EditorBarStructureBreadcrumbMenuNavigateToCodeElementCommand)]
internal sealed class NavigateToCodeElementCommand : BaseMenuContextCommand<StructureBreadcrumbMenuContext, NavigateToCodeElementCommand>
{
    protected override async Task ExecuteCoreAsync(StructureBreadcrumbMenuContext context)
    {
        if (context.Outline is { } outline)
        {
            outline.Navigate(outline.Root.NameSpan.Start);
            return;
        }

        await Navigator.NavigateToAnchorAsync(context.CurrentBreadcrumb!.AnchorPoint);
    }
}
